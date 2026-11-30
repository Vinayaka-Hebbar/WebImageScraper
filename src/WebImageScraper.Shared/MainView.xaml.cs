using System.Collections.Specialized;
using NativeUI.Controls;
using NativeUI.Core;
using NativeUI.Layout;
using WebImageScraper.Models;
using WebImageScraper.Views;

namespace WebImageScraper;

/// <summary>
/// Root view for the Web Image Scraper application.
/// </summary>
[Route("/")]
public partial class MainView
{
    private const int GridColumnCount = 4;
    private MainViewModel? _subscribedViewModel;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainView"/> class.
    /// </summary>
    public MainView()
    {
        InitializeComponent();
        KeyDown += OnMainViewKeyDown;
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <inheritdoc />
    protected override void OnDataContextChanged(DataContextChangedEventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.LightboxOpenRequested -= OnLightboxOpenRequested;
            _subscribedViewModel.PagedImagesChanged -= RebuildGalleryGrid;
        }

        _subscribedViewModel = e.NewValue as MainViewModel;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.LightboxOpenRequested += OnLightboxOpenRequested;
            _subscribedViewModel.PagedImagesChanged += RebuildGalleryGrid;
            RebuildGalleryGrid();
        }
    }

    private void RebuildGalleryGrid()
    {
        GalleryGrid.Children.Clear();
        if (ViewModel is null || ViewModel.PagedImages.Count == 0)
        {
            return;
        }

        int rowCount = (int)Math.Ceiling(ViewModel.PagedImages.Count / (double)GridColumnCount);
        GalleryGrid.Rows = Enumerable.Repeat(GridLength.Auto, rowCount).ToArray();

        for (int i = 0; i < ViewModel.PagedImages.Count; i++)
        {
            ScrapedImage image = ViewModel.PagedImages[i];
            ImageCardView card = new() { DataContext = image };
            card.InspectRequested += img => ViewModel.OpenLightbox(img);
            card.CopyRequested += img => _ = ViewModel.CopyUrlAsync(img);
            card.SaveRequested += img => _ = ViewModel.DownloadSingleAsync(img);
            card.DimensionsLoaded += (img, w, h) => ViewModel.UpdateImageDimensions(img, w, h);

            Grid.SetRow(card, i / GridColumnCount);
            Grid.SetColumn(card, i % GridColumnCount);
            GalleryGrid.Children.Add(card);
        }
    }

    private void OnLightboxOpenRequested(bool shouldOpen)
    {
        if (shouldOpen)
        {
            LightboxDialog.Show();
        }
        else
        {
            LightboxDialog.Close();
        }
    }

    private void OnMainViewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is null || !LightboxDialog.IsOpen)
        {
            return;
        }

        if (e.Key == Key.ArrowLeft)
        {
            ViewModel.PreviousLightboxImage();
            e.Handled = true;
        }
        else if (e.Key == Key.ArrowRight)
        {
            ViewModel.NextLightboxImage();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ViewModel.CloseLightbox();
            e.Handled = true;
        }
    }
}
