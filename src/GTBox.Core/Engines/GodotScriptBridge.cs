using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// G2.3/G7 Godot 4 外部脚本启动桥（审计验证 Round177）：不改游戏 PCK/EXE，用
/// <c>exe --script &lt;绝对路径.gd&gt;</c> 注入一个 SceneTree 脚本。Godot 仍先加载游戏 autoload，
/// 脚本在 _process 中手动 <c>change_scene_to_file</c> 加载 <c>application/run/main_scene</c>，
/// 并在最上层 CanvasLayer 叠加带 CJK/ExtB/emoji fallback 链的标签（G7 运行时字体验证/后续桥底座）。
/// 仅 Godot 4 语法（实测 4.4.1）；脚本只写 GTBox data\godot-script\&lt;id&gt;\，不写游戏目录。
/// </summary>
public static class GodotScriptBridge
{
    public const string DirName = "godot-script";
    public const string LogFileName = "gtbox_runtime.log";
    public const string DefaultOverlayText = "GTBox运行中：中文𠮷𠀀𪚥😀🎮✔★";

    public static string ScriptPath(GameEntry game) => Path.Combine(AppPaths.DataDir, DirName, game.Id, "gtbox_boot.gd");

    /// <summary>Godot 4.4.x：已实测支持外部 --script（4.4.1）。</summary>
    public static bool IsScriptSupported(int major, int minor) => major == 4 && minor == 4;

    /// <summary>Godot 4.6.x/4.7.x：已实测支持外部 override.cfg [autoload] 指向绝对路径脚本（4.6.3；4.7.0/4.7.2 autoload 探针验证）。</summary>
    public static bool IsAutoloadSupported(int major, int minor) => major == 4 && (minor == 6 || minor == 7);

    public static bool IsSupportedVersion(int major, int minor) => IsScriptSupported(major, minor) || IsAutoloadSupported(major, minor);

    /// <summary>返回 "script"（--script）/ "autoload"（override.cfg [autoload]）/ null（未支持，需 --force）；--force 对未知版本走 script 尝试。</summary>
    public static string? GetLaunchMode(int major, int minor, bool force = false)
    {
        if (IsScriptSupported(major, minor)) return "script";
        if (IsAutoloadSupported(major, minor)) return "autoload";
        return force ? "script" : null;
    }

    /// <summary>除已实测 4.4.x/4.6.x/4.7.x 外默认拒绝；--force 才允许尝试未验证版本。</summary>
    public static bool ShouldRefuseVersion(int major, int minor, bool force) => !force && !IsSupportedVersion(major, minor);

    /// <summary>规则热键：F8 保留为面板开关；允许 F1..F7/F9..F12（大小写不敏感）。</summary>
    public static bool IsAllowedRuleKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var k = key.Trim().ToUpperInvariant();
        if (k.Length < 2 || k[0] != 'F') return false;
        return int.TryParse(k.AsSpan(1), out var n) && n >= 1 && n <= 12 && n != 8;
    }

    public static string LaunchArguments(string scriptPath) => "--script \"" + scriptPath.Replace("\"", "\\\"") + "\"";

    public static string BuildBootScript(string overlayText, bool overlay = true, string? mainSceneOverride = null,
        IReadOnlyDictionary<string, string>? textMap = null, string? labelDumpPath = null,
        string? evalCode = null, string? evalTarget = null, bool cheatPanel = false,
        IReadOnlyList<GodotCheatRule>? cheatRules = null, bool autoloadMode = false, string? markerPath = null,
        bool fallbackAll = false, bool themeFont = false)
    {
        var template = """
extends SceneTree
var _log
var _frames = 0
var _scene_loaded = false
var _reported = false
var _overlay_added = false
var _cjk: Font = null
var _text_scan_ms = 0
var _seen_texts = {}
var _last_dump_count = -1
var _start_ms = 0
var _eval_done = false
var _cheat_layer: CanvasLayer = null
var _cheat_btn: Button = null
var _cheat_pause_btn: Button = null
var _cheat_status: Label = null
var _cheat_open = false
var _f8_down = false
var _cheat_idx = 0
var _cheat_paused = false
var _cheat_saved_scale = 1.0
var _cheat_speeds = [1.0, 2.0, 4.0, 8.0, 0.5]
var _cheat_rules = __CHEAT_RULES__
var _cheat_key_down = []
var _patched_fonts = {}
var _patched_font_count = 0
__TEXT_MAP__
__TEXT_MAP_VALUES__
const LABEL_DUMP_PATH = "__LABEL_DUMP_PATH__"
const EVAL_TARGET = "__EVAL_TARGET__"
const EVAL_CODE = "__EVAL_CODE__"
const CHEAT_PANEL = __CHEAT_PANEL__
const BOOT_MARKER_PATH = "__BOOT_MARKER_PATH__"
const FALLBACK_ALL = __FALLBACK_ALL__
const THEME_FONT = __THEME_FONT__

func _ensure_font():
    if _cjk == null:
        _cjk = _build_font()
    return _cjk

func _log_line(text):
    if _log != null:
        _log.store_line(text)
        _log.flush()

func _build_font():
    var cjk = SystemFont.new()
    cjk.font_names = PackedStringArray(["Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Source Han Sans CN"])
    cjk.allow_system_fallback = false
    var fbs: Array[Font] = []
    var emoji = FontFile.new()
    if emoji.load_dynamic_font("C:/Windows/Fonts/seguiemj.ttf") == OK:
        emoji.allow_system_fallback = false
        fbs.append(emoji)
    var extb = FontFile.new()
    if extb.load_dynamic_font("C:/Windows/Fonts/simsunb.ttf") == OK:
        extb.allow_system_fallback = false
        fbs.append(extb)
    cjk.fallbacks = fbs
    _log_line("font built fallbacks=" + str(fbs.size()))
    return cjk

func _add_overlay():
    var cjk = _ensure_font()
    var layer = CanvasLayer.new()
    layer.layer = 250
    var panel = ColorRect.new()
    panel.color = Color(0.02, 0.02, 0.06, 0.92)
    panel.position = Vector2(0, 0)
    panel.size = Vector2(1600, 74)
    layer.add_child(panel)
    var label = Label.new()
    label.text = "__OVERLAY_TEXT__"
    label.add_theme_font_override("font", cjk)
    label.add_theme_font_size_override("font_size", 20)
    label.add_theme_color_override("font_color", Color(1, 1, 0, 1))
    label.position = Vector2(16, 20)
    label.size = Vector2(1560, 40)
    label.clip_text = true
    layer.add_child(label)
    root.add_child.call_deferred(layer)
    _overlay_added = true
    _log_line("overlay_added text_len=" + str(label.text.length()))

func _append_fallback(f):
    if f == null:
        return false
    var fb = _ensure_font()
    if f == fb or fb.fallbacks.has(f):
        return false
    var id = f.get_instance_id()
    if _patched_fonts.has(id):
        return false
    var arr = f.fallbacks
    if arr.has(fb):
        _patched_fonts[id] = true
        return false
    arr.append(fb)
    f.fallbacks = arr
    _patched_fonts[id] = true
    return true

func _apply_theme_font():
    var fb = _ensure_font()
    ThemeDB.fallback_font = fb
    var dt = ThemeDB.get_default_theme()
    var dt_slots = 0
    if dt != null:
        dt.set_default_font(fb)
        for fk in ["bold_font", "italics_font", "bold_italics_font"]:
            var rf = dt.get_font(fk, "RichTextLabel")
            if rf != null and _append_fallback(rf):
                dt_slots += 1
    var pt = ThemeDB.get_project_theme()
    var pt_slots = 0
    if pt != null:
        pt.set_default_font(fb)
        for fk in ["bold_font", "italics_font", "bold_italics_font"]:
            var pf = pt.get_font(fk, "RichTextLabel")
            if pf != null and _append_fallback(pf):
                pt_slots += 1
    _log_line("theme_font_applied default_theme=" + str(dt != null) + " project_theme=" + str(pt != null) + " dt_slots=" + str(dt_slots) + " pt_slots=" + str(pt_slots))

func _apply_text_map():
    if current_scene == null:
        return
    var want_map = TEXT_MAP.size() > 0
    var want_dump = LABEL_DUMP_PATH != ""
    var stack = [current_scene]
    var visited = 0
    var changed = 0
    var new_patched = 0
    while stack.size() > 0 and visited < 6000:
        var node = stack.pop_back()
        visited += 1
        if _cheat_layer != null and (node == _cheat_layer or _cheat_layer.is_ancestor_of(node)):
            continue
        var cls = node.get_class()
        if cls == "Label" or cls == "Button" or cls == "LinkButton" or cls == "CheckBox" or cls == "CheckButton" or cls == "OptionButton" or cls == "RichTextLabel" or cls == "LineEdit" or cls == "TextEdit" or cls == "CodeEdit":
            if FALLBACK_ALL:
                if cls == "RichTextLabel":
                    for fk in ["normal_font", "bold_font", "italics_font", "bold_italics_font", "mono_font"]:
                        var rtf = node.get_theme_font(fk)
                        if rtf != null and _append_fallback(rtf):
                            _patched_font_count += 1
                            new_patched += 1
                else:
                    var tf = node.get_theme_font("font")
                    if tf != null and _append_fallback(tf):
                        _patched_font_count += 1
                        new_patched += 1
            var v = node.get("text")
            if v != null:
                var s = str(v)
                var is_input = cls == "LineEdit" or cls == "TextEdit" or cls == "CodeEdit"
                var editing_input = is_input and node.has_focus()
                if s != "" and want_dump and not TEXT_MAP_VALUES.has(s) and not editing_input:
                    var skip_dump = is_input and s.length() > 512
                    if cls == "LineEdit" and node.get("secret") == true:
                        skip_dump = true
                    if not skip_dump:
                        _seen_texts[s] = true
                if want_map and not editing_input and TEXT_MAP.has(s):
                    var tgt = TEXT_MAP[s]
                    var already_mapped = node.has_meta("gtbox_mapped_to") and str(node.get_meta("gtbox_mapped_to")) == s
                    if tgt != s and not already_mapped:
                        node.set("text", tgt)
                        node.set_meta("gtbox_mapped_to", tgt)
                        if cls == "RichTextLabel":
                            for fk in ["normal_font", "bold_font", "italics_font", "bold_italics_font"]:
                                node.add_theme_font_override(fk, _ensure_font())
                            var mf = node.get_theme_font("mono_font")
                            if mf != null:
                                _append_fallback(mf)
                        else:
                            node.add_theme_font_override("font", _ensure_font())
                        changed += 1
        for c in node.get_children():
            stack.append(c)
    if changed > 0:
        _log_line("text_map_replaced=" + str(changed))
    if new_patched > 0:
        _log_line("font_fallback_patched=" + str(_patched_font_count))
    if want_dump and _seen_texts.size() != _last_dump_count:
        _last_dump_count = _seen_texts.size()
        var f = FileAccess.open(LABEL_DUMP_PATH, FileAccess.WRITE)
        if f != null:
            var keys = _seen_texts.keys()
            keys.sort()
            var out = {}
            for k in keys:
                out[str(k)] = str(k)
            f.store_string(JSON.stringify(out, "  "))
            f.close()
            _log_line("labels_dumped=" + str(keys.size()))

func _resolve_target_name(t):
    if t == "engine":
        return Engine
    if t == "scene" or t == "":
        return self
    if t == "current_scene":
        return current_scene
    if t.begins_with("autoload:"):
        return root.get_node_or_null(t.substr(9))
    if t.begins_with("node:"):
        var p = t.substr(5)
        if p.begins_with("/root/"):
            p = p.substr(6)
        return root.get_node_or_null(p)
    return null

func _resolve_eval_target():
    return _resolve_target_name(EVAL_TARGET)

func _run_eval():
    _log_line("eval_start target=" + EVAL_TARGET + " code_len=" + str(EVAL_CODE.length()))
    var base = _resolve_eval_target()
    if base == null:
        _log_line("eval_target_null")
        return
    var expr = Expression.new()
    var pe = expr.parse(EVAL_CODE)
    if pe != OK:
        _log_line("eval_parse_error=" + expr.get_error_text())
        return
    var rv = expr.execute([], base)
    _log_line("eval_result=" + str(rv))
    _log_line("eval_execute_error=" + expr.get_error_text())
    _log_line("eval_time_scale=" + str(Engine.time_scale))

func _build_cheat_panel():
    if not CHEAT_PANEL:
        return
    for i in range(_cheat_rules.size()):
        _cheat_key_down.append(false)
    _cheat_layer = CanvasLayer.new()
    _cheat_layer.layer = 260
    var bg = ColorRect.new()
    bg.color = Color(0.03, 0.03, 0.08, 0.94)
    bg.position = Vector2(10, 40)
    bg.size = Vector2(220, 136 + _cheat_rules.size() * 40 + (34 if _cheat_rules.size() > 0 else 0))
    _cheat_layer.add_child(bg)
    var title = Label.new()
    title.text = "GTBox 工具 (F8)"
    title.add_theme_font_override("font", _ensure_font())
    title.add_theme_font_size_override("font_size", 16)
    title.add_theme_color_override("font_color", Color(1, 1, 0, 1))
    title.position = Vector2(18, 46)
    title.size = Vector2(204, 28)
    _cheat_layer.add_child(title)
    _cheat_btn = Button.new()
    _cheat_btn.text = "时间速度 ×1"
    _cheat_btn.add_theme_font_override("font", _ensure_font())
    _cheat_btn.add_theme_font_size_override("font_size", 16)
    _cheat_btn.position = Vector2(18, 78)
    _cheat_btn.size = Vector2(204, 36)
    _cheat_btn.pressed.connect(_on_cheat_speed)
    _cheat_layer.add_child(_cheat_btn)
    _cheat_pause_btn = Button.new()
    _cheat_pause_btn.text = "暂停游戏"
    _cheat_pause_btn.add_theme_font_override("font", _ensure_font())
    _cheat_pause_btn.add_theme_font_size_override("font_size", 16)
    _cheat_pause_btn.position = Vector2(18, 116)
    _cheat_pause_btn.size = Vector2(204, 34)
    _cheat_pause_btn.pressed.connect(_on_cheat_pause)
    _cheat_layer.add_child(_cheat_pause_btn)
    for i in range(_cheat_rules.size()):
        var rule = _cheat_rules[i]
        var rb = Button.new()
        rb.text = str(rule.get("label", "规则" + str(i + 1)))
        rb.add_theme_font_override("font", _ensure_font())
        rb.add_theme_font_size_override("font_size", 16)
        rb.position = Vector2(18, 154 + i * 40)
        rb.size = Vector2(204, 34)
        rb.pressed.connect(_on_cheat_rule.bind(i))
        _cheat_layer.add_child(rb)
    if _cheat_rules.size() > 0:
        _cheat_status = Label.new()
        _cheat_status.text = "结果: 就绪"
        _cheat_status.add_theme_font_override("font", _ensure_font())
        _cheat_status.add_theme_font_size_override("font_size", 14)
        _cheat_status.add_theme_color_override("font_color", Color(0.7, 1, 0.7, 1))
        _cheat_status.position = Vector2(18, 154 + _cheat_rules.size() * 40)
        _cheat_status.size = Vector2(204, 28)
        _cheat_layer.add_child(_cheat_status)
    _cheat_layer.visible = false
    root.add_child.call_deferred(_cheat_layer)
    _log_line("cheat_panel_built speeds=5 buttons=2 rules=" + str(_cheat_rules.size()) + " initial_scale=" + str(Engine.time_scale))

func _on_cheat_speed():
    _cheat_idx = (_cheat_idx + 1) % _cheat_speeds.size()
    var speed = float(_cheat_speeds[_cheat_idx])
    _cheat_btn.text = "时间速度 ×" + str(speed)
    if _cheat_paused:
        _cheat_saved_scale = speed
        _log_line("cheat_speed_pending=" + str(speed))
    else:
        Engine.time_scale = speed
        _log_line("cheat_time_scale=" + str(Engine.time_scale))

func _on_cheat_pause():
    if not _cheat_paused:
        _cheat_saved_scale = Engine.time_scale
        _cheat_paused = true
        Engine.time_scale = 0.0
        _cheat_pause_btn.text = "继续游戏"
        _log_line("cheat_paused=true saved_scale=" + str(_cheat_saved_scale) + " time_scale=" + str(Engine.time_scale))
    else:
        _cheat_paused = false
        Engine.time_scale = _cheat_saved_scale
        _cheat_pause_btn.text = "暂停游戏"
        _log_line("cheat_paused=false time_scale=" + str(Engine.time_scale))

func _on_cheat_rule(index):
    if index < 0 or index >= _cheat_rules.size():
        return
    var rule = _cheat_rules[index]
    var label = str(rule.get("label", ""))
    var target = str(rule.get("target", "scene"))
    var code = str(rule.get("expr", ""))
    _log_line("cheat_rule_start label=" + label + " target=" + target)
    var base = _resolve_target_name(target)
    if base == null:
        _log_line("cheat_rule_target_null=" + target)
        if _cheat_status != null:
            _cheat_status.text = "错误: 目标为空"
        return
    var expr = Expression.new()
    var pe = expr.parse(code)
    if pe != OK:
        _log_line("cheat_rule_parse_error=" + expr.get_error_text())
        if _cheat_status != null:
            _cheat_status.text = "错误: 解析失败"
        return
    var rv = expr.execute([], base)
    if _cheat_status != null:
        _cheat_status.text = "结果: " + str(rv)
    _log_line("cheat_rule_result=" + str(rv))
    _log_line("cheat_rule_error=" + expr.get_error_text())
    _log_line("cheat_rule_time_scale=" + str(Engine.time_scale))

func _key_code(k):
    match k:
        "F1": return KEY_F1
        "F2": return KEY_F2
        "F3": return KEY_F3
        "F4": return KEY_F4
        "F5": return KEY_F5
        "F6": return KEY_F6
        "F7": return KEY_F7
        "F8": return KEY_F8
        "F9": return KEY_F9
        "F10": return KEY_F10
        "F11": return KEY_F11
        "F12": return KEY_F12
    return -1

func _initialize():
    _log = FileAccess.open("user://gtbox_runtime.log", FileAccess.WRITE)
    _start_ms = Time.get_ticks_msec()
    _log_line("initialize")
    if BOOT_MARKER_PATH != "":
        var mf = FileAccess.open(BOOT_MARKER_PATH, FileAccess.WRITE)
        if mf != null:
            mf.store_string("booted")
            mf.close()
    if THEME_FONT:
        _apply_theme_font()
    __OVERLAY_CALL__
    _build_cheat_panel()

func _process(_delta):
    _frames += 1
    if not _scene_loaded and _frames >= 2:
        _scene_loaded = true
        var main_scene = "__MAIN_SCENE_OVERRIDE__"
        if main_scene == "":
            main_scene = str(ProjectSettings.get_setting("application/run/main_scene"))
        if main_scene != "":
            var e = change_scene_to_file(main_scene)
            _log_line("change_scene_to_file " + main_scene + " => " + str(e))
        else:
            _log_line("main_scene_empty")
    if (TEXT_MAP.size() > 0 or LABEL_DUMP_PATH != "" or FALLBACK_ALL) and Time.get_ticks_msec() - _text_scan_ms >= 300:
        _text_scan_ms = Time.get_ticks_msec()
        _apply_text_map()
    if EVAL_CODE != "" and not _eval_done and Time.get_ticks_msec() - _start_ms >= 2000:
        var target_ready = EVAL_TARGET == "engine" or EVAL_TARGET == "scene" or EVAL_TARGET.begins_with("autoload:")
        if target_ready or current_scene != null or Time.get_ticks_msec() - _start_ms >= 8000:
            _eval_done = true
            _run_eval()
    if CHEAT_PANEL:
        var f8 = Input.is_key_pressed(KEY_F8)
        if f8 and not _f8_down:
            _f8_down = true
            _cheat_open = not _cheat_open
            _cheat_layer.visible = _cheat_open
            _log_line("cheat_panel_visible=" + str(_cheat_open))
        elif not f8:
            _f8_down = false
        for i in range(_cheat_rules.size()):
            var kn = str(_cheat_rules[i].get("key", ""))
            if kn == "":
                continue
            var kc = _key_code(kn)
            if kc < 0:
                continue
            var pressed = Input.is_key_pressed(kc)
            if pressed and not _cheat_key_down[i]:
                _cheat_key_down[i] = true
                _log_line("cheat_rule_hotkey=" + kn + " label=" + str(_cheat_rules[i].get("label", "")))
                _on_cheat_rule(i)
            elif not pressed and _cheat_key_down[i]:
                _cheat_key_down[i] = false
    if not _reported and _frames >= 90:
        _reported = true
        _log_line("frames=" + str(_frames) + " current_scene=" + str(current_scene))
    return false
""";
        var mapText = new StringBuilder();
        if (textMap is { Count: > 0 })
        {
            mapText.Append("const TEXT_MAP = {\n");
            foreach (var kv in textMap.OrderBy(k => k.Key, StringComparer.Ordinal))
                mapText.Append("    \"").Append(EscapeGd(kv.Key)).Append("\": \"").Append(EscapeGd(kv.Value)).Append("\",\n");
            mapText.Append("}");
        }
        else mapText.Append("const TEXT_MAP = {}");
        var valuesText = new StringBuilder();
        if (textMap is { Count: > 0 })
        {
            valuesText.Append("const TEXT_MAP_VALUES = {\n");
            foreach (var val in textMap.Values.Distinct(StringComparer.Ordinal).OrderBy(v => v, StringComparer.Ordinal))
                valuesText.Append("    \"").Append(EscapeGd(val)).Append("\": true,\n");
            valuesText.Append("}");
        }
        else valuesText.Append("const TEXT_MAP_VALUES = {}");
        var rulesText = new StringBuilder("[");
        if (cheatRules is { Count: > 0 })
        {
            for (var i = 0; i < cheatRules.Count; i++)
            {
                if (i > 0) rulesText.Append(", ");
                var rule = cheatRules[i];
                rulesText.Append("{\"label\": \"").Append(EscapeGd(rule.Label))
                    .Append("\", \"target\": \"").Append(EscapeGd(rule.Target))
                    .Append("\", \"expr\": \"").Append(EscapeGd(rule.Expr)).Append("\"");
                if (!string.IsNullOrEmpty(rule.Key))
                    rulesText.Append(", \"key\": \"").Append(EscapeGd(rule.Key)).Append("\"");
                rulesText.Append("}");
            }
        }
        rulesText.Append("]");
        var sourceScript = autoloadMode ? ToAutoloadScript(template) : template;
        return sourceScript
            .Replace("__TEXT_MAP__", mapText.ToString())
            .Replace("__TEXT_MAP_VALUES__", valuesText.ToString())
            .Replace("__CHEAT_RULES__", rulesText.ToString())
            .Replace("__LABEL_DUMP_PATH__", EscapeGd((labelDumpPath ?? "").Replace('\\', '/')))
            .Replace("__EVAL_TARGET__", EscapeGd(evalTarget ?? "scene"))
            .Replace("__EVAL_CODE__", EscapeGd(evalCode ?? ""))
            .Replace("__CHEAT_PANEL__", cheatPanel ? "true" : "false")
            .Replace("__FALLBACK_ALL__", fallbackAll ? "true" : "false")
            .Replace("__THEME_FONT__", themeFont ? "true" : "false")
            .Replace("__BOOT_MARKER_PATH__", EscapeGd((markerPath ?? "").Replace('\\', '/')))
            .Replace("__OVERLAY_TEXT__", EscapeGd(overlayText))
            .Replace("__MAIN_SCENE_OVERRIDE__", EscapeGd(mainSceneOverride ?? ""))
            .Replace("__OVERLAY_CALL__", overlay ? "_add_overlay()" : "pass");
    }

    public static (bool ok, string message) Generate(GameEntry game, string overlayText, bool overlay = true, string? mainSceneOverride = null,
        IReadOnlyDictionary<string, string>? textMap = null, string? labelDumpPath = null,
        string? evalCode = null, string? evalTarget = null, bool cheatPanel = false,
        IReadOnlyList<GodotCheatRule>? cheatRules = null, bool autoloadMode = false, bool fallbackAll = false,
        bool themeFont = false)
    {
        try
        {
            var path = ScriptPath(game);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var marker = autoloadMode ? MarkerPath(game).Replace('\\', '/') : null;
            File.WriteAllText(path, BuildBootScript(overlayText, overlay, mainSceneOverride, textMap, labelDumpPath, evalCode, evalTarget, cheatPanel, cheatRules, autoloadMode, marker, fallbackAll, themeFont), new UTF8Encoding(false));
            return (true, (autoloadMode ? "已生成 Godot 4.6.x/4.7.x autoload 脚本（Node；不写游戏目录/PCK/EXE）：" : "已生成外部启动脚本（不写游戏目录、不改 PCK/EXE）：") + path);
        }
        catch (Exception ex) { return (false, "生成外部脚本失败：" + ex.Message); }
    }

    public static (bool ok, string message) Launch(GameEntry game)
    {
        var path = ScriptPath(game);
        if (!File.Exists(path)) return (false, "还没生成外部脚本，先 --generate。");
        try
        {
            // 必须 bInheritHandles=false：Process.Start 即使重定向也会继承调用方 stdout 管道写端，
            // 导致捕获 CLI 输出的脚本/API 一直等 EOF；UseShellExecute=true 又会触发带 MOTW exe 的
            // Windows 安全警告。所以用 CreateProcessW 不继承句柄启动 GUI 游戏。
            var cmd = new StringBuilder($"\"{game.ExePath}\" --script \"{path}\"");
            var si = new STARTUPINFOW { cb = Marshal.SizeOf<STARTUPINFOW>() };
            var created = CreateProcessW(game.ExePath, cmd, IntPtr.Zero, IntPtr.Zero, false,
                CreateNewProcessGroup, IntPtr.Zero, game.RootDir, ref si, out var pi);
            if (!created)
            {
                var err = Marshal.GetLastWin32Error();
                return (false, $"启动失败：CreateProcessW Win32={err}（{new Win32Exception(err).Message}）");
            }
            try
            {
                return (true, $"已用外部 --script 启动 Godot 游戏（不改 PCK/EXE）：{game.ExePath}，PID={pi.dwProcessId}" +
                          $"；脚本日志在游戏 user:// 目录的 {LogFileName}（autoload 正常，脚本加载主场景并叠加 fallback 标签）");
            }
            finally
            {
                if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
                if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            }
        }
        catch (Exception ex) { return (false, "启动失败：" + ex.Message); }
    }

    public static string OverridePath(GameEntry game) => Path.Combine(game.RootDir, "override.cfg");
    public static string MarkerPath(GameEntry game) => Path.Combine(AppPaths.DataDir, DirName, game.Id, "boot.marker");
    public static string BuildOverrideCfg(string scriptPath) => "[autoload]\nGTBoxBoot=\"*" + scriptPath.Replace('\\', '/') + "\"\n";

    /// <summary>仅识别 GTBox 自己生成的 override.cfg：两行 `[autoload]` + `GTBoxBoot="*非空路径"`（忽略 CRLF/行尾空白）；其它任何 override.cfg 都拒绝覆盖。</summary>
    public static bool IsOwnOverrideCfg(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n');
        if (lines.Length != 2) return false;
        if (lines[0].Trim() != "[autoload]") return false;
        var line = lines[1].Trim();
        const string prefix = "GTBoxBoot=\"*";
        if (!line.StartsWith(prefix, StringComparison.Ordinal) || !line.EndsWith("\"", StringComparison.Ordinal)) return false;
        if (line.Length <= prefix.Length + 1) return false;
        var inner = line.Substring(prefix.Length, line.Length - prefix.Length - 1);
        return inner.Length > 0 && !inner.Contains('"') && !inner.Contains('\r') && !inner.Contains('\n');
    }

    /// <summary>Godot 4.6.x/4.7.x：临时写游戏目录 override.cfg [autoload] 指向绝对脚本；等脚本写 marker 后立即删除 override.cfg；原目录若已有 override.cfg 则拒绝覆盖。</summary>
    public static (bool ok, string message) LaunchAutoload(GameEntry game)
    {
        var scriptPath = ScriptPath(game);
        if (!File.Exists(scriptPath)) return (false, "还没生成外部脚本，先 --generate。");
        if (scriptPath.Contains('"') || scriptPath.Contains('\n') || scriptPath.Contains('\r'))
            return (false, "脚本路径包含引号/换行，无法安全写入 override.cfg：" + scriptPath);
        var overridePath = OverridePath(game);
        var markerPath = MarkerPath(game);
        var staleOwn = false;
        if (File.Exists(overridePath))
        {
            string existing;
            try { existing = File.ReadAllText(overridePath, Encoding.UTF8); }
            catch (Exception ex) { return (false, "读取已有 override.cfg 失败，未覆盖：" + ex.Message); }
            if (!IsOwnOverrideCfg(existing))
                return (false, "游戏目录已有非 GTBox 的 override.cfg，为避免覆盖未写入；请先备份/移除后重试：" + overridePath);
            try { File.Delete(overridePath); staleOwn = true; }
            catch (Exception ex) { return (false, "清理遗留 GTBox override.cfg 失败：" + ex.Message); }
        }
        var wrote = false;
        try
        {
            try { if (File.Exists(markerPath)) File.Delete(markerPath); } catch { }
            wrote = true;
            File.WriteAllText(overridePath, BuildOverrideCfg(scriptPath), new UTF8Encoding(false));
            var cmd = new StringBuilder($"\"{game.ExePath}\"");
            var si = new STARTUPINFOW { cb = Marshal.SizeOf<STARTUPINFOW>() };
            var created = CreateProcessW(game.ExePath, cmd, IntPtr.Zero, IntPtr.Zero, false,
                CreateNewProcessGroup, IntPtr.Zero, game.RootDir, ref si, out var pi);
            if (!created)
            {
                var err = Marshal.GetLastWin32Error();
                return (false, $"启动失败：CreateProcessW Win32={err}（{new Win32Exception(err).Message}）");
            }
            var pid = pi.dwProcessId;
            if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
            if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            var sw = Stopwatch.StartNew();
            var booted = false;
            while (sw.ElapsedMilliseconds < 60000)
            {
                if (File.Exists(markerPath)) { booted = true; break; }
                var exited = false;
                try { var proc = Process.GetProcessById(pid); if (proc.HasExited) exited = true; }
                catch { exited = true; }
                if (exited) break;
                Thread.Sleep(150);
            }
            try { File.Delete(overridePath); } catch { }
            wrote = false;
            if (!booted)
                return (false, $"已启动游戏（PID={pi.dwProcessId}），但 60 秒内未见脚本启动 marker；临时 override.cfg 已删除（脚本可能未加载，游戏可能仍在运行，请检查日志/目录）。");
            return (true, $"已用外部 override.cfg [autoload] 启动 Godot 4.6.x/4.7.x 游戏（不改 PCK/EXE）：{game.ExePath}，PID={pi.dwProcessId}；脚本绝对路径已生效（marker 已出现），临时 override.cfg 已删除" +
                  (staleOwn ? "（检测到并替换了遗留的 GTBox override.cfg）" : "") + $"；日志在游戏 user:// 目录的 {LogFileName}");
        }
        catch (Exception ex) { return (false, "启动失败：" + ex.Message); }
        finally
        {
            if (wrote) { try { File.Delete(overridePath); } catch { } }
        }
    }

    /// <summary>把 SceneTree 版模板转换为 Godot 4.6.x/4.7.x autoload Node 版：extends Node；_ready 取 get_tree().root；current_scene 每帧取 get_tree().current_scene；不手动加载主场景（游戏自行加载）。</summary>
    private static string ToAutoloadScript(string script)
    {
        script = script.Replace("extends SceneTree\n", "extends Node\nvar _root: Window\nvar current_scene: Node = null\n");
        script = script.Replace("root.add_child", "_root.add_child")
            .Replace("root.get_node_or_null", "_root.get_node_or_null")
            .Replace("root.get_child_count", "_root.get_child_count");
        script = script.Replace(
            "func _initialize():\n    _log = FileAccess.open(\"user://gtbox_runtime.log\", FileAccess.WRITE)\n",
            "func _ready():\n    _root = get_tree().root\n    _log = FileAccess.open(\"user://gtbox_runtime.log\", FileAccess.WRITE)\n");
        var loadBlock = "    if not _scene_loaded and _frames >= 2:\n        _scene_loaded = true\n        var main_scene = \"__MAIN_SCENE_OVERRIDE__\"\n        if main_scene == \"\":\n            main_scene = str(ProjectSettings.get_setting(\"application/run/main_scene\"))\n        if main_scene != \"\":\n            var e = change_scene_to_file(main_scene)\n            _log_line(\"change_scene_to_file \" + main_scene + \" => \" + str(e))\n        else:\n            _log_line(\"main_scene_empty\")\n";
        script = script.Replace(loadBlock, "    current_scene = get_tree().current_scene\n");
        var lines = script.Replace("\r\n", "\n").Split('\n').ToList();
        lines.Remove("    return false");
        script = string.Join("\n", lines);
        script = script.Replace("    if t == \"scene\" or t == \"\":\n        return self", "    if t == \"scene\" or t == \"\":\n        return get_tree()");
        return script;
    }

    private const uint CreateNewProcessGroup = 0x00000200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? lpApplicationName, StringBuilder lpCommandLine,
        IntPtr lpProcessAttributes, IntPtr lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags,
        IntPtr lpEnvironment, string? lpCurrentDirectory, ref STARTUPINFOW lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private static string EscapeGd(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }
}

/// <summary>G3.5 自定义 F8 面板规则：按钮 label，点击或按可选热键(F1..F12)时对 target 执行 GDScript Expression expr（单机离线自有游戏）。</summary>
public sealed record GodotCheatRule(string Label, string Target, string Expr, string? Key = null);
