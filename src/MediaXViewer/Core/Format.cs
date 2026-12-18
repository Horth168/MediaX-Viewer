using System.Globalization;

namespace MediaXViewer.Core;

public static class Format
{
    public static string FileSize(long bytes)
    {
        string[] units = { "bytes", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes:N0} bytes" : v.ToString(v >= 100 ? "0" : "0.#", CultureInfo.CurrentCulture) + " " + units[u];
    }

    public static string Duration(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes}:{t.Seconds:00}";
    }

    public static string Megapixels(int w, int h)
    {
        var mp = w * (double)h / 1_000_000;
        return mp >= 0.1 ? $"  ({mp.ToString("0.#", CultureInfo.CurrentCulture)} MP)" : "";
    }
}
