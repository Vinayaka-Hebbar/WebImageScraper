using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WebImageScraper.Models;

/// <summary>
/// Represents an image discovered on a scraped web page.
/// </summary>
public sealed class ScrapedImage : INotifyPropertyChanged
{
    private bool _isSelected;
    private int _width;
    private int _height;
    private long? _byteLength;
    private string _format = "OTHER";

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrapedImage"/> class.
    /// </summary>
    public ScrapedImage(
        int id,
        string url,
        string fileName,
        string altText,
        string format,
        string sourceTag,
        int width = 0,
        int height = 0)
    {
        Id = id;
        Url = url;
        FileName = fileName;
        AltText = altText;
        _format = format;
        SourceTag = sourceTag;
        _width = width;
        _height = height;
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gets the sequential identifier for this image in the current scrape.
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// Gets the normalized absolute URL of the image.
    /// </summary>
    public string Url { get; }

    /// <summary>
    /// Gets the inferred file name.
    /// </summary>
    public string FileName { get; }

    /// <summary>
    /// Gets the alt text extracted from the page, if any.
    /// </summary>
    public string AltText { get; }

    /// <summary>
    /// Gets the HTML or CSS source tag that referenced this image.
    /// </summary>
    public string SourceTag { get; }

    /// <summary>
    /// Gets or sets the normalized format label (PNG, JPG, WEBP, SVG, GIF, AVIF, ICO, OTHER).
    /// </summary>
    public string Format
    {
        get => _format;
        set
        {
            if (string.Equals(_format, value, StringComparison.Ordinal))
            {
                return;
            }

            _format = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MetaSummary));
        }
    }

    /// <summary>
    /// Gets or sets whether this image is selected for bulk download.
    /// </summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the natural pixel width of the image.
    /// </summary>
    public int Width
    {
        get => _width;
        set
        {
            if (_width == value)
            {
                return;
            }

            _width = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DimensionsText));
            OnPropertyChanged(nameof(MetaSummary));
        }
    }

    /// <summary>
    /// Gets or sets the natural pixel height of the image.
    /// </summary>
    public int Height
    {
        get => _height;
        set
        {
            if (_height == value)
            {
                return;
            }

            _height = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DimensionsText));
            OnPropertyChanged(nameof(MetaSummary));
        }
    }

    /// <summary>
    /// Gets or sets the encoded byte length reported by the server, if known.
    /// </summary>
    public long? ByteLength
    {
        get => _byteLength;
        set
        {
            if (_byteLength == value)
            {
                return;
            }

            _byteLength = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FileSizeText));
            OnPropertyChanged(nameof(MetaSummary));
        }
    }

    /// <summary>
    /// Gets the display name shown on cards and in the lightbox.
    /// </summary>
    public string DisplayName => !string.IsNullOrWhiteSpace(FileName)
        ? FileName
        : (!string.IsNullOrWhiteSpace(AltText) ? AltText : "image");

    /// <summary>
    /// Gets the formatted dimensions text.
    /// </summary>
    public string DimensionsText => Width > 0 && Height > 0
        ? $"{Width}×{Height}"
        : "—";

    /// <summary>
    /// Gets the formatted file size text.
    /// </summary>
    public string FileSizeText => ByteLength is > 0
        ? FormatBytes(ByteLength.Value)
        : "—";

    /// <summary>
    /// Gets the combined metadata line shown in the lightbox.
    /// </summary>
    public string MetaSummary => $"{Format} • {DimensionsText} • {FileSizeText}";

    /// <summary>
    /// Gets the card footer summary of dimensions and file size.
    /// </summary>
    public string CardStats => $"{DimensionsText} • {FileSizeText}";

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        double kb = bytes / 1024.0;
        if (kb < 1024)
        {
            return $"{kb:0.#} KB";
        }

        double mb = kb / 1024.0;
        return $"{mb:0.##} MB";
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
