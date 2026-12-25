using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Round109：运行方式纯能力解析（Electron CdPAttach / MV StaticHttp / RenPy Embed / 缺失exe Unsupported）。</summary>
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
                && !byModeMv[GameRunMode.LaunchAttach].Enabled && byModeMv[GameRunMode.LaunchAttach].DisabledReason.Contains("不支持")
                && byModeMv[GameRunMode.OpenOnly].Enabled
                && !byModeMv[GameRunMode.AttachExisting].Enabled
                && RunModeChoices.FirstEnabled(mvChoices) == GameRunMode.Embed;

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

            Check("运行方式能力解析：Electron→嵌入禁用/启动后附加启用默认；MV→嵌入启用默认/启动后附加禁用/附加已打开禁用；RenPy→嵌入+附加已打开启用；缺exe→全禁用有原因",
                eOk && mvOk && rOk && xOk,
                $"electron={eOk} mv={mvOk} renpy={rOk} missing={xOk}");
        }
        catch (Exception ex) { Check("运行方式能力解析：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
    }
}
