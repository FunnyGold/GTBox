using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// RPG Maker MV / MZ。数据是明文 JSON，可以完整地“提取 → 翻译 → 回写”。
/// 另外提供一个运行时覆盖插件，作为不动 data 的替代方案。
/// </summary>
public sealed class MvMzAdapter : IEngineAdapter, IRuntimeOverlay
{
    private static readonly string[] DbTextFields =
        { "name", "nickname", "profile", "description", "message1", "message2", "message3", "message4" };

    private static readonly string[] DatabaseFiles =
    {
        "Actors.json", "Classes.json", "Skills.json", "Items.json", "Weapons.json",
        "Armors.json", "Enemies.json", "States.json", "Troops.json", "CommonEvents.json"
    };

    public MvMzAdapter(string id)
    {
        Id = id;
    }

    public string Id { get; }
    public string DisplayName => Id == "mv" ? "RPG Maker MV" : "RPG Maker MZ";
    public bool CanExtract => true;
    public bool CanPatch => true;

    public string DataRelative => Id == "mv" ? Path.Combine("www", "data") : "data";
    public string JsRelative => Id == "mv" ? Path.Combine("www", "js") : "js";
    public string RootRelative => Id == "mv" ? "www" : "";

    private string DataDir(GameEntry g) => Path.Combine(g.RootDir, DataRelative);

    // ───────────────────────────── 提取 ─────────────────────────────

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var dataDir = DataDir(game);
        if (!Directory.Exists(dataDir))
        {
            result.Warnings.Add($"找不到数据目录：{dataDir}");
            return result;
        }

        var files = new List<string>();
        var sys = Path.Combine(dataDir, "System.json");
        if (File.Exists(sys)) files.Add(sys);
        files.AddRange(DatabaseFiles.Select(f => Path.Combine(dataDir, f)).Where(File.Exists));
        var mapInfos = Path.Combine(dataDir, "MapInfos.json");
        if (File.Exists(mapInfos)) files.Add(mapInfos);
        files.AddRange(Directory.EnumerateFiles(dataDir, "Map*.json")
            .Where(p => !Path.GetFileName(p).Equals("MapInfos.json", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase));

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var text = ReadText(file);
                var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                int before = result.Segments.Count;
                ExtractFromFile(node, rel, options, result);
                result.FilesScanned++;
                // 说"扫到 N 条"而不是"新增 N 条"：体检（audit）也会走这里，
                // "新增"会被读成"项目里新增了 N 条"，其实只是本次扫描到这么多文本。
                progress?.Report($"{rel}：扫到 {result.Segments.Count - before} 条文本");
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{rel} 解析失败：{ex.Message}");
            }
        }

        // 合并重复句：同一句在多个地图/事件里反复出现，翻一次就够。
        // 回写时 Apply 会按**原文**在所有位置展开写入（见 ExpandByText），所以不会漏。
        var seenText = new HashSet<string>(StringComparer.Ordinal);
        var keptSegs = new List<Segment>(result.Segments.Count);
        int mergedDup = 0;
        foreach (var seg in result.Segments)
        {
            var key = (seg.Original ?? "").Trim();
            if (key.Length > 0 && !seenText.Add(key)) { mergedDup++; continue; }
            keptSegs.Add(seg);
        }
        if (mergedDup > 0)
        {
            result.Segments.Clear();
            result.Segments.AddRange(keptSegs);
            result.Warnings.Add($"已合并 {mergedDup:N0} 条重复句（同一句只翻一次；回写时会按原文匹配写入所有出现位置）");
        }
        result.Summary = $"扫描 {result.FilesScanned} 个数据文件，提取 {result.Segments.Count} 条文本" +
                         $"（对白 {result.Segments.Count(s => s.Kind == "message")}，" +
                         $"选项 {result.Segments.Count(s => s.Kind == "choice")}，" +
                         $"名称/说明 {result.Segments.Count(s => s.Kind is "name" or "description")}）";
        Log.Info(result.Summary);
        return result;
    }

    private void ExtractFromFile(JsonNode? root, string rel, ExtractionOptions options, ExtractionResult result)
    {
        var fileName = Path.GetFileName(rel);
        var segments = result.Segments;

        void Add(string path, string kind, string? value)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (!TextFilter.ShouldTranslate(value, options)) return;
            segments.Add(new Segment
            {
                Id = rel + "|" + path,
                File = rel,
                Locator = path,
                Original = value,
                Kind = kind
            });
        }

        if (fileName.Equals("System.json", StringComparison.OrdinalIgnoreCase) && root is JsonObject sys)
        {
            Add("gameTitle", "name", JsonPath.AsString(sys["gameTitle"]));
            Add("currencyUnit", "name", JsonPath.AsString(sys["currencyUnit"]));
            if (options.IncludeSystemTerms && sys["terms"] is JsonObject terms)
            {
                foreach (var key in new[] { "basic", "commands", "params", "messages" })
                {
                    if (terms[key] is not JsonArray arr) continue;
                    for (int i = 0; i < arr.Count; i++) Add($"terms.{key}[{i}]", "name", JsonPath.AsString(arr[i]));
                }
            }
            foreach (var key in new[] { "armorTypes", "weaponTypes", "elements", "skillTypes" })
            {
                if (sys[key] is not JsonArray arr) continue;
                for (int i = 0; i < arr.Count; i++)
                {
                    // 默认是 [{name:"…"}]，但不少游戏/插件直接写成 ["…"]
                    if (arr[i] is JsonObject o) Add($"{key}[{i}].name", "name", JsonPath.AsString(o["name"]));
                    else Add($"{key}[{i}]", "name", JsonPath.AsString(arr[i]));
                }
            }
            if (options.IncludeMenuNames)
            {
                foreach (var key in new[] { "switches", "variables" })
                {
                    if (sys[key] is not JsonArray arr) continue;
                    for (int i = 0; i < arr.Count; i++) Add($"{key}[{i}]", "name", JsonPath.AsString(arr[i]));
                }
            }
            return;
        }

        if (fileName.Equals("MapInfos.json", StringComparison.OrdinalIgnoreCase) && root is JsonArray infos)
        {
            for (int i = 0; i < infos.Count; i++)
                if (infos[i] is JsonObject info) Add($"[{i}].name", "name", JsonPath.AsString(info["name"]));
            return;
        }

        // 数据库文件：顶层是对象数组
        if (root is JsonArray dbArray)
        {
            for (int i = 0; i < dbArray.Count; i++)
            {
                var obj = dbArray[i] as JsonObject;
                if (obj is null) continue;
                var kind = fileName.Equals("CommonEvents.json", StringComparison.OrdinalIgnoreCase) ||
                           fileName.Equals("Troops.json", StringComparison.OrdinalIgnoreCase) ? "name" : "name";
                Add($"[{i}].name", kind, JsonPath.AsString(obj["name"]));
                Add($"[{i}].nickname", "name", JsonPath.AsString(obj["nickname"]));
                Add($"[{i}].profile", "description", JsonPath.AsString(obj["profile"]));
                Add($"[{i}].description", "description", JsonPath.AsString(obj["description"]));
                for (int m = 1; m <= 4; m++) Add($"[{i}].message{m}", "description", JsonPath.AsString(obj["message" + m]));
                if (options.IncludeNotes) Add($"[{i}].note", "description", JsonPath.AsString(obj["note"]));
                WalkValue(obj, $"[{i}]", Add, options);
            }
            return;
        }

        // 地图：对象
        if (root is JsonObject map)
        {
            Add("displayName", "name", JsonPath.AsString(map["displayName"]));
            if (options.IncludeNotes) Add("note", "description", JsonPath.AsString(map["note"]));
            WalkValue(map, "", Add, options);
        }
    }

    /// <summary>递归找事件指令列表（Troops.pages[].list / Map.events[].pages[].list / CommonEvents.list）。</summary>
    private static void WalkValue(JsonNode? node, string basePath, Action<string, string, string?> add, ExtractionOptions options)
    {
        if (node is JsonArray array)
        {
            for (int i = 0; i < array.Count; i++)
                WalkValue(array[i], $"{basePath}[{i}]", add, options);
            return;
        }
        if (node is not JsonObject obj) return;
        foreach (var kv in obj)
        {
            var childPath = string.IsNullOrEmpty(basePath) ? kv.Key : basePath + "." + kv.Key;
            if (kv.Key == "list" && kv.Value is JsonArray list)
            {
                WalkCommandList(list, childPath, add, options);
                continue;
            }
            if (kv.Value is JsonObject or JsonArray) WalkValue(kv.Value, childPath, add, options);
        }
    }

    /// <summary>
    /// 按原文把译文写到该文件里所有出现位置。
    /// 提取时同一句只保留一条（合并重复），所以这里必须展开，否则其余位置仍会保留原文。
    /// </summary>
    private static int ExpandByText(JsonNode? root, Dictionary<string, string> byText, Encoding enc, PatchResult result)
    {
        if (byText.Count == 0) return 0;
        var pairs = new List<(string Locator, string Text)>();
        EnumerateStrings(root, "", (loc, txt) => pairs.Add((loc, txt)));
        int changed = 0;
        foreach (var (locator, text) in pairs)
        {
            var key = text.Trim();
            if (byText.TryGetValue(key, out var tr))
            {
                if (JsonPath.AsString(JsonPath.Resolve(root, locator)) != text) continue;   // 已被按路径写过
                if (EncodingHelper.CanEncode(enc, tr) && JsonPath.TrySet(root, locator, tr)) changed++;
                continue;
            }
            if (TryUnquoteJsString(text, out var inner) && byText.TryGetValue(inner.Trim(), out var tr2))
            {
                if (JsonPath.AsString(JsonPath.Resolve(root, locator)) != text) continue;
                if (EncodingHelper.CanEncode(enc, tr2) && JsonPath.TrySet(root, locator, QuoteJsString(tr2))) changed++;
            }
        }
        return changed;
    }

    /// <summary>枚举 JSON 里所有字符串值与其路径（路径语法与 JsonPath 一致）。</summary>
    private static void EnumerateStrings(JsonNode? node, string basePath, Action<string, string> visit)
    {
        // 数组元素也可能直接就是字符串（RPG Maker 的 parameters[0] 就是），必须先处理
        if (node is JsonValue scalar && scalar.TryGetValue<string>(out var sv) && sv.Length > 0)
        {
            visit(basePath, sv);
            return;
        }
        if (node is JsonArray arr)
        {
            for (int i = 0; i < arr.Count; i++)
                EnumerateStrings(arr[i], $"{basePath}[{i}]", visit);
            return;
        }
        if (node is not JsonObject obj) return;
        foreach (var kv in obj)
        {
            var child = string.IsNullOrEmpty(basePath) ? kv.Key : basePath + "." + kv.Key;
            EnumerateStrings(kv.Value, child, visit);
        }
    }

    /// <summary>整串就是一个 JS 双引号字符串字面量时取内文（"台词" → 台词）；形态复杂就不动。</summary>
    private static bool TryUnquoteJsString(string? expr, out string inner)
    {
        inner = "";
        if (expr is null) return false;
        var t = expr.Trim();
        if (t.Length < 2 || t[0] != '"' || t[^1] != '"') return false;
        var body = t[1..^1];
        if (body.Contains('"') || body.Contains('\\')) return false;   // 有转义/拼接，形态复杂，不碰
        inner = body;
        return inner.Length > 0;
    }

    private static string QuoteJsString(string text)
        => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static int IntOf(JsonNode? node)
    {
        try { return node?.GetValue<int>() ?? 0; } catch { return 0; }
    }

    private static void WalkCommandList(JsonArray list, string basePath, Action<string, string, string?> add, ExtractionOptions options)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is not JsonObject cmd) continue;
            int code = 0;
            try { code = cmd["code"]?.GetValue<int>() ?? 0; } catch { }
            var p = cmd["parameters"] as JsonArray;
            if (p is null) continue;
            var path = $"{basePath}[{i}].parameters";
            switch (code)
            {
                case 101: // 显示文字：MZ 的 parameters[4] 是说话人名（MV 只有 4 个参数，不会命中）
                    if (p.Count > 4 && p[4]?.GetValueKind() == JsonValueKind.String)
                        add($"{path}[4]", "name", JsonPath.AsString(p[4]));
                    break;
                case 401: // 显示文字
                    if (p.Count > 0) add($"{path}[0]", "message", JsonPath.AsString(p[0]));
                    break;
                case 405: // 滚动文字头指令：parameters[0] 是速度（数字），不是文案
                case 406: // 滚动文字行
                    if (p.Count > 0 && p[0]?.GetValueKind() == JsonValueKind.String)
                        add($"{path}[0]", "message", JsonPath.AsString(p[0]));
                    break;
                // 注释/注释续行：插件普遍用 <标签: 值> 这种注释传配置，而很多标签的值就是
                // 显示在界面上的文案（<Mini Label: 温室>）。以前整条跳过，表现为"提取不全"。
                // 只收含中日韩文字的，避免把 <Sprite Offset Y: +5> 这类纯技术标签也当成文案。
                case 108:
                case 408:
                    if (p.Count > 0 && p[0]?.GetValueKind() == JsonValueKind.String)
                    {
                        var comment = JsonPath.AsString(p[0]);
                        if (comment is not null && TextFilter.ContainsCjk(comment))
                            add($"{path}[0]", "description", comment);
                    }
                    break;
                case 102: // 显示选项
                    if (p.Count > 0 && p[0] is JsonArray choices)
                        for (int c = 0; c < choices.Count; c++)
                            add($"{path}[0][{c}]", "choice", JsonPath.AsString(choices[c]));
                    break;
                case 402: // 选项分支文本
                    if (p.Count > 0) add($"{path}[0]", "choice", JsonPath.AsString(p[0]));
                    break;
                case 320: // 更改名字
                    if (p.Count > 1) add($"{path}[1]", "name", JsonPath.AsString(p[1]));
                    break;
                // 控制变量：operandType==4（脚本）时 parameters[4] 是一个 JS 表达式。
                // 不少日系游戏把整句台词塞进变量（$gameVariables.setValue(N, "台词")），
                // 后面靠 \V[N] 显示出来。这些是正文，不提就是"提取不全"。
                case 122:
                    if (p.Count > 4 && IntOf(p[3]) == 4)
                    {
                        var expr = JsonPath.AsString(p[4]);
                        if (expr is not null && TryUnquoteJsString(expr, out var inner))
                            add($"{path}[4]", "message", inner);
                    }
                    break;
                case 324: // 更改昵称
                    if (p.Count > 1) add($"{path}[1]", "name", JsonPath.AsString(p[1]));
                    break;
                case 325: // 更改简介
                    if (p.Count > 1) add($"{path}[1]", "description", JsonPath.AsString(p[1]));
                    break;
            }
        }
    }

    // ───────────────────────────── 回写 ─────────────────────────────

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var todo = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && !string.Equals(s.Original, s.Translated, StringComparison.Ordinal))
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (todo.Count == 0)
        {
            result.Warnings.Add("没有需要回写的译文");
            return result;
        }

        var fileList = todo.Select(g => g.Key).ToList();
        if (!options.PreviewOnly && options.CreateBackup)
        {
            var backup = new BackupService().Create(game, fileList, "patch", "翻译回写前备份");
            result.BackupId = backup.Id;
        }

        // 全局"原文 → 译文"表：提取时同一句只保留一条（合并重复），回写必须按原文把所有出现位置补齐
        var byText = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var seg in project.Segments)
        {
            if (seg.Excluded || !seg.HasTranslation) continue;
            if (string.Equals(seg.Original, seg.Translated, StringComparison.Ordinal)) continue;
            var k = (seg.Original ?? "").Trim();
            if (k.Length > 0) byText[k] = seg.Translated;
        }

        foreach (var group in todo)
        {
            if (!options.Allows(group.Key)) continue;
            ct.ThrowIfCancellationRequested();
            var path = BackupService.SafeCombine(game.RootDir, group.Key);
            if (path is null) { result.Warnings.Add("路径不在游戏目录内，已跳过：" + group.Key); continue; }
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            try
            {
                if (!options.PreviewOnly && options.ClearReadOnly) ClearReadOnly(path);
                var (raw, enc) = EncodingHelper.ReadText(path);
                var root = JsonNode.Parse(raw, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                int changed = 0;
                foreach (var seg in group)
                {
                    var cur = JsonPath.AsString(JsonPath.Resolve(root, seg.Locator));
                    // 变量里的台词：原值带 JS 引号（"台词"），提取时只留了内文，回写要重新加引号。
                    // 必须在下面的"原文不匹配"判断之前处理，否则带引号的值永远对不上。
                    var isQuotedLiteral = TryUnquoteJsString(cur, out var innerText) && innerText == seg.Original;
                    if (!isQuotedLiteral && cur != seg.Original)
                    {
                        // 原文已经变了（游戏更新或已被改过），跳过以免破坏
                        result.Warnings.Add($"{seg.File} 的 {seg.Locator} 原文不匹配，已跳过");
                        continue;
                    }
                    if (!EncodingHelper.CanEncode(enc, seg.Translated))
                    {
                        result.Warnings.Add($"{seg.File} 的 {seg.Locator} 译文里有 {enc.WebName} 表示不了的字，已跳过");
                        continue;
                    }
                    if (isQuotedLiteral)
                    {
                        if (JsonPath.TrySet(root, seg.Locator, QuoteJsString(seg.Translated))) changed++;
                        else result.Warnings.Add($"{seg.File} 写回失败：{seg.Locator}");
                        continue;
                    }
                    if (JsonPath.TrySet(root, seg.Locator, seg.Translated)) changed++;
                    else result.Warnings.Add($"{seg.File} 写回失败：{seg.Locator}");
                }
                changed += ExpandByText(root, byText, enc, result);
                if (changed > 0)
                {
                    var pretty = raw.Contains('\n');
                    var outJson = root!.ToJsonString(new JsonSerializerOptions { WriteIndented = pretty, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                    if (!options.PreviewOnly) EncodingHelper.WriteText(path, outJson, enc);
                    result.ChangedPaths.Add(group.Key);
                    result.FilesChanged++;
                    result.ValuesChanged += changed;
                    progress?.Report($"{group.Key}：写入 {changed} 处");
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{group.Key} 回写失败：{ex.Message}");
            }
        }

        Log.Info(result.Summary);
        return result;
    }

    // ───────────────────────── 运行时覆盖插件 ─────────────────────────

    private string PluginPath(GameEntry g) => Path.Combine(g.RootDir, JsRelative, "plugins", "GTBoxTranslator.js");
    private string PluginIndexPath(GameEntry g) => Path.Combine(g.RootDir, JsRelative, "plugins.js");
    private string DictPath(GameEntry g) => Path.Combine(g.RootDir, RootRelative, "GTBoxTranslations.json");

    public bool IsOverlayInstalled(GameEntry game) => File.Exists(PluginPath(game));

    public (bool ok, string message) InstallOverlay(GameEntry game, TranslationProject project)
    {
        try
        {
            var dict = new Dictionary<string, string>();
            foreach (var s in project.Segments.Where(x => !x.Excluded && x.HasTranslation))
                if (!dict.ContainsKey(s.Original)) dict[s.Original] = s.Translated;
            if (dict.Count == 0) return (false, "当前没有已翻译的条目");

            var dictPath = DictPath(game);
            File.WriteAllText(dictPath, JsonSerializer.Serialize(dict,
                new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true }),
                new UTF8Encoding(false));

            var pluginPath = PluginPath(game);
            Directory.CreateDirectory(Path.GetDirectoryName(pluginPath)!);
            File.WriteAllText(pluginPath, MvMzPluginSource, new UTF8Encoding(false));

            var idx = PluginIndexPath(game);
            if (File.Exists(idx))
            {
                var js = File.ReadAllText(idx);
                if (!js.Contains("GTBoxTranslator"))
                {
                    var backup = new BackupService().Create(game, new[] { Path.GetRelativePath(game.RootDir, idx) }, "patch", "安装运行时插件前备份");
                    ClearReadOnly(idx);
                    js += Environment.NewLine +
                          "// GTBox runtime overlay" + Environment.NewLine +
                          "if (typeof $plugins !== 'undefined') { $plugins.push({name:'GTBoxTranslator',status:true,description:'GTBox 运行时翻译',parameters:{}}); }" +
                          Environment.NewLine;
                    File.WriteAllText(idx, js, new UTF8Encoding(false));
                    Log.Info("已写入 plugins.js（备份 " + backup.Id + "）");
                }
            }
            Log.Info($"运行时覆盖已安装：{dict.Count} 条");
            return (true, $"已安装运行时覆盖：{dict.Count} 条译文，启动游戏即生效（不改 data）");
        }
        catch (Exception ex)
        {
            Log.Error("安装运行时覆盖失败：" + ex);
            return (false, "安装失败：" + ex.Message);
        }
    }

    public (bool ok, string message) UninstallOverlay(GameEntry game)
    {
        try
        {
            var p = PluginPath(game);
            if (File.Exists(p)) { ClearReadOnly(p); File.Delete(p); }
            var d = DictPath(game);
            if (File.Exists(d)) { ClearReadOnly(d); File.Delete(d); }
            var idx = PluginIndexPath(game);
            if (File.Exists(idx))
            {
                var lines = File.ReadAllLines(idx).Where(l => !l.Contains("GTBoxTranslator")).ToArray();
                ClearReadOnly(idx);
                File.WriteAllLines(idx, lines, new UTF8Encoding(false));
            }
            return (true, "已卸载运行时覆盖");
        }
        catch (Exception ex) { return (false, "卸载失败：" + ex.Message); }
    }

    // ───────────────────────────── 杂项 ─────────────────────────────

    public string? FindSaveDirectory(GameEntry game)
    {
        var candidates = Id == "mv"
            ? new[] { Path.Combine(game.RootDir, "www", "save"), Path.Combine(game.RootDir, "save") }
            : new[] { Path.Combine(game.RootDir, "save"), Path.Combine(game.RootDir, "www", "save") };
        return candidates.FirstOrDefault(Directory.Exists);
    }

    internal static string ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        return Encoding.UTF8.GetString(bytes);
    }

    internal static void ClearReadOnly(string path)
    {
        try
        {
            var attr = File.GetAttributes(path);
            if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
        }
        catch { }
    }

    private const string MvMzPluginSource = @"/*:
 * @plugindesc GTBox 运行时翻译覆盖 v1.0
 * @author GTBox
 */
(function () {
    'use strict';
    var dict = {};
    try {
        var xhr = new XMLHttpRequest();
        xhr.open('GET', 'GTBoxTranslations.json', false);
        try { xhr.overrideMimeType('application/json'); } catch (e) { }
        xhr.send(null);
        if (xhr.responseText) dict = JSON.parse(xhr.responseText) || {};
    } catch (e) { return; }
    var keys = Object.keys(dict);
    if (!keys.length) return;

    function lookup(text) {
        if (typeof text !== 'string' || !text) return text;
        var hit = dict[text];
        if (hit !== undefined) return hit;
        var trimmed = text.replace(/\s+$/, '');
        if (trimmed !== text && dict[trimmed] !== undefined) return dict[trimmed];
        return text;
    }

    function translateLines(text) {
        if (typeof text !== 'string') return text;
        return text.split('\n').map(function (line) { return lookup(line); }).join('\n');
    }

    if (typeof Window_Base !== 'undefined') {
        var origDraw = Window_Base.prototype.drawText;
        Window_Base.prototype.drawText = function (text, x, y, maxWidth, align) {
            return origDraw.call(this, lookup(text), x, y, maxWidth, align);
        };
        var origDrawEx = Window_Base.prototype.drawTextEx;
        if (origDrawEx) {
            Window_Base.prototype.drawTextEx = function (text, x, y) {
                return origDrawEx.call(this, translateLines(text), x, y);
            };
        }
    }
    if (typeof Game_Message !== 'undefined') {
        var origAllText = Game_Message.prototype.allText;
        Game_Message.prototype.allText = function () { return translateLines(origAllText.call(this)); };
        var origChoices = Game_Message.prototype.choices;
        Game_Message.prototype.choices = function () {
            var list = origChoices.call(this);
            return Array.isArray(list) ? list.map(function (c) { return lookup(c); }) : list;
        };
    }
    if (typeof Window_Help !== 'undefined' && Window_Help.prototype.setText) {
        var origSetText = Window_Help.prototype.setText;
        Window_Help.prototype.setText = function (text) { return origSetText.call(this, lookup(text)); };
    }
})();
";
}
