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
            var badVersions = new[]
            {
                "1..2", "1.+2", "1.2.", ".1.2", "01.2", "1.02", " 1.2", "1.2 ", "+1.2", "-1.2",
                "1.2+build", "1.2.3.4", "1", "v", "vv1.2", "1.2.-3", "1.2.3 "
            };
            var badVersionsRejected = badVersions.All(v => UpdateChecker.ParseVersion(v) is null);
            Check("更新：版本号解析",
                v1 == new Version(1, 48, 0, 0) && v2 == v1 && v3 == new Version(1, 48, 0, 0) &&
                UpdateChecker.ParseVersion("abc") is null && UpdateChecker.ParseVersion("") is null &&
                UpdateChecker.ParseVersion("1") is null && UpdateChecker.ParseVersion(null) is null &&
                badVersionsRejected,
                $"{v1} / {v2} / {v3}; 非法版本全部拒绝={badVersionsRejected}");

            Check("更新：新旧判断",
                UpdateChecker.IsNewer(new Version(1, 48, 0), new Version(1, 47, 9)) &&
                !UpdateChecker.IsNewer(new Version(1, 48, 0), new Version(1, 48, 0)) &&
                UpdateChecker.IsNewer(new Version(2, 0, 0), new Version(1, 99, 99)) &&
                !UpdateChecker.IsNewer(new Version(1, 47, 0), new Version(1, 48, 0)),
                "1.48.0>1.47.9 = true");

            // ── 1b. 更新清单源安全：只允许 HTTPS；回环 HTTP 仅本地自测；非回环 HTTP 默认拒绝 ──
            Check("更新源：HTTPS 允许",
                UpdateChecker.IsAllowedFeedUri("https://example.com/gtbox-update.json") &&
                UpdateChecker.IsAllowedFeedUri(UpdateChecker.DefaultFeedUrl) &&
                UpdateChecker.IsAllowedFeedUri("HTTPS://example.com/feed.json"),
                "https / 默认官方源 / 大写 HTTPS");
            Check("更新源：回环 HTTP 默认允许（仅本地自测）",
                UpdateChecker.IsAllowedFeedUri("http://127.0.0.1:5000/feed.json") &&
                UpdateChecker.IsAllowedFeedUri("http://localhost:5000/feed.json") &&
                UpdateChecker.IsAllowedFeedUri("http://[::1]:5000/feed.json"),
                "127.0.0.1 / localhost / ::1");
            Check("更新源：非回环 HTTP 默认拒绝，allowInsecureHttp=true 才允许检查",
                !UpdateChecker.IsAllowedFeedUri("http://example.com/gtbox-update.json") &&
                !UpdateChecker.IsAllowedFeedUri("http://192.168.1.10/feed.json") &&
                UpdateChecker.IsAllowedFeedUri("http://example.com/gtbox-update.json", allowInsecureHttp: true) &&
                UpdateChecker.IsAllowedFeedUri("http://192.168.1.10/feed.json", allowInsecureHttp: true),
                "example.com / 内网 IP 默认拒绝；显式允许才通过");
            Check("更新源：非 HTTP(S) 或非法地址始终拒绝",
                !UpdateChecker.IsAllowedFeedUri("ftp://example.com/feed.json", allowInsecureHttp: true) &&
                !UpdateChecker.IsAllowedFeedUri("file:///C:/gtbox-update.json", allowInsecureHttp: true) &&
                !UpdateChecker.IsAllowedFeedUri("/feed.json", allowInsecureHttp: true) &&
                !UpdateChecker.IsAllowedFeedUri("", allowInsecureHttp: true) &&
                !UpdateChecker.IsAllowedFeedUri(null, allowInsecureHttp: true),
                "ftp/file/相对/空/null");
            Check("更新源：CheckAsync 默认拒绝非回环 HTTP（返回 null，不发请求）",
                UpdateChecker.CheckAsync("http://example.com/gtbox-update.json").GetAwaiter().GetResult() is null,
                "http://example.com 默认返回 null，不联网");
            var insecureTarget = Path.Combine(AppPaths.DataDir, "selftest-update", "insecure-http.exe");
            try { if (File.Exists(insecureTarget)) File.Delete(insecureTarget); } catch { }
            var insecureDownloadOk = UpdateChecker.DownloadAsync(new UpdateInfo
            {
                Version = new Version(9, 9, 9),
                Url = "http://example.com/GTBox-Setup.exe",
                Sha256 = new string('a', 64),
                Size = 1
            }, insecureTarget).GetAwaiter().GetResult();
            Check("更新源：清单显式允许不安全 HTTP 也不放开安装包下载",
                !insecureDownloadOk && !File.Exists(insecureTarget),
                "非回环 HTTP 安装包下载仍被拒绝，未落盘");

            // ── 1c. M3：不安全 HTTP 源确认文案与 IsUsableUpdate 语义必须诚实一致 ──
            var insecureNotice = MainViewModel.InsecureFeedCheckNotice;
            var insecureNoticeOk = insecureNotice.Contains("不安全的 HTTP") &&
                insecureNotice.Contains("仅允许继续检查清单") &&
                insecureNotice.Contains("安装包下载仍强制 HTTPS（回环除外）") &&
                insecureNotice.Contains("安装包地址不是 HTTPS 将被拒绝") &&
                insecureNotice.Contains("建议改用 HTTPS") &&
                insecureNotice.Contains("点「确定」仅继续检查") &&
                insecureNotice.Contains("点「取消」放弃") &&
                !insecureNotice.Contains("仍继续，点");
            Check("更新源：非回环 HTTP 手动确认文案只承诺继续检查清单，明确安装包下载仍强制 HTTPS/回环且不安全地址会被拒",
                insecureNoticeOk, insecureNotice);
            Check("更新源：立即更新再次确认文案说明安装包仍强制 HTTPS/回环，不承诺放开明文下载",
                MainViewModel.InsecureFeedInstallNotice.Contains("安装包下载仍强制 HTTPS（回环除外）") &&
                MainViewModel.InsecureFeedInstallNotice.Contains("点「确定」继续更新") &&
                MainViewModel.InsecureFeedInstallNotice.Contains("点「取消」放弃"),
                MainViewModel.InsecureFeedInstallNotice);

            var goodShaForUsability = new string('a', 64);
            var securePkg = new UpdateInfo
            {
                Version = new Version(9, 9, 9),
                Url = "https://example.com/GTBox-Setup.exe",
                Sha256 = goodShaForUsability,
                Size = 1024
            };
            var insecurePkg = new UpdateInfo
            {
                Version = new Version(9, 9, 9),
                Url = "http://example.com/GTBox-Setup.exe",
                Sha256 = goodShaForUsability,
                Size = 1024
            };
            var loopbackPkg = new UpdateInfo
            {
                Version = new Version(9, 9, 9),
                Url = "http://127.0.0.1:5000/GTBox-Setup.exe",
                Sha256 = goodShaForUsability,
                Size = 1024
            };
            var noShaPkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", Sha256 = "", Size = 1024 };
            var badShaPkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", Sha256 = new string('z', 64), Size = 1024 };
            var hugePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", Sha256 = goodShaForUsability, Size = UpdateChecker.MaxDownloadBytes + 1 };
            var zeroSizePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", Sha256 = goodShaForUsability, Size = 0 };
            var negativeSizePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", Sha256 = goodShaForUsability, Size = -1 };
            var emptyUrlPkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "", Sha256 = goodShaForUsability, Size = 1024 };
            // 绿色版只看真正会打开的发布页 PageUrl；安装包 Url/SHA/大小都不参与绿色版可用性判断。
            var greenHttpsPagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "", Sha256 = "", Size = 0, PageUrl = "https://example.com/releases" };
            var greenHttpPkgHttpsPagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://example.com/GTBox-Setup.exe", Sha256 = "", Size = 1024, PageUrl = "https://example.com/releases" };
            var greenEmptyPagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://example.com/GTBox-Setup.exe", Sha256 = "", Size = 1024, PageUrl = "" };
            var greenWhitespacePagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "", PageUrl = "   " };
            var greenLoopbackPagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", Sha256 = "", PageUrl = "http://127.0.0.1:5000/releases" };
            var greenInsecurePagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", Sha256 = goodShaForUsability, Size = 1024, PageUrl = "http://example.com/releases" };
            var greenJavascriptPagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", PageUrl = "javascript:alert(1)" };
            var greenFilePagePkg = new UpdateInfo { Version = new Version(9, 9, 9), Url = "https://example.com/GTBox-Setup.exe", PageUrl = "file:///C:/Windows/System32/calc.exe" };

            var secureInstalledOk = MainViewModel.IsUsableUpdate(securePkg, installed: true, out var secureReason);
            var insecureInstalledRejected = !MainViewModel.IsUsableUpdate(insecurePkg, installed: true, out var insecureReason);
            // 绿色版默认发布页与 OpenReleasePage 回落值一致（两处常量不得漂移）。
            var defaultReleasePageOk = UpdateChecker.DefaultReleasePageUrl == UpdateService.DefaultReleasePageUrl &&
                UpdateChecker.EffectiveReleasePageUrl("") == UpdateChecker.DefaultReleasePageUrl &&
                UpdateChecker.EffectiveReleasePageUrl("   ") == UpdateChecker.DefaultReleasePageUrl &&
                UpdateChecker.EffectiveReleasePageUrl(null) == UpdateChecker.DefaultReleasePageUrl &&
                UpdateChecker.DefaultReleasePageUrl == "https://github.com/FunnyGold/GTBox/releases/latest";
            var greenHttpsPageOk = MainViewModel.IsUsableUpdate(greenHttpsPagePkg, installed: false, out var greenHttpsReason);
            var greenHttpPkgHttpsPageOk = MainViewModel.IsUsableUpdate(greenHttpPkgHttpsPagePkg, installed: false, out _);
            var greenInsecurePkgBlankPageOk = MainViewModel.IsUsableUpdate(insecurePkg, installed: false, out _); // 发布页为空→默认 https，不看 http 安装包
            var greenEmptyPageOk = MainViewModel.IsUsableUpdate(greenEmptyPagePkg, installed: false, out _);
            var greenWhitespacePageOk = MainViewModel.IsUsableUpdate(greenWhitespacePagePkg, installed: false, out _);
            var greenLoopbackPageOk = MainViewModel.IsUsableUpdate(greenLoopbackPagePkg, installed: false, out _);
            var greenInsecurePageRejected = !MainViewModel.IsUsableUpdate(greenInsecurePagePkg, installed: false, out var greenInsecurePageReason);
            var greenJavascriptRejected = !MainViewModel.IsUsableUpdate(greenJavascriptPagePkg, installed: false, out var greenJavascriptReason);
            var greenFileRejected = !MainViewModel.IsUsableUpdate(greenFilePagePkg, installed: false, out var greenFileReason);
            var greenBadPageReasonsOk = greenInsecurePageReason == MainViewModel.InsecureReleasePageMessage &&
                                        greenJavascriptReason == MainViewModel.InsecureReleasePageMessage &&
                                        greenFileReason == MainViewModel.InsecureReleasePageMessage &&
                                        MainViewModel.InsecureReleasePageMessage.Contains("发布页地址不是 HTTPS，无法打开") &&
                                        MainViewModel.InsecureReleasePageMessage != MainViewModel.InsecurePackageMessage;
            var loopbackInstalledOk = MainViewModel.IsUsableUpdate(loopbackPkg, installed: true, out _);
            var loopbackGreenOk = MainViewModel.IsUsableUpdate(loopbackPkg, installed: false, out _);
            var noShaInstalledRejected = !MainViewModel.IsUsableUpdate(noShaPkg, installed: true, out var noShaReason);
            var badShaInstalledRejected = !MainViewModel.IsUsableUpdate(badShaPkg, installed: true, out var badShaReason);
            var hugeInstalledRejected = !MainViewModel.IsUsableUpdate(hugePkg, installed: true, out var hugeReason);
            var greenOnlyOpensPageOk = MainViewModel.IsUsableUpdate(noShaPkg, installed: false, out _) &&
                                       MainViewModel.IsUsableUpdate(badShaPkg, installed: false, out _);
            // 安装版即使发布页是 https 或缺失，也绝不因绿色版规则放宽：非回环 HTTP 安装包、缺失/非法 SHA 仍拒绝。
            var greenHttpsPageDoesNotLoosenInstalled = !MainViewModel.IsUsableUpdate(greenHttpPkgHttpsPagePkg, installed: true, out var installedWithHttpsPageReason) &&
                !MainViewModel.IsUsableUpdate(new UpdateInfo { Url = "http://192.168.1.10/GTBox-Setup.exe", Sha256 = goodShaForUsability, Size = 1024, PageUrl = "https://example.com/releases" }, installed: true, out _) &&
                installedWithHttpsPageReason == MainViewModel.InsecurePackageMessage &&
                !MainViewModel.IsUsableUpdate(new UpdateInfo { Url = "https://example.com/GTBox-Setup.exe", Sha256 = "", Size = 1024, PageUrl = "https://example.com/releases" }, installed: true, out _);
            var nullRejected = !MainViewModel.IsUsableUpdate(null, installed: true, out var nullReason);
            var nullGreenRejected = !MainViewModel.IsUsableUpdate(null, installed: false, out var nullGreenReason);
            var emptyUrlRejected = !MainViewModel.IsUsableUpdate(emptyUrlPkg, installed: true, out var emptyUrlReason);
            var missingRejected = nullRejected && emptyUrlRejected;
            Check("更新可用性：安装版要求安装包为 HTTPS/回环且 SHA-256 有效、大小不超限；绿色版无 SHA/HTTPS URL 也应可用",
                secureInstalledOk && string.IsNullOrEmpty(secureReason) &&
                loopbackInstalledOk && loopbackGreenOk &&
                noShaInstalledRejected && badShaInstalledRejected && hugeInstalledRejected &&
                noShaReason.Contains("SHA-256") && badShaReason.Contains("SHA-256") &&
                hugeReason.Contains("大小上限") &&
                greenOnlyOpensPageOk && missingRejected &&
                !string.IsNullOrEmpty(nullReason) && !string.IsNullOrEmpty(emptyUrlReason),
                $"secure={secureInstalledOk} loopback={loopbackInstalledOk}/{loopbackGreenOk} noSha={noShaInstalledRejected} badSha={badShaInstalledRejected} huge={hugeInstalledRejected} greenPage={greenOnlyOpensPageOk}");
            Check("更新可用性：非回环 HTTP 安装包对安装版仍拒绝，原因明确为“安装包地址不是 HTTPS，无法下载”；绿色版不看安装包地址",
                insecureInstalledRejected &&
                insecureReason == MainViewModel.InsecurePackageMessage &&
                MainViewModel.InsecurePackageMessage.Contains("安装包地址不是 HTTPS，无法下载") &&
                MainViewModel.IsUsableUpdate(insecurePkg, installed: false, out _) &&
                greenInsecurePkgBlankPageOk,
                $"installed({insecureInstalledRejected})={insecureReason}；greenBlankPage={greenInsecurePkgBlankPageOk}");
            Check("更新可用性：绿色版只校验发布页 PageUrl——HTTPS 或回环 HTTP 可用，与安装包 Url/SHA 无关；http 安装包 + https PageUrl 可用",
                defaultReleasePageOk && greenHttpsPageOk && string.IsNullOrEmpty(greenHttpsReason) &&
                greenHttpPkgHttpsPageOk && greenEmptyPageOk && greenWhitespacePageOk && greenLoopbackPageOk &&
                greenHttpsPageDoesNotLoosenInstalled &&
                nullGreenRejected && !string.IsNullOrEmpty(nullGreenReason),
                $"default={defaultReleasePageOk} httpsPage={greenHttpsPageOk} httpPkgHttpsPage={greenHttpPkgHttpsPageOk} emptyDefault={greenEmptyPageOk} whitespaceDefault={greenWhitespacePageOk} loopbackPage={greenLoopbackPageOk} installedStillStrict={greenHttpsPageDoesNotLoosenInstalled}");
            Check("更新可用性：绿色版发布页 http 非回环 / javascript: / file: 一律拒绝，原因为“发布页地址不是 HTTPS，无法打开”",
                greenInsecurePageRejected && greenJavascriptRejected && greenFileRejected && greenBadPageReasonsOk,
                $"http={greenInsecurePageRejected}({greenInsecurePageReason}) js={greenJavascriptRejected}({greenJavascriptReason}) file={greenFileRejected}({greenFileReason})");
            var zeroInstalledRejected = !MainViewModel.IsUsableUpdate(zeroSizePkg, installed: true, out var zeroSizeReason);
            var negativeInstalledRejected = !MainViewModel.IsUsableUpdate(negativeSizePkg, installed: true, out var negativeSizeReason);
            var zeroGreenStillUsable = MainViewModel.IsUsableUpdate(zeroSizePkg, installed: false, out _);
            Check("更新可用性：安装版拒绝 size<=0（缺失/非法大小），绿色版仍只校验发布页",
                zeroInstalledRejected && negativeInstalledRejected && zeroGreenStillUsable &&
                zeroSizeReason.Contains("大小") && negativeSizeReason.Contains("大小"),
                $"zero={zeroInstalledRejected}({zeroSizeReason}) negative={negativeInstalledRejected}({negativeSizeReason}) green={zeroGreenStillUsable}");

            // ── 2. 清单解析 ──
            var validManifestSha = new string('a', 64);
            var manifestJson = $$"""
            {"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe",
             "sha256":"{{validManifestSha}}","size":52608075,"notes":"修了点东西","page":"https://example.com/releases"}
            """;
            var info = UpdateChecker.Parse(manifestJson);
            Check("更新：清单解析",
                info is not null && info.VersionText == "1.48.1" && info.Size == 52608075 &&
                info.Sha256 == validManifestSha && info.Notes.Contains("修了") && info.SizeMb > 50,
                $"{info?.VersionText} / {info?.SizeMb:0.0} MB");

            Check("更新：坏清单不崩",
                UpdateChecker.Parse("{") is null &&
                UpdateChecker.Parse("""{"version":"","url":"x"}""") is null &&
                UpdateChecker.Parse("""{"version":"1.0.0"}""") is null,
                "非法 JSON / 缺字段都返回 null");

            var strictBadManifests = new[]
            {
                // size 缺失 / 0 / 负数 / 非整数 / 字符串 / 超过 512MB 上限
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}"}""",
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":0}""",
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":-1}""",
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":1024.5}""",
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":"1024"}""",
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":{{UpdateChecker.MaxDownloadBytes + 1}}}""",
                // sha256 缺失 / 过短 / 非十六进制 / 带空白
                """{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","size":1024}""",
                """{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"ABC123","size":1024}""",
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":"{{new string('z', 64)}}","size":1024}""",
                $$"""{"version":"1.48.1","url":"https://example.com/GTBox-Setup.exe","sha256":" {{validManifestSha}} ","size":1024}""",
                // 畸形版本 / url 缺失或空白
                $$"""{"version":"1..2","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":1024}""",
                $$"""{"version":"1.+2","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":1024}""",
                $$"""{"version":"01.2.3","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":1024}""",
                $$"""{"version":"1.2.3.4","url":"https://example.com/GTBox-Setup.exe","sha256":"{{validManifestSha}}","size":1024}""",
                $$"""{"version":"1.48.1","sha256":"{{validManifestSha}}","size":1024}""",
                $$"""{"version":"1.48.1","url":"   ","sha256":"{{validManifestSha}}","size":1024}"""
            };
            var strictRejected = strictBadManifests.All(m => UpdateChecker.Parse(m) is null);
            Check("更新：清单严格解析拒绝 size<=0/超限/缺失、短或非十六进制 sha256、畸形版本与缺失 url",
                strictRejected, $"坏清单样例 {strictBadManifests.Length} 个全部返回 null={strictRejected}");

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
            var remoteAllowed = UpdateChecker.CheckAsync(feedUrl, allowInsecureHttp: true).GetAwaiter().GetResult();
            Check("更新：本地服务器清单显式传入 allowInsecureHttp=true 仍可取到",
                remoteAllowed is not null && remoteAllowed.VersionText == "9.9.9",
                remoteAllowed?.Url ?? "(null)");

            // 重定向安全：本地回环清单若 302 到非回环 HTTP，默认必须拒绝且不跟随（不发外部请求）。
            server.SetRedirect("GET /redirect-insecure.json", "http://example.com/feed.json");
            var redirectRejected = false;
            try
            {
                _ = UpdateChecker.CheckAsync($"http://127.0.0.1:{server.Port}/redirect-insecure.json")
                    .GetAwaiter().GetResult();
            }
            catch (InvalidOperationException) { redirectRejected = true; }
            Check("更新源：清单重定向到非回环 HTTP 要拒绝且不跟随",
                redirectRejected, "回环 HTTP → http://example.com 被拦截");

            server.SetRedirect("GET /redirect-pkg.exe", "http://example.com/GTBox-Setup.exe");
            var redirectPkg = Path.Combine(dir, "redirect.exe");
            var redirectDownloadRejected = false;
            try
            {
                _ = UpdateChecker.DownloadAsync(new UpdateInfo
                {
                    Version = new Version(9, 9, 9),
                    Url = $"http://127.0.0.1:{server.Port}/redirect-pkg.exe",
                    Sha256 = goodSha,
                    Size = payload.Length
                }, redirectPkg).GetAwaiter().GetResult();
            }
            catch (InvalidOperationException) { redirectDownloadRejected = true; }
            Check("更新源：安装包重定向到非回环 HTTP 要拒绝并清理半成品",
                redirectDownloadRejected && !File.Exists(redirectPkg) && !File.Exists(redirectPkg + ".part"),
                "回环 HTTP → http://example.com 安装包被拦截，无残留文件");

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

            // size<=0 / 超过上限：即使 sha 合法、URL 是回环可访问地址，也必须在发请求/落盘前拒绝。
            var zeroSizeTarget = Path.Combine(dir, "zerosize.exe");
            var zeroSizeOk = UpdateChecker.DownloadAsync(new UpdateInfo
            {
                Version = remote.Version, Url = remote.Url, Sha256 = goodSha, Size = 0
            }, zeroSizeTarget).GetAwaiter().GetResult();
            var negativeSizeOk = UpdateChecker.DownloadAsync(new UpdateInfo
            {
                Version = remote.Version, Url = remote.Url, Sha256 = goodSha, Size = -1
            }, zeroSizeTarget).GetAwaiter().GetResult();
            var overMaxSizeOk = UpdateChecker.DownloadAsync(new UpdateInfo
            {
                Version = remote.Version, Url = remote.Url, Sha256 = goodSha, Size = UpdateChecker.MaxDownloadBytes + 1
            }, zeroSizeTarget).GetAwaiter().GetResult();
            Check("更新：直接构造的 UpdateInfo size<=0/超限必须拒绝下载（不落盘）",
                !zeroSizeOk && !negativeSizeOk && !overMaxSizeOk && !File.Exists(zeroSizeTarget) && !File.Exists(zeroSizeTarget + ".part"),
                $"zero={zeroSizeOk} negative={negativeSizeOk} overMax={overMaxSizeOk}");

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
    private readonly Dictionary<string, string> _redirects = new(StringComparer.OrdinalIgnoreCase);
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
    public void SetRedirect(string route, string location) => _redirects[route] = location;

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

                if (_redirects.TryGetValue(route, out var location))
                {
                    var redirect = Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 302 Found\r\nLocation: {location}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(redirect);
                    return;
                }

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
