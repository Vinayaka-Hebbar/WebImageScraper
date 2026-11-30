using System.Net;
using System.Text.RegularExpressions;
using WebImageScraper.Models;

namespace WebImageScraper.Services;

/// <summary>
/// Extracts, normalizes, deduplicates, and probes image references from HTML documents.
/// </summary>
public sealed partial class ImageScraperService
{
    private readonly IPlatformServices _platform;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImageScraperService"/> class.
    /// </summary>
    public ImageScraperService(IPlatformServices platform)
    {
        _platform = platform;
    }

    /// <summary>
    /// Fetches the target page and extracts all unique image entries.
    /// </summary>
    public async Task<(string FinalUrl, IReadOnlyList<ScrapedImage> Images)> ScrapeAsync(
        string rawUrl,
        CancellationToken cancellationToken)
    {
        string normalizedUrl = NormalizeInputUrl(rawUrl);
        ScrapeFetchResult fetchResult = await _platform.FetchHtmlAsync(normalizedUrl, cancellationToken);
        IReadOnlyList<ScrapedImage> images = ExtractImages(fetchResult.Html, fetchResult.FinalUrl);
        return (fetchResult.FinalUrl, images);
    }

    /// <summary>
    /// Probes image headers concurrently and invokes <paramref name="onItemProbed"/> for each result.
    /// </summary>
    public async Task ProbeMetadataAsync(
        IReadOnlyList<ScrapedImage> images,
        Action<ScrapedImage, string?, long?, int, int>? onItemProbed,
        CancellationToken cancellationToken)
    {
        if (images.Count == 0)
        {
            return;
        }

        using SemaphoreSlim semaphore = new(6);
        int completed = 0;
        int total = images.Count;

        Task[] tasks = new Task[total];
        for (int i = 0; i < total; i++)
        {
            ScrapedImage image = images[i];
            tasks[i] = ProbeOneAsync(image);
        }

        await Task.WhenAll(tasks);

        async Task ProbeOneAsync(ScrapedImage image)
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            string? probedFormat = null;
            long? probedLength = null;
            try
            {
                ImageProbeResult? probe = await _platform.ProbeImageAsync(image.Url, cancellationToken).ConfigureAwait(false);
                if (probe is not null)
                {
                    if (!string.IsNullOrWhiteSpace(probe.ContentType))
                    {
                        string fmt = InferFormatFromMime(probe.ContentType);
                        if (fmt != "OTHER")
                        {
                            probedFormat = fmt;
                        }
                    }

                    if (probe.ContentLength is > 0)
                    {
                        probedLength = probe.ContentLength;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Ignore individual probe failures.
            }
            finally
            {
                semaphore.Release();
                int done = Interlocked.Increment(ref completed);
                onItemProbed?.Invoke(image, probedFormat, probedLength, done, total);
            }
        }
    }

    /// <summary>
    /// Extracts and deduplicates image candidates from an HTML string.
    /// </summary>
    public static IReadOnlyList<ScrapedImage> ExtractImages(string html, string pageUrl)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        Uri? pageUri = Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri? parsedPage) ? parsedPage : null;
        Uri? baseUri = pageUri;

        Match baseMatch = BaseTagRegex().Match(html);
        if (baseMatch.Success)
        {
            string? baseHref = GetAttribute(baseMatch.Value, "href");
            if (!string.IsNullOrWhiteSpace(baseHref) &&
                TryResolveUri(baseHref, pageUri, out Uri? resolvedBase))
            {
                baseUri = resolvedBase;
            }
        }

        List<ScrapedImage> results = [];
        HashSet<string> seenUrls = new(StringComparer.OrdinalIgnoreCase);
        int nextId = 1;

        void TryAdd(string? rawSrc, string alt, string sourceTag, int width = 0, int height = 0)
        {
            if (string.IsNullOrWhiteSpace(rawSrc))
            {
                return;
            }

            string decoded = WebUtility.HtmlDecode(rawSrc).Trim();
            if (decoded.Length == 0 ||
                decoded.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("#", StringComparison.Ordinal))
            {
                return;
            }

            string canonical;
            if (decoded.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                canonical = decoded;
            }
            else if (TryResolveUri(decoded, baseUri, out Uri? resolved))
            {
                UriBuilder builder = new(resolved!) { Fragment = string.Empty };
                canonical = builder.Uri.AbsoluteUri;
            }
            else
            {
                return;
            }

            if (!seenUrls.Add(canonical))
            {
                return;
            }

            string format = InferFormatFromUrl(canonical);
            string fileName = ExtractFileName(canonical, format, nextId);
            results.Add(new ScrapedImage(
                nextId++,
                canonical,
                fileName,
                WebUtility.HtmlDecode(alt).Trim(),
                format,
                sourceTag,
                width,
                height));
        }

        // 1. <img> tags
        foreach (Match match in ImgTagRegex().Matches(html))
        {
            string tag = match.Value;
            string alt = GetAttribute(tag, "alt") ?? string.Empty;
            int width = ParsePositiveInt(GetAttribute(tag, "width"));
            int height = ParsePositiveInt(GetAttribute(tag, "height"));

            string? srcset = GetAttribute(tag, "srcset") ?? GetAttribute(tag, "data-srcset");
            string? bestFromSet = SelectBestFromSrcSet(srcset);
            string? src = bestFromSet
                ?? GetAttribute(tag, "data-old-hires")
                ?? GetAttribute(tag, "data-hi-res-src")
                ?? GetAttribute(tag, "data-original-src")
                ?? GetAttribute(tag, "data-src")
                ?? GetAttribute(tag, "data-lazy-src")
                ?? GetAttribute(tag, "data-original")
                ?? GetAttribute(tag, "src");

            TryAdd(src, alt, "<img>", width, height);

            string? dynamicJson = GetAttribute(tag, "data-a-dynamic-image");
            if (!string.IsNullOrWhiteSpace(dynamicJson))
            {
                string decodedJson = WebUtility.HtmlDecode(dynamicJson);
                foreach (Match urlMatch in JsonImageUrlRegex().Matches(decodedJson))
                {
                    TryAdd(urlMatch.Value, alt, "<img>", width, height);
                }
            }
        }

        // 2. <source> tags (typically inside <picture>)
        foreach (Match match in SourceTagRegex().Matches(html))
        {
            string tag = match.Value;
            string? srcset = GetAttribute(tag, "srcset") ?? GetAttribute(tag, "src");
            string? best = SelectBestFromSrcSet(srcset) ?? srcset;
            TryAdd(best, string.Empty, "<picture>");
        }

        // 3. <meta property="og:image"> and <meta name="twitter:image">
        foreach (Match match in MetaTagRegex().Matches(html))
        {
            string tag = match.Value;
            string? key = GetAttribute(tag, "property") ?? GetAttribute(tag, "name");
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (key.Equals("og:image", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("og:image:url", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("og:image:secure_url", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("twitter:image", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("twitter:image:src", StringComparison.OrdinalIgnoreCase))
            {
                string? content = GetAttribute(tag, "content");
                TryAdd(content, string.Empty, $"<meta {key}>");
            }
        }

        // 4. <link rel="icon"> / apple-touch-icon
        foreach (Match match in LinkTagRegex().Matches(html))
        {
            string tag = match.Value;
            string? rel = GetAttribute(tag, "rel");
            if (string.IsNullOrWhiteSpace(rel))
            {
                continue;
            }

            if (rel.Contains("icon", StringComparison.OrdinalIgnoreCase))
            {
                string? href = GetAttribute(tag, "href");
                TryAdd(href, string.Empty, "<link icon>");
            }
        }

        // 5. Inline CSS url(...)
        foreach (Match match in StyleAttributeRegex().Matches(html))
        {
            string styleContent = match.Groups["val"].Value;
            foreach (Match urlMatch in CssUrlRegex().Matches(styleContent))
            {
                string candidate = urlMatch.Groups["url"].Value.Trim().Trim('\'', '"');
                TryAdd(candidate, string.Empty, "css url()");
            }
        }

        // 6. Structured JSON-LD image URLs
        foreach (Match match in JsonLdScriptRegex().Matches(html))
        {
            string jsonContent = match.Groups["json"].Value.Replace(@"\/", "/", StringComparison.Ordinal);
            foreach (Match urlMatch in JsonImageUrlRegex().Matches(jsonContent))
            {
                TryAdd(urlMatch.Value, string.Empty, "json-ld");
            }
        }

        return results;
    }

    /// <summary>
    /// Ensures the user-entered URL has an HTTP or HTTPS scheme.
    /// </summary>
    public static string NormalizeInputUrl(string rawUrl)
    {
        string trimmed = rawUrl.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ArgumentException("Please enter a URL to scrape.", nameof(rawUrl));
        }

        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = $"https://{trimmed}";
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Please enter a valid http:// or https:// URL.", nameof(rawUrl));
        }

        return uri.AbsoluteUri;
    }

    private static bool TryResolveUri(string raw, Uri? baseUri, out Uri? resolved)
    {
        if (raw.StartsWith("//", StringComparison.Ordinal) && baseUri is not null)
        {
            return Uri.TryCreate($"{baseUri.Scheme}:{raw}", UriKind.Absolute, out resolved);
        }

        if (Uri.TryCreate(raw, UriKind.Absolute, out resolved) &&
            (resolved.Scheme == Uri.UriSchemeHttp || resolved.Scheme == Uri.UriSchemeHttps))
        {
            return true;
        }

        if (baseUri is not null && Uri.TryCreate(baseUri, raw, out resolved) &&
            (resolved.Scheme == Uri.UriSchemeHttp || resolved.Scheme == Uri.UriSchemeHttps))
        {
            return true;
        }

        resolved = null;
        return false;
    }

    private static string? SelectBestFromSrcSet(string? srcset)
    {
        if (string.IsNullOrWhiteSpace(srcset))
        {
            return null;
        }

        string? bestUrl = null;
        double bestScore = -1;

        string[] entries = srcset.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string entry in entries)
        {
            string[] parts = entry.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                continue;
            }

            string url = parts[0];
            double score = 1;
            if (parts.Length > 1)
            {
                string descriptor = parts[^1].Trim().ToLowerInvariant();
                if (descriptor.EndsWith('w') && double.TryParse(descriptor[..^1], out double w))
                {
                    score = w;
                }
                else if (descriptor.EndsWith('x') && double.TryParse(descriptor[..^1], out double x))
                {
                    score = x * 1000;
                }
            }

            if (score >= bestScore)
            {
                bestScore = score;
                bestUrl = url;
            }
        }

        return bestUrl;
    }

    private static string? GetAttribute(string tag, string attributeName)
    {
        foreach (Match attr in AttributeRegex().Matches(tag))
        {
            if (!attr.Groups["name"].Value.Equals(attributeName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (attr.Groups["dq"].Success)
            {
                return attr.Groups["dq"].Value;
            }

            if (attr.Groups["sq"].Success)
            {
                return attr.Groups["sq"].Value;
            }

            if (attr.Groups["uq"].Success)
            {
                return attr.Groups["uq"].Value;
            }
        }

        return null;
    }

    private static int ParsePositiveInt(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return 0;
        }

        return int.TryParse(value.Trim(), out int parsed) && parsed > 0 ? parsed : 0;
    }

    private static string InferFormatFromMime(string mimeType)
    {
        string lower = mimeType.ToLowerInvariant();
        if (lower.Contains("png")) return "PNG";
        if (lower.Contains("jpeg") || lower.Contains("jpg")) return "JPG";
        if (lower.Contains("webp")) return "WEBP";
        if (lower.Contains("svg")) return "SVG";
        if (lower.Contains("gif")) return "GIF";
        if (lower.Contains("avif")) return "AVIF";
        if (lower.Contains("icon")) return "ICO";
        return "OTHER";
    }

    private static string InferFormatFromUrl(string url)
    {
        if (url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            int semi = url.IndexOf(';');
            string mime = semi > 5 ? url[5..semi] : url[5..];
            return InferFormatFromMime(mime);
        }

        string path = Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            ? uri.AbsolutePath
            : url;

        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".png" => "PNG",
            ".jpg" or ".jpeg" or ".jpe" => "JPG",
            ".webp" => "WEBP",
            ".svg" or ".svgz" => "SVG",
            ".gif" => "GIF",
            ".avif" => "AVIF",
            ".ico" => "ICO",
            _ => "OTHER"
        };
    }

    private static string ExtractFileName(string url, string format, int id)
    {
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            string ext = format == "OTHER" ? "img" : format.ToLowerInvariant();
            return $"inline-image-{id}.{ext}";
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            string segment = Path.GetFileName(uri.AbsolutePath);
            if (!string.IsNullOrWhiteSpace(segment))
            {
                return Uri.UnescapeDataString(segment);
            }
        }

        string fallbackExt = format == "OTHER" ? "img" : format.ToLowerInvariant();
        return $"image-{id}.{fallbackExt}";
    }

    [GeneratedRegex(@"<base\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BaseTagRegex();

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ImgTagRegex();

    [GeneratedRegex(@"<source\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex SourceTagRegex();

    [GeneratedRegex(@"<meta\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaTagRegex();

    [GeneratedRegex(@"<link\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LinkTagRegex();

    [GeneratedRegex(@"\bstyle\s*=\s*(?:""(?<val>[^""]*)""|'(?<val>[^']*)')", RegexOptions.IgnoreCase)]
    private static partial Regex StyleAttributeRegex();

    [GeneratedRegex(@"url\(\s*(?<url>[^)]+?)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex CssUrlRegex();

    [GeneratedRegex(@"(?<name>[a-zA-Z0-9_:-]+)\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<uq>[^\s>]+))")]
    private static partial Regex AttributeRegex();

    [GeneratedRegex(@"<script\b[^>]*type\s*=\s*(?:""application/ld\+json""|'application/ld\+json')[^>]*>(?<json>[\s\S]*?)</script>", RegexOptions.IgnoreCase)]
    private static partial Regex JsonLdScriptRegex();

    [GeneratedRegex(@"https?://[^\s""'<>\\]+?\.(?:png|jpe?g|webp|svg|gif|avif)(?:\?[^\s""'<>\\]*)?", RegexOptions.IgnoreCase)]
    private static partial Regex JsonImageUrlRegex();
}
