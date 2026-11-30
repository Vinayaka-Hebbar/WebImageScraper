using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using NativeUI.Core;
using WebImageScraper.Models;
using WebImageScraper.Services;

namespace WebImageScraper;

/// <summary>
/// Represents a numbered page button in the pagination bar.
/// </summary>
public sealed class PageButtonItem
{
    private readonly Action<int> _onSelect;
    private bool _isActive;

    /// <summary>
    /// Initializes a new instance of the <see cref="PageButtonItem"/> class.
    /// </summary>
    public PageButtonItem(int pageNumber, bool isActive, Action<int> onSelect)
    {
        PageNumber = pageNumber;
        _isActive = isActive;
        _onSelect = onSelect;
        Label = pageNumber.ToString();
    }

    /// <summary>
    /// Gets the 1-based page number.
    /// </summary>
    public int PageNumber { get; }

    /// <summary>
    /// Gets the display label.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets or sets whether this page is currently active.
    /// </summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
            {
                return;
            }

            _isActive = value;
            if (value)
            {
                _onSelect(PageNumber);
            }
        }
    }
}

/// <summary>
/// ViewModel for <see cref="MainView"/> managing scraping, filtering, pagination, selection, and lightbox inspection.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IPlatformServices _platform;
    private readonly IDispatcher _dispatcher;
    private readonly ImageScraperService _scraper;
    private readonly List<ScrapedImage> _allImages = [];
    private List<ScrapedImage> _filteredImages = [];
    private CancellationTokenSource? _scrapeCts;

    private string _url = "https://nativeui.dev";
    private string _activeFormat = "ALL";
    private string _searchQuery = string.Empty;
    private string _sizeFilter = "Any size";
    private string _selectedPageSize = "24";
    private int _currentPage = 1;
    private bool _isScraping;
    private bool _isIndeterminateProgress;
    private double _progressValue;
    private double _progressMaximum = 100;
    private string _statusMessage = "Enter a URL to extract images.";
    private string _errorMessage = string.Empty;
    private ScrapedImage? _lightboxImage;
    private string? _lastScrapedUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainViewModel"/> class with default platform services.
    /// </summary>
    public MainViewModel()
        : this(new DefaultPlatformServices())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MainViewModel"/> class.
    /// </summary>
    public MainViewModel(IPlatformServices platform, IDispatcher? dispatcher = null)
    {
        _platform = platform;
        _dispatcher = dispatcher ?? Dispatcher.UIThread;
        _scraper = new ImageScraperService(platform);

        ScrapeCommand = new RelayCommand(() => _ = ScrapeAsync(), () => !IsScraping);
        CancelCommand = new RelayCommand(CancelScrape, () => IsScraping);
        SelectAllCommand = new RelayCommand(ToggleSelectAll, () => _filteredImages.Count > 0);
        DownloadSelectedCommand = new RelayCommand(() => _ = DownloadSelectedAsync(), () => SelectedCount > 0);
        PreviousPageCommand = new RelayCommand(() => GoToPage(CurrentPage - 1), () => CanGoPreviousPage);
        NextPageCommand = new RelayCommand(() => GoToPage(CurrentPage + 1), () => CanGoNextPage);
        CloseLightboxCommand = new RelayCommand(CloseLightbox);
        PreviousImageCommand = new RelayCommand(PreviousLightboxImage, () => CanGoPreviousImage);
        NextImageCommand = new RelayCommand(NextLightboxImage, () => CanGoNextImage);
        CopyLightboxUrlCommand = new RelayCommand(() => _ = CopyLightboxUrlAsync(), () => LightboxImage is not null);
        DownloadLightboxImageCommand = new RelayCommand(() => _ = DownloadLightboxImageAsync(), () => LightboxImage is not null);

        RefreshDerivedState();
        PagedImagesChanged?.Invoke();
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Raised when the view should open or close the lightbox dialog.
    /// </summary>
    public event Action<bool>? LightboxOpenRequested;

    /// <summary>
    /// Raised once after <see cref="PagedImages"/> is updated for a page or filter change.
    /// </summary>
    public event Action? PagedImagesChanged;

    /// <summary>
    /// Gets the currently visible slice of filtered images for the active page.
    /// </summary>
    public ObservableCollection<ScrapedImage> PagedImages { get; } = [];

    /// <summary>
    /// Gets the numbered page buttons for the pagination bar.
    /// </summary>
    public ObservableCollection<PageButtonItem> PageButtons { get; } = [];

    /// <summary>
    /// Gets the recently scraped URLs.
    /// </summary>
    public ObservableCollection<string> RecentUrls { get; } = [];

    /// <summary>
    /// Gets the available size filter options.
    /// </summary>
    public IReadOnlyList<string> SizeFilterOptions { get; } =
    [
        "Any size",
        "Large (>= 800px)",
        "Medium (>= 300px)",
        "Icons (< 128px)"
    ];

    /// <summary>
    /// Gets the available page size options.
    /// </summary>
    public IReadOnlyList<string> PageSizeOptions { get; } = ["24", "48", "96"];

    /// <summary>
    /// Gets or sets the target web page URL.
    /// </summary>
    public string Url
    {
        get => _url;
        set
        {
            if (string.Equals(_url, value, StringComparison.Ordinal))
            {
                return;
            }

            _url = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the active format filter (`ALL`, `PNG`, `JPG`, `WEBP`, `SVG`, `GIF`).
    /// </summary>
    public string ActiveFormat
    {
        get => _activeFormat;
        set
        {
            if (string.Equals(_activeFormat, value, StringComparison.Ordinal))
            {
                return;
            }

            _activeFormat = value;
            _currentPage = 1;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsAllFormat));
            OnPropertyChanged(nameof(IsPngFormat));
            OnPropertyChanged(nameof(IsJpgFormat));
            OnPropertyChanged(nameof(IsWebpFormat));
            OnPropertyChanged(nameof(IsSvgFormat));
            OnPropertyChanged(nameof(IsGifFormat));
            ApplyFiltersAndPagination();
        }
    }

    /// <summary>
    /// Gets or sets the search query matching filename, alt text, or URL.
    /// </summary>
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (string.Equals(_searchQuery, value, StringComparison.Ordinal))
            {
                return;
            }

            _searchQuery = value;
            _currentPage = 1;
            OnPropertyChanged();
            ApplyFiltersAndPagination();
        }
    }

    /// <summary>
    /// Gets or sets the active size filter option.
    /// </summary>
    public string SizeFilter
    {
        get => _sizeFilter;
        set
        {
            if (string.Equals(_sizeFilter, value, StringComparison.Ordinal))
            {
                return;
            }

            _sizeFilter = value;
            _currentPage = 1;
            OnPropertyChanged();
            ApplyFiltersAndPagination();
        }
    }

    /// <summary>
    /// Gets or sets the selected page size string (`24`, `48`, `96`).
    /// </summary>
    public string SelectedPageSize
    {
        get => _selectedPageSize;
        set
        {
            if (string.Equals(_selectedPageSize, value, StringComparison.Ordinal))
            {
                return;
            }

            _selectedPageSize = value;
            _currentPage = 1;
            OnPropertyChanged();
            ApplyFiltersAndPagination();
        }
    }

    /// <summary>
    /// Gets the current 1-based page number.
    /// </summary>
    public int CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (_currentPage == value)
            {
                return;
            }

            _currentPage = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets whether a scrape operation is currently running.
    /// </summary>
    public bool IsScraping
    {
        get => _isScraping;
        private set
        {
            if (_isScraping == value)
            {
                return;
            }

            _isScraping = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsNotScraping));
            OnPropertyChanged(nameof(ScrapeButtonText));
            OnPropertyChanged(nameof(IsEmpty));
            ScrapeCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Gets whether no scrape operation is currently running.
    /// </summary>
    public bool IsNotScraping => !IsScraping;

    /// <summary>
    /// Gets whether the progress bar is indeterminate.
    /// </summary>
    public bool IsIndeterminateProgress
    {
        get => _isIndeterminateProgress;
        private set
        {
            if (_isIndeterminateProgress == value)
            {
                return;
            }

            _isIndeterminateProgress = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets the current progress bar value.
    /// </summary>
    public double ProgressValue
    {
        get => _progressValue;
        private set
        {
            if (Math.Abs(_progressValue - value) < 0.01)
            {
                return;
            }

            _progressValue = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets the progress bar maximum value.
    /// </summary>
    public double ProgressMaximum
    {
        get => _progressMaximum;
        private set
        {
            if (Math.Abs(_progressMaximum - value) < 0.01)
            {
                return;
            }

            _progressMaximum = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets the status message displayed to the user.
    /// </summary>
    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (string.Equals(_statusMessage, value, StringComparison.Ordinal))
            {
                return;
            }

            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets the current error message, if any.
    /// </summary>
    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (string.Equals(_errorMessage, value, StringComparison.Ordinal))
            {
                return;
            }

            _errorMessage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasError));
        }
    }

    /// <summary>
    /// Gets whether an error message is present.
    /// </summary>
    public bool HasError => !string.IsNullOrEmpty(_errorMessage);

    /// <summary>
    /// Gets whether recent URLs are available.
    /// </summary>
    public bool HasRecentUrls => RecentUrls.Count > 0;

    /// <summary>
    /// Gets whether there are no images matching the current filter.
    /// </summary>
    public bool IsEmpty => PagedImages.Count == 0 && !IsScraping;

    /// <summary>
    /// Gets the label for the primary scrape button.
    /// </summary>
    public string ScrapeButtonText => IsScraping ? "Scraping..." : "Scrape Images";

    /// <summary>
    /// Gets the summary badge text.
    /// </summary>
    public string CountLabel => _filteredImages.Count == 1
        ? "1 image found"
        : $"{_filteredImages.Count} images found";

    /// <summary>
    /// Gets the total number of selected images.
    /// </summary>
    public int SelectedCount => _allImages.Count(static i => i.IsSelected);

    /// <summary>
    /// Gets whether at least one image is selected.
    /// </summary>
    public bool HasSelectedImages => SelectedCount > 0;

    /// <summary>
    /// Gets the download selected button label.
    /// </summary>
    public string DownloadSelectedText => $"Download Selected ({SelectedCount})";

    /// <summary>
    /// Gets the select-all button label.
    /// </summary>
    public string SelectAllText => _filteredImages.Count > 0 && _filteredImages.All(static i => i.IsSelected)
        ? "Deselect All"
        : "Select All";

    /// <summary>
    /// Gets the pagination range summary text.
    /// </summary>
    public string PageRangeText
    {
        get
        {
            int total = _filteredImages.Count;
            if (total == 0)
            {
                return "Showing 0 of 0";
            }

            int pageSize = GetPageSizeInt();
            int start = ((CurrentPage - 1) * pageSize) + 1;
            int end = Math.Min(CurrentPage * pageSize, total);
            return $"Showing {start}–{end} of {total}";
        }
    }

    /// <summary>
    /// Gets whether the previous page button is enabled.
    /// </summary>
    public bool CanGoPreviousPage => CurrentPage > 1;

    /// <summary>
    /// Gets whether the next page button is enabled.
    /// </summary>
    public bool CanGoNextPage => CurrentPage < GetTotalPages();

    /// <summary>
    /// Gets or sets whether each format chip is active.
    /// </summary>
    public bool IsAllFormat
    {
        get => ActiveFormat == "ALL";
        set { if (value) SetFormat("ALL"); }
    }

    public bool IsPngFormat
    {
        get => ActiveFormat == "PNG";
        set { if (value) SetFormat("PNG"); }
    }

    public bool IsJpgFormat
    {
        get => ActiveFormat == "JPG";
        set { if (value) SetFormat("JPG"); }
    }

    public bool IsWebpFormat
    {
        get => ActiveFormat == "WEBP";
        set { if (value) SetFormat("WEBP"); }
    }

    public bool IsSvgFormat
    {
        get => ActiveFormat == "SVG";
        set { if (value) SetFormat("SVG"); }
    }

    public bool IsGifFormat
    {
        get => ActiveFormat == "GIF";
        set { if (value) SetFormat("GIF"); }
    }

    /// <summary>
    /// Gets the format chip labels with live counts.
    /// </summary>
    public string AllFilterLabel => $"All ({_allImages.Count})";
    public string PngFilterLabel => $"PNG ({CountFormat("PNG")})";
    public string JpgFilterLabel => $"JPG ({CountFormat("JPG")})";
    public string WebpFilterLabel => $"WebP ({CountFormat("WEBP")})";
    public string SvgFilterLabel => $"SVG ({CountFormat("SVG")})";
    public string GifFilterLabel => $"GIF ({CountFormat("GIF")})";

    /// <summary>
    /// Gets the image currently inspected in the lightbox.
    /// </summary>
    public ScrapedImage? LightboxImage
    {
        get => _lightboxImage;
        private set
        {
            if (ReferenceEquals(_lightboxImage, value))
            {
                return;
            }

            _lightboxImage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LightboxTitle));
            OnPropertyChanged(nameof(LightboxMeta));
            OnPropertyChanged(nameof(LightboxUrl));
            OnPropertyChanged(nameof(LightboxImageUrl));
            OnPropertyChanged(nameof(CanGoPreviousImage));
            OnPropertyChanged(nameof(CanGoNextImage));
            CopyLightboxUrlCommand.RaiseCanExecuteChanged();
            DownloadLightboxImageCommand.RaiseCanExecuteChanged();
            PreviousImageCommand.RaiseCanExecuteChanged();
            NextImageCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Gets the lightbox title.
    /// </summary>
    public string LightboxTitle => LightboxImage?.DisplayName ?? string.Empty;

    /// <summary>
    /// Gets the lightbox metadata subtitle.
    /// </summary>
    public string LightboxMeta => LightboxImage?.MetaSummary ?? string.Empty;

    /// <summary>
    /// Gets the lightbox URL string.
    /// </summary>
    public string LightboxUrl => LightboxImage?.Url ?? string.Empty;

    /// <summary>
    /// Gets the lightbox image source string.
    /// </summary>
    public string? LightboxImageUrl => LightboxImage?.Url;

    /// <summary>
    /// Gets whether there is a previous image in the filtered list for lightbox navigation.
    /// </summary>
    public bool CanGoPreviousImage => GetLightboxIndex() > 0;

    /// <summary>
    /// Gets whether there is a next image in the filtered list for lightbox navigation.
    /// </summary>
    public bool CanGoNextImage
    {
        get
        {
            int index = GetLightboxIndex();
            return index >= 0 && index < _filteredImages.Count - 1;
        }
    }

    /// <summary>
    /// Gets the command to start scraping the entered URL.
    /// </summary>
    public RelayCommand ScrapeCommand { get; }

    /// <summary>
    /// Gets the command to cancel an active scrape.
    /// </summary>
    public RelayCommand CancelCommand { get; }

    /// <summary>
    /// Gets the command to toggle selection across all filtered images.
    /// </summary>
    public RelayCommand SelectAllCommand { get; }

    /// <summary>
    /// Gets the command to download all selected images.
    /// </summary>
    public RelayCommand DownloadSelectedCommand { get; }

    /// <summary>
    /// Gets the command to navigate to the previous page.
    /// </summary>
    public RelayCommand PreviousPageCommand { get; }

    /// <summary>
    /// Gets the command to navigate to the next page.
    /// </summary>
    public RelayCommand NextPageCommand { get; }

    /// <summary>
    /// Gets the command to close the lightbox dialog.
    /// </summary>
    public RelayCommand CloseLightboxCommand { get; }

    /// <summary>
    /// Gets the command to inspect the previous image in the lightbox.
    /// </summary>
    public RelayCommand PreviousImageCommand { get; }

    /// <summary>
    /// Gets the command to inspect the next image in the lightbox.
    /// </summary>
    public RelayCommand NextImageCommand { get; }

    /// <summary>
    /// Gets the command to copy the lightbox image URL.
    /// </summary>
    public RelayCommand CopyLightboxUrlCommand { get; }

    /// <summary>
    /// Gets the command to download the lightbox image.
    /// </summary>
    public RelayCommand DownloadLightboxImageCommand { get; }

    /// <summary>
    /// Scrapes the current <see cref="Url"/> and probes discovered image metadata.
    /// </summary>
    public async Task ScrapeAsync()
    {
        if (IsScraping)
        {
            return;
        }

        _scrapeCts?.Cancel();
        _scrapeCts?.Dispose();
        _scrapeCts = new CancellationTokenSource();
        CancellationToken ct = _scrapeCts.Token;

        ErrorMessage = string.Empty;
        IsScraping = true;
        IsIndeterminateProgress = true;
        ProgressValue = 0;
        ProgressMaximum = 100;
        StatusMessage = "Fetching page HTML...";

        try
        {
            (string finalUrl, IReadOnlyList<ScrapedImage> extracted) = await _scraper.ScrapeAsync(Url, ct).ConfigureAwait(false);
            RunOnUi(() =>
            {
                _lastScrapedUrl = finalUrl;
                Url = finalUrl;
                AddRecentUrl(finalUrl);
                ReplaceImages(extracted);
                StatusMessage = $"Found {extracted.Count} image(s). Probing metadata...";
            });

            if (extracted.Count > 0)
            {
                RunOnUi(() =>
                {
                    IsIndeterminateProgress = false;
                    ProgressMaximum = extracted.Count;
                    ProgressValue = 0;
                });

                await _scraper.ProbeMetadataAsync(
                    extracted,
                    (image, probedFormat, probedLength, done, total) => RunOnUi(() =>
                    {
                        if (!string.IsNullOrEmpty(probedFormat))
                        {
                            image.Format = probedFormat;
                        }

                        if (probedLength is > 0)
                        {
                            image.ByteLength = probedLength;
                        }

                        ProgressValue = done;
                        StatusMessage = $"Probing metadata ({done}/{total})...";
                    }),
                    ct).ConfigureAwait(false);

                RunOnUi(() =>
                {
                    RefreshFormatLabels();
                    ApplyFiltersAndPagination();
                });
            }

            RunOnUi(() => StatusMessage = $"Ready • {extracted.Count} image(s) extracted from {GetHostLabel(finalUrl)}");
        }
        catch (OperationCanceledException)
        {
            RunOnUi(() => StatusMessage = "Scrape cancelled.");
        }
        catch (Exception ex)
        {
            RunOnUi(() =>
            {
                ErrorMessage = ex.Message;
                StatusMessage = "Scrape failed.";
            });
        }
        finally
        {
            RunOnUi(() =>
            {
                IsIndeterminateProgress = false;
                IsScraping = false;
            });
        }
    }

    /// <summary>
    /// Cancels the active scrape operation.
    /// </summary>
    public void CancelScrape()
    {
        _scrapeCts?.Cancel();
    }

    /// <summary>
    /// Sets the active format filter.
    /// </summary>
    public void SetFormat(string format)
    {
        ActiveFormat = format;
    }

    /// <summary>
    /// Navigates to the specified 1-based page number.
    /// </summary>
    public void GoToPage(int pageNumber)
    {
        int totalPages = GetTotalPages();
        int clamped = Math.Clamp(pageNumber, 1, totalPages);
        if (clamped == CurrentPage)
        {
            return;
        }

        CurrentPage = clamped;
        UpdatePagedSlice();
    }

    /// <summary>
    /// Opens the lightbox dialog for the specified image.
    /// </summary>
    public void OpenLightbox(ScrapedImage image)
    {
        LightboxImage = image;
        LightboxOpenRequested?.Invoke(true);
    }

    /// <summary>
    /// Closes the lightbox dialog.
    /// </summary>
    public void CloseLightbox()
    {
        LightboxOpenRequested?.Invoke(false);
    }

    /// <summary>
    /// Navigates to the previous image in the lightbox.
    /// </summary>
    public void PreviousLightboxImage()
    {
        int index = GetLightboxIndex();
        if (index > 0)
        {
            LightboxImage = _filteredImages[index - 1];
        }
    }

    /// <summary>
    /// Navigates to the next image in the lightbox.
    /// </summary>
    public void NextLightboxImage()
    {
        int index = GetLightboxIndex();
        if (index >= 0 && index < _filteredImages.Count - 1)
        {
            LightboxImage = _filteredImages[index + 1];
        }
    }

    /// <summary>
    /// Copies the given image's URL to the clipboard.
    /// </summary>
    public async Task CopyUrlAsync(ScrapedImage image)
    {
        await _platform.CopyTextAsync(image.Url);
        StatusMessage = $"Copied URL for {image.DisplayName}";
    }

    /// <summary>
    /// Downloads a single image using the platform download handler.
    /// </summary>
    public async Task DownloadSingleAsync(ScrapedImage image)
    {
        try
        {
            StatusMessage = $"Downloading {image.DisplayName}...";
            string message = await _platform.DownloadImagesAsync([image], _lastScrapedUrl, CancellationToken.None);
            StatusMessage = message;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>
    /// Downloads all currently selected images.
    /// </summary>
    public async Task DownloadSelectedAsync()
    {
        List<ScrapedImage> selected = _allImages.Where(static i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            return;
        }

        try
        {
            StatusMessage = $"Downloading {selected.Count} image(s)...";
            string message = await _platform.DownloadImagesAsync(selected, _lastScrapedUrl, CancellationToken.None);
            StatusMessage = message;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>
    /// Updates natural dimensions when an image finishes decoding in the UI.
    /// </summary>
    public void UpdateImageDimensions(ScrapedImage image, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        bool changed = image.Width != width || image.Height != height;
        if (!changed)
        {
            return;
        }

        image.Width = width;
        image.Height = height;

        if (ReferenceEquals(LightboxImage, image))
        {
            OnPropertyChanged(nameof(LightboxMeta));
        }

        if (SizeFilter != "Any size")
        {
            ApplyFiltersAndPagination();
        }
    }

    private void ReplaceImages(IReadOnlyList<ScrapedImage> extracted)
    {
        foreach (ScrapedImage existing in _allImages)
        {
            existing.PropertyChanged -= OnImagePropertyChanged;
        }

        _allImages.Clear();
        foreach (ScrapedImage item in extracted)
        {
            item.PropertyChanged += OnImagePropertyChanged;
            _allImages.Add(item);
        }

        _currentPage = 1;
        RefreshFormatLabels();
        ApplyFiltersAndPagination();
    }

    private void OnImagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScrapedImage.IsSelected))
        {
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(HasSelectedImages));
            OnPropertyChanged(nameof(DownloadSelectedText));
            OnPropertyChanged(nameof(SelectAllText));
            DownloadSelectedCommand.RaiseCanExecuteChanged();
        }
        else if (e.PropertyName == nameof(ScrapedImage.Format))
        {
            RefreshFormatLabels();
        }
    }

    private void ToggleSelectAll()
    {
        if (_filteredImages.Count == 0)
        {
            return;
        }

        bool shouldSelect = !_filteredImages.All(static i => i.IsSelected);
        foreach (ScrapedImage image in _filteredImages)
        {
            image.IsSelected = shouldSelect;
        }

        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelectedImages));
        OnPropertyChanged(nameof(DownloadSelectedText));
        OnPropertyChanged(nameof(SelectAllText));
        DownloadSelectedCommand.RaiseCanExecuteChanged();
    }

    private void ApplyFiltersAndPagination()
    {
        string query = SearchQuery.Trim();

        _filteredImages = _allImages.Where(img =>
        {
            if (ActiveFormat != "ALL" && !string.Equals(img.Format, ActiveFormat, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(query) &&
                !img.FileName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !img.AltText.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !img.Url.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return MatchesSizeFilter(img);
        }).ToList();

        int totalPages = GetTotalPages();
        if (CurrentPage > totalPages)
        {
            CurrentPage = totalPages;
        }

        UpdatePagedSlice();
    }

    private bool MatchesSizeFilter(ScrapedImage img)
    {
        int maxDim = Math.Max(img.Width, img.Height);
        return SizeFilter switch
        {
            "Large (>= 800px)" => maxDim >= 800,
            "Medium (>= 300px)" => maxDim >= 300,
            "Icons (< 128px)" => maxDim > 0 && maxDim < 128,
            _ => true
        };
    }

    private void UpdatePagedSlice()
    {
        int pageSize = GetPageSizeInt();
        int skip = (CurrentPage - 1) * pageSize;

        PagedImages.Clear();
        foreach (ScrapedImage item in _filteredImages.Skip(skip).Take(pageSize))
        {
            PagedImages.Add(item);
        }

        PageButtons.Clear();
        int totalPages = GetTotalPages();
        for (int p = 1; p <= totalPages; p++)
        {
            PageButtons.Add(new PageButtonItem(p, p == CurrentPage, GoToPage));
        }

        RefreshDerivedState();
        PagedImagesChanged?.Invoke();
    }

    private void RefreshDerivedState()
    {
        OnPropertyChanged(nameof(CountLabel));
        OnPropertyChanged(nameof(PageRangeText));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelectedImages));
        OnPropertyChanged(nameof(DownloadSelectedText));
        OnPropertyChanged(nameof(SelectAllText));
        OnPropertyChanged(nameof(CanGoPreviousPage));
        OnPropertyChanged(nameof(CanGoNextPage));
        OnPropertyChanged(nameof(IsEmpty));
        SelectAllCommand.RaiseCanExecuteChanged();
        DownloadSelectedCommand.RaiseCanExecuteChanged();
        PreviousPageCommand.RaiseCanExecuteChanged();
        NextPageCommand.RaiseCanExecuteChanged();
    }

    private void RefreshFormatLabels()
    {
        OnPropertyChanged(nameof(AllFilterLabel));
        OnPropertyChanged(nameof(PngFilterLabel));
        OnPropertyChanged(nameof(JpgFilterLabel));
        OnPropertyChanged(nameof(WebpFilterLabel));
        OnPropertyChanged(nameof(SvgFilterLabel));
        OnPropertyChanged(nameof(GifFilterLabel));
    }

    private int CountFormat(string format) =>
        _allImages.Count(img => string.Equals(img.Format, format, StringComparison.OrdinalIgnoreCase));

    private int GetPageSizeInt() =>
        int.TryParse(SelectedPageSize, out int parsed) && parsed > 0 ? parsed : 24;

    private int GetTotalPages()
    {
        int pageSize = GetPageSizeInt();
        return Math.Max(1, (int)Math.Ceiling(_filteredImages.Count / (double)pageSize));
    }

    private int GetLightboxIndex()
    {
        if (LightboxImage is null)
        {
            return -1;
        }

        return _filteredImages.IndexOf(LightboxImage);
    }

    private async Task CopyLightboxUrlAsync()
    {
        if (LightboxImage is not null)
        {
            await CopyUrlAsync(LightboxImage);
        }
    }

    private async Task DownloadLightboxImageAsync()
    {
        if (LightboxImage is not null)
        {
            await DownloadSingleAsync(LightboxImage);
        }
    }

    private void AddRecentUrl(string url)
    {
        int existingIndex = -1;
        for (int i = 0; i < RecentUrls.Count; i++)
        {
            if (string.Equals(RecentUrls[i], url, StringComparison.OrdinalIgnoreCase))
            {
                existingIndex = i;
                break;
            }
        }

        if (existingIndex >= 0)
        {
            RecentUrls.RemoveAt(existingIndex);
        }

        RecentUrls.Insert(0, url);
        while (RecentUrls.Count > 5)
        {
            RecentUrls.RemoveAt(RecentUrls.Count - 1);
        }

        OnPropertyChanged(nameof(HasRecentUrls));
    }

    private static string GetHostLabel(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri.Host : url;

    private void RunOnUi(Action action)
    {
        if (_dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            _dispatcher.Invoke(action);
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// Simple <see cref="ICommand"/> implementation with explicit <see cref="RaiseCanExecuteChanged"/>.
    /// </summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool>? _canExecute;

        /// <summary>
        /// Initializes a new instance of the <see cref="RelayCommand"/> class.
        /// </summary>
        public RelayCommand(Action execute, Func<bool>? canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        /// <inheritdoc />
        public event EventHandler? CanExecuteChanged;

        /// <inheritdoc />
        public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

        /// <inheritdoc />
        public void Execute(object? parameter) => _execute();

        /// <summary>
        /// Notifies listeners that <see cref="CanExecute"/> may have changed.
        /// </summary>
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
