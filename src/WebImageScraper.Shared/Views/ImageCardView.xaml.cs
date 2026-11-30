using WebImageScraper.Models;

namespace WebImageScraper.Views;

/// <summary>
/// Displays a single scraped image card with selection checkbox, format badge, metadata, and quick actions.
/// </summary>
public partial class ImageCardView
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImageCardView"/> class.
    /// </summary>
    public ImageCardView()
    {
        InitializeComponent();

        ThumbnailImage.ImageOpened += (_, _) =>
        {
            if (DataContext is ScrapedImage image && ThumbnailImage.DecodedImage is { } decoded)
            {
                DimensionsLoaded?.Invoke(image, (int)decoded.Size.Width, (int)decoded.Size.Height);
            }
        };

        ThumbnailImage.ImageFailed += (_, _) =>
        {
            ThumbnailImage.IsVisible = false;
            FallbackText.IsVisible = true;
        };

        CopyButton.Click += (_, _) =>
        {
            if (DataContext is ScrapedImage image)
            {
                CopyRequested?.Invoke(image);
            }
        };

        SaveButton.Click += (_, _) =>
        {
            if (DataContext is ScrapedImage image)
            {
                SaveRequested?.Invoke(image);
            }
        };

        InspectButton.Click += (_, _) =>
        {
            if (DataContext is ScrapedImage image)
            {
                InspectRequested?.Invoke(image);
            }
        };
    }

    /// <summary>
    /// Raised when the user clicks Inspect.
    /// </summary>
    public event Action<ScrapedImage>? InspectRequested;

    /// <summary>
    /// Raised when the user clicks Copy.
    /// </summary>
    public event Action<ScrapedImage>? CopyRequested;

    /// <summary>
    /// Raised when the user clicks Save.
    /// </summary>
    public event Action<ScrapedImage>? SaveRequested;

    /// <summary>
    /// Raised when the thumbnail finishes decoding with its natural pixel dimensions.
    /// </summary>
    public event Action<ScrapedImage, int, int>? DimensionsLoaded;
}
