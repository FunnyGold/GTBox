using System.Globalization;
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

    /// <summary>默认发布页（绿色版手动下载入口）：清单未提供 page 或 page 为空时使用；与 UpdateService.OpenReleasePage 的回落值保持一致。</summary>
    public const string DefaultReleasePageUrl =
        "https://github.com/FunnyGold/GTBox/releases/latest";

    /// <summary>绿色版实际会打开的发布页：PageUrl 非空用 PageUrl，为空（或纯空白）回落默认发布页。</summary>
    public static string EffectiveReleasePageUrl(string? pageUrl)
        => string.IsNullOrWhiteSpace(pageUrl) ? DefaultReleasePageUrl : pageUrl.Trim();

    /// <summary>最多跟随的安全重定向次数（每一跳都先校验，避免被重定向到明文地址）。</summary>
    private const int MaxSafeRedirects = 10;

    private const string UnsafeRedirectMessage =
        "更新地址重定向到了不被允许的地址：仅允许 HTTPS（回环 HTTP 仅限本地自测）";

    /// <summary>
    /// 检查更新清单。默认只允许 HTTPS；回环 HTTP（127.0.0.1 / localhost / ::1）仅用于本地自测。
    /// 非回环 HTTP 在默认参数下直接返回 null（不发请求）；只有调用方在用户明确确认后传入
    /// allowInsecureHttp=true 才允许检查。重定向逐跳校验，不允许从 HTTPS 降级到非回环 HTTP。
    /// 该开关只影响清单检查，安装包下载始终由 <see cref="DownloadAsync"/> 强制 HTTPS/回环。
    /// </summary>
    public static async Task<UpdateInfo?> CheckAsync(string feedUrl, CancellationToken ct = default, bool allowInsecureHttp = false)
    {
        if (string.IsNullOrWhiteSpace(feedUrl)) return null;
        var trimmed = feedUrl.Trim();
        if (!IsAllowedFeedUri(trimmed, allowInsecureHttp)) return null;

        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

        using var response = await GetWithSafeRedirectsAsync(
            http, new Uri(trimmed, UriKind.Absolute), HttpCompletionOption.ResponseHeadersRead,
            uri => IsAllowedFeedUri(uri.AbsoluteUri, allowInsecureHttp), ct);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct);
        return Parse(json);
    }

    /// <summary>解析清单文本（单独拆出来，方便自测）。格式不对返回 null，不抛异常。</summary>
    /// <remarks>
    /// 严格契约：version 必须是 2–3 段规范十进制（每段无符号、无前导零，允许单个 v/V 前缀兼容旧源）；
    /// url 必须非空；sha256 必须是恰好 64 位十六进制；size 必须存在且为 (0, MaxDownloadBytes] 的整数。
    /// 缺失/非法 sha256 或 size 直接视为坏清单，绝不默认 0 后继续提供下载。
    /// </remarks>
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

            var sha256 = GetString(root, "sha256");
            if (!IsValidSha256(sha256)) return null;

            if (!root.TryGetProperty("size", out var sizeElement) ||
                sizeElement.ValueKind != JsonValueKind.Number ||
                !sizeElement.TryGetInt64(out var size) ||
                size <= 0 || size > MaxDownloadBytes)
                return null;

            return new UpdateInfo
            {
                Version = version,
                Url = url!,
                Sha256 = sha256!,
                Size = size,
                Notes = GetString(root, "notes") ?? "",
                PageUrl = GetString(root, "page") ?? ""
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 把 "1.48.0" / "v1.48.0" / "1.48" 归一成三段 Version；空段（1..2）、符号/加号（1.+2）、
    /// 空白、前导零、非数字、四段或溢出都返回 null（避免显示/下载/pending 版本不一致）。
    /// v/V 前缀仅作为旧清单兼容保留，发布脚本本身只生成不带前缀的 2–3 段版本。
    /// </summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var s = text.Length > 1 && (text[0] == 'v' || text[0] == 'V') ? text.Substring(1) : text;
        var parts = s.Split('.');
        if (parts.Length is < 2 or > 3) return null;

        var nums = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 0) return null;
            if (part.Length > 1 && part[0] == '0') return null;
            foreach (var ch in part)
                if (ch < '0' || ch > '9') return null;
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out nums[i]) || nums[i] < 0)
                return null;
        }
        return new Version(nums[0], nums[1], nums[2], nums[3]);
    }

    public static bool IsNewer(Version latest, Version current)
        => Normalize(latest) > Normalize(current);

    private static Version Normalize(Version v)
        => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    /// <summary>更新包最大允许大小（512MB）；防止异常清单/慢速超大响应无限写入。</summary>
    public const long MaxDownloadBytes = 512L * 1024 * 1024;
    public static readonly TimeSpan ReadStallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 检查更新清单源是否允许：仅 HTTPS；回环 HTTP（127.0.0.1 / localhost / ::1）仅用于本地自测。
    /// 默认拒绝非回环 HTTP（公网/内网自定义源）；allowInsecureHttp=true 时仅放开清单检查的 HTTP 限制
    /// （调用方必须在用户明确确认“仅继续检查清单”后传入），仍拒绝 ftp/file/相对地址等非 HTTP(S) 地址。
    /// 该开关不传入 <see cref="IsAllowedDownloadUri"/>，安装包下载永远只允许 HTTPS/回环。
    /// </summary>
    public static bool IsAllowedFeedUri(string? url, bool allowInsecureHttp = false)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return true;
        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)) return false;
        return allowInsecureHttp || uri.IsLoopback;
    }

    /// <summary>
    /// 安装包下载地址的硬性规则：只允许 HTTPS；自测回环 HTTP 例外。没有“用户已确认明文本地源”的覆盖开关，
    /// 清单检查的 allowInsecureHttp 也绝不会放开这里。避免自定义源/重定向把执行文件降级为明文。
    /// </summary>
    public static bool IsAllowedDownloadUri(string? raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return true;
        return uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback;
    }

    /// <summary>
    /// 发布页（绿色版手动下载入口）可打开规则：仅 HTTPS；回环 HTTP（127.0.0.1 / localhost / ::1）仅本地自测例外。
    /// 与安装包下载地址规则相同，显式拒绝 file/javascript/custom 等协议与非回环 HTTP。空值由调用方先经
    /// <see cref="EffectiveReleasePageUrl"/> 回落默认发布页，再交给本方法校验。
    /// </summary>
    public static bool IsAllowedReleasePageUri(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return true;
        return uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback;
    }

    /// <summary>下载到 destPath（先写 .part，校验通过后原子改名）；支持取消与读取停滞超时，失败/取消清理半成品。</summary>
    public static async Task<bool> DownloadAsync(UpdateInfo info, string destPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        // 更新包必须带有效 SHA-256；缺失/格式错误时拒绝下载，不能把“没有哈希”当成校验通过。
        var expectedSha = (info.Sha256 ?? "").Trim();
        if (expectedSha.Length != 64 || !expectedSha.All(Uri.IsHexDigit)) return false;
        if (!IsAllowedDownloadUri(info.Url)) return false;
        // 直接构造的 UpdateInfo 也要独立拒绝缺失/非法 size；不能依赖 Parse 的校验。
        if (info.Size <= 0 || info.Size > MaxDownloadBytes) return false;
        var partPath = destPath + ".part";
        try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

        var dir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        try
        {
            // 逐跳校验重定向：即使初始 URL 是 HTTPS，也不允许被重定向到明文 HTTP 安装包地址。
            using var response = await GetWithSafeRedirectsAsync(
                http, new Uri(info.Url, UriKind.Absolute), HttpCompletionOption.ResponseHeadersRead,
                uri => IsAllowedDownloadUri(uri.AbsoluteUri), ct);
            response.EnsureSuccessStatusCode();
            var headerLen = response.Content.Headers.ContentLength;
            if (headerLen > MaxDownloadBytes) throw new IOException("更新包超过安全大小上限");
            var total = headerLen ?? info.Size;
            long received = 0;
            await using (var output = File.Create(partPath))
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            {
                var buffer = new byte[81920];
                while (true)
                {
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    readCts.CancelAfter(ReadStallTimeout);
                    int read;
                    try { read = await input.ReadAsync(buffer, readCts.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    { throw new TimeoutException($"下载读取超过 {ReadStallTimeout.TotalSeconds:0} 秒无数据"); }
                    if (read == 0) break;
                    received += read;
                    if (received > MaxDownloadBytes) throw new IOException("更新包超过安全大小上限");
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    if (total > 0) progress?.Report(Math.Clamp((double)received / total, 0, 1));
                }
            }

            if (info.Size > 0 && received != info.Size)
            {
                try { File.Delete(partPath); } catch { }
                return false;
            }

            var hash = await ComputeSha256Async(partPath, ct);
            if (string.Equals(hash, expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                File.Move(partPath, destPath, true);
                return true;
            }

            try { File.Delete(partPath); } catch { }
            return false;
        }
        catch
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
            throw;
        }
    }

    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct = default)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// 手动跟随重定向（HttpClient 关闭自动重定向）：每一跳在发请求前先用 isAllowed 校验，
    /// 最终响应再核对 RequestMessage.RequestUri；任何一跳不被允许立即抛出明确异常，不读取其响应体。
    /// </summary>
    private static async Task<HttpResponseMessage> GetWithSafeRedirectsAsync(
        HttpClient http, Uri start, HttpCompletionOption completion,
        Func<Uri, bool> isAllowed, CancellationToken ct)
    {
        var current = start;
        for (var hop = 0; ; hop++)
        {
            if (!isAllowed(current)) throw new InvalidOperationException(UnsafeRedirectMessage);
            var response = await http.GetAsync(current, completion, ct);
            var code = (int)response.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location;
                if (location is null)
                {
                    try { EnsureFinalUriAllowed(response, isAllowed); }
                    catch { response.Dispose(); throw; }
                    return response;
                }
                response.Dispose();
                if (hop >= MaxSafeRedirects) throw new InvalidOperationException("更新地址重定向次数过多，已中止");
                Uri next;
                try { next = location.IsAbsoluteUri ? location : new Uri(current, location); }
                catch { throw new InvalidOperationException("更新地址重定向目标无效，已中止"); }
                // 下一跳在发请求前即校验：非回环 HTTP / 非 HTTP(S) 直接拒绝，绝不向其发送请求。
                if (!isAllowed(next)) throw new InvalidOperationException(UnsafeRedirectMessage);
                current = next;
                continue;
            }
            try
            {
                EnsureFinalUriAllowed(response, isAllowed);
            }
            catch
            {
                response.Dispose();
                throw;
            }
            return response;
        }
    }

    private static void EnsureFinalUriAllowed(HttpResponseMessage response, Func<Uri, bool> isAllowed)
    {
        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is null || !isAllowed(finalUri)) throw new InvalidOperationException(UnsafeRedirectMessage);
    }

    private static string? GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static bool IsValidSha256(string? value)
        => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
