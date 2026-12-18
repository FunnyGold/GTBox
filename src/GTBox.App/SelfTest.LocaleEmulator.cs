using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Launching;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    private const string LocaleTestJapaneseGuid = "11111111-2222-3333-4444-555555555555";
    private const string LocaleTestEnglishGuid = "22222222-3333-4444-5555-666666666666";

    /// <summary>
    /// Locale Emulator 启动：RunInJapanese 字段、ResolveLeProc 路径优先级、-runas 参数引用、
    /// 各类缺失错误，以及 Electron 环境变量清理。只构造命令、不实际启动 LEProc / 游戏。
    /// </summary>
    private static void TestLocaleEmulator()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-locale-emulator");
        var oldEnv = Environment.GetEnvironmentVariable(LocaleEmulator.EnvironmentVariable);

        static bool SamePath(string? a, string? b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static string ConfigXml(string jpGuid, bool includeJapanese, bool includeEnglish = true)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<LEConfig><Profiles>");
            if (includeJapanese)
            {
                sb.AppendLine($"  <Profile Name=\"Run in Japanese\" Guid=\"{jpGuid}\" MainMenu=\"false\">");
                sb.AppendLine("    <Parameter></Parameter><Location>ja-JP</Location><Timezone>Tokyo Standard Time</Timezone>");
                sb.AppendLine("    <RunAsAdmin>false</RunAsAdmin><RedirectRegistry>true</RedirectRegistry><IsAdvancedRedirection>false</IsAdvancedRedirection><RunWithSuspend>false</RunWithSuspend>");
                sb.AppendLine("  </Profile>");
            }
            if (includeEnglish)
            {
                sb.AppendLine($"  <Profile Name=\"Run in English\" Guid=\"{LocaleTestEnglishGuid}\" MainMenu=\"false\">");
                sb.AppendLine("    <Parameter></Parameter><Location>en-US</Location><Timezone>Pacific Standard Time</Timezone>");
                sb.AppendLine("    <RunAsAdmin>false</RunAsAdmin><RedirectRegistry>true</RedirectRegistry><IsAdvancedRedirection>false</IsAdvancedRedirection><RunWithSuspend>false</RunWithSuspend>");
                sb.AppendLine("  </Profile>");
            }
            sb.AppendLine("</Profiles></LEConfig>");
            return sb.ToString();
        }

        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);

            // ── 1. GameEntry.RunInJapanese：默认值、属性通知、JSON 往返 ──
            var plain = new GameEntry();
            Check("locale-emulator：RunInJapanese 默认 false", !plain.RunInJapanese, $"RunInJapanese={plain.RunInJapanese}");

            var changed = new List<string>();
            var flagged = new GameEntry { Id = "locale-test", Title = "日语游戏" };
            flagged.PropertyChanged += (_, e) => { if (!string.IsNullOrEmpty(e.PropertyName)) changed.Add(e.PropertyName!); };
            flagged.RunInJapanese = true;
            Check("locale-emulator：切换 RunInJapanese 发出属性通知且 LaunchLocaleText 为日语区",
                changed.Contains(nameof(GameEntry.RunInJapanese)) && changed.Contains(nameof(GameEntry.LaunchLocaleText)) &&
                flagged.LaunchLocaleText == "日语区",
                "通知=" + string.Join(",", changed));

            var flagJson = JsonSerializer.Serialize(flagged);
            var roundTrip = JsonSerializer.Deserialize<GameEntry>(flagJson);
            Check("locale-emulator：RunInJapanese=true 可 JSON 往返",
                roundTrip is not null && roundTrip.RunInJapanese && flagJson.Contains("\"RunInJapanese\":true", StringComparison.Ordinal),
                flagJson.Contains("\"RunInJapanese\":true", StringComparison.Ordinal) ? "JSON 含 RunInJapanese:true" : flagJson);

            // ── 2. 准备假的 LE 安装与游戏目录（仅空壳文件，绝不执行）──
            var leDir = Path.Combine(root, "Locale.Emulator.test");
            Directory.CreateDirectory(leDir);
            var leProc = Path.Combine(leDir, "LEProc.exe");
            File.WriteAllBytes(leProc, Array.Empty<byte>());
            var leConfig = Path.Combine(leDir, "LEConfig.xml");
            File.WriteAllText(leConfig, ConfigXml(LocaleTestJapaneseGuid, true), new UTF8Encoding(false));

            // 环境变量先清掉，避免从外部继承的值干扰基准断言。
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, null);

            var byDir = LocaleEmulator.ResolveLeProc(leDir);
            Check("locale-emulator：configuredPath 传安装目录可解析到 LEProc.exe", SamePath(byDir, leProc), byDir ?? "(null)");
            var byExe = LocaleEmulator.ResolveLeProc(leProc);
            Check("locale-emulator：configuredPath 传 LEProc.exe 可解析", SamePath(byExe, leProc), byExe ?? "(null)");
            var quoted = LocaleEmulator.ResolveLeProc("  \"" + leDir + "\"  ");
            Check("locale-emulator：configuredPath 两端空白/引号可容忍", SamePath(quoted, leProc), quoted ?? "(null)");

            // 非 LEProc.exe 的文件不能当启动器。
            var bogusExe = Path.Combine(leDir, "notepad.exe");
            File.WriteAllBytes(bogusExe, Array.Empty<byte>());
            var bogusResolved = LocaleEmulator.ResolveLeProc(bogusExe);
            Check("locale-emulator：拒绝名称不是 LEProc.exe 的 configuredPath 文件",
                bogusResolved is null || !SamePath(bogusResolved, bogusExe),
                bogusResolved ?? "(null，已拒绝)");

            // ── 3. 环境变量覆盖与 configuredPath 优先级 ──
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, leDir);
            Check("locale-emulator：环境变量指定目录优先于参考目录自动探测", SamePath(LocaleEmulator.ResolveLeProc(null), leProc),
                LocaleEmulator.ResolveLeProc(null) ?? "(null)");
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, leProc);
            Check("locale-emulator：环境变量指定 LEProc.exe 文件可用", SamePath(LocaleEmulator.ResolveLeProc(""), leProc),
                LocaleEmulator.ResolveLeProc("") ?? "(null)");

            var leDir2 = Path.Combine(root, "AnotherLE");
            Directory.CreateDirectory(leDir2);
            var leProc2 = Path.Combine(leDir2, "LEProc.exe");
            File.WriteAllBytes(leProc2, Array.Empty<byte>());
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, leDir);
            Check("locale-emulator：configuredPath 优先于环境变量", SamePath(LocaleEmulator.ResolveLeProc(leDir2), leProc2),
                LocaleEmulator.ResolveLeProc(leDir2) ?? "(null)");

            // 环境变量是硬覆盖：指向无效目录时不回退到其它安装，而应明确解析失败。
            var emptyDir = Path.Combine(root, "empty-le");
            Directory.CreateDirectory(emptyDir);
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, emptyDir);
            Check("locale-emulator：环境变量硬覆盖为无效目录时返回 null（不悄悄回退）", LocaleEmulator.ResolveLeProc(null) is null,
                LocaleEmulator.ResolveLeProc(null) ?? "(null)");

            // 参考目录（本机可能存在则验证自动探测；不存在则明确跳过，不算失败）。
            var referenceExe = Path.Combine(LocaleEmulator.ReferenceDirectory, LocaleEmulator.LeProcFileName);
            if (File.Exists(referenceExe))
            {
                Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, null);
                Check("locale-emulator：无配置时自动探测到参考目录 LEProc.exe",
                    SamePath(LocaleEmulator.ResolveLeProc(null), referenceExe),
                    LocaleEmulator.ResolveLeProc(null) ?? "(null)");
            }
            else
            {
                Report.AppendLine("  · locale-emulator：本机无参考目录，跳过参考目录自动探测用例");
            }

            // ── 4. BuildStartInfo / TryBuildLaunch：路径、引号、工作目录、Profile GUID ──
            var gameDir = Path.Combine(root, "日本語 游戏 & test (x86)");
            Directory.CreateDirectory(gameDir);
            var gameExe = Path.Combine(gameDir, "ゲーム 起動.exe");
            File.WriteAllBytes(gameExe, Array.Empty<byte>());
            var game = new GameEntry
            {
                Id = "locale-test", Title = "テストゲーム", EngineId = "electron", EngineName = "Electron",
                ExePath = gameExe, RootDir = gameDir, RunInJapanese = true
            };

            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, null);

            // 临时设置 ELECTRON_RUN_AS_NODE=1，验证 BuildStartInfo 确实会把它从子进程环境中移除。
            var oldElectron = Environment.GetEnvironmentVariable("ELECTRON_RUN_AS_NODE");
            ProcessStartInfo? psi;
            string buildError;
            try
            {
                Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", "1");
                psi = LocaleEmulator.BuildStartInfo(game, leDir, out buildError);
            }
            finally
            {
                Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", oldElectron);
            }
            var electronStripped = psi is not null && !psi.Environment.ContainsKey("ELECTRON_RUN_AS_NODE");
            Check("locale-emulator：BuildStartInfo 为含空格/中文/特殊字符路径的游戏构造成功", psi is not null, buildError);
            if (psi is not null)
            {
                var expectedArgs = "-runas " + LocaleTestJapaneseGuid + " \"" + gameExe + "\"";
                Check("locale-emulator：FileName 为 LEProc.exe 完整路径", SamePath(psi.FileName, leProc), psi.FileName);
                Check("locale-emulator：UseShellExecute=false（LEProc 直接启动，不经 shell）", !psi.UseShellExecute, $"UseShellExecute={psi.UseShellExecute}");
                Check("locale-emulator：WorkingDirectory=游戏 RootDir", SamePath(psi.WorkingDirectory, gameDir), psi.WorkingDirectory);
                Check("locale-emulator：参数使用 -runas + 从 LEConfig 读取的 GUID + 引号包裹游戏路径",
                    psi.Arguments == expectedArgs, psi.Arguments);
                Check("locale-emulator：不使用会弹 LEGUI 的 -run/-manage/-global",
                    !psi.Arguments.Contains(" -run ", StringComparison.Ordinal) &&
                    !psi.Arguments.Contains(" -manage ", StringComparison.Ordinal) &&
                    !psi.Arguments.Contains(" -global", StringComparison.Ordinal),
                    psi.Arguments);
                Check("locale-emulator：Electron 游戏从启动环境中移除 ELECTRON_RUN_AS_NODE", electronStripped,
                    electronStripped ? "已移除" : "仍存在");
            }

            var built = LocaleEmulator.TryBuildLaunch(game, leProc, out var cmd, out var cmdError);
            Check("locale-emulator：TryBuildLaunch 返回 FileName/Arguments/WorkingDirectory/LeProcPath/GamePath",
                built && cmd is not null &&
                SamePath(cmd.FileName, leProc) && SamePath(cmd.LeProcPath, leProc) && SamePath(cmd.GamePath, gameExe) &&
                SamePath(cmd.WorkingDirectory, gameDir) && cmd.Arguments == "-runas " + LocaleTestJapaneseGuid + " \"" + gameExe + "\"",
                cmdError.Length > 0 ? cmdError : (built ? cmd!.Arguments : "(false)"));

            // GUID 不是写死的：配置文件换一个 GUID，参数必须跟着换。
            var leDir3 = Path.Combine(root, "Locale.Emulator.custom-guid");
            Directory.CreateDirectory(leDir3);
            File.WriteAllBytes(Path.Combine(leDir3, "LEProc.exe"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(leDir3, "LEConfig.xml"), ConfigXml(LocaleTestEnglishGuid, true), new UTF8Encoding(false));
            var custom = LocaleEmulator.TryBuildLaunch(game, leDir3, out var customCmd, out var customError);
            Check("locale-emulator：Profile GUID 从 LEConfig.xml 动态读取（不写死）",
                custom && customCmd.Arguments == "-runas " + LocaleTestEnglishGuid + " \"" + gameExe + "\"",
                customError.Length > 0 ? customError : (custom ? customCmd.Arguments : "(false)"));

            // 引用规则：无空白原样；有空白整体加引号；结尾反斜杠加倍。
            Check("locale-emulator：QuoteArgument 对空格/尾随反斜杠的引用正确",
                LocaleEmulator.QuoteArgument(@"C:\a b\ゲーム.exe") == "\"C:\\a b\\ゲーム.exe\"" &&
                LocaleEmulator.QuoteArgument(@"C:\a\ゲーム.exe") == @"C:\a\ゲーム.exe" &&
                LocaleEmulator.QuoteArgument("C:\\a b\\") == "\"C:\\a b\\\\\"",
                LocaleEmulator.QuoteArgument("C:\\a b\\"));

            // ── 4b. extraArguments：内部可信片段追加（保留空格/引号）；MvMzInjector 日语区与普通路径 ──
            const string extraFragment = "--remote-debugging-port=9333 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 --title=\"My Game\"";
            var extraOk = LocaleEmulator.TryBuildLaunch(game, leDir, extraFragment, out var extraCmd, out var extraError);
            Check("locale-emulator：extraArguments 原样追加在已引用游戏路径之后（保留空格与引号）",
                extraOk && extraCmd.Arguments == "-runas " + LocaleTestJapaneseGuid + " \"" + gameExe + "\" " + extraFragment,
                extraError.Length > 0 ? extraError : (extraOk ? extraCmd!.Arguments : "(false)"));
            var noneOk = LocaleEmulator.TryBuildLaunch(game, leDir, "   ", out var noneCmd, out _);
            Check("locale-emulator：extraArguments 为空/空白时命令行与旧行为一致",
                noneOk && noneCmd.Arguments == "-runas " + LocaleTestJapaneseGuid + " \"" + gameExe + "\"",
                noneOk ? noneCmd.Arguments : "(false)");
            var missingExe = new GameEntry { Title = "缺少主程序", EngineId = "mv", ExePath = Path.Combine(gameDir, "missing.exe"), RootDir = gameDir };
            var missingExtraOk = !LocaleEmulator.TryBuildLaunch(missingExe, leDir, "--remote-debugging-port=1", out _, out var missingExtraError);
            Check("locale-emulator：带 extraArguments 时缺失游戏 exe 仍明确报错",
                missingExtraOk && missingExtraError.Contains("找不到游戏主程序", StringComparison.Ordinal), missingExtraError);
            var extraPsi = LocaleEmulator.BuildStartInfo(game, leDir, "--remote-debugging-port=9444", out var extraPsiError);
            Check("locale-emulator：BuildStartInfo 重载支持 extraArguments",
                extraPsi is not null &&
                extraPsi.Arguments == "-runas " + LocaleTestJapaneseGuid + " \"" + gameExe + "\" --remote-debugging-port=9444",
                extraPsiError.Length > 0 ? extraPsiError : (extraPsi?.Arguments ?? "(null)"));

            // MvMzInjector：RunInJapanese=true 时返回 LEProc 启动信息并带调试端口；普通路径保持原样。
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, leDir);
            game.RunInJapanese = true;
            var oldElectron2 = Environment.GetEnvironmentVariable("ELECTRON_RUN_AS_NODE");
            var oldNw = Environment.GetEnvironmentVariable("NW_JS_AS_NODE");
            try
            {
                Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", "1");
                Environment.SetEnvironmentVariable("NW_JS_AS_NODE", "1");
                var mvPsi = GTBox.Core.Runtime.MvMzInjector.BuildStartInfo(game, 9444);
                Check("locale-runtime：MvMzInjector 日语区路径使用 LEProc 并保留 --remote-debugging-port",
                    SamePath(mvPsi.FileName, leProc) &&
                    mvPsi.Arguments == "-runas " + LocaleTestJapaneseGuid + " \"" + gameExe + "\" --remote-debugging-port=9444" &&
                    SamePath(mvPsi.WorkingDirectory, gameDir) && !mvPsi.UseShellExecute,
                    mvPsi.FileName + " | " + mvPsi.Arguments);
                Check("locale-runtime：MvMzInjector 日语区路径移除 ELECTRON_RUN_AS_NODE/NW_JS_AS_NODE",
                    !mvPsi.Environment.ContainsKey("ELECTRON_RUN_AS_NODE") && !mvPsi.Environment.ContainsKey("NW_JS_AS_NODE"),
                    "已移除");

                game.RunInJapanese = false;
                var mvNormal = GTBox.Core.Runtime.MvMzInjector.BuildStartInfo(game, 9444);
                Check("locale-runtime：MvMzInjector 普通路径仍直接启动游戏 exe",
                    SamePath(mvNormal.FileName, gameExe) && mvNormal.Arguments == "--remote-debugging-port=9444" &&
                    SamePath(mvNormal.WorkingDirectory, gameDir) && !mvNormal.UseShellExecute,
                    mvNormal.FileName + " | " + mvNormal.Arguments);

                game.RunInJapanese = true;
                Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, emptyDir);
                var mvNoLe = false;
                var mvNoLeMsg = "";
                try { GTBox.Core.Runtime.MvMzInjector.BuildStartInfo(game, 9444); }
                catch (InvalidOperationException ex) { mvNoLe = true; mvNoLeMsg = ex.Message; }
                Check("locale-runtime：MvMzInjector 日语区找不到 LEProc 时抛出明确中文错误",
                    mvNoLe && mvNoLeMsg.Contains("未找到 Locale Emulator", StringComparison.Ordinal), mvNoLeMsg);
            }
            finally
            {
                game.RunInJapanese = true;
                Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, null);
                Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", oldElectron2);
                Environment.SetEnvironmentVariable("NW_JS_AS_NODE", oldNw);
            }

            // ── 5. 错误路径：缺失主程序 / 缺失游戏目录 / 缺失 LE / 配置问题 ──
            var missExeOk = !LocaleEmulator.TryBuildLaunch(missingExe, leDir, out var missExeCmd, out var missExeError);
            Check("locale-emulator：游戏主程序不存在时失败并给出中文错误",
                missExeOk && missExeCmd is null && missExeError.Contains("找不到游戏主程序", StringComparison.Ordinal), missExeError);

            var missingRoot = new GameEntry { Title = "缺少目录", EngineId = "mv", ExePath = gameExe, RootDir = Path.Combine(root, "missing-root") };
            var missRootOk = !LocaleEmulator.TryBuildLaunch(missingRoot, leDir, out _, out var missRootError);
            Check("locale-emulator：游戏 RootDir 不存在时失败并给出中文错误",
                missRootOk && missRootError.Contains("找不到游戏目录", StringComparison.Ordinal), missRootError);

            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, emptyDir);
            var noLe = LocaleEmulator.BuildStartInfo(game, null, out var noLeError);
            Check("locale-emulator：找不到 LEProc.exe 时返回 null 并提示“未找到 Locale Emulator”（不静默普通启动）",
                noLe is null && noLeError.Contains("未找到 Locale Emulator", StringComparison.Ordinal), noLeError);
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, null);

            var noJpDir = Path.Combine(root, "Locale.Emulator.no-jp");
            Directory.CreateDirectory(noJpDir);
            File.WriteAllBytes(Path.Combine(noJpDir, "LEProc.exe"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(noJpDir, "LEConfig.xml"), ConfigXml(LocaleTestJapaneseGuid, false, true), new UTF8Encoding(false));
            var noJpOk = !LocaleEmulator.TryBuildLaunch(game, noJpDir, out _, out var noJpError);
            Check("locale-emulator：配置中没有日语区 Profile 时拒绝启动并明确报错",
                noJpOk && noJpError.Contains("日语区", StringComparison.Ordinal), noJpError);

            var noConfigDir = Path.Combine(root, "Locale.Emulator.no-config");
            Directory.CreateDirectory(noConfigDir);
            File.WriteAllBytes(Path.Combine(noConfigDir, "LEProc.exe"), Array.Empty<byte>());
            var noCfgOk = !LocaleEmulator.TryBuildLaunch(game, noConfigDir, out _, out var noCfgError);
            Check("locale-emulator：缺少 LEConfig.xml 时拒绝启动并提示配置文件路径",
                noCfgOk && noCfgError.Contains("LEConfig.xml", StringComparison.Ordinal), noCfgError);

            // 管理版 Profile 不应被当成普通日语区配置来静默使用。
            var adminDir = Path.Combine(root, "Locale.Emulator.admin-only");
            Directory.CreateDirectory(adminDir);
            File.WriteAllBytes(Path.Combine(adminDir, "LEProc.exe"), Array.Empty<byte>());
            File.WriteAllText(Path.Combine(adminDir, "LEConfig.xml"),
                $"<LEConfig><Profiles><Profile Name=\"Run in Japanese\" Guid=\"{LocaleTestJapaneseGuid}\" MainMenu=\"false\"><Location>ja-JP</Location><Timezone>Tokyo Standard Time</Timezone><RunAsAdmin>true</RunAsAdmin></Profile></Profiles></LEConfig>",
                new UTF8Encoding(false));
            var adminOk = !LocaleEmulator.TryBuildLaunch(game, adminDir, out _, out var adminError);
            Check("locale-emulator：只有管理员日语区 Profile 时拒绝（不意外触发提权）", adminOk && adminError.Contains("日语区", StringComparison.Ordinal), adminError);

            // Settings.LocaleEmulatorPath 往返（纯内存/JSON，不写用户设置文件）。
            var settings = new AppSettings { LocaleEmulatorPath = leDir };
            var settingsJson = JsonSerializer.Serialize(settings);
            var settingsRoundTrip = JsonSerializer.Deserialize<AppSettings>(settingsJson);
            Check("locale-emulator：AppSettings.LocaleEmulatorPath 可 JSON 往返",
                settingsRoundTrip is not null && settingsRoundTrip.LocaleEmulatorPath == leDir,
                settingsRoundTrip?.LocaleEmulatorPath ?? "(null)");
        }
        catch (Exception ex)
        {
            Check("locale-emulator：自测全程未抛异常", false, ex.ToString());
        }
        finally
        {
            Environment.SetEnvironmentVariable(LocaleEmulator.EnvironmentVariable, oldEnv);
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
