using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CardDesk;

public static class WallpaperProviderService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CardDesk/1.0 (+https://picsum.photos)");
        return client;
    }

    public static async Task<string> DownloadRandomAsync(string provider, CancellationToken cancellationToken = default)
    {
        provider = (provider ?? "").Trim().ToLowerInvariant();
        string imageUrl;
        if (provider == "picsum")
        {
            imageUrl = $"https://picsum.photos/seed/carddesk-{Guid.NewGuid():N}/2560/1600";
        }
        else if (provider == "unsplash")
        {
            var photos = new[]
            {
                "https://images.unsplash.com/photo-1500530855697-b586d89ba3ee?w=2560&q=80&auto=format&fit=crop",
                "https://images.unsplash.com/photo-1501785888041-af3ef285b470?w=2560&q=80&auto=format&fit=crop",
                "https://images.unsplash.com/photo-1470770841072-f978cf4d019e?w=2560&q=80&auto=format&fit=crop",
                "https://images.unsplash.com/photo-1441974231531-c6227db76b6e?w=2560&q=80&auto=format&fit=crop",
                "https://images.unsplash.com/photo-1469474968028-56623f02e42e?w=2560&q=80&auto=format&fit=crop",
            };
            imageUrl = photos[Random.Shared.Next(photos.Length)];
        }
        else if (provider == "wallhaven")
        {
            var apiUrl = "https://wallhaven.cc/api/v1/search?categories=100&purity=100&sorting=random&atleast=2560x1440&page=1";
            var json = await Http.GetStringAsync(apiUrl, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0)
            {
        throw new InvalidOperationException(Loc.T("Wallhaven 未返回可用壁纸"));
            }
            var count = data.GetArrayLength();
            var index = Random.Shared.Next(count);
            var entry = data[index];
            imageUrl = "";
            if (entry.TryGetProperty("thumbs", out var thumbs) && thumbs.TryGetProperty("large", out var large))
            {
                imageUrl = large.GetString() ?? "";
            }
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                imageUrl = entry.GetProperty("path").GetString() ?? "";
            }
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
        throw new InvalidOperationException(Loc.T("Wallhaven 返回了空图片地址"));
            }
        }
        else
        {
        throw new ArgumentException(Loc.T("未知的壁纸源：") + provider);
        }

        var bytes = await Http.GetByteArrayAsync(imageUrl, cancellationToken).ConfigureAwait(false);
        if (bytes.Length < 10_000)
        {
        throw new InvalidOperationException(Loc.T("壁纸图片过小或下载失败"));
        }
        var directory = Path.Combine(AppPaths.DataDirectory, "wallpapers");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{provider}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
        return path;
    }
}
