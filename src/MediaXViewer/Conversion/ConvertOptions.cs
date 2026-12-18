namespace MediaXViewer.Conversion;

public enum OutputFormat { Jpeg, Png }

/// <summary>How a photo is converted. <see cref="Telegram"/> is the one-click preset.</summary>
public sealed record ConvertOptions(OutputFormat Format, int? MaxLongSide, int Quality, bool RemoveLocation, string? OutputFolder)
{
    public const string DefaultFolderName = "Converted";

    public static ConvertOptions Telegram { get; } = new(OutputFormat.Jpeg, 2560, 85, true, null);

    public string Extension => Format == OutputFormat.Png ? ".png" : ".jpg";
}
