using NativeUI.Controls.MacOS;
using WebImageScraper;
using WebImageScraper.MacOS;

MainViewModel viewModel = new(new MacOSPlatformServices());
MainView view = new()
{
    DataContext = viewModel
};

using Window window = new()
{
    Title = "Web Image Scraper",
    Width = 1160,
    Height = 840,
    Content = view
};

MacOSHost host = new();
host.Run(window);
