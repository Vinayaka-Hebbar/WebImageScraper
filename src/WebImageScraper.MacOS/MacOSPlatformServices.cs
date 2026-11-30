using NativeUI.Controls.MacOS;
using WebImageScraper.Models;
using WebImageScraper.Services;

namespace WebImageScraper.MacOS;

/// <summary>
/// macOS desktop implementation of <see cref="IPlatformServices"/>.
/// </summary>
public sealed class MacOSPlatformServices : DefaultPlatformServices
{
    /// <inheritdoc />
    public override Task CopyTextAsync(string text)
    {
        return MacOSClipboard.Instance.SetTextAsync(text).AsTask();
    }

    /// <inheritdoc />
    public override async Task<string> DownloadImagesAsync(
        IReadOnlyList<ScrapedImage> images,
        string? pageUrl,
        CancellationToken cancellationToken)
    {
        string downloadsRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            "WebImageScraper");

        string folderName = "images";
        if (Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri? pageUri) && !string.IsNullOrWhiteSpace(pageUri.Host))
        {
            folderName = SanitizeFileName(pageUri.Host);
        }

        string targetDir = Path.Combine(downloadsRoot, folderName);
        Directory.CreateDirectory(targetDir);

        int saved = 0;
        foreach (ScrapedImage image in images)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (image.Url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                byte[] bytes = await HttpClient.GetByteArrayAsync(image.Url, cancellationToken);
                string fileName = EnsureUniqueFileName(targetDir, SanitizeFileName(image.DisplayName));
                await File.WriteAllBytesAsync(Path.Combine(targetDir, fileName), bytes, cancellationToken);
                saved++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Skip individual download failures so remaining selected images still save.
            }
        }

        return $"Saved {saved} of {images.Count} image(s) to ~/Downloads/WebImageScraper/{folderName}";
    }

    private static string EnsureUniqueFileName(string directory, string fileName)
    {
        string path = Path.Combine(directory, fileName);
        if (!File.Exists(path))
        {
            return fileName;
        }

        string stem = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        int counter = 1;
        while (File.Exists(Path.Combine(directory, $"{stem}-{counter}{ext}")))
        {
            counter++;
        }

        return $"{stem}-{counter}{ext}";
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "image" : cleaned;
    }
}
