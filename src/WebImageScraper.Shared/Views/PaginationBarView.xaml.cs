using System.Collections.Specialized;
using NativeUI.Controls;
using NativeUI.Core;

namespace WebImageScraper.Views;

/// <summary>
/// Footer bar displaying item range, page size selector, and page navigation buttons.
/// </summary>
public partial class PaginationBarView
{
    private MainViewModel? _subscribedViewModel;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaginationBarView"/> class.
    /// </summary>
    public PaginationBarView()
    {
        InitializeComponent();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <inheritdoc />
    protected override void OnDataContextChanged(DataContextChangedEventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PageButtons.CollectionChanged -= OnPageButtonsChanged;
        }

        _subscribedViewModel = e.NewValue as MainViewModel;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PageButtons.CollectionChanged += OnPageButtonsChanged;
            RebuildPageNumbers();
        }
    }

    private void OnPageButtonsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildPageNumbers();

    private void RebuildPageNumbers()
    {
        PageNumbersPanel.Children.Clear();
        if (ViewModel is null)
        {
            return;
        }

        foreach (PageButtonItem item in ViewModel.PageButtons)
        {
            Toggle btn = new()
            {
                Class = "page-btn",
                Content = item.Label,
                IsPressed = item.IsActive
            };
            btn.PropertyChanged += (_, args) =>
            {
                if (args.Property == Toggle.IsPressedProperty && btn.IsPressed)
                {
                    ViewModel.GoToPage(item.PageNumber);
                }
            };
            PageNumbersPanel.Children.Add(btn);
        }
    }
}
