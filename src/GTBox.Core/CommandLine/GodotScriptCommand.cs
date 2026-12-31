using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>G2.3/G7 Godot 4 外部脚本启动桥 CLI：生成/检查/启动（不写游戏目录、不改 PCK/EXE）。</summary>
public static class GodotScriptCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path) || path == "true")
        {
            PrintUsage();
            return 1;
        }
        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 1; }
            path = exes[0];
        }
        if (!File.Exists(path)) { Console.WriteLine("找不到文件：" + path); return 1; }
        var det = EngineDetector.Detect(path);
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(path),
            ExePath = det.ExePath,
            RootDir = det.RootDir,
            EngineId = o.TryGetValue("engine", out var eng) ? eng : det.EngineId,
            EngineName = EngineCatalog.Get(o.TryGetValue("engine", out var eng2) ? eng2 : det.EngineId).Name,
            Title = det.Title
        };
        if (!string.Equals(game.EngineId, "godot", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"这个游戏是 {game.EngineName}（{game.EngineId}），godotscript 只适用于 Godot。");
            return 1;
        }
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
        {
            Console.WriteLine("找不到 Godot 主程序 exe：" + game.ExePath);
            return 1;
        }
        var (ver, major, minor) = DetectGodotVersion(game);
        var force = o.ContainsKey("force");
        var supported = GodotScriptBridge.IsSupportedVersion(major, minor);
        var launchMode = GodotScriptBridge.GetLaunchMode(major, minor, force);
        var autoloadMode = launchMode == "autoload";
        var supportText = supported
            ? (GodotScriptBridge.IsAutoloadSupported(major, minor)
                ? "已实测支持（4.6.x/4.7.x：外部 override.cfg [autoload] 指向脚本绝对路径；4.6.3 验证，4.7.0/4.7.2 autoload 探针验证）"
                : "已实测支持（4.4.x：外部 --script；4.4.1 验证）")
            : "未支持/未验证（默认拒绝；--force 仅按 --script 尝试）";
        var overlay = !o.ContainsKey("no-overlay");
        var overlayText = o.TryGetValue("overlay-text", out var ot) && !string.IsNullOrWhiteSpace(ot) && ot != "true"
            ? ot : GodotScriptBridge.DefaultOverlayText;
        string? mainScene = o.TryGetValue("main-scene", out var ms) && !string.IsNullOrWhiteSpace(ms) && ms != "true" ? ms : null;
        var scriptPath = GodotScriptBridge.ScriptPath(game);

        if (o.ContainsKey("check"))
        {
            Console.WriteLine($"Godot 版本：{ver}；支持状态：{supportText}；游戏：{game.Title}");
            Console.WriteLine($"外部脚本位置：{scriptPath}（{(File.Exists(scriptPath) ? "已存在" : "未生成")}）");
            if (autoloadMode || GodotScriptBridge.IsAutoloadSupported(major, minor))
                Console.WriteLine("启动方式（4.6.x/4.7.x）：临时在游戏目录写 override.cfg `[autoload] GTBoxBoot=\"*<脚本绝对路径>\"`，正常启动 exe；脚本 _ready 写 marker 后 CLI 立即删除 override.cfg；原目录已有 override.cfg 时拒绝覆盖；不改 PCK/EXE。");
            else
                Console.WriteLine("启动方式（4.4.x）：\"<游戏exe>\" --script \"<外部.gd>\"；不改 PCK/EXE、不写游戏目录。");
            Console.WriteLine("运行时：Godot 先加载游戏 autoload；脚本加载/接管主场景（4.4: change_scene_to_file；4.6/4.7: 游戏自行加载，脚本每帧取 current_scene），并在最上层 CanvasLayer 叠加中文/ExtB/emoji fallback 标签。");
            Console.WriteLine("日志：游戏 user://gtbox_runtime.log（Windows 通常为 %APPDATA%\\Godot\\app_userdata\\<游戏名>\\gtbox_runtime.log）。");
            if (!o.ContainsKey("generate") && !o.ContainsKey("launch")) return 0;
        }
        if (!o.ContainsKey("generate") && !o.ContainsKey("launch"))
        {
            PrintUsage();
            return 1;
        }
        if (GodotScriptBridge.ShouldRefuseVersion(major, minor, force))
        {
            Console.WriteLine($"godotscript 仅支持已实测 Godot 4.4.x（--script）与 4.6.x/4.7.x（override.cfg autoload；4.6.3、4.7.0/4.7.2 验证）（检测到：{ver}）；其它版本默认拒绝。确需尝试可加 --force（仅按 --script 尝试，不保证生效）。");
            return 1;
        }
        if (!supported) Console.WriteLine($"警告：Godot {ver} 未验证；--force 按 --script 尝试（不保证生效）。");
        if (autoloadMode && mainScene is not null) { Console.WriteLine("提示：4.6.x/4.7.x autoload 模式由游戏自身加载主场景，--main-scene 不适用（忽略）。"); mainScene = null; }
        IReadOnlyDictionary<string, string>? textMap = null;
        if (o.TryGetValue("text-map", out var mapPath) && !string.IsNullOrWhiteSpace(mapPath) && mapPath != "true")
        {
            if (!File.Exists(mapPath)) { Console.WriteLine("找不到文本映射文件：" + mapPath); return 1; }
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(mapPath, Encoding.UTF8));
                if (doc.RootElement.ValueKind != JsonValueKind.Object) { Console.WriteLine("--text-map 需要 JSON 对象：{\"原文\":\"译文\"}"); return 1; }
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.String) continue;
                    var key = prop.Name; var val = prop.Value.GetString() ?? "";
                    if (key.Length == 0 || val.Length == 0) continue;
                    map[key] = val;
                }
                if (map.Count == 0) { Console.WriteLine("--text-map 里没有可用的字符串映射（需非空原文/译文）。"); return 1; }
                textMap = map;
            }
            catch (Exception ex) { Console.WriteLine("读取 --text-map JSON 失败：" + ex.Message); return 1; }
        }
        string? labelDumpPath = null;
        if (o.TryGetValue("dump-labels", out var dumpArg) && !string.IsNullOrWhiteSpace(dumpArg) && dumpArg != "true")
        {
            try
            {
                labelDumpPath = Path.GetFullPath(dumpArg);
                var dumpDir = Path.GetDirectoryName(labelDumpPath);
                if (!string.IsNullOrWhiteSpace(dumpDir)) Directory.CreateDirectory(dumpDir);
            }
            catch (Exception ex) { Console.WriteLine("解析 --dump-labels 路径失败：" + ex.Message); return 1; }
        }
        string? evalCode = null;
        var evalTarget = "scene";
        if (o.TryGetValue("eval-gd", out var evalArg) && !string.IsNullOrWhiteSpace(evalArg) && evalArg != "true")
        {
            evalCode = evalArg;
            if (o.TryGetValue("eval-target", out var et) && !string.IsNullOrWhiteSpace(et) && et != "true") evalTarget = et;
        }
        else if (o.ContainsKey("eval-gd"))
        {
            Console.WriteLine("--eval-gd 需要表达式，例如 --eval-target engine --eval-gd \"set('time_scale', 2.0)\"");
            return 1;
        }
        List<GodotCheatRule>? cheatRules = null;
        if (o.TryGetValue("cheat-rules", out var rulesPath) && !string.IsNullOrWhiteSpace(rulesPath) && rulesPath != "true")
        {
            if (!File.Exists(rulesPath)) { Console.WriteLine("找不到规则文件：" + rulesPath); return 1; }
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(rulesPath, Encoding.UTF8));
                if (doc.RootElement.ValueKind != JsonValueKind.Array) { Console.WriteLine("--cheat-rules 需要 JSON 数组：[{\"label\":\"...\",\"target\":\"engine\",\"expr\":\"...\"}]"); return 1; }
                var list = new List<GodotCheatRule>();
                var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object) { Console.WriteLine("--cheat-rules 每项需为对象"); return 1; }
                    var label = el.TryGetProperty("label", out var lp) && lp.ValueKind == JsonValueKind.String ? (lp.GetString() ?? "") : "";
                    var expr = el.TryGetProperty("expr", out var ep) && ep.ValueKind == JsonValueKind.String ? (ep.GetString() ?? "") : "";
                    var target = el.TryGetProperty("target", out var tp) && tp.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(tp.GetString()) ? tp.GetString()! : "scene";
                    if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(expr)) { Console.WriteLine("--cheat-rules 每条需要非空 label 与 expr"); return 1; }
                    if (label.Length > 32) { Console.WriteLine("--cheat-rules label 最长 32 字符：" + label); return 1; }
                    if (list.Count >= 8) { Console.WriteLine("--cheat-rules 最多 8 条（面板高度限制）"); return 1; }
                    var key = el.TryGetProperty("key", out var kp) && kp.ValueKind == JsonValueKind.String ? (kp.GetString() ?? "").Trim().ToUpperInvariant() : "";
                    if (key.Length > 0 && !GodotScriptBridge.IsAllowedRuleKey(key)) { Console.WriteLine("--cheat-rules key 只支持 F1..F7/F9..F12（F8 保留为面板开关）：" + key); return 1; }
                    if (key.Length > 0 && !usedKeys.Add(key)) Console.WriteLine("提示：热键 " + key + " 在多个规则中重复，按下会同时触发这些规则。");
                    list.Add(new GodotCheatRule(label.Trim(), target.Trim(), expr, key.Length > 0 ? key : null));
                }
                if (list.Count == 0) { Console.WriteLine("--cheat-rules 里没有规则"); return 1; }
                cheatRules = list;
            }
            catch (Exception ex) { Console.WriteLine("读取 --cheat-rules JSON 失败：" + ex.Message); return 1; }
        }
        var cheatPanel = o.ContainsKey("cheat-panel") || cheatRules is not null;
        var fallbackAll = o.ContainsKey("fallback-all");
        var themeFont = o.ContainsKey("theme-font");
        var (ok, msg) = GodotScriptBridge.Generate(game, overlayText, overlay, mainScene, textMap, labelDumpPath, evalCode, evalTarget, cheatPanel, cheatRules, autoloadMode, fallbackAll, themeFont);
        Console.WriteLine(msg);
        if (textMap is not null) Console.WriteLine($"文本映射：{textMap.Count} 条（运行时仅精确替换 Label/Button/LinkButton/CheckBox/CheckButton/OptionButton/RichTextLabel/LineEdit/TextEdit/CodeEdit 的 text，并给替换节点注入 fallback 字体；输入控件编辑态跳过，已映射节点不重复/不链式替换）");
        if (labelDumpPath is not null) Console.WriteLine($"标签采集：运行时把见到的文本去重写为 JSON 模板（\"原文\":\"原文\"）→ {labelDumpPath}（可直接翻译 value 后作为 --text-map；LineEdit secret=true/编辑态输入控件不采集，输入控件文本>512字符不采集）");
        if (evalCode is not null) Console.WriteLine($"运行时代码：启动约2秒后用 Expression 执行一次；current_scene/node: 目标等待主场景加载（最多至8秒）。（单机离线自有游戏；作弊/修改风险自担）target={evalTarget}，结果写日志 eval_parse/eval_result/eval_execute_error/eval_time_scale");
        if (cheatPanel) Console.WriteLine("F8工具面板：已启用（F8 显示/隐藏；时间速度按钮循环 Engine.time_scale ×1→×2→×4→×8→×0.5；暂停游戏/继续游戏按钮 time_scale=0 恢复保存倍率；日志 cheat_panel_visible/cheat_time_scale/cheat_paused；单机离线自有游戏）");
        if (cheatRules is not null) Console.WriteLine($"自定义规则：{cheatRules.Count} 条按钮（其中 {cheatRules.Count(r => r.Key is not null)} 条带 F1..F7/F9..F12 热键；F8保留面板开关；点击/热键对 target 执行 expr，日志 cheat_rule_hotkey/cheat_rule_start/cheat_rule_result/cheat_rule_error/cheat_rule_time_scale；仅单机离线自有游戏，作弊/修改风险自担）");
        if (autoloadMode) Console.WriteLine($"4.6.x/4.7.x 模式：{GodotScriptBridge.BuildOverrideCfg(scriptPath).Trim()}（--launch 会临时写入并在脚本 marker 出现后删除 override.cfg；原目录已有 override.cfg 时拒绝覆盖）");
        if (fallbackAll) Console.WriteLine("字体 fallback：已启用 --fallback-all（给白名单控件现有字体追加系统 CJK/ExtB/emoji fallback 链，保留原字体与文本；日志 font_fallback_patched=N；仅单机离线）");
        if (themeFont) Console.WriteLine("主题字体：已启用 --theme-font（ThemeDB.fallback_font 兜底[可能覆盖游戏原值] + 默认/项目主题 set_default_font(CJK) + RichTextLabel bold/italics/bold_italics 现有槽追加 fallback；日志 theme_font_applied dt_slots/pt_slots；会改变使用默认主题字体的控件字形/度量，不修显式控件字体；仅单机离线）");
        if (!ok) return 1;
        if (!o.ContainsKey("launch")) return 0;
        var (ok2, msg2) = autoloadMode ? GodotScriptBridge.LaunchAutoload(game) : GodotScriptBridge.Launch(game);
        Console.WriteLine(msg2);
        return ok2 ? 0 : 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("用法：godotscript --game <游戏目录或exe> (--check | --generate | --launch) [--overlay-text <文本>] [--no-overlay] [--text-map <JSON>] [--dump-labels <文件>] [--fallback-all] [--theme-font] [--eval-gd <表达式>] [--eval-target <scene|engine|current_scene|autoload:Name|node:Path>] [--cheat-panel] [--cheat-rules <JSON>] [--main-scene <res://...>] [--force]");
        Console.WriteLine("  --generate：在 GTBox 数据目录 data\\godot-script\\<游戏ID>\\gtbox_boot.gd 生成外部启动脚本（不写游戏目录）。");
        Console.WriteLine("  --launch：生成后启动；4.4.x 用 `exe --script <脚本绝对路径>`（脚本加载主场景）；4.6.x/4.7.x 临时写游戏目录 override.cfg [autoload] 并正常启动 exe（marker 后自动删除 override）；不改 PCK/EXE。");
        Console.WriteLine("  --overlay-text/--no-overlay：最上层中文/ExtB/emoji fallback 诊断标签（默认开，可自定义文本或关闭）；--main-scene 可覆盖主场景路径。");
        Console.WriteLine("  --text-map <JSON>：{\"原文\":\"译文\"} 精确替换运行时 Label/Button/RichTextLabel/LineEdit/TextEdit/CodeEdit 等文本，并只给被替换节点注入 fallback 字体；每300ms重扫（加载/换页后出现的新文本也会替换）；输入控件编辑态(has_focus)跳过；已映射节点不重复/不链式再替换，自映射忽略；RichTextLabel 保留 mono_font 并给它追加 fallback；不处理 placeholder_text/secret 掩码。");
        Console.WriteLine("  --dump-labels <文件>：运行时每300ms扫描 Label/Button/RichTextLabel/LineEdit/TextEdit/CodeEdit 等 text，去重按 key 排序后把 JSON 模板（\"原文\":\"原文\"）写为 UTF-8 JSON；可翻译后直接作 --text-map。与 --text-map 同时用时跳过映射中的译文值，只采集原文；LineEdit secret=true、正在编辑的输入控件、以及输入控件文本超过512字符时不采集（避免密码/大文本进入标签文件）。");
        Console.WriteLine("  --fallback-all：给白名单控件（Label/Button/RichTextLabel/LineEdit/TextEdit/CodeEdit 等）的现有 Font 追加 fallback（system CJK/ExtB/emoji），保留原字体与原文、不替换节点；日志 font_fallback_patched=N；用于原始文本缺字兜底（仅白名单控件，不是完整原生主题 hook）。");
        Console.WriteLine("  --theme-font：opt-in 主题级字体替换：ThemeDB.fallback_font 兜底(可能覆盖游戏原值) + 默认主题/项目主题 set_default_font(CJK) + RichTextLabel bold/italics/bold_italics 现有槽追加 fallback（日志 theme_font_applied dt_slots/pt_slots）；用于默认主题控件缺字兜底；会全局改变默认控件字形/度量，不修复显式 Latin-only 字体（请配合 --fallback-all）；可单独开关/按游戏灰度；仅单机离线。");
        Console.WriteLine("  --eval-gd <表达式> [--eval-target ...]：启动约2秒后对目标对象执行一次 GDScript Expression（默认 scene=SceneTree；engine=Engine；autoload:Game 约2秒；current_scene/node:/root/... 等主场景加载，最多至8秒）；仅单机离线自有游戏，作弊/修改风险自担；解析/执行错误只记日志不崩。");
        Console.WriteLine("  --cheat-panel：F8 开关的工具面板（时间速度按钮循环 Engine.time_scale ×1/×2/×4/×8/×0.5 + 暂停游戏/继续游戏按钮）；不参与文本映射/标签采集；仅单机离线自有游戏，作弊风险自担。");
        Console.WriteLine("  --cheat-rules <JSON>：最多8条 [{\"label\":\"按钮名\",\"target\":\"engine|scene|current_scene|autoload:Name|node:Path\",\"expr\":\"GDScript表达式\",\"key\":\"F9\"}]；key 可选仅 F1..F7/F9..F12（F8 保留为面板开关，非法即报错；重复键会提示并同时触发）；自动启用F8面板并每个规则加一个按钮，点击或按键（按下沿防连发）执行并写 cheat_rule_hotkey/cheat_rule_* 日志；仅单机离线自有游戏，作弊/修改风险自担。");
        Console.WriteLine("  默认支持：Godot 4.4.x → --script；Godot 4.6.x/4.7.x → 临时 override.cfg [autoload] 指向绝对脚本（4.6.3、4.7.0/4.7.2 实测）；其它版本默认拒绝（--force 仅按 --script 尝试）。4.6.x/4.7.x 不改 PCK/EXE，但启动期间临时写游戏目录 override.cfg，marker 出现后自动删除；已有 override.cfg 拒绝覆盖。");
        Console.WriteLine("  布尔开关按参数出现即启用（无值）；如需关闭请不要传该参数（例如 --theme-font false 仍会启用）。");
    }

    private static (string version, int major, int minor) DetectGodotVersion(GameEntry game)
    {
        static (string, int, int) FromPck(GodotPck pck) => ($"{pck.GodotMajor}.{pck.GodotMinor}.{pck.GodotPatch}", (int)pck.GodotMajor, (int)pck.GodotMinor);
        try
        {
            var pck = GodotPck.Read(game.ExePath);
            if (pck.GodotMajor > 0) return FromPck(pck);
        }
        catch { }
        try
        {
            foreach (var file in Directory.EnumerateFiles(game.RootDir, "*.pck", SearchOption.TopDirectoryOnly))
                try
                {
                    var pck = GodotPck.Read(file);
                    if (pck.GodotMajor > 0) return FromPck(pck);
                }
                catch { }
        }
        catch { }
        return ("未知", 0, 0);
    }
}
