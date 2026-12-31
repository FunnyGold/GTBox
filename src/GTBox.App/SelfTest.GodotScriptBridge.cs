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
            var map = new Dictionary<string, string> { ["Are you 18 or older?"] = "你已满 18 岁了吗？", ["A\"B"] = "甲\"乙" };
            var mapped = GodotScriptBridge.BuildBootScript("X", overlay: false, mainSceneOverride: null, textMap: map);
            var mapOk = mapped.Contains("const TEXT_MAP = {")
                && mapped.Contains("\"Are you 18 or older?\": \"你已满 18 岁了吗？\",")
                && mapped.Contains("\"A\\\"B\": \"甲\\\"乙\",")
                && mapped.Contains("func _apply_text_map():")
                && mapped.Contains("node.set(\"text\", tgt)")
                && mapped.Contains("node.add_theme_font_override(\"font\", _ensure_font())")
                && mapped.Contains("_apply_text_map()")
                && mapped.Contains("(TEXT_MAP.size() > 0 or LABEL_DUMP_PATH != \"\" or FALLBACK_ALL) and Time.get_ticks_msec()");
            Check("G7/G2.3 godotscript文本映射：TEXT_MAP字典生成/转义/周期扫描/替换节点fallback字体注入脚本正确",
                mapOk, $"mapLen={mapped.Length} hasReplacer={mapped.Contains("_apply_text_map()")}");
            Check("G7/G2.3 godotscript版本门：4.4.x→script、4.6.x/4.7.x→autoload支持；3.5/4.5/未知默认拒绝；--force按script尝试",
                GodotScriptBridge.IsSupportedVersion(4, 4)
                && GodotScriptBridge.IsSupportedVersion(4, 6)
                && GodotScriptBridge.IsSupportedVersion(4, 7)
                && !GodotScriptBridge.IsSupportedVersion(4, 8)
                && !GodotScriptBridge.IsSupportedVersion(3, 5)
                && !GodotScriptBridge.IsSupportedVersion(4, 5)
                && !GodotScriptBridge.IsSupportedVersion(0, 0)
                && !GodotScriptBridge.ShouldRefuseVersion(4, 4, false)
                && !GodotScriptBridge.ShouldRefuseVersion(4, 6, false)
                && !GodotScriptBridge.ShouldRefuseVersion(4, 7, false)
                && GodotScriptBridge.ShouldRefuseVersion(4, 5, false)
                && !GodotScriptBridge.ShouldRefuseVersion(4, 6, true)
                && GodotScriptBridge.ShouldRefuseVersion(0, 0, false)
                && !GodotScriptBridge.ShouldRefuseVersion(0, 0, true)
                && GodotScriptBridge.GetLaunchMode(4, 4, false) == "script"
                && GodotScriptBridge.GetLaunchMode(4, 6, false) == "autoload"
                && GodotScriptBridge.GetLaunchMode(4, 7, false) == "autoload"
                && GodotScriptBridge.GetLaunchMode(4, 8, false) is null
                && GodotScriptBridge.GetLaunchMode(4, 5, false) is null
                && GodotScriptBridge.GetLaunchMode(4, 5, true) == "script"
                && GodotScriptBridge.GetLaunchMode(0, 0, true) == "script",
                "4.4 script / 4.6-4.7 autoload / others refuse unless force");
            var dumped = GodotScriptBridge.BuildBootScript("X", overlay: false, mainSceneOverride: null, textMap: null, labelDumpPath: "H:\\外\\labels.json");
            var dumpOk = dumped.Contains("const LABEL_DUMP_PATH = \"H:/外/labels.json\"")
                && dumped.Contains("_seen_texts")
                && dumped.Contains("keys.sort()")
                && dumped.Contains("JSON.stringify(out, \"  \")")
                && dumped.Contains("labels_dumped=")
                && dumped.Contains("if (TEXT_MAP.size() > 0 or LABEL_DUMP_PATH != \"\" or FALLBACK_ALL)")
                && dumped.Contains("if s != \"\" and want_dump and not TEXT_MAP_VALUES.has(s) and not editing_input:");
            Check("G7/G2.3 godotscript标签采集：--dump-labels路径转义/去重排序/JSON模板写出脚本正确",
                dumpOk, $"dumpLen={dumped.Length} hasDumpConst={dumped.Contains("LABEL_DUMP_PATH")}");
            var evalScript = GodotScriptBridge.BuildBootScript("X", overlay: false, mainSceneOverride: null, textMap: null, labelDumpPath: null,
                evalCode: "set('time_scale', 2.0)", evalTarget: "engine");
            var evalOk = evalScript.Contains("const EVAL_TARGET = \"engine\"")
                && evalScript.Contains("const EVAL_CODE = \"set('time_scale', 2.0)\"")
                && evalScript.Contains("Expression.new()")
                && evalScript.Contains("expr.parse(EVAL_CODE)")
                && evalScript.Contains("expr.execute([], base)")
                && evalScript.Contains("if t == \"engine\":")
                && evalScript.Contains("eval_execute_error=")
                && evalScript.Contains("eval_time_scale=")
                && evalScript.Contains("Time.get_ticks_msec() - _start_ms >= 2000");
            Check("G3.5/G2.3 godotscript运行时代码：Expression解析/执行/engine与autoload目标/日志/延迟触发脚本正确",
                evalOk, $"evalLen={evalScript.Length} hasExpression={evalScript.Contains("Expression.new()")}");
            var cheatScript = GodotScriptBridge.BuildBootScript("X", overlay: false, cheatPanel: true);
            var cheatOk = cheatScript.Contains("const CHEAT_PANEL = true")
                && cheatScript.Contains("Input.is_key_pressed(KEY_F8)")
                && cheatScript.Contains("_cheat_layer.layer = 260")
                && cheatScript.Contains("_cheat_btn.pressed.connect(_on_cheat_speed)")
                && cheatScript.Contains("var speed = float(_cheat_speeds[_cheat_idx])")
                && cheatScript.Contains("Engine.time_scale = speed")
                && cheatScript.Contains("cheat_panel_visible=")
                && cheatScript.Contains("cheat_time_scale=")
                && cheatScript.Contains("时间速度 ×")
                && cheatScript.Contains("_cheat_layer.is_ancestor_of(node)");
            Check("G3.5/G2.3 godotscript --cheat-panel：F8面板/时间速度循环Engine.time_scale/日志/文本扫描跳过面板脚本正确",
                cheatOk, $"cheatLen={cheatScript.Length}");
            var pauseOk = cheatScript.Contains("_cheat_pause_btn.text = \"暂停游戏\"")
                && cheatScript.Contains("_cheat_pause_btn.text = \"继续游戏\"")
                && cheatScript.Contains("_cheat_pause_btn.pressed.connect(_on_cheat_pause)")
                && cheatScript.Contains("Engine.time_scale = 0.0")
                && cheatScript.Contains("_cheat_saved_scale = Engine.time_scale")
                && cheatScript.Contains("Engine.time_scale = _cheat_saved_scale")
                && cheatScript.Contains("cheat_paused=true saved_scale=")
                && cheatScript.Contains("cheat_paused=false time_scale=")
                && cheatScript.Contains("cheat_speed_pending=")
                && cheatScript.Contains("buttons=2");
            Check("G3.5/G2.3 godotscript --cheat-panel：暂停/继续按钮（time_scale=0与恢复保存倍率，暂停时调速挂起）脚本正确",
                pauseOk, $"pauseLen={cheatScript.Length}");
            var rules = new List<GodotCheatRule>
            {
                new("三倍速", "engine", "set('time_scale', 3.0)", "F9"),
                new("主场景类", "current_scene", "get_class()"),
                new("含\"引号", "engine", "get('time_scale')"),
            };
            var ruleScript = GodotScriptBridge.BuildBootScript("X", overlay: false, cheatPanel: true, cheatRules: rules);
            var rulesOk = ruleScript.Contains("var _cheat_rules = [{")
                && ruleScript.Contains("\"label\": \"三倍速\", \"target\": \"engine\", \"expr\": \"set('time_scale', 3.0)\"")
                && ruleScript.Contains("\"label\": \"主场景类\", \"target\": \"current_scene\", \"expr\": \"get_class()\"")
                && ruleScript.Contains("含\\\"引号")
                && ruleScript.Contains("_on_cheat_rule.bind(i)")
                && ruleScript.Contains("136 + _cheat_rules.size() * 40")
                && ruleScript.Contains("_resolve_target_name(target)")
                && ruleScript.Contains("cheat_rule_start label=")
                && ruleScript.Contains("cheat_rule_result=")
                && ruleScript.Contains("cheat_rule_error=")
                && ruleScript.Contains("cheat_rule_time_scale=");
            Check("G3.5/G2.3 godotscript --cheat-rules：规则按钮/目标解析/表达式执行/日志/面板增高脚本正确",
                rulesOk, $"rulesLen={ruleScript.Length}");
            var statusOk = ruleScript.Contains("var _cheat_status: Label = null")
                && ruleScript.Contains("136 + _cheat_rules.size() * 40 + (34 if _cheat_rules.size() > 0 else 0)")
                && ruleScript.Contains("_cheat_status.text = \"结果: 就绪\"")
                && ruleScript.Contains("_cheat_status.text = \"结果: \" + str(rv)")
                && ruleScript.Contains("_cheat_status.text = \"错误: 解析失败\"")
                && ruleScript.Contains("_cheat_status.text = \"错误: 目标为空\"");
            Check("G3.5/G2.3 godotscript --cheat-rules结果反馈：面板状态Label/结果显示/错误提示/增高脚本正确",
                statusOk, $"statusLen={ruleScript.Length}");
            var hotkeyOk = ruleScript.Contains("\"key\": \"F9\"")
                && ruleScript.Contains("var _cheat_key_down = []")
                && ruleScript.Contains("_cheat_key_down.append(false)")
                && ruleScript.Contains("cheat_rule_hotkey=")
                && ruleScript.Contains("Input.is_key_pressed(kc)")
                && ruleScript.Contains("func _key_code(k):")
                && ruleScript.Contains("\"F9\": return KEY_F9")
                && ruleScript.Contains("\"F12\": return KEY_F12")
                && ruleScript.Contains("elif not pressed and _cheat_key_down[i]:");
            Check("G3.5/G2.3 godotscript --cheat-rules热键：F1..F12映射/按下沿触发/防连发/日志脚本正确",
                hotkeyOk, $"hotkeyLen={ruleScript.Length}");
            var keyGateOk = GodotScriptBridge.IsAllowedRuleKey("F1")
                && GodotScriptBridge.IsAllowedRuleKey("f9")
                && GodotScriptBridge.IsAllowedRuleKey("F7")
                && GodotScriptBridge.IsAllowedRuleKey("F12")
                && !GodotScriptBridge.IsAllowedRuleKey("F8")
                && !GodotScriptBridge.IsAllowedRuleKey("f8")
                && !GodotScriptBridge.IsAllowedRuleKey("F0")
                && !GodotScriptBridge.IsAllowedRuleKey("F13")
                && !GodotScriptBridge.IsAllowedRuleKey("G1")
                && !GodotScriptBridge.IsAllowedRuleKey("")
                && !GodotScriptBridge.IsAllowedRuleKey(null);
            Check("G3.5/G2.3 规则热键保留F8：F1..F7/F9..F12允许（大小写不敏感），F8/F0/F13/G1/空拒绝",
                keyGateOk, "F8 reserved for panel toggle");
            var comboMap = new Dictionary<string, string> { ["Are you 18 or older?"] = "你已满 18 岁了吗？", ["BEFORE WE START"] = "开始之前" };
            var comboScript = GodotScriptBridge.BuildBootScript("X", overlay: false, textMap: comboMap, labelDumpPath: "H:/x.json");
            var comboOk = comboScript.Contains("const TEXT_MAP_VALUES = {")
                && comboScript.Contains("\"你已满 18 岁了吗？\": true,")
                && comboScript.Contains("\"开始之前\": true,")
                && comboScript.Contains("if s != \"\" and want_dump and not TEXT_MAP_VALUES.has(s) and not editing_input:")
                && comboScript.Contains("const TEXT_MAP = {");
            Check("G7/G2.3 godotscript dump+text-map：TEXT_MAP_VALUES译文集合/采集跳过译文只留原文脚本正确",
                comboOk, $"comboLen={comboScript.Length} hasValues={comboScript.Contains("TEXT_MAP_VALUES.has(s)")}");
            var autoloadScript = GodotScriptBridge.BuildBootScript("X", overlay: false, autoloadMode: true, markerPath: "H:/marker.txt");
            var autoOk = autoloadScript.StartsWith("extends Node")
                && autoloadScript.Contains("var _root: Window")
                && autoloadScript.Contains("var current_scene: Node = null")
                && autoloadScript.Contains("func _ready():")
                && autoloadScript.Contains("_root = get_tree().root")
                && autoloadScript.Contains("current_scene = get_tree().current_scene")
                && autoloadScript.Contains("const BOOT_MARKER_PATH = \"H:/marker.txt\"")
                && autoloadScript.Contains("FileAccess.open(BOOT_MARKER_PATH, FileAccess.WRITE)")
                && !autoloadScript.Contains("change_scene_to_file")
                && !autoloadScript.Contains("func _initialize():")
                && !autoloadScript.Split('\n').Contains("    return false")
                && autoloadScript.Contains("if t == \"scene\" or t == \"\":")
                && autoloadScript.Contains("        return get_tree()");
            Check("G2.3 godotscript Godot4.6/4.7 autoload模式：Node脚本/_ready/_root/current_scene/marker/无change_scene/目标get_tree转换正确",
                autoOk, $"autoLen={autoloadScript.Length} starts=" + autoloadScript.Split('\n')[0]);
            var ownCfg = GodotScriptBridge.BuildOverrideCfg("H:/a b/gtbox_boot.gd");
            var ownOk = GodotScriptBridge.IsOwnOverrideCfg(ownCfg)
                && GodotScriptBridge.IsOwnOverrideCfg(ownCfg.Replace("\n", "\r\n"))
                && !GodotScriptBridge.IsOwnOverrideCfg("[application]\nrun/main_scene=\"res://x\"\n")
                && !GodotScriptBridge.IsOwnOverrideCfg("[autoload]\nOther=\"*res://x.gd\"\n")
                && !GodotScriptBridge.IsOwnOverrideCfg("[autoload]\nGTBoxBoot=\"*H:/x.gd\"\n[application]\nconfig/name=\"x\"\n")
                && !GodotScriptBridge.IsOwnOverrideCfg("[autoload]\nGTBoxBoot=\"*\"\n")
                && !GodotScriptBridge.IsOwnOverrideCfg("[autoload]\nGTBoxBoot=\"*a\"b\"\n")
                && !GodotScriptBridge.IsOwnOverrideCfg(ownCfg + "\nother=1\n")
                && !GodotScriptBridge.IsOwnOverrideCfg("")
                && !GodotScriptBridge.IsOwnOverrideCfg(null);
            Check("G2.3 godotscript 4.6/4.7 override安全：仅识别遗留GTBox override（含空格路径/CRLF），拒绝其它autoload/application/空内容",
                ownOk, $"ownLen={ownCfg.Length}");
            var fbScript = GodotScriptBridge.BuildBootScript("X", overlay: false, fallbackAll: true);
            var fbOk = fbScript.Contains("const FALLBACK_ALL = true")
                && fbScript.Contains("var _patched_fonts = {}")
                && fbScript.Contains("func _append_fallback(f):")
                && fbScript.Contains("var fb = _ensure_font()")
                && fbScript.Contains("if f == fb or fb.fallbacks.has(f):")
                && fbScript.Contains("var arr = f.fallbacks")
                && fbScript.Contains("if arr.has(fb):")
                && fbScript.Contains("arr.append(fb)")
                && fbScript.Contains("f.fallbacks = arr")
                && fbScript.IndexOf("if f == fb or fb.fallbacks.has(f):", StringComparison.Ordinal) < fbScript.IndexOf("arr.append(fb)", StringComparison.Ordinal)
                && fbScript.IndexOf("if arr.has(fb):", StringComparison.Ordinal) < fbScript.IndexOf("arr.append(fb)", StringComparison.Ordinal)
                && fbScript.Contains("var tf = node.get_theme_font(\"font\")")
                && fbScript.Contains("font_fallback_patched=")
                && fbScript.Contains("or FALLBACK_ALL) and Time.get_ticks_msec()");
            Check("G7/G2.3 godotscript --fallback-all：现有字体fallback追加/去重/日志/扫描条件正确，且防_cjk自引用/循环与重复fallback",
                fbOk, $"fbLen={fbScript.Length}");
            var richMap = new Dictionary<string, string> { ["[b]测试[/b]"] = "[b]译文[/b]" };
            var richScript = GodotScriptBridge.BuildBootScript("X", overlay: false, textMap: richMap, fallbackAll: true);
            var richOk = richScript.Contains("or cls == \"RichTextLabel\"")
                && richScript.Contains("var rtf = node.get_theme_font(fk)")
                && richScript.Contains("\"normal_font\", \"bold_font\", \"italics_font\", \"bold_italics_font\", \"mono_font\"")
                && richScript.Contains("node.add_theme_font_override(fk, _ensure_font())");
            Check("G2.3/G7 godotscript RichTextLabel支持：白名单/RichText字体normal..mono fallback与替换override脚本正确",
                richOk, $"richLen={richScript.Length}");
            var inputScript = GodotScriptBridge.BuildBootScript("X", overlay: false, textMap: new Dictionary<string, string> { ["Name"] = "名称" }, fallbackAll: true);
            var inputOk = inputScript.Contains("or cls == \"RichTextLabel\" or cls == \"LineEdit\" or cls == \"TextEdit\" or cls == \"CodeEdit\"")
                && inputScript.Contains("var tf = node.get_theme_font(\"font\")")
                && inputScript.Contains("node.add_theme_font_override(\"font\", _ensure_font())");
            Check("G2.3/G7 godotscript LineEdit/TextEdit/CodeEdit支持：白名单/现有font追加fallback/text替换font override脚本正确",
                inputOk, $"inputLen={inputScript.Length}");
            var themeScript = GodotScriptBridge.BuildBootScript("X", overlay: false, themeFont: true);
            var themeOk = themeScript.Contains("const THEME_FONT = true")
                && themeScript.Contains("func _apply_theme_font():")
                && themeScript.Contains("ThemeDB.fallback_font = fb")
                && themeScript.Contains("var dt = ThemeDB.get_default_theme()")
                && themeScript.Contains("dt.set_default_font(fb)")
                && themeScript.Contains("var pt = ThemeDB.get_project_theme()")
                && themeScript.Contains("pt.set_default_font(fb)")
                && themeScript.Contains("dt.get_font(fk, \"RichTextLabel\")")
                && themeScript.Contains("pt.get_font(fk, \"RichTextLabel\")")
                && themeScript.Contains("theme_font_applied default_theme=")
                && themeScript.Contains("dt_slots=") && themeScript.Contains("pt_slots=")
                && themeScript.Contains("if THEME_FONT:")
                && GodotScriptBridge.BuildBootScript("X", overlay: false).Contains("const THEME_FONT = false");
            Check("G7/G2.3 godotscript --theme-font：ThemeDB fallback/默认+项目主题default_font/RichTextLabel显式槽fallback与开关脚本正确",
                themeOk, $"themeLen={themeScript.Length}");
            var autoTheme = GodotScriptBridge.BuildBootScript("X", overlay: false, autoloadMode: true, markerPath: "H:/m.txt", themeFont: true);
            var readyPos = autoTheme.IndexOf("func _ready():", StringComparison.Ordinal);
            var themeIfPos = autoTheme.IndexOf("if THEME_FONT:", StringComparison.Ordinal);
            var themeCallPos = themeIfPos >= 0 ? autoTheme.IndexOf("_apply_theme_font()", themeIfPos, StringComparison.Ordinal) : -1;
            var themeCombo = GodotScriptBridge.BuildBootScript("X", overlay: false, textMap: new Dictionary<string, string> { ["A"] = "B", ["B"] = "C" }, fallbackAll: true, themeFont: true);
            var themeComboOk = autoTheme.StartsWith("extends Node")
                && readyPos >= 0 && themeIfPos > readyPos && themeCallPos > themeIfPos
                && themeCombo.Contains("const THEME_FONT = true")
                && themeCombo.Contains("const FALLBACK_ALL = true")
                && themeCombo.Contains("const TEXT_MAP = {")
                && themeCombo.Contains("if f == fb or fb.fallbacks.has(f):");
            Check("G2.3/G7 godotscript autoload+themeFont：_apply_theme_font调用在_ready且三开关组合脚本完整",
                themeComboOk, $"autoLen={autoTheme.Length} comboLen={themeCombo.Length}");
            var safetyOk = inputScript.Contains("var is_input = cls == \"LineEdit\" or cls == \"TextEdit\" or cls == \"CodeEdit\"")
                && inputScript.Contains("var editing_input = is_input and node.has_focus()")
                && inputScript.Contains("node.get(\"secret\") == true")
                && inputScript.Contains("s.length() > 512")
                && inputScript.Contains("want_dump and not TEXT_MAP_VALUES.has(s) and not editing_input")
                && inputScript.Contains("want_map and not editing_input and TEXT_MAP.has(s)")
                && inputScript.Contains("node.has_meta(\"gtbox_mapped_to\")")
                && inputScript.Contains("if tgt != s and not already_mapped:")
                && inputScript.Contains("node.set_meta(\"gtbox_mapped_to\", tgt)")
                && inputScript.Contains("var mf = node.get_theme_font(\"mono_font\")")
                && inputScript.Contains("_append_fallback(mf)");
            Check("G7/G2.3 godotscript输入控件安全：secret/编辑态/大文本不采集，编辑态跳过替换，已映射不链式，RichTextLabel保留mono_font",
                safetyOk, $"safetyLen={inputScript.Length}");
        }
        catch (Exception ex) { Check("G7/G2.3 godotscript自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
