using System.Security.Cryptography;
using System.Text.Json;

namespace GTBox.Core.Updates;

/// <summary>更新清单（gtbox-update.json），由发版脚本生成并随 Release 上传。</summary>
public sealed class UpdateInfo
{
    public Version Version { get; init; } = new(0, 0);
    public string Url { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public long Size { get; init; }
    public string Notes { get; init; } = "";
    public string PageUrl { get; init; } = "";

    public string VersionText => Version.ToString(3);
    public double SizeMb => Size / 1024.0 / 1024.0;
}

/// <summary>检查更新 / 下载 / 校验。清单是静态 JSON，不依赖 GitHub API（避开限流）。</summary>
public static class UpdateChecker
{
    private const string UserAgent = "GTBox-Updater";

    /// <summary>清单地址默认值：Release 里的 latest/download，浏览器和程序都能直接取。</summary>
    public const string DefaultFeedUrl =
        "https://github.com/FunnyGold/GTBox/releases/latest/download/gtbox-update.json";

    public static async Task<UpdateInfo?> CheckAsync(string feedUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(feedUrl)) return null;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

        var json = await http.GetStringAsync(feedUrl.Trim(), ct);
        return Parse(json);
    }

    /// <summary>解析清单文本（单独拆出来，方便自测）。格式不对返回 null，不抛异常。</summary>
    public static UpdateInfo? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var versionText = GetString(root, "version");
            if (versionText is null) return null;

            var version = ParseVersion(versionText);
            if (version is null) return null;

            var url = GetString(root, "url");
            if (string.IsNullOrWhiteSpace(url)) return null;

            return new UpdateInfo
            {
                Version = version,
                Url = url!,
                Sha256 = GetString(root, "sha256") ?? "",
                Size = GetLong(root, "size"),
                Notes = GetString(root, "notes") ?? "",
                PageUrl = GetString(root, "page") ?? ""
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>把 "1.48.0" / "v1.48.0" / "1.48" 都归一成三段 Version；四段或非法返回 null（避免显示/下载/pending 版本不一致）。</summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim().TrimStart('v', 'V');
        var parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 2 or > 3) return null;

        var nums = new int[4];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], out nums[i]) || nums[i] < 0) return null;
        return new Version(nums[0], nums[1], nums[2], nums[3]);
    }

    public static bool IsNewer(Version latest, Version current)
        => Normalize(latest) > Normalize(current);

    private static Version Normalize(Version v)
        => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    /// <summary>下载到 destPath；清单给了 sha256 就必须一致，否则返回 false（并删除坏文件）。</summary>
    public static async Task<bool> DownloadAsync(UpdateInfo info, string destPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        // 更新包必须带有效 SHA-256；缺失/格式错误时拒绝下载，不能把“没有哈希”当成校验通过。
        var expectedSha = (info.Sha256 ?? "").Trim();
        if (expectedSha.Length != 64 || !expectedSha.All(Uri.IsHexDigit)) return false;
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

        var dir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var response = await http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? info.Size;
        long received = 0;
        await using (var output = File.Create(destPath))
        await using (var input = await response.Content.ReadAsStreamAsync(ct))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                received += read;
                if (total > 0) progress?.Report(Math.Clamp((double)received / total, 0, 1));
            }
        }

        if (info.Size > 0 && received != info.Size)
        {
            try { File.Delete(destPath); } catch { }
            return false;
        }

        var hash = await ComputeSha256Async(destPath, ct);
        if (string.Equals(hash, expectedSha, StringComparison.OrdinalIgnoreCase)) return true;

        try { File.Delete(destPath); } catch { }
        return false;
    }

    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct = default)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static long GetLong(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
}
