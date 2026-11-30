using System.Collections.Specialized;
using NativeUI.Controls;
using NativeUI.Core;

namespace WebImageScraper.Views;

/// <summary>
/// Top toolbar containing the URL input, scrape progress, recent URLs, and format/search/size filters.
/// </summary>
public partial class HeaderToolbarView
{
    private MainViewModel? _subscribedViewModel;

    /// <summary>
    /// Initializes a new instance of the <see cref="HeaderToolbarView"/> class.
    /// </summary>
    public HeaderToolbarView()
    {
        InitializeComponent();
        UrlInput.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && ViewModel is not null && !ViewModel.IsScraping)
            {
                _ = ViewModel.ScrapeAsync();
                e.Handled = true;
            }
        };
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <inheritdoc />
    protected override void OnDataContextChanged(DataContextChangedEventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.RecentUrls.CollectionChanged -= OnRecentUrlsChanged;
        }

        _subscribedViewModel = e.NewValue as MainViewModel;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.RecentUrls.CollectionChanged += OnRecentUrlsChanged;
            RebuildRecentUrls();
        }
    }

    private void OnRecentUrlsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildRecentUrls();

    private void RebuildRecentUrls()
    {
        RecentUrlsPanel.Children.Clear();
        if (ViewModel is null)
        {
            return;
        }

        foreach (string url in ViewModel.RecentUrls)
        {
            Button chip = new()
            {
                Class = "recent-chip",
                Text = FormatRecentLabel(url)
            };
            chip.Click += (_, _) =>
            {
                ViewModel.Url = url;
                _ = ViewModel.ScrapeAsync();
            };
            RecentUrlsPanel.Children.Add(chip);
        }
    }

    private static string FormatRecentLabel(string url)
    {
        string display = url;
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            display = uri.PathAndQuery == "/" ? uri.Host : $"{uri.Host}{uri.PathAndQuery}";
        }

        return display.Length > 36 ? $"{display[..33]}..." : display;
    }
}
