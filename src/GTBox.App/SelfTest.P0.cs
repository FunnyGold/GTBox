using System.Text.Json;
using GTBox.Core;

namespace GTBox.App;

/// <summary>
/// P0 新宿主：设置模型默认值与序列化往返（按钮位置按游戏记忆、快捷键、外观等）。
/// 真实窗口拖动/DPI 仍需人工/宿主启动回归，这里先锁住配置契约。
/// </summary>
public static partial class SelfTest
{
    private static void TestHostOverlaySettings()
    {
        var s = new AppSettings();
        Check("P0 悬浮按钮：默认快捷键 Alt+G（与作弊 F8 分开）",
            s.HostOverlayHotkey == "Alt+G" && s.CheatHotkey == "F8", s.HostOverlayHotkey + " / " + s.CheatHotkey);
        Check("P0 悬浮按钮：默认 75% 不透明、中号、自动淡出、吸附开",
            Math.Abs(s.HostOverlayButtonOpacity - 0.75) < 0.0001 && s.HostOverlayButtonSize == "medium"
            && s.HostOverlayAutoFade && s.HostOverlaySnapEdge && !s.HostOverlayHideButtonKeepHotkey,
            $"opacity={s.HostOverlayButtonOpacity}, size={s.HostOverlayButtonSize}");

        s.HostOverlayButtonOpacity = 0.42;
        s.HostOverlayButtonSize = "small";
        s.HostOverlayAutoFade = false;
        s.HostOverlaySnapEdge = false;
        s.HostOverlayHideButtonKeepHotkey = true;
        s.HostOverlayHotkey = "Ctrl+Shift+G";
        s.HostOverlayButtonPositions["game-a"] = "123.45,67.89";
        var json = JsonSerializer.Serialize(s);
        var back = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        Check("P0 悬浮按钮：设置序列化往返（外观/快捷键/开关）",
            Math.Abs(back.HostOverlayButtonOpacity - 0.42) < 0.0001 && back.HostOverlayButtonSize == "small"
            && !back.HostOverlayAutoFade && !back.HostOverlaySnapEdge && back.HostOverlayHideButtonKeepHotkey
            && back.HostOverlayHotkey == "Ctrl+Shift+G",
            $"opacity={back.HostOverlayButtonOpacity}, hotkey={back.HostOverlayHotkey}");
        Check("P0 悬浮按钮：每游戏位置照常序列化往返",
            back.HostOverlayButtonPositions.TryGetValue("game-a", out var pos) && pos == "123.45,67.89", pos ?? "(null)");
        Check("P0 悬浮按钮：缺字段的旧设置仍能得到默认按钮字段",
            new AppSettings().HostOverlayButtonPositions is { Count: 0 } && new AppSettings().HostOverlayHotkey == "Alt+G",
            "ok");
    }
}
