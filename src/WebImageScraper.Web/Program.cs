using System.Runtime.Versioning;
using NativeUI.Controls.Web;
using WebImageScraper;
using WebImageScraper.Web;

[assembly: SupportedOSPlatform("browser")]

WebHost.MapView("/", static () => new MainView { DataContext = new MainViewModel(new WebPlatformServices()) });

await WebHost.HydrateAsync();
