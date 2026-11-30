using System.IO.Compression;
using System.Net;
using System.Text.Json;
using NativeUI.Controls.Web.Server;
using WebImageScraper;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient("Scraper", client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = true,
    MaxAutomaticRedirections = 10,
    AutomaticDecompression = DecompressionMethods.All
});

WebApplication app = builder.Build();

app.MapGet("/api/scrape", async (string url, IHttpClientFactory httpClientFactory, CancellationToken ct) =>
{
    if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
        (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
    {
        return Results.BadRequest(new { error = "Invalid http/https URL." });
    }

    HttpClient client = httpClientFactory.CreateClient("Scraper");
    using HttpRequestMessage request = new(HttpMethod.Get, uri);
    request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");

    using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);
    if (!response.IsSuccessStatusCode)
    {
        return Results.StatusCode((int)response.StatusCode);
    }

    string html = await response.Content.ReadAsStringAsync(ct);
    string finalUrl = response.RequestMessage?.RequestUri?.AbsoluteUri ?? uri.AbsoluteUri;
    return Results.Ok(new ScrapeApiResponse(finalUrl, html));
});

app.MapGet("/api/probe", async (string url, IHttpClientFactory httpClientFactory, CancellationToken ct) =>
{
    if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
        (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
    {
        return Results.BadRequest();
    }

    try
    {
        HttpClient client = httpClientFactory.CreateClient("Scraper");
        using HttpRequestMessage request = new(HttpMethod.Head, uri);
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            return Results.Ok(new ProbeApiResponse(null, null));
        }

        return Results.Ok(new ProbeApiResponse(
            response.Content.Headers.ContentType?.MediaType,
            response.Content.Headers.ContentLength));
    }
    catch
    {
        return Results.Ok(new ProbeApiResponse(null, null));
    }
});

app.MapGet("/api/download", async (string url, string? name, IHttpClientFactory httpClientFactory, CancellationToken ct) =>
{
    if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
        (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
    {
        return Results.BadRequest();
    }

    HttpClient client = httpClientFactory.CreateClient("Scraper");
    using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
    if (!response.IsSuccessStatusCode)
    {
        return Results.StatusCode((int)response.StatusCode);
    }

    byte[] bytes = await response.Content.ReadAsByteArrayAsync(ct);
    string contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
    string fileName = string.IsNullOrWhiteSpace(name) ? "image" : Path.GetFileName(name);
    return Results.File(bytes, contentType, fileName);
});

app.MapPost("/api/download-zip", async (HttpRequest httpRequest, IHttpClientFactory httpClientFactory, CancellationToken ct) =>
{
    DownloadZipRequest? body = await JsonSerializer.DeserializeAsync<DownloadZipRequest>(
        httpRequest.Body,
        new JsonSerializerOptions(JsonSerializerDefaults.Web),
        ct);

    if (body?.Files is null || body.Files.Count == 0)
    {
        return Results.BadRequest();
    }

    HttpClient client = httpClientFactory.CreateClient("Scraper");
    using MemoryStream zipStream = new();
    using (ZipArchive archive = new(zipStream, ZipArchiveMode.Create, leaveOpen: true))
    {
        HashSet<string> usedNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (DownloadFileItem item in body.Files)
        {
            if (!Uri.TryCreate(item.Url, UriKind.Absolute, out Uri? uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            try
            {
                byte[] bytes = await client.GetByteArrayAsync(uri, ct);
                string entryName = MakeUniqueEntryName(usedNames, Path.GetFileName(item.Name));
                ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
                await using Stream entryStream = entry.Open();
                await entryStream.WriteAsync(bytes, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Skip individual failed image fetches.
            }
        }
    }

    return Results.File(zipStream.ToArray(), "application/zip", "scraped-images.zip");
});

app.MapStaticAssets();
app.MapView<MainView>(() => new MainView());
app.MapViews();

app.Run();

static string MakeUniqueEntryName(HashSet<string> usedNames, string rawName)
{
    string baseName = string.IsNullOrWhiteSpace(rawName) ? "image" : rawName;
    if (usedNames.Add(baseName))
    {
        return baseName;
    }

    string stem = Path.GetFileNameWithoutExtension(baseName);
    string ext = Path.GetExtension(baseName);
    int i = 1;
    while (!usedNames.Add($"{stem}-{i}{ext}"))
    {
        i++;
    }

    return $"{stem}-{i}{ext}";
}

internal sealed record ScrapeApiResponse(string FinalUrl, string Html);
internal sealed record ProbeApiResponse(string? ContentType, long? ContentLength);
internal sealed record DownloadFileItem(string Url, string Name);
internal sealed record DownloadZipRequest(List<DownloadFileItem> Files);
