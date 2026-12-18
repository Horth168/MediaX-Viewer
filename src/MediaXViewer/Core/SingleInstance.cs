using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace MediaXViewer.Core;

/// <summary>
/// Keeps one MediaX Viewer window per user session. A second launch (for example File Explorer
/// starting the app once per selected file) forwards its arguments to the running instance over a
/// named pipe and exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly string _pipeName;
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();
    private bool _ownsMutex;

    public SingleInstance(string id = "MediaXViewer")
    {
        var user = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        var session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        _pipeName = $"{id}-{user}-{session}";
        _mutex = new Mutex(false, $"Local\\{id}-{user}");
    }

    public string PipeName => _pipeName;

    /// <summary>True if this process is the primary instance.</summary>
    public bool TryBecomePrimary()
    {
        try
        {
            _ownsMutex = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            _ownsMutex = true;
        }
        return _ownsMutex;
    }

    /// <summary>Sends arguments to the primary instance. Returns false if it could not be reached.</summary>
    public bool TrySendToPrimary(IReadOnlyList<string> args, int timeoutMs = 3000)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            client.Connect(timeoutMs);
            var payload = Encoding.UTF8.GetBytes(string.Join("\n", args.Select(a => Path.GetFullPath(a))) + "\n");
            client.Write(payload, 0, payload.Length);
            client.Flush();
            client.WaitForPipeDrain();
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Could not forward arguments to running instance: " + ex.Message);
            return false;
        }
    }

    /// <summary>Starts listening for arguments from secondary instances.</summary>
    public void StartListening(Action<string[]> onArguments)
    {
        var token = _cts.Token;
        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var text = await reader.ReadToEndAsync(token).ConfigureAwait(false);
                    var args = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    onArguments(args);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warn("Pipe listener error: " + ex.Message);
                    await Task.Delay(200).ConfigureAwait(false);
                }
            }
        }, token);
    }

    public void Dispose()
    {
        _cts.Cancel();
        if (_ownsMutex)
        {
            try { _mutex.ReleaseMutex(); } catch (Exception) { }
        }
        _mutex.Dispose();
    }
}
