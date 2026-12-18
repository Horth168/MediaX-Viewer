using MediaXViewer.Core;
using System.Globalization;
using ImageMagick;
using ImageMagick.Formats;

namespace MediaXViewer.Conversion;

public sealed record ConvertResult(string Source, string? Output, string? Error)
{
    public bool Ok => Error is null;
}

/// <summary>Converts one photo (HEIC, JPG, …) to a share-ready JPG/PNG. UI-free.</summary>
public static class PhotoConverter
{
    private const string ExifDateFormat = "yyyy:MM:dd HH:mm:ss";

    public static ConvertResult Convert(string source, ConvertOptions options, string outputFolder, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            // Read through a stream: Magick's own path handling mangles some non-ASCII (e.g. Khmer) names.
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var image = new MagickImage(input);
            ct.ThrowIfCancellationRequested();

            // Capture the metadata we keep before anything modifies the image.
            var exif = image.GetExifProfile();
            var dateText = exif?.GetValue(ExifTag.DateTimeOriginal)?.Value;
            var make = exif?.GetValue(ExifTag.Make)?.Value;
            var model = exif?.GetValue(ExifTag.Model)?.Value;

            image.AutoOrient();

            var icc = image.GetColorProfile();
            if (icc is not null && !IsSrgb(icc))
            {
                image.TransformColorSpace(ColorProfiles.SRGB);
            }

            if (options.MaxLongSide is int max)
            {
                image.Resize(new MagickGeometry((uint)max, (uint)max) { Greater = true });
            }

            if (options.RemoveLocation)
            {
                image.Strip();
                var clean = new ExifProfile();
                if (dateText is not null) clean.SetValue(ExifTag.DateTimeOriginal, dateText);
                if (make is not null) clean.SetValue(ExifTag.Make, make);
                if (model is not null) clean.SetValue(ExifTag.Model, model);
                image.SetProfile(clean);
            }
            else
            {
                var keep = image.GetExifProfile();
                if (keep is not null)
                {
                    keep.SetValue(ExifTag.Orientation, (ushort)1);
                    image.SetProfile(keep);
                }
            }
            image.Orientation = Orientation.TopLeft;

            if (options.Format == OutputFormat.Jpeg)
            {
                if (image.HasAlpha)
                {
                    // JPG has no transparency: put transparent areas on white instead of black.
                    image.BackgroundColor = MagickColors.White;
                    image.Alpha(AlphaAction.Remove);
                }
                image.Quality = (uint)options.Quality;
                image.Format = MagickFormat.Jpeg;
            }
            else
            {
                image.Format = MagickFormat.Png;
            }

            // Encode fully in memory first, so a failure can never leave a partial output file.
            using var buffer = new MemoryStream();
            image.Write(buffer);
            ct.ThrowIfCancellationRequested();

            Directory.CreateDirectory(outputFolder);
            var baseName = Path.GetFileNameWithoutExtension(source);
            var output = WriteUnique(outputFolder, baseName, options.Extension, fs => { buffer.Position = 0; buffer.CopyTo(fs); });

            try
            {
                File.SetLastWriteTime(output, ParseExifDate(dateText) ?? File.GetLastWriteTime(source));
            }
            catch (Exception ex)
            {
                // The converted file is complete and valid; a timestamp problem must not report failure.
                Log.Warn($"Could not set the file date of {output}: {ex.Message}");
            }
            return new ConvertResult(source, output, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new ConvertResult(source, null, ShortMessage(ex));
        }
    }

    private const int MaxNameAttempts = 1000;

    /// <summary>
    /// Creates a new file (never overwriting) at the first free name and writes it. Only "already exists"
    /// triggers a retry with the next name; a failure while writing deletes the partial file and rethrows.
    /// </summary>
    internal static string WriteUnique(string folder, string baseName, string extension, Action<Stream> write,
        Func<string, string, string, string>? pickPath = null)
    {
        pickPath ??= OutputNaming.UniquePath;
        for (int attempt = 0; attempt < MaxNameAttempts; attempt++)
        {
            var path = pickPath(folder, baseName, extension);
            FileStream fs;
            try
            {
                fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (File.Exists(path))
            {
                continue; // appeared between the check and the create: take the next free name
            }

            try
            {
                using (fs) write(fs);
                return path;
            }
            catch
            {
                try { File.Delete(path); } catch (Exception) { }
                throw;
            }
        }
        throw new IOException("Could not find a free output file name.");
    }

    private static bool IsSrgb(IColorProfile profile)
    {
        var name = profile.Description ?? "";
        return name.Contains("sRGB", StringComparison.OrdinalIgnoreCase);
    }

    private static DateTime? ParseExifDate(string? text) =>
        DateTime.TryParseExact(text, ExifDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string ShortMessage(Exception ex)
    {
        var msg = ex.Message.Split('\n')[0].Trim();
        return msg.Length > 200 ? msg[..200] : msg;
    }
}
