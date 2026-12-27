using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>G2.3/G7 Godot 外部 --script 启动桥：脚本生成/转义/占位替换与开关断言（不启动进程）。</summary>
public static partial class SelfTest
{
    private static void TestGodotScriptBridge()
    {
        try
        {
            var withOverlay = GodotScriptBridge.BuildBootScript("中文\"引号\\斜杠𠮷😀", overlay: true, mainSceneOverride: "res://ui_alt/main.tscn");
            var noOverlay = GodotScriptBridge.BuildBootScript("X", overlay: false);
            var ok = withOverlay.Contains("extends SceneTree")
                && withOverlay.Contains("label.text = \"中文\\\"引号\\\\斜杠𠮷😀\"")
                && withOverlay.Contains("var main_scene = \"res://ui_alt/main.tscn\"")
                && withOverlay.Contains("SystemFont.new()")
                && withOverlay.Contains("Microsoft YaHei")
                && withOverlay.Contains("seguiemj.ttf") && withOverlay.Contains("simsunb.ttf")
                && withOverlay.Contains("cjk.fallbacks = fbs")
                && withOverlay.Contains("change_scene_to_file(main_scene)")
                && withOverlay.Contains("    _add_overlay()")
                && !withOverlay.Contains("__OVERLAY")
                && noOverlay.Contains("    pass")
                && !noOverlay.Contains("    _add_overlay()")
                && GodotScriptBridge.LaunchArguments("C:\\带 空格\\x.gd") == "--script \"C:\\带 空格\\x.gd\"";
            Check("G7/G2.3 godotscript：外部.gd生成（转义/主场景/系统字体fallback/开关）与--script参数正确",
                ok, $"len={withOverlay.Length} noOverlayCall={noOverlay.Contains("    _add_overlay()")}");
        }
        catch (Exception ex) { Check("G7/G2.3 godotscript自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
