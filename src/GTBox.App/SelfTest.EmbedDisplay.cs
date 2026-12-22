using System.Diagnostics;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 内嵌运行的显示尺寸计算（EmbedDisplay）：启动参数、启动分辨率策略、等比/铺满的摆放。
/// 都是纯函数，可以确定性验证 ---- 不用依赖真实游戏窗口。
/// </summary>
public static partial class SelfTest
{
    private static void TestEmbedDisplay()
    {
        // ① 各引擎的启动参数
        Check("内嵌尺寸：Unity 参数带窗口模式与分辨率",
            EmbedDisplay.UnitArgs("unity", 1600, 900) == "-screen-fullscreen 0 -screen-width 1600 -screen-height 900",
            EmbedDisplay.UnitArgs("unity", 1600, 900));
        Check("内嵌尺寸：Godot 参数带 --resolution 与 --windowed",
            EmbedDisplay.UnitArgs("godot", 1600, 900) == "--resolution 1600x900 --windowed",
            EmbedDisplay.UnitArgs("godot", 1600, 900));
        Check("内嵌尺寸：其它引擎不加参数", EmbedDisplay.UnitArgs("renpy", 1600, 900) == "",
            "空串");
        // ①b Unity 启动门控：只认两个已实测的 NTRMAN/Unity 2021.3.33 Mono 样本，其它 Unity 游戏不能被延迟启动
        Check("内嵌尺寸：Unity 启动门控只匹配 NTRMAN 的 Chona / ChristaAndTonyo",
            NativeEmbedSession.IsUnityStartupGateApp("unity", "Chona.exe", "NTRMAN", "Chona")
            && NativeEmbedSession.IsUnityStartupGateApp("unity", "ChristaAndTonyo.exe", "NTRMAN", "ChristaAndTonyo"), "ok");
        Check("内嵌尺寸：Unity 启动门控不匹配其它 Unity/其它引擎",
            !NativeEmbedSession.IsUnityStartupGateApp("unity", "Adelaide Inn.exe", "NTRMAN", "Adelaide Inn")
            && !NativeEmbedSession.IsUnityStartupGateApp("unity", "Chona.exe", "NTRMAN", "Other")
            && !NativeEmbedSession.IsUnityStartupGateApp("godot", "Chona.exe", "NTRMAN", "Chona")
            && !NativeEmbedSession.IsUnityStartupGateApp(null, null, null, null), "ok");

        // ② 启动分辨率策略
        var follow = EmbedDisplay.PickLaunchSize(1366, 768, "follow", 1280, 720);
        Check("内嵌尺寸：跟随面板时用面板尺寸", follow.width == 1366 && follow.height == 768,
            $"{follow.width}×{follow.height}");
        var fixedMode = EmbedDisplay.PickLaunchSize(1366, 768, "fixed", 1280, 720);
        Check("内嵌尺寸：固定策略时用钉死的尺寸",
            fixedMode.width == 1280 && fixedMode.height == 720, $"{fixedMode.width}×{fixedMode.height}");
        var noPanel = EmbedDisplay.PickLaunchSize(0, 0, "follow", 1280, 720);
        Check("内嵌尺寸：面板还没布局时退回固定值",
            noPanel.width == 1280 && noPanel.height == 720, $"{noPanel.width}×{noPanel.height}");

        // ③ 等比摆放：16:9 画面放进 1000×1000 的方形面板 → 上下留黑边，居中
        var box = EmbedDisplay.Fit(16, 9, 1000, 1000, false);
        Check("内嵌尺寸：等比时保持宽高比并居中",
            box.width == 1000 && box.height == 562 && box.x == 0 && box.y == 219,
            $"({box.x},{box.y}) {box.width}×{box.height}");

        // ④ 铺满：直接填满
        var filled = EmbedDisplay.Fit(16, 9, 1000, 1000, true);
        Check("内嵌尺寸：铺满时填满面板",
            filled.width == 1000 && filled.height == 1000 && filled.x == 0 && filled.y == 0,
            $"{filled.width}×{filled.height}");

        // ⑤ 强制重排的尺寸序列：抖动后必须回到目标尺寸
        var plan = GTBox.Core.Runtime.NativeEmbedSession.RelayoutPlan(802, 749, 3);
        Check("内嵌尺寸：重排序列 6 次，抖动后回到目标尺寸",
            plan.Count == 6 &&
            plan.Where((_, i) => i % 2 == 1).All(p => p.width == 802 && p.height == 749) &&
            plan.Where((_, i) => i % 2 == 0).All(p => p.width == 800 && p.height == 747),
            $"{plan.Count} 次，末次 {plan[^1].width}×{plan[^1].height}");
        var plan1 = GTBox.Core.Runtime.NativeEmbedSession.RelayoutPlan(64, 64, 1);
        Check("内嵌尺寸：极小窗口重排不会算出 <64",
            plan1.All(p => p.width >= 64 && p.height >= 64),
            string.Join(",", plan1.Select(p => $"{p.width}x{p.height}")));

        // ⑥ DPI 修正：非 DPI 感知的游戏按逻辑像素设窗口
        var aware = EmbedDisplay.DpiAwareSize(1334, 1000, 1.5, false);
        Check("内嵌尺寸：DPI 感知进程保持物理像素", aware.width == 1334 && aware.height == 1000,
            $"{aware.width}×{aware.height}");
        var unaware = EmbedDisplay.DpiAwareSize(1334, 1000, 1.5, true);
        Check("内嵌尺寸：非 DPI 感知进程按 1/dpi 换算", unaware.width == 889 && unaware.height == 667,
            $"{unaware.width}×{unaware.height}");
        var dpi100 = EmbedDisplay.DpiAwareSize(1334, 1000, 1.0, true);
        Check("内嵌尺寸：100% 缩放时不做换算", dpi100.width == 1334 && dpi100.height == 1000,
            $"{dpi100.width}×{dpi100.height}");

        // ⑦ 人工校准：偏移与缩放围绕中心
        var cal = EmbedDisplay.ApplyCalibration(0, 200, 1000, 500, 1000, 1000, 10, -20, 100);
        Check("内嵌尺寸：校准偏移作用在中心", cal.x == 10 && cal.y == 180 && cal.width == 1000,
            $"({cal.x},{cal.y}) {cal.width}×{cal.height}");
        var half = EmbedDisplay.ApplyCalibration(0, 0, 1000, 500, 1000, 1000, 0, 0, 50);
        Check("内嵌尺寸：校准缩放围绕中心（50% → 500×250 居中）",
            half.width == 500 && half.height == 250 && half.x == 250 && half.y == 125,
            $"({half.x},{half.y}) {half.width}×{half.height}");

        // ⑦b 宽高比可信度：不可信时要按"铺满"处理，否则会留下大片黑边
        Check("内嵌尺寸：16:9 窗口的比例可信", EmbedDisplay.IsTrustworthyAspect(16.0 / 9, 802.0 / 749), "ok");
        Check("内嵌尺寸：等于启动比例时不可信（那是我们摆的）",
            !EmbedDisplay.IsTrustworthyAspect(802.0 / 749, 802.0 / 749), "ok");
        Check("内嵌尺寸：接近方形的窗口比例不可信",
            !EmbedDisplay.IsTrustworthyAspect(1.038, 1.0), "ok");
        Check("内嵌尺寸：离谱比例不可信",
            !EmbedDisplay.IsTrustworthyAspect(5.0, 1.0) && !EmbedDisplay.IsTrustworthyAspect(0, 1.0), "ok");

        // ⑧ 极窄面板不会算出 0 宽高
        var tiny = EmbedDisplay.Fit(1920, 1080, 500, 100, false);
        Check("内嵌尺寸：极端比例下宽高不为 0", tiny.width > 0 && tiny.height > 0,
            $"{tiny.width}×{tiny.height}");

        // ⑨ 宿主关闭清理决策：加载中/已嵌入结束本次启动游戏；接管/手动脱离/嵌入失败保持不杀
        Check("关闭清理：已嵌入或加载中（未脱离/未失败/非接管）应结束本次启动的游戏",
            NativeHostWindow.ShouldEndGameOnHostClose(true, false, false, false)
            && NativeHostWindow.ShouldEndGameOnHostClose(false, false, false, false)
            , "ok");
        Check("关闭清理：接管的既存进程/用户脱离/嵌入失败不结束游戏",
            !NativeHostWindow.ShouldEndGameOnHostClose(true, true, false, false)
            && !NativeHostWindow.ShouldEndGameOnHostClose(true, false, true, false)
            && !NativeHostWindow.ShouldEndGameOnHostClose(false, false, true, false)
            && !NativeHostWindow.ShouldEndGameOnHostClose(false, false, false, true), "ok");
        // ⑩ 合成进程：不响应关闭的子进程经宽限后被 Kill(true) 结束；已正常退出（exit=7）的原样返回、退出码不变
        Process? stubborn = null, normal = null;
        try
        {
            stubborn = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 60\"")
            { UseShellExecute = false, CreateNoWindow = true });
            if (stubborn is not null)
            {
                var killed = NativeEmbedSession.EndLaunchedProcess(stubborn, IntPtr.Zero, 200) && stubborn.HasExited;
                Check("关闭清理：不响应关闭的合成子进程在宽限后被结束进程树", killed,
                    $"pid={stubborn.Id} exited={stubborn.HasExited}");
            }
            else Check("关闭清理：不响应关闭的合成子进程在宽限后被结束进程树", false, "启动失败");
            normal = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 7") { UseShellExecute = false, CreateNoWindow = true });
            if (normal is not null) normal.WaitForExit(5000);
            var untouched = normal is not null && NativeEmbedSession.EndLaunchedProcess(normal, IntPtr.Zero, 100);
            Check("关闭清理：已正常退出的合成子进程不被改动（exit=7）",
                normal is not null && untouched && normal.HasExited && normal.ExitCode == 7,
                normal is null ? "启动失败" : $"exit={normal.ExitCode}");
        }
        catch (Exception ex) { Check("关闭清理：合成子进程自检", false, ex.Message); }
        finally { try { stubborn?.Dispose(); normal?.Dispose(); } catch { } }

        // ⑪ 800ms 延迟重扫竞态：延迟重扫只认 PPID==本 GTBox 的新进程；explorer 快速重启同路径 exe（父不是本进程）不误杀
        Check("关闭清理：延迟重扫只认本进程子进程（不误杀 explorer 快速重启的同路径 exe）",
            NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 500, 500, false, true)
            && !NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 999, 500, true, true)
            && NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 999, 500, true, false), "ok");
        Check("关闭清理：启动前既有/创建时间不可证明新建/不同路径的进程不清理（立即与延迟重扫一致）",
            !NativeEmbedSession.ShouldKillPendingLaunch(true, 111, 111, 500, 500, true, false)
            && !NativeEmbedSession.ShouldKillPendingLaunch(true, 111, 0, 500, 500, true, false)
            && !NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 999, 500, false, false)
            && !NativeEmbedSession.ShouldKillPendingLaunch(true, 111, 222, 999, 500, true, true), "ok");
    }
}
