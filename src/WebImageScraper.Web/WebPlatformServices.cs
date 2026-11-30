using System.Net.Http.Json;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebImageScraper.Models;
using WebImageScraper.Services;

namespace WebImageScraper.Web;

/// <summary>
/// Browser WebAssembly implementation of <see cref="IPlatformServices"/> using server proxy endpoints.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed partial class WebPlatformServices : IPlatformServices
{
    private readonly HttpClient _http;
    private Task? _jsModuleTask;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebPlatformServices"/> class.
    /// </summary>
    public WebPlatformServices()
    {
        _http = new HttpClient();
    }

    /// <inheritdoc />
    public async Task<ScrapeFetchResult> FetchHtmlAsync(string url, CancellationToken cancellationToken)
    {
        await EnsureReadyAsync();
        string endpoint = $"/api/scrape?url={Uri.EscapeDataString(url)}";
        ScrapeApiDto? result = await _http.GetFromJsonAsync(
            endpoint,
            WebJsonContext.Default.ScrapeApiDto,
            cancellationToken);

        if (result is null)
        {
            throw new InvalidOperationException("Empty response from /api/scrape.");
        }

        return new ScrapeFetchResult(result.FinalUrl, result.Html);
    }

    /// <inheritdoc />
    public async Task<ImageProbeResult?> ProbeImageAsync(string url, CancellationToken cancellationToken)
    {
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            await EnsureReadyAsync();
            string endpoint = $"/api/probe?url={Uri.EscapeDataString(url)}";
            ProbeApiDto? result = await _http.GetFromJsonAsync(
                endpoint,
                WebJsonContext.Default.ProbeApiDto,
                cancellationToken);

            return result is null ? null : new ImageProbeResult(result.ContentType, result.ContentLength);
        }
        catch
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task CopyTextAsync(string text)
    {
        await EnsureReadyAsync();
        await CopyTextJsAsync(text);
    }

    /// <inheritdoc />
    public async Task<string> DownloadImagesAsync(
        IReadOnlyList<ScrapedImage> images,
        string? pageUrl,
        CancellationToken cancellationToken)
    {
        await EnsureReadyAsync();

        if (images.Count == 1)
        {
            ScrapedImage single = images[0];
            string downloadUrl = $"/api/download?url={Uri.EscapeDataString(single.Url)}&name={Uri.EscapeDataString(single.DisplayName)}";
            TriggerDownloadJs(downloadUrl, single.DisplayName);
            return $"Started download for {single.DisplayName}";
        }

        DownloadZipPayload payload = new(
            images.Select(i => new DownloadFileDto(i.Url, i.DisplayName)).ToList());
        string json = JsonSerializer.Serialize(payload, WebJsonContext.Default.DownloadZipPayload);
        await DownloadZipJsAsync(json);
        return $"Downloaded {images.Count} image(s) as scraped-images.zip";
    }

    private async Task EnsureReadyAsync()
    {
        _jsModuleTask ??= JSHost.ImportAsync("scraper", "../scraper.js");
        await _jsModuleTask;
        if (_http.BaseAddress is null)
        {
            _http.BaseAddress = new Uri(GetOriginJs());
        }
    }

    [JSImport("getOrigin", "scraper")]
    private static partial string GetOriginJs();

    [JSImport("copyText", "scraper")]
    private static partial Task CopyTextJsAsync(string text);

    [JSImport("triggerDownload", "scraper")]
    private static partial void TriggerDownloadJs(string url, string fileName);

    [JSImport("downloadZip", "scraper")]
    private static partial Task DownloadZipJsAsync(string payloadJson);

    internal sealed record ScrapeApiDto(string FinalUrl, string Html);
    internal sealed record ProbeApiDto(string? ContentType, long? ContentLength);
    internal sealed record DownloadFileDto(string Url, string Name);
    internal sealed record DownloadZipPayload(List<DownloadFileDto> Files);

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    [JsonSerializable(typeof(ScrapeApiDto))]
    [JsonSerializable(typeof(ProbeApiDto))]
    [JsonSerializable(typeof(DownloadZipPayload))]
    internal sealed partial class WebJsonContext : JsonSerializerContext;
}
