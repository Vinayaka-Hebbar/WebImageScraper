using System.Net;
using WebImageScraper.Models;

namespace WebImageScraper.Services;

/// <summary>
/// Result of fetching HTML from a target URL.
/// </summary>
/// <param name="FinalUrl">The final resolved URL after redirects.</param>
/// <param name="Html">The HTML document text.</param>
public sealed record ScrapeFetchResult(string FinalUrl, string Html);

/// <summary>
/// Result of probing an image resource for content type and byte length.
/// </summary>
/// <param name="ContentType">The MIME content type, if reported.</param>
/// <param name="ContentLength">The byte length, if reported.</param>
public sealed record ImageProbeResult(string? ContentType, long? ContentLength);

/// <summary>
/// Platform-specific operations for fetching pages, probing images, copying text, and downloading files.
/// </summary>
public interface IPlatformServices
{
    /// <summary>
    /// Fetches HTML content for the given URL.
    /// </summary>
    Task<ScrapeFetchResult> FetchHtmlAsync(string url, CancellationToken cancellationToken);

    /// <summary>
    /// Probes an image URL for content type and content length metadata.
    /// </summary>
    Task<ImageProbeResult?> ProbeImageAsync(string url, CancellationToken cancellationToken);

    /// <summary>
    /// Copies text to the system clipboard.
    /// </summary>
    Task CopyTextAsync(string text);

    /// <summary>
    /// Downloads one or more images and returns a user-facing status message.
    /// </summary>
    Task<string> DownloadImagesAsync(
        IReadOnlyList<ScrapedImage> images,
        string? pageUrl,
        CancellationToken cancellationToken);
}

/// <summary>
/// Default direct-<see cref="HttpClient"/> implementation of <see cref="IPlatformServices"/>.
/// </summary>
public class DefaultPlatformServices : IPlatformServices
{
    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    /// <summary>
    /// Gets the shared <see cref="HttpClient"/> configured with browser-like headers.
    /// </summary>
    protected static HttpClient HttpClient => SharedHttpClient;

    /// <inheritdoc />
    public virtual async Task<ScrapeFetchResult> FetchHtmlAsync(string url, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");

        using HttpResponseMessage response = await SharedHttpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseContentRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();
        string html = await response.Content.ReadAsStringAsync(cancellationToken);
        string finalUrl = response.RequestMessage?.RequestUri?.AbsoluteUri ?? url;
        return new ScrapeFetchResult(finalUrl, html);
    }

    /// <inheritdoc />
    public virtual async Task<ImageProbeResult?> ProbeImageAsync(string url, CancellationToken cancellationToken)
    {
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Head, url);
            using HttpResponseMessage response = await SharedHttpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            string? contentType = response.Content.Headers.ContentType?.MediaType;
            long? contentLength = response.Content.Headers.ContentLength;
            return new ImageProbeResult(contentType, contentLength);
        }
        catch
        {
            return null;
        }
    }

    /// <inheritdoc />
    public virtual Task CopyTextAsync(string text) => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task<string> DownloadImagesAsync(
        IReadOnlyList<ScrapedImage> images,
        string? pageUrl,
        CancellationToken cancellationToken)
    {
        return Task.FromResult($"Prepared {images.Count} image(s).");
    }

    private static HttpClient CreateHttpClient()
    {
        HttpClientHandler handler = new()
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            AutomaticDecompression = DecompressionMethods.All
        };

        HttpClient client = new(handler)
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        return client;
    }
}
