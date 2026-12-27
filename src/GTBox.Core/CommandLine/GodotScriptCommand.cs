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
        var supportText = supported
            ? "已实测支持（4.4.1）"
            : "未支持/未验证（4.6.3 release 模板实测忽略 --script，脚本不会执行）";
        var overlay = !o.ContainsKey("no-overlay");
        var overlayText = o.TryGetValue("overlay-text", out var ot) && !string.IsNullOrWhiteSpace(ot) && ot != "true"
            ? ot : GodotScriptBridge.DefaultOverlayText;
        string? mainScene = o.TryGetValue("main-scene", out var ms) && !string.IsNullOrWhiteSpace(ms) && ms != "true" ? ms : null;
        var scriptPath = GodotScriptBridge.ScriptPath(game);

        if (o.ContainsKey("check"))
        {
            Console.WriteLine($"Godot 版本：{ver}；支持状态：{supportText}；游戏：{game.Title}");
            Console.WriteLine($"外部脚本位置：{scriptPath}（{(File.Exists(scriptPath) ? "已存在" : "未生成")}）");
            Console.WriteLine("启动方式：\"<游戏exe>\" --script \"<外部.gd>\"；不改 PCK/EXE、不写游戏目录。");
            Console.WriteLine("运行时：Godot 先加载 autoload；脚本在第2帧 change_scene_to_file 加载主场景，并在最上层 CanvasLayer 叠加中文/ExtB/emoji fallback 标签。");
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
            Console.WriteLine($"godotscript 仅在 Godot 4.4.x 实测通过（检测到：{ver}）；Godot 4.6.3 release 模板实测忽略 --script（脚本不执行，只会启动原游戏），默认拒绝。确需尝试可加 --force。");
            return 1;
        }
        if (!supported) Console.WriteLine($"警告：Godot {ver} 未验证；4.6.3 实测 --script 被忽略（脚本不会运行）。--force 继续尝试。");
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
        var (ok, msg) = GodotScriptBridge.Generate(game, overlayText, overlay, mainScene, textMap, labelDumpPath, evalCode, evalTarget, cheatPanel, cheatRules);
        Console.WriteLine(msg);
        if (textMap is not null) Console.WriteLine($"文本映射：{textMap.Count} 条（运行时仅精确替换 Label/Button/LinkButton/CheckBox/CheckButton/OptionButton 的 text，并给替换节点注入 fallback 字体）");
        if (labelDumpPath is not null) Console.WriteLine($"标签采集：运行时把见到的文本去重写为 JSON 模板（\"原文\":\"原文\"）→ {labelDumpPath}（可直接翻译 value 后作为 --text-map）");
        if (evalCode is not null) Console.WriteLine($"运行时代码：启动约2秒后用 Expression 执行一次；current_scene/node: 目标等待主场景加载（最多至8秒）。（单机离线自有游戏；作弊/修改风险自担）target={evalTarget}，结果写日志 eval_parse/eval_result/eval_execute_error/eval_time_scale");
        if (cheatPanel) Console.WriteLine("F8工具面板：已启用（F8 显示/隐藏；时间速度按钮循环 Engine.time_scale ×1→×2→×4→×8→×0.5；暂停游戏/继续游戏按钮 time_scale=0 恢复保存倍率；日志 cheat_panel_visible/cheat_time_scale/cheat_paused；单机离线自有游戏）");
        if (cheatRules is not null) Console.WriteLine($"自定义规则：{cheatRules.Count} 条按钮（其中 {cheatRules.Count(r => r.Key is not null)} 条带 F1..F7/F9..F12 热键；F8保留面板开关；点击/热键对 target 执行 expr，日志 cheat_rule_hotkey/cheat_rule_start/cheat_rule_result/cheat_rule_error/cheat_rule_time_scale；仅单机离线自有游戏，作弊/修改风险自担）");
        if (!ok) return 1;
        if (!o.ContainsKey("launch")) return 0;
        var (ok2, msg2) = GodotScriptBridge.Launch(game);
        Console.WriteLine(msg2);
        return ok2 ? 0 : 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("用法：godotscript --game <游戏目录或exe> (--check | --generate | --launch) [--overlay-text <文本>] [--no-overlay] [--text-map <JSON>] [--dump-labels <文件>] [--eval-gd <表达式>] [--eval-target <scene|engine|current_scene|autoload:Name|node:Path>] [--cheat-panel] [--cheat-rules <JSON>] [--main-scene <res://...>] [--force]");
        Console.WriteLine("  --generate：在 GTBox 数据目录 data\\godot-script\\<游戏ID>\\gtbox_boot.gd 生成外部启动脚本（不写游戏目录）。");
        Console.WriteLine("  --launch：生成后用 `exe --script <脚本绝对路径>` 启动；Godot 先加载 autoload，脚本手动加载 application/run/main_scene。");
        Console.WriteLine("  --overlay-text/--no-overlay：最上层中文/ExtB/emoji fallback 诊断标签（默认开，可自定义文本或关闭）；--main-scene 可覆盖主场景路径。");
        Console.WriteLine("  --text-map <JSON>：{\"原文\":\"译文\"} 精确替换运行时 Label/Button 等文本，并只给被替换节点注入 fallback 字体；每300ms重扫（加载/换页后出现的新文本也会替换）。");
        Console.WriteLine("  --dump-labels <文件>：运行时每300ms扫描 Label/Button 等 text，去重按 key 排序后把 JSON 模板（\"原文\":\"原文\"）写为 UTF-8 JSON；可翻译后直接作 --text-map。与 --text-map 同时用时跳过映射中的译文值，只采集原文。");
        Console.WriteLine("  --eval-gd <表达式> [--eval-target ...]：启动约2秒后对目标对象执行一次 GDScript Expression（默认 scene=SceneTree；engine=Engine；autoload:Game 约2秒；current_scene/node:/root/... 等主场景加载，最多至8秒）；仅单机离线自有游戏，作弊/修改风险自担；解析/执行错误只记日志不崩。");
        Console.WriteLine("  --cheat-panel：F8 开关的工具面板（时间速度按钮循环 Engine.time_scale ×1/×2/×4/×8/×0.5 + 暂停游戏/继续游戏按钮）；不参与文本映射/标签采集；仅单机离线自有游戏，作弊风险自担。");
        Console.WriteLine("  --cheat-rules <JSON>：最多8条 [{\"label\":\"按钮名\",\"target\":\"engine|scene|current_scene|autoload:Name|node:Path\",\"expr\":\"GDScript表达式\",\"key\":\"F9\"}]；key 可选仅 F1..F7/F9..F12（F8 保留为面板开关，非法即报错；重复键会提示并同时触发）；自动启用F8面板并每个规则加一个按钮，点击或按键（按下沿防连发）执行并写 cheat_rule_hotkey/cheat_rule_* 日志；仅单机离线自有游戏，作弊/修改风险自担。");
        Console.WriteLine("  仅默认支持已实测 Godot 4.4.x（4.4.1 通过）；Godot 4.6.3 release 模板实测忽略 --script、Godot 3/未知版本默认拒绝（--force 才尝试并警告）；不修改 PCK/EXE，不写游戏目录。");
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
