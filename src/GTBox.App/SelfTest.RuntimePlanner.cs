using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 运行方式判定：**"不能注入翻译" ≠ "不能嵌入运行"**。
/// 只要游戏有 exe 就应该能嵌进来跑（翻译可以走写回/覆盖层），不能因为不支持注入就直接拒绝。
/// </summary>
public static partial class SelfTest
{
    private static void TestRuntimeHostPlanner(string root)
    {
        var dir = Path.Combine(root, "PlannerGame");
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, "g.exe");
            File.WriteAllBytes(exe, Array.Empty<byte>());

            GameEntry Make(string engine, string engineName) => new()
            {
                Id = "planner-" + engine, Title = engine, RootDir = dir, ExePath = exe,
                EngineId = engine, EngineName = engineName
            };

            var unity = RuntimeHostPlanner.Plan(Make("unity", "Unity"));
            Check("运行方式：Unity 用嵌入模式（不是拒绝）",
                unity.Mode == RuntimeHostMode.Embed && unity.Supported, unity.Mode + " / " + unity.Reason);

            var godot = RuntimeHostPlanner.Plan(Make("godot", "Godot"));
            Check("运行方式：Godot 用嵌入模式", godot.Mode == RuntimeHostMode.Embed, godot.Reason);

            var renpy = RuntimeHostPlanner.Plan(Make("renpy", "Ren'Py"));
            Check("运行方式：Ren'Py 用嵌入模式", renpy.Mode == RuntimeHostMode.Embed, renpy.Reason);

            // 关键回归：以前这里返回 Unsupported，导致"不能注入"的游戏连跑都跑不了
            var unknown = RuntimeHostPlanner.Plan(Make("someengine", "某引擎"));
            Check("运行方式：未知引擎只要有 exe 也能兼容嵌入",
                unknown.Mode == RuntimeHostMode.Embed && unknown.Reason.Contains("兼容"),
                unknown.Mode + " / " + unknown.Reason);

            // 没有 exe 才是真的没法启动
            var noExe = RuntimeHostPlanner.Plan(new GameEntry
            {
                Id = "planner-noexe", Title = "NoExe", RootDir = dir,
                ExePath = Path.Combine(dir, "不存在.exe"), EngineId = "someengine", EngineName = "某引擎"
            });
            Check("运行方式：没有 exe 才算不支持", noExe.Mode == RuntimeHostMode.Unsupported, noExe.Reason);

            // MV/MZ/Twine/Electron 仍走各自专门通道
            var twine = RuntimeHostPlanner.Plan(Make("twine", "Twine"));
            Check("运行方式：Twine 没 HTML 时明确报缺文件",
                twine.Mode == RuntimeHostMode.Unsupported && twine.Reason.Contains("HTML"), twine.Reason);
        }
        catch (Exception ex)
        {
            Check("运行方式：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
