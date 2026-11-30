namespace WebImageScraper.Views;

/// <summary>
/// Modal lightbox inspector dialog for previewing a scraped image and its metadata.
/// </summary>
public partial class LightboxDialogView
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LightboxDialogView"/> class.
    /// </summary>
    public LightboxDialogView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Gets whether the lightbox dialog is currently open.
    /// </summary>
    public bool IsOpen => DialogHost.IsOpen;

    /// <summary>
    /// Opens the lightbox dialog.
    /// </summary>
    public void Show()
    {
        _ = DialogHost.ShowAsync(null!);
    }

    /// <summary>
    /// Closes the lightbox dialog.
    /// </summary>
    public void Close()
    {
        DialogHost.Close(null!);
    }
}
