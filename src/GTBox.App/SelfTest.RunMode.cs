using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Round109 + G2.2：运行方式纯能力解析（Electron CdPAttach / MV-MZ StaticHttp 默认嵌入+实验启动后附加 / RenPy Embed / 缺失exe Unsupported）。</summary>
    private static void TestRunModeChoices()
    {
        var root = Path.Combine(Path.GetTempPath(), "gtbox-runmode-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(root);
            var exe = Path.Combine(root, "Game.exe"); File.WriteAllText(exe, "x");
            var electronGame = new GameEntry { Id = "r109-e", Title = "E", EngineId = "electron", EngineName = "Electron", ExePath = exe, RootDir = root };
            var ePlan = RuntimeHostPlanner.Plan(electronGame);
            var eChoices = RunModeChoices.Build(ePlan, electronGame);
            var byModeE = eChoices.ToDictionary(c => c.Mode);
            var eOk = ePlan.Mode == RuntimeHostMode.CdPAttach
                && !byModeE[GameRunMode.Embed].Enabled && byModeE[GameRunMode.Embed].DisabledReason.Contains("Electron")
                && byModeE[GameRunMode.LaunchAttach].Enabled
                && !byModeE[GameRunMode.LaunchAttachEmbed].Enabled && byModeE[GameRunMode.LaunchAttachEmbed].DisabledReason.Contains("仅开放 MZ")
                && byModeE[GameRunMode.OpenOnly].Enabled
                && byModeE[GameRunMode.AttachExisting].Enabled
                && RunModeChoices.FirstEnabled(eChoices) == GameRunMode.LaunchAttach;

            var mvRoot = Path.Combine(root, "mv"); Directory.CreateDirectory(Path.Combine(mvRoot, "www")); File.WriteAllText(Path.Combine(mvRoot, "www", "index.html"), "<html></html>"); var mvExe = Path.Combine(mvRoot, "Game.exe"); File.WriteAllText(mvExe, "x");
            var mvGame = new GameEntry { Id = "r109-mv", Title = "MV", EngineId = "mv", EngineName = "RPG Maker MV", ExePath = mvExe, RootDir = mvRoot };
            var mvPlan = RuntimeHostPlanner.Plan(mvGame);
            var mvChoices = RunModeChoices.Build(mvPlan, mvGame);
            var byModeMv = mvChoices.ToDictionary(c => c.Mode);
            var mvOk = mvPlan.Mode == RuntimeHostMode.StaticHttp
                && byModeMv[GameRunMode.Embed].Enabled
                && !byModeMv[GameRunMode.LaunchAttach].Enabled
                && !byModeMv[GameRunMode.LaunchAttachEmbed].Enabled && byModeMv[GameRunMode.LaunchAttachEmbed].DisabledReason.Contains("仅开放 MZ")
                && byModeMv[GameRunMode.LaunchAttach].DisabledReason.Contains("MV 原 exe 的 CDP 附加暂未开放")
                && byModeMv[GameRunMode.LaunchAttach].DisabledReason.Contains("旧版 NW.js 未开放")
                && byModeMv[GameRunMode.LaunchAttach].DisabledReason.Contains("www/save")
                && byModeMv[GameRunMode.OpenOnly].Enabled
                && !byModeMv[GameRunMode.AttachExisting].Enabled
                && RunModeChoices.FirstEnabled(mvChoices) == GameRunMode.Embed;

            var mzRoot = Path.Combine(root, "mz"); Directory.CreateDirectory(mzRoot); File.WriteAllText(Path.Combine(mzRoot, "index.html"), "<html></html>"); var mzExe = Path.Combine(mzRoot, "Game.exe"); File.WriteAllText(mzExe, "x");
            var mzGame = new GameEntry { Id = "g22-mz", Title = "MZ", EngineId = "mz", EngineName = "RPG Maker MZ", ExePath = mzExe, RootDir = mzRoot };
            var mzPlan = RuntimeHostPlanner.Plan(mzGame);
            var mzChoices = RunModeChoices.Build(mzPlan, mzGame);
            var byModeMz = mzChoices.ToDictionary(c => c.Mode);
            var mzOk = mzPlan.Mode == RuntimeHostMode.StaticHttp
                && byModeMz[GameRunMode.Embed].Enabled
                && byModeMz[GameRunMode.LaunchAttach].Enabled
                && byModeMz[GameRunMode.LaunchAttach].Description.Contains("实验")
                && byModeMz[GameRunMode.LaunchAttachEmbed].Enabled && byModeMz[GameRunMode.LaunchAttachEmbed].Description.Contains("嵌入")
                && byModeMz[GameRunMode.OpenOnly].Enabled
                && !byModeMz[GameRunMode.AttachExisting].Enabled
                && RunModeChoices.FirstEnabled(mzChoices) == GameRunMode.Embed;

            // G2.2：MV/MZ 没有 exe 时嵌入仍可用，但实验附加路径必须禁用并给出原因；附加已打开仍禁用。
            var mvNoExe = new GameEntry { Id = "g22-mv-noexe", Title = "MV缺exe", EngineId = "mv", EngineName = "RPG Maker MV", ExePath = Path.Combine(mvRoot, "missing.exe"), RootDir = mvRoot };
            var mvNoExePlan = RuntimeHostPlanner.Plan(mvNoExe);
            var mvNoExeChoices = RunModeChoices.Build(mvNoExePlan, mvNoExe);
            var byModeNoExe = mvNoExeChoices.ToDictionary(c => c.Mode);
            var mvNoExeOk = mvNoExePlan.Mode == RuntimeHostMode.StaticHttp
                && byModeNoExe[GameRunMode.Embed].Enabled
                && !byModeNoExe[GameRunMode.LaunchAttach].Enabled
                && !byModeNoExe[GameRunMode.LaunchAttachEmbed].Enabled
                && byModeNoExe[GameRunMode.LaunchAttach].DisabledReason.Contains("找不到游戏可执行文件")
                && !byModeNoExe[GameRunMode.OpenOnly].Enabled
                && !byModeNoExe[GameRunMode.AttachExisting].Enabled
                && RunModeChoices.FirstEnabled(mvNoExeChoices) == GameRunMode.Embed;

            // G2.2：MZ 启动参数只带本机回环调试端口 + GTBox 数据目录下的 NW 配置目录；不带 no-sandbox/lang；清除两种 Node 模式环境变量；Electron 参数保持原样。
            mvGame.RunInJapanese = true;
            var mvPsi = ElectronRuntimeSession.BuildStartInfo(mvGame, 9666);
            var mzPsi = ElectronRuntimeSession.BuildStartInfo(mzGame, 9777);
            mvGame.RunInJapanese = false;
            var ePlainPsi = ElectronRuntimeSession.BuildStartInfo(electronGame, 9555);
            var expectedMzUserDir = "--user-data-dir=\"" + ElectronRuntimeSession.GetNwUserDataDir(mzGame) + "\"";
            var argsOk = mzPsi.Arguments == "--remote-debugging-port=9777 --remote-debugging-address=127.0.0.1 " + expectedMzUserDir
                && !mzPsi.Arguments.Contains("--no-sandbox") && !mzPsi.Arguments.Contains("--lang")
                && mvPsi.Arguments.StartsWith("--remote-debugging-port=9666 --remote-debugging-address=127.0.0.1 --user-data-dir=\"")
                && !mzPsi.EnvironmentVariables.ContainsKey("ELECTRON_RUN_AS_NODE") && !mzPsi.EnvironmentVariables.ContainsKey("NW_JS_AS_NODE")
                && ePlainPsi.Arguments == "--remote-debugging-port=9555";

            // G2.2：MV/MZ 页面 target 白名单（127.0.0.1 http / 游戏 RootDir 内 file / chrome-extension index.html），其余跳过。
            var mvIndexUrl = new Uri(Path.Combine(mvRoot, "www", "index.html")).AbsoluteUri;
            var targetOk = ElectronRuntimeSession.IsMvMzAttachPageTarget("http://127.0.0.1:8123/index.html", mvRoot)
                && ElectronRuntimeSession.IsMvMzAttachPageTarget(mvIndexUrl, mvRoot)
                && ElectronRuntimeSession.IsMvMzAttachPageTarget("chrome-extension://abcdefghijklmnop/index.html", mvRoot)
                && !ElectronRuntimeSession.IsMvMzAttachPageTarget("http://localhost:8123/index.html", mvRoot)
                && !ElectronRuntimeSession.IsMvMzAttachPageTarget("https://127.0.0.1:8123/index.html", mvRoot)
                && !ElectronRuntimeSession.IsMvMzAttachPageTarget("http://example.com/index.html", mvRoot)
                && !ElectronRuntimeSession.IsMvMzAttachPageTarget("devtools://devtools/bundled/inspector.html", mvRoot)
                && !ElectronRuntimeSession.IsMvMzAttachPageTarget("about:blank", mvRoot)
                && !ElectronRuntimeSession.IsMvMzAttachPageTarget("file:///C:/Windows/win.ini", mvRoot)
                && !ElectronRuntimeSession.IsMvMzAttachPageTarget("chrome-extension://abcdefghijklmnop/_generated_background_page.html", mvRoot)
                && ElectronRuntimeSession.IsMvMzDebuggerWebSocket("ws://127.0.0.1:9666/devtools/page/ABC", 9666)
                && !ElectronRuntimeSession.IsMvMzDebuggerWebSocket("ws://127.0.0.1:9777/devtools/page/ABC", 9666)
                && !ElectronRuntimeSession.IsMvMzDebuggerWebSocket("ws://192.168.1.5:9666/devtools/page/ABC", 9666);

            var rpyGame = new GameEntry { Id = "r109-rpy", Title = "RPY", EngineId = "renpy", EngineName = "Ren'Py", ExePath = exe, RootDir = root };
            var rPlan = RuntimeHostPlanner.Plan(rpyGame);
            var rChoices = RunModeChoices.Build(rPlan, rpyGame);
            var byModeR = rChoices.ToDictionary(c => c.Mode);
            var rOk = rPlan.Mode == RuntimeHostMode.Embed
                && byModeR[GameRunMode.Embed].Enabled && !byModeR[GameRunMode.LaunchAttach].Enabled
                && byModeR[GameRunMode.OpenOnly].Enabled && byModeR[GameRunMode.AttachExisting].Enabled
                && RunModeChoices.FirstEnabled(rChoices) == GameRunMode.Embed;

            var missing = new GameEntry { Id = "r109-missing", Title = "Missing", EngineId = "electron", EngineName = "Electron", ExePath = Path.Combine(root, "missing.exe"), RootDir = root };
            var xPlan = RuntimeHostPlanner.Plan(missing);
            var xChoices = RunModeChoices.Build(xPlan, missing);
            var xOk = !xPlan.Supported && xChoices.All(c => !c.Enabled && !string.IsNullOrWhiteSpace(c.DisabledReason)) && RunModeChoices.FirstEnabled(xChoices) is null;

            Check("运行方式能力解析：Electron→嵌入禁用/启动后附加启用默认；MZ→嵌入启用默认/启动后附加实验+注入并嵌入实验(MZ)启用/附加已打开禁用；MV→先只开放MZ，附加实验与注入并嵌入禁用有原因；MV缺exe→附加实验禁用有原因；RenPy→嵌入+附加已打开启用；缺exe→全禁用有原因",
                eOk && mvOk && mzOk && mvNoExeOk && rOk && xOk,
                $"electron={eOk} mv={mvOk} mz={mzOk} mvNoExe={mvNoExeOk} renpy={rOk} missing={xOk}");
            Check("G2.2：MZ 启动参数=本机回环调试端口+GTBox数据目录user-data-dir，无 no-sandbox/lang；清除 ELECTRON_RUN_AS_NODE/NW_JS_AS_NODE；Electron 参数不变；页面 target 白名单与调试 ws 端口校验",
                argsOk && targetOk,
                $"args={argsOk} target={targetOk}; mvArgs={mvPsi.Arguments}");
        }
        catch (Exception ex) { Check("运行方式能力解析：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
    }
}
