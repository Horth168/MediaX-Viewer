using System.Globalization;
using MediaXViewer.Core;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace MediaXViewer.Imaging;

public sealed record InfoEntry(string Label, string Value);

/// <summary>Reads EXIF / camera metadata (JPEG, HEIC, TIFF, PNG, WebP, AVIF ...).</summary>
public static class MetadataReader
{
    public static List<InfoEntry> ReadExif(string path)
    {
        var list = new List<InfoEntry>();
        IReadOnlyList<MetadataExtractor.Directory> dirs;
        try
        {
            dirs = ImageMetadataReader.ReadMetadata(path);
        }
        catch (Exception ex)
        {
            Log.Info($"No metadata for {path}: {ex.Message}");
            return list;
        }

        var ifd0 = dirs.OfType<ExifIfd0Directory>().FirstOrDefault();
        var sub = dirs.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        var gps = dirs.OfType<GpsDirectory>().FirstOrDefault();

        void Add(string label, MetadataExtractor.Directory? dir, int tag)
        {
            if (dir is null || !dir.ContainsTag(tag)) return;
            var text = dir.GetDescription(tag);
            if (!string.IsNullOrWhiteSpace(text)) list.Add(new InfoEntry(label, text.Trim()));
        }

        var make = ifd0?.GetDescription(ExifDirectoryBase.TagMake)?.Trim();
        var model = ifd0?.GetDescription(ExifDirectoryBase.TagModel)?.Trim();
        if (!string.IsNullOrEmpty(model))
        {
            var camera = !string.IsNullOrEmpty(make) && !model.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? $"{make} {model}" : model;
            list.Add(new InfoEntry("Camera", camera));
        }
        Add("Lens", sub, ExifDirectoryBase.TagLensModel);

        if (sub is not null && sub.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var taken))
        {
            list.Add(new InfoEntry("Date taken", taken.ToString("f", CultureInfo.CurrentCulture)));
        }
        Add("Exposure", sub, ExifDirectoryBase.TagExposureTime);
        Add("Aperture", sub, ExifDirectoryBase.TagFNumber);
        Add("ISO", sub, ExifDirectoryBase.TagIsoEquivalent);
        Add("Focal length", sub, ExifDirectoryBase.TagFocalLength);
        Add("Focal length (35mm)", sub, ExifDirectoryBase.Tag35MMFilmEquivFocalLength);
        Add("Flash", sub, ExifDirectoryBase.TagFlash);
        Add("White balance", sub, ExifDirectoryBase.TagWhiteBalanceMode);
        Add("Exposure bias", sub, ExifDirectoryBase.TagExposureBias);
        Add("Metering", sub, ExifDirectoryBase.TagMeteringMode);
        Add("Orientation", ifd0, ExifDirectoryBase.TagOrientation);
        Add("Software", ifd0, ExifDirectoryBase.TagSoftware);

        if (gps is not null)
        {
            var loc = gps.GetGeoLocation();
            if (loc is { } l && !l.IsZero)
            {
                list.Add(new InfoEntry("Location", $"{l.Latitude.ToString("F5", CultureInfo.InvariantCulture)}, {l.Longitude.ToString("F5", CultureInfo.InvariantCulture)}"));
            }
            Add("Altitude", gps, GpsDirectory.TagAltitude);
        }
        return list;
    }
}
