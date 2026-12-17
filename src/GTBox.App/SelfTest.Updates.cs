using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using GTBox.Core;
using GTBox.Core.Updates;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>检查更新：版本比较、清单解析、下载 + SHA-256 校验（本地假服务器，不联网）。</summary>
    private static void TestUpdates()
    {
        try
        {
            // ── 1. 版本解析与比较 ──
            var v1 = UpdateChecker.ParseVersion("1.48.0");
            var v2 = UpdateChecker.ParseVersion("v1.48.0");
            var v3 = UpdateChecker.ParseVersion("1.48");
            Check("更新：版本号解析",
                v1 == new Version(1, 48, 0, 0) && v2 == v1 && v3 == new Version(1, 48, 0, 0) &&
                UpdateChecker.ParseVersion("abc") is null && UpdateChecker.ParseVersion("") is null &&
                UpdateChecker.ParseVersion("1") is null,
                $"{v1} / {v2} / {v3}");

            Check("更新：新旧判断",
                UpdateChecker.IsNewer(new Version(1, 48, 0), new Version(1, 47, 9)) &&
                !UpdateChecker.IsNewer(new Version(1, 48, 0), new Version(1, 48, 0)) &&
                UpdateChecker.IsNewer(new Version(2, 0, 0), new Version(1, 99, 99)) &&
                !UpdateChecker.IsNewer(new Version(1, 47, 0), new Version(1, 48, 0)),
                "1.48.0>1.47.9 = true");

            // ── 2. 清单解析 ──
            var manifestJson = """
            {"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe",
             "sha256":"ABC123","size":52608075,"notes":"修了点东西","page":"https://example.com/releases"}
            """;
            var info = UpdateChecker.Parse(manifestJson);
            Check("更新：清单解析",
                info is not null && info.VersionText == "1.48.1" && info.Size == 52608075 &&
                info.Sha256 == "ABC123" && info.Notes.Contains("修了") && info.SizeMb > 50,
                $"{info?.VersionText} / {info?.SizeMb:0.0} MB");

            Check("更新：坏清单不崩",
                UpdateChecker.Parse("{") is null &&
                UpdateChecker.Parse("""{"version":"","url":"x"}""") is null &&
                UpdateChecker.Parse("""{"version":"1.0.0"}""") is null,
                "非法 JSON / 缺字段都返回 null");

            // ── 3. 本地假服务器：清单 + 安装包 + 校验 ──
            var dir = Path.Combine(AppPaths.DataDir, "selftest-update");
            Directory.CreateDirectory(dir);
            var payload = Encoding.UTF8.GetBytes("fake installer bytes " + new string('x', 4000));
            var goodSha = GetSha256(payload);

            using var server = new MiniHttp(("GET /feed.json", Encoding.UTF8.GetBytes(
                    $$"""
                    {"version":"9.9.9","url":"http://127.0.0.1:{{0}}/pkg.exe","sha256":"{{goodSha}}","size":{{payload.Length}},"notes":"自测"}
                    """)),
                ("GET /pkg.exe", payload));
            // 上面 url 里的端口要等服务器起来后替换 → 用两步：先起服务器拿端口，再构造清单
            Check("更新：本地假服务器可启动", server.Port > 0, "端口 " + server.Port);
            server.SetBody("GET /feed.json", Encoding.UTF8.GetBytes(
                $$"""
                {"version":"9.9.9","url":"http://127.0.0.1:{{server.Port}}/pkg.exe","sha256":"{{goodSha}}","size":{{payload.Length}},"notes":"自测"}
                """));

            var feedUrl = $"http://127.0.0.1:{server.Port}/feed.json";
            var remote = UpdateChecker.CheckAsync(feedUrl).GetAwaiter().GetResult();
            Check("更新：从本地服务器取到清单", remote is not null && remote.VersionText == "9.9.9",
                remote?.Url ?? "(null)");

            var target = Path.Combine(dir, "pkg.exe");
            var okDownload = UpdateChecker.DownloadAsync(remote!, target).GetAwaiter().GetResult();
            var downloadedSha = GetSha256(File.ReadAllBytes(target));
            Check("更新：下载并校验成功", okDownload && downloadedSha == goodSha,
                $"{new FileInfo(target).Length} 字节，sha 一致={downloadedSha == goodSha}");

            // 篡改清单里的 sha → 必须失败且删掉文件
            var badInfo = new UpdateInfo
            {
                Version = remote!.Version,
                Url = remote.Url,
                Sha256 = new string('0', 64),
                Size = remote.Size
            };
            var badTarget = Path.Combine(dir, "bad.exe");
            var okBad = UpdateChecker.DownloadAsync(badInfo, badTarget).GetAwaiter().GetResult();
            Check("更新：SHA 不符要拒绝并删除",
                !okBad && !File.Exists(badTarget), $"返回 {okBad}，文件还在={File.Exists(badTarget)}");

            // 缺失/非法 SHA 或大小不符也必须失败，不能未校验就放行自动安装
            var noShaTarget = Path.Combine(dir, "nosha.exe");
            var noShaOk = UpdateChecker.DownloadAsync(new UpdateInfo
            {
                Version = remote!.Version, Url = remote.Url, Sha256 = "", Size = payload.Length
            }, noShaTarget).GetAwaiter().GetResult();
            Check("更新：清单缺失/非法 SHA 必须拒绝下载", !noShaOk && !File.Exists(noShaTarget), $"返回 {noShaOk}");

            var badSizeTarget = Path.Combine(dir, "badsize.exe");
            var badSizeOk = UpdateChecker.DownloadAsync(new UpdateInfo
            {
                Version = remote.Version, Url = remote.Url, Sha256 = goodSha, Size = payload.Length + 100
            }, badSizeTarget).GetAwaiter().GetResult();
            Check("更新：下载字节数与清单 size 不符要拒绝并删除", !badSizeOk && !File.Exists(badSizeTarget), $"返回 {badSizeOk}");

            // ── 4. 当前版本 / 安装形态 ──
            Check("更新：当前版本可读", UpdateService.CurrentVersion.Major >= 1,
                UpdateService.VersionText);
            // 安装版目录里有 unins000.exe，绿色版没有——按实际情况判断，两种环境都要对
            var expectInstalled = File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));
            Check("更新：安装形态识别正确", UpdateService.IsInstalled == expectInstalled,
                $"IsInstalled={UpdateService.IsInstalled}，目录里有卸载器={expectInstalled}");
            Check("更新：默认清单地址是本仓库",
                UpdateChecker.DefaultFeedUrl.Contains("FunnyGold/GTBox") &&
                UpdateChecker.DefaultFeedUrl.EndsWith("gtbox-update.json"),
                UpdateChecker.DefaultFeedUrl);

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("更新：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static string GetSha256(byte[] data)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).ToLowerInvariant();
}

/// <summary>自测用的极简 HTTP 服务器（HttpListener 在这台机器上会报句柄无效）。</summary>
internal sealed class MiniHttp : IDisposable
{
    private readonly TcpListener _listener;
    private readonly Dictionary<string, byte[]> _routes = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _cts = new();

    public int Port { get; }

    public MiniHttp(params (string Route, byte[] Body)[] routes)
    {
        foreach (var (route, body) in routes) _routes[route] = body;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(LoopAsync);
    }

    public void SetBody(string route, byte[] body) => _routes[route] = body;

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch { return; }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            await using (var stream = client.GetStream())
            {
                // 读请求头
                var buffer = new byte[2048];
                var sb = new StringBuilder();
                int read;
                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    sb.Append(Encoding.ASCII.GetString(buffer, 0, read));
                    if (sb.ToString().Contains("\r\n\r\n")) break;
                }
                var requestLine = sb.ToString().Split("\r\n")[0];
                var parts = requestLine.Split(' ');
                var route = parts.Length >= 2 ? $"{parts[0]} {parts[1]}" : "";

                if (!_routes.TryGetValue(route, out var body))
                {
                    var notFound = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(notFound);
                    return;
                }
                var header = $"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header));
                await stream.WriteAsync(body);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch { }
        _cts.Dispose();
    }
}
