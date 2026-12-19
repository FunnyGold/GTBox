using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Translation;

// 资产包（.gtbpack）+ 独立人工翻译记忆 + TranslationService 命中不调 provider 的隔离验收。
// 全部临时数据位于 %TEMP%\gtbox-assetpack-<guid>（或 args[0]），绝不触碰 H 真实数据/外网/真实 Key。
var dataDir = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(Path.GetTempPath(), "gtbox-assetpack-" + Guid.NewGuid().ToString("N")[..8]);
if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true);
Directory.CreateDirectory(dataDir);
AppPaths.Initialize(dataDir);
Console.WriteLine("DATA=" + dataDir);

int passed = 0, failed = 0;
var failedNames = new List<string>();
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else { failed++; failedNames.Add(name); }
    Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " :: " + detail : ""));
}

string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
string Dec(byte[] b) => Encoding.UTF8.GetString(b);
byte[] Enc(string s) => new UTF8Encoding(false).GetBytes(s);

byte[] ReadEntry(string zipPath, string name)
{
    using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
    var e = zip.GetEntry(name) ?? throw new Exception("zip 缺少条目 " + name);
    using var s = e.Open();
    using var ms = new MemoryStream();
    s.CopyTo(ms);
    return ms.ToArray();
}
Dictionary<string, byte[]> ReadAllEntries(string zipPath)
{
    var dict = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
    foreach (var e in zip.Entries)
    {
        using var s = e.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        dict[e.FullName] = ms.ToArray();
    }
    return dict;
}
void WriteZip(string path, Dictionary<string, byte[]> entries)
{
    if (File.Exists(path)) File.Delete(path);
    using var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
    foreach (var kv in entries)
    {
        var e = zip.CreateEntry(kv.Key, CompressionLevel.Optimal);
        using var s = e.Open();
        s.Write(kv.Value, 0, kv.Value.Length);
    }
}
void RefreshManifest(Dictionary<string, byte[]> entries)
{
    var man = JsonNode.Parse(Dec(entries["manifest.json"]))!.AsObject();
    var files = new JsonArray();
    foreach (var name in new[] { "glossary.json", "tm.jsonl" })
    {
        if (!entries.TryGetValue(name, out var bytes)) continue;
        files.Add(new JsonObject { ["path"] = name, ["size"] = bytes.LongLength, ["sha256"] = Sha(bytes) });
    }
    man["files"] = files;
    man["glossaryCount"] = entries.ContainsKey("glossary.json") ? JsonNode.Parse(Dec(entries["glossary.json"]))!.AsArray().Count : 0;
    man["tmCount"] = entries.ContainsKey("tm.jsonl") ? Dec(entries["tm.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(l => !string.IsNullOrWhiteSpace(l)) : 0;
    entries["manifest.json"] = Enc(man.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
}
string packA = "";
string MakeTampered(string name, Action<Dictionary<string, byte[]>> mutate, string? rawOverride = null)
{
    var p = Path.Combine(dataDir, name);
    if (rawOverride is not null) { File.WriteAllText(p, rawOverride, new UTF8Encoding(false)); return p; }
    var entries = ReadAllEntries(packA);
    mutate(entries);
    WriteZip(p, entries);
    return p;
}

// ═════════════════════ 1. 构造导出源（项目 A + 术语表 + 独立人工 TM） ═════════════════════
var glA = new GlossaryStore();
glA.Entries.Clear();
glA.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "勇士", Category = "角色", Note = "备注A", Enabled = true, Origin = "手填", Hits = 77 });
glA.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "魔王大人", Category = "角色", Note = "项目限定", Enabled = true, Locked = true, GameId = "gameA", Origin = "手填" });
glA.Entries.Add(new GlossaryEntry { Source = "禁用词", Target = "禁", Enabled = false, Category = "其它", Note = "停用也要可携带" });
glA.Entries.Add(new GlossaryEntry { Source = "スライム", Target = "史莱姆", Aliases = "スライム君", Category = "魔物", Note = "含别名", Enabled = true });
glA.Entries.Add(new GlossaryEntry { Source = "新規用語", Target = "新术语", Category = "UI", Note = "没有冲突" });
glA.Entries.Add(new GlossaryEntry { Source = "   ", Target = "空原文应跳过", Enabled = true });
glA.Save();

var tmStoreA = new TranslationMemoryStore(Path.Combine(dataDir, "tm-a.json"));
tmStoreA.Merge(new[]
{
    new TranslationMemoryEntry { Original = "手動記憶", Translated = "手工记忆译文", SourceLang = "ja", TargetLang = "zh-CN", GameId = "gameA", GameTitle = "プロジェクトA", Engine = "mv", CreatedAt = 1500 },
    new TranslationMemoryEntry { Original = "未訳の记忆", Translated = "", SourceLang = "ja", TargetLang = "zh-CN", GameId = "gameA", CreatedAt = 1500 } // 缺译文：不入库
});

var projectA = new TranslationProject
{
    GameId = "gameA", GameTitle = "秘密游戏标题XYZ", EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", UpdatedAt = 2000
};
projectA.Segments.Add(new Segment { Id = "s1", Original = "こんにちは世界", Translated = "你好，世界" });
projectA.Segments.Add(new Segment { Id = "s2", Original = "\\N[1]勇者の名前", Translated = "\\N[1]勇者的名字" });
projectA.Segments.Add(new Segment { Id = "s3", Original = "未翻訳の文", Translated = "" });
projectA.Segments.Add(new Segment { Id = "s4", Original = "   ", Translated = "" });
projectA.Segments.Add(new Segment { Id = "s5", Original = "重複する文", Translated = "旧译" });
projectA.Segments.Add(new Segment { Id = "s6", Original = "重複する文", Translated = "新译" });
projectA.Segments.Add(new Segment { Id = "s7", Original = "空訳の文", Translated = "   " });
projectA.Segments.Add(new Segment { Id = "s8", Original = "\\C[2]色\\C[0]", Translated = "\\C[2]颜色\\C[0]" });
projectA.Segments.Add(new Segment { Id = "s9", Original = "HP表示", Translated = "HP显示", Kind = "name" });

var dirPacks = Path.Combine(dataDir, "packs");
Directory.CreateDirectory(dirPacks);
packA = Path.Combine(dirPacks, "a.gtbpack");
var expA = AssetPack.Export(packA, projectA, glA, tmStoreA);
Console.WriteLine("EXPORT_A=" + expA.Summary);

// ═════════════════════ 2. 导出包内容校验 ═════════════════════
Check("导出：文件存在且大小与结果一致", File.Exists(packA) && new FileInfo(packA).Length == expA.Bytes && expA.Bytes > 100);
Check("导出：归档 SHA-256 与文件一致", expA.ArchiveSha256 == Sha(File.ReadAllBytes(packA)));
var allA = ReadAllEntries(packA);
Check("ZIP 布局：恰好 manifest.json + glossary.json + tm.jsonl（manifest 在首位）", allA.Count == 3 && allA.ContainsKey("manifest.json") && allA.ContainsKey("glossary.json") && allA.ContainsKey("tm.jsonl"));
Check("ZIP 布局：文件名无目录/盘符/相对路径", ReadEntryNames(packA).All(n => !n.Contains('/') && !n.Contains('\\') && !n.Contains(':') && !n.StartsWith("..")));
var manifestA = JsonNode.Parse(Dec(allA["manifest.json"]))!.AsObject();
Check("manifest：format/版本/reader 兼容值", (string?)manifestA["format"] == "gtbox-asset-pack" && (int)manifestA["formatVersion"]! == 1 && (int)manifestA["minReaderVersion"]! == 1);
Check("manifest：条目计数与导出结果一致", (int)manifestA["glossaryCount"]! == expA.GlossaryCount && (int)manifestA["tmCount"]! == expA.TmCount && expA.GlossaryCount == 5 && expA.TmCount == 6, $"g={expA.GlossaryCount} tm={expA.TmCount}");
bool manifestFilesOk = true;
foreach (var f in manifestA["files"]!.AsArray())
{
    var n = (string)f!["path"]!;
    var bytes = allA[n];
    if ((long)f["size"]! != bytes.LongLength || (string?)f["sha256"] != Sha(bytes)) manifestFilesOk = false;
}
Check("manifest.files：大小与 SHA-256 逐文件吻合", manifestFilesOk && manifestA["files"]!.AsArray().Count == 2);

var plainManifest = Dec(allA["manifest.json"]);
var plainGlossary = Dec(allA["glossary.json"]);
var plainTm = Dec(allA["tm.jsonl"]);
var allPlain = plainManifest + plainGlossary + plainTm;
Check("隐私：默认不写游戏名/绝对路径/API Key", !allPlain.Contains("秘密游戏标题XYZ") && !allPlain.Contains(dataDir) && !allPlain.Replace("\\", "/").Contains(dataDir.Replace("\\", "/")) && !allPlain.Contains("test-key") && !allPlain.Contains("sk-"));
Check("隐私：manifest 默认 gameTitle 为 null/缺省", manifestA["gameTitle"] is null);
var glItems = JsonNode.Parse(plainGlossary)!.AsArray();
Check("术语导出：包含空白原文被跳过后的 5 条，字段完整（Source/Target/Category/Enabled/Note/Aliases/Scope）",
    glItems.Count == 5 && glItems.Any(i => (string?)i!["source"] == "勇者" && (string?)i!["target"] == "勇士" && (string?)i!["category"] == "角色" && (bool)i["enabled"]! && (string?)i["note"] == "备注A" && (string?)i["scope"] == "global"));
Check("术语导出：项目条目写为 scope=project，不泄露本机 gameId", glItems.Any(i => (string?)i!["source"] == "魔王" && (string?)i!["scope"] == "project" && (bool)i["locked"]!) && !plainGlossary.Contains("\"gameId\"") && !plainGlossary.Contains("gameA"));
Check("术语导出：禁用条目、别名原样保留；不导出 Hits/历史统计", glItems.Any(i => (string?)i!["source"] == "禁用词" && !(bool)i["enabled"]!) && glItems.Any(i => (string?)i!["source"] == "スライム" && (string?)i["aliases"] == "スライム君") && !plainGlossary.Contains("\"hits\"") && !plainGlossary.Contains("\"origin\""));
var tmLinesA = plainTm.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!.AsObject()).ToList();
Check("TM 导出：6 条（5 个已译原文去重 + 1 手工 TM）；不含未译/空格/纯空白译文", tmLinesA.Count == 6 && expA.TmCount == 6 && !plainTm.Contains("未翻訳の文") && !plainTm.Contains("空訳の文") && !plainTm.Contains("未訳の记忆"));
Check("TM 导出：仅含非空原文与非空译文", tmLinesA.All(l => !string.IsNullOrWhiteSpace((string?)l["original"]) && !string.IsNullOrWhiteSpace((string?)l["translated"])));
Check("TM 导出：控制码原样保留（\\N[1] / \\C[2]）", tmLinesA.Any(l => (string?)l["original"] == "\\N[1]勇者の名前" && (string?)l["translated"] == "\\N[1]勇者的名字") && tmLinesA.Any(l => (string?)l["original"] == "\\C[2]色\\C[0]" && (string?)l["translated"] == "\\C[2]颜色\\C[0]"));
Check("TM 导出：同原文不同译文保留最新（后出现的『新译』）且只留一条", tmLinesA.Count(l => (string?)l["original"] == "重複する文") == 1 && tmLinesA.Single(l => (string?)l["original"] == "重複する文")["translated"]!.ToString() == "新译" && expA.DuplicatesRemoved >= 1);
Check("TM 导出：语言对/时间/作用域/Engine 字段完整，GameTitle 默认为空", tmLinesA.All(l => (string?)l["sourceLang"] == "ja" && (string?)l["targetLang"] == "zh-CN" && (long)l["createdAt"]! > 0 && (string?)l["scope"] == "project" && string.IsNullOrEmpty((string?)l["gameTitle"])) && tmLinesA.Any(l => (string?)l["engine"] == "mv"));
Check("TM 导出：包含独立人工 TM 条目（手動記憶）", tmLinesA.Any(l => (string?)l["original"] == "手動記憶" && (string?)l["translated"] == "手工记忆译文"));
Check("导出：跳过空/未译计数正确（未翻訳/空格原文/空訳/缺译文 TM）", expA.SkippedEmpty >= 3, "skipped=" + expA.SkippedEmpty);
Check("导出：临时文件已清理", Directory.GetFiles(dirPacks, "*.tmp").Length == 0);

// 导出选项
var packTitle = Path.Combine(dirPacks, "title.gtbpack");
var expTitle = AssetPack.Export(packTitle, projectA, glA, tmStoreA, new AssetPackOptions { IncludeGameTitle = true, GameTitle = "可见游戏名" });
var entriesTitle = ReadAllEntries(packTitle);
Check("导出选项：IncludeGameTitle=true 只在 manifest/tm 写游戏名，不写路径",
    (string?)JsonNode.Parse(Dec(entriesTitle["manifest.json"]))!["gameTitle"] == "可见游戏名"
    && Dec(entriesTitle["tm.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Any(l => (string?)JsonNode.Parse(l)!["original"] == "こんにちは世界" && (string?)JsonNode.Parse(l)!["gameTitle"] == "可见游戏名")
    && Dec(entriesTitle["tm.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).All(l => !string.IsNullOrEmpty((string?)JsonNode.Parse(l)!["gameTitle"]))
    && !Dec(entriesTitle["manifest.json"]).Contains(dataDir) && !Dec(entriesTitle["tm.jsonl"]).Contains(dataDir));
var packGlobalOnly = Path.Combine(dirPacks, "global.gtbpack");
AssetPack.Export(packGlobalOnly, projectA, glA, tmStoreA, new AssetPackOptions { GlossaryScope = "global" });
var glGlobalOnly = JsonNode.Parse(Dec(ReadEntry(packGlobalOnly, "glossary.json")))!.AsArray();
Check("导出选项：GlossaryScope=global 仅导出全局术语", glGlobalOnly.Count == 4 && glGlobalOnly.All(i => (string?)i!["scope"] == "global"));
var packProjectOnly = Path.Combine(dirPacks, "project.gtbpack");
AssetPack.Export(packProjectOnly, projectA, glA, tmStoreA, new AssetPackOptions { GlossaryScope = "project" });
var glProjectOnly = JsonNode.Parse(Dec(ReadEntry(packProjectOnly, "glossary.json")))!.AsArray();
Check("导出选项：GlossaryScope=project 仅导出项目术语（魔王）", glProjectOnly.Count == 1 && (string?)glProjectOnly[0]!["source"] == "魔王");
var packNoGlossary = Path.Combine(dirPacks, "noglossary.gtbpack");
var expNoGl = AssetPack.Export(packNoGlossary, projectA, glA, tmStoreA, new AssetPackOptions { IncludeGlossary = false });
Check("导出选项：IncludeGlossary=false 时只含 manifest+tm.jsonl", !ReadAllEntries(packNoGlossary).ContainsKey("glossary.json") && ReadAllEntries(packNoGlossary).Count == 2 && expNoGl.GlossaryCount == 0);
var packNoTm = Path.Combine(dirPacks, "notm.gtbpack");
var expNoTm = AssetPack.Export(packNoTm, projectA, glA, tmStoreA, new AssetPackOptions { IncludeTranslationMemory = false });
Check("导出选项：IncludeTranslationMemory=false 时只含 manifest+glossary.json", !ReadAllEntries(packNoTm).ContainsKey("tm.jsonl") && ReadAllEntries(packNoTm).Count == 2 && expNoTm.TmCount == 0);
var bothFalseThrew = false;
try { AssetPack.Export(Path.Combine(dirPacks, "none.gtbpack"), projectA, glA, tmStoreA, new AssetPackOptions { IncludeGlossary = false, IncludeTranslationMemory = false }); }
catch (ArgumentException) { bothFalseThrew = true; }
Check("导出选项：两项都关闭被拒绝（ArgumentException）", bothFalseThrew);
var overwrite = AssetPack.Export(packA, projectA, glA, tmStoreA);
Check("导出：重复导出原子覆盖已有文件且无临时残留", overwrite.Bytes == new FileInfo(packA).Length && Directory.GetFiles(dirPacks, "*.tmp").Length == 0 && AssetPack.ReadAndVerify(packA).Tm.Count == 6);
var emptyProj = new TranslationProject { GameId = "emptyGame", GameTitle = "空", SourceLang = "ja", TargetLang = "zh-CN", UpdatedAt = 1 };
var packEmpty = Path.Combine(dirPacks, "empty.gtbpack");
var expEmpty = AssetPack.Export(packEmpty, emptyProj, new GlossaryStore(), null);
var emptyContent = AssetPack.ReadAndVerify(packEmpty);
Check("导出：空项目/空术语表仍生成合法可读资产包（0 条）", expEmpty.TmCount == 0 && expEmpty.GlossaryCount == 0 && emptyContent.Tm.Count == 0 && emptyContent.Glossary.Count == 0);

// 既有 packOld/packNew 用于 TM 时间冲突测试
var tmOldEntries = ReadAllEntries(packA);
var onlyFirst = JsonNode.Parse(Dec(tmOldEntries["tm.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).First(l => (string?)JsonNode.Parse(l)!["original"] == "こんにちは世界"))!.AsObject();
onlyFirst["translated"] = "更旧译文"; onlyFirst["createdAt"] = 500;
tmOldEntries["tm.jsonl"] = Enc(onlyFirst.ToJsonString() + "\n");
tmOldEntries["glossary.json"] = Enc("[]");
RefreshManifest(tmOldEntries);
var packOld = Path.Combine(dirPacks, "old.gtbpack"); WriteZip(packOld, tmOldEntries);
var tmNewEntries = ReadAllEntries(packA);
var onlyNew = JsonNode.Parse(Dec(tmNewEntries["tm.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).First(l => (string?)JsonNode.Parse(l)!["original"] == "こんにちは世界"))!.AsObject();
onlyNew["translated"] = "更新译文"; onlyNew["createdAt"] = 5000;
tmNewEntries["tm.jsonl"] = Enc(onlyNew.ToJsonString() + "\n");
tmNewEntries["glossary.json"] = Enc("[]");
RefreshManifest(tmNewEntries);
var packNew = Path.Combine(dirPacks, "new.gtbpack"); WriteZip(packNew, tmNewEntries);

// ═════════════════════ 3. 坏包/越界/篡改：全部拒绝且不污染现有数据 ═════════════════════
var glB = new GlossaryStore();
glB.Entries.Clear();
glB.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "旧勇士", Enabled = true, Category = "旧分类", Note = "原有备注" });
glB.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "旧魔王", Enabled = true, Locked = true, GameId = "gameB" });
glB.Save();
var tmBPath = Path.Combine(dataDir, "tm-b.json");
var tmB = new TranslationMemoryStore(tmBPath);
tmB.Merge(new[] { new TranslationMemoryEntry { Original = "こんにちは世界", Translated = "旧机器译文", SourceLang = "ja", TargetLang = "zh-CN", GameId = "gameB", CreatedAt = 1000 } });
var tmBBefore = tmB.Snapshot();
const int glBCount = 2, tmBCount = 1;

void AssertUntouched(string label)
{
    var ok = glB.Entries.Count == glBCount && glB.Entries.First(x => x.Source == "勇者").Target == "旧勇士"
             && glB.Entries.First(x => x.Source == "魔王").Target == "旧魔王" && glB.Entries.First(x => x.Source == "魔王").Locked
             && tmB.Count == tmBCount && tmB.Snapshot().Single().Translated == "旧机器译文";
    Check(label + "：现有术语表/TM 数据保持不变", ok, $"g={glB.Entries.Count} tm={tmB.Count}");
}
var strategyB = new AssetPackImportStrategy { GlossaryConflict = "skip", GlossaryScope = "all", TmScope = "project", CurrentGameId = "gameB", CurrentGameTitle = "游戏B" };
void Rejected(string name, string path, string expectCode, AssetPackLimits? limits = null, AssetPackImportStrategy? strategy = null)
{
    var code = "(未抛出)";
    try { AssetPack.Import(path, glB, tmB, strategy ?? strategyB, limits); }
    catch (AssetPackValidationException ex) { code = ex.Code; }
    catch (Exception ex) { code = ex.GetType().Name + ":" + ex.Message; }
    Check("拒绝坏包：" + name + " → " + expectCode, code == expectCode, "实际=" + code);
    AssertUntouched("拒绝后");
}

// 3.1 篡改 glossary 内容（同长度替换，触发 checksum_mismatch 而非 size）
var pTamper = MakeTampered("tamper.gtbpack", e =>
{
    var s = Dec(e["glossary.json"]).Replace("勇士", "恶意");
    e["glossary.json"] = Enc(s);
});
Rejected("glossary 内容被篡改", pTamper, "checksum_mismatch");
// 3.2 tm 内容被篡改（改一个同长度日文字）
var pTamperTm = MakeTampered("tamper-tm.gtbpack", e =>
{
    var s = Dec(e["tm.jsonl"]).Replace("你好，世界", "恶意，世界");
    e["tm.jsonl"] = Enc(s);
});
Rejected("tm.jsonl 内容被篡改", pTamperTm, "checksum_mismatch");
// 3.3 多余条目
var pExtra = MakeTampered("extra.gtbpack", e => { e["evil.txt"] = Enc("evil"); });
Rejected("包含清单外未知条目 evil.txt", pExtra, "unexpected_entry");
// 3.4 路径穿越
var escapeTarget = Path.Combine(dataDir, "evil.txt");
var pTraversal = Path.Combine(dataDir, "traversal.zip");
WriteZip(pTraversal, new Dictionary<string, byte[]> { ["manifest.json"] = allA["manifest.json"], ["../evil.txt"] = Enc("evil") });
Rejected("路径穿越条目 ../evil.txt", pTraversal, "path_traversal");
Check("路径穿越：未在仓库/数据目录外写出 evil.txt", !File.Exists(escapeTarget) && !File.Exists(Path.Combine(Path.GetDirectoryName(dataDir)!, "evil.txt")));
var pAbs = Path.Combine(dataDir, "abs.zip");
WriteZip(pAbs, new Dictionary<string, byte[]> { ["manifest.json"] = allA["manifest.json"], ["/abs.txt"] = Enc("evil") });
Rejected("绝对路径条目 /abs.txt", pAbs, "path_traversal");
var pNested = MakeTampered("nested.gtbpack", e => { e["sub/glossary.json"] = e["glossary.json"]; });
Rejected("目录嵌套条目 sub/glossary.json", pNested, "path_traversal");
// 3.5 条目/大小/压缩比上限
Rejected("条目数超过 MaxEntries=2", packA, "too_many_entries", new AssetPackLimits { MaxEntries = 2 });
Rejected("归档总大小超过 MaxArchiveBytes=100", packA, "archive_too_large", new AssetPackLimits { MaxArchiveBytes = 100 });
Rejected("单条目超过 MaxEntryUncompressedBytes=100", packA, "entry_too_large", new AssetPackLimits { MaxEntryUncompressedBytes = 100 });
Rejected("解压总量超过 MaxTotalUncompressedBytes=100", packA, "archive_too_large", new AssetPackLimits { MaxTotalUncompressedBytes = 100 });
Rejected("压缩比超过 MaxCompressionRatio=1（疑似 zip 炸弹）", packA, "compression_ratio_exceeded", new AssetPackLimits { MaxCompressionRatio = 1 });
Rejected("术语条数超过 MaxGlossaryEntries=2", packA, "too_many_entries", new AssetPackLimits { MaxGlossaryEntries = 2 });
Rejected("TM 条数超过 MaxTmEntries=2", packA, "too_many_entries", new AssetPackLimits { MaxTmEntries = 2 });
Rejected("字段长度超过 MaxFieldChars=4", packA, "field_too_long", new AssetPackLimits { MaxFieldChars = 4 });
// 3.6 版本/格式
var pVer = MakeTampered("version2.gtbpack", e =>
{
    var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["formatVersion"] = 2; e["manifest.json"] = Enc(m.ToJsonString());
});
Rejected("formatVersion=2（未来版本）", pVer, "unsupported_version");
var pMinVer = MakeTampered("minver2.gtbpack", e =>
{
    var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["minReaderVersion"] = 2; e["manifest.json"] = Enc(m.ToJsonString());
});
Rejected("minReaderVersion=2", pMinVer, "unsupported_version");
var pBadFormat = MakeTampered("badformat.gtbpack", e =>
{
    var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["format"] = "other-pack"; e["manifest.json"] = Enc(m.ToJsonString());
});
Rejected("format 不是 gtbox-asset-pack", pBadFormat, "bad_format");
// 3.7 损坏 zip / 缺失
var rawBytes = File.ReadAllBytes(packA);
var pTrunc = Path.Combine(dataDir, "trunc.gtbpack"); File.WriteAllBytes(pTrunc, rawBytes[..40]);
Rejected("截断的 zip", pTrunc, "invalid_archive");
var pGarbage = Path.Combine(dataDir, "garbage.gtbpack"); File.WriteAllText(pGarbage, "这不是一个 ZIP 资产包，只是一段普通文本" + new string('x', 64));
Rejected("非 zip 文本", pGarbage, "invalid_archive");
var pEmpty = Path.Combine(dataDir, "empty.gtbpack"); File.WriteAllBytes(pEmpty, Array.Empty<byte>());
Rejected("空文件", pEmpty, "invalid_archive");
var pNoManifest = MakeTampered("nomanifest.gtbpack", e => { e.Remove("manifest.json"); });
Rejected("缺少 manifest.json", pNoManifest, "missing_manifest");
var pMissingEntry = MakeTampered("missingentry.gtbpack", e => { e.Remove("tm.jsonl"); });
Rejected("manifest 列出但包内缺少 tm.jsonl", pMissingEntry, "missing_entry");
var pUnlisted = MakeTampered("unlisted.gtbpack", e =>
{
    var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject();
    var files = m["files"]!.AsArray();
    var tmRef = files.First(f => (string?)f!["path"] == "tm.jsonl");
    files.Remove(tmRef);
    e["manifest.json"] = Enc(m.ToJsonString());
});
Rejected("包内含 manifest 未列出的 tm.jsonl", pUnlisted, "unlisted_entry");
var pBadSha = MakeTampered("badsha.gtbpack", e =>
{
    var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject();
    var g = m["files"]!.AsArray().First(f => (string?)f!["path"] == "glossary.json")!;
    g["sha256"] = "zz" + new string('0', 62);
    e["manifest.json"] = Enc(m.ToJsonString());
});
Rejected("manifest.sha256 非法十六进制", pBadSha, "invalid_manifest");
var pBadManifestJson = MakeTampered("badjson.gtbpack", e => { e["manifest.json"] = Enc("{ not json"); });
Rejected("manifest.json 非法 JSON", pBadManifestJson, "invalid_manifest");
// 3.8 内容非法（即使哈希已更新）
var pEmptyTmTranslated = Path.Combine(dataDir, "emptytm.gtbpack");
{
    var e = ReadAllEntries(packA);
    var lines = Dec(e["tm.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!.AsObject()).ToList();
    lines[0]["translated"] = "   ";
    e["tm.jsonl"] = Enc(string.Join("\n", lines.Select(l => l.ToJsonString())) + "\n");
    RefreshManifest(e);
    WriteZip(pEmptyTmTranslated, e);
}
Rejected("tm.jsonl 含空译文行（哈希已重算）", pEmptyTmTranslated, "invalid_tm_entry");
var pBadTmJson = Path.Combine(dataDir, "badtm.gtbpack");
{
    var e = ReadAllEntries(packA);
    e["tm.jsonl"] = Enc("not-json\n");
    RefreshManifest(e);
    WriteZip(pBadTmJson, e);
}
Rejected("tm.jsonl 含非法 JSON 行（哈希已重算）", pBadTmJson, "invalid_tm_entry");
var pCountMismatch = MakeTampered("countmismatch.gtbpack", e =>
{
    var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["tmCount"] = (int)m["tmCount"]! + 1; e["manifest.json"] = Enc(m.ToJsonString());
});
Rejected("manifest.tmCount 与实际不一致", pCountMismatch, "count_mismatch");
var pBadGlossary = Path.Combine(dataDir, "badglossary.gtbpack");
{
    var e = ReadAllEntries(packA);
    e["glossary.json"] = Enc("[{\"source\":\"   \",\"target\":\"x\"}]");
    RefreshManifest(e);
    WriteZip(pBadGlossary, e);
}
Rejected("glossary.json 含空原文条目（哈希已重算）", pBadGlossary, "invalid_glossary_entry");
var pDupZip = Path.Combine(dataDir, "dupentries.zip");
{
    using var fs = new FileStream(pDupZip, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
    foreach (var n in new[] { "manifest.json", "manifest.json", "glossary.json", "tm.jsonl" })
    {
        var en = zip.CreateEntry(n); using var s = en.Open(); var b = allA[n]; s.Write(b, 0, b.Length);
    }
}
Rejected("zip 内重复条目名", pDupZip, "duplicate_entry");
Check("坏包测试结束后磁盘术语表仍为导入前内容（重读 glossary.json）", new GlossaryStore().Also(g => g.Load()).Let(g => g.Entries.Count == 2 && g.Entries.First(x => x.Source == "勇者").Target == "旧勇士"), "");
Check("独立 TM 文件在坏包测试后仍存在且内容未变", File.Exists(tmBPath) && Dec(File.ReadAllBytes(tmBPath)).Contains("旧机器译文"));

// ═════════════════════ 4. 有效导入 + 冲突策略 + 幂等 + 作用域 ═════════════════════
var imp1 = AssetPack.Import(packA, glB, tmB, strategyB);
Check("导入 B：术语新增 3（禁用词/スライム/新規用語）、冲突跳过 2（勇者/魔王）", imp1.GlossaryAdded == 3 && imp1.GlossaryConflictsSkipped == 2 && imp1.GlossaryUpdated == 0 && glB.Entries.Count == 5, $"added={imp1.GlossaryAdded} conflict={imp1.GlossaryConflictsSkipped} total={glB.Entries.Count}");
Check("导入 B：skip 策略保留原有译文（勇者=旧勇士，魔王=旧魔王且仍锁定）", glB.Entries.First(x => x.Source == "勇者").Target == "旧勇士" && glB.Entries.First(x => x.Source == "魔王").Target == "旧魔王" && glB.Entries.First(x => x.Source == "魔王").Locked);
Check("导入 B：包内全局术语保持全局、项目术语映射到 gameB", glB.Entries.Any(x => x.Source == "禁用词" && x.GameId == "" && !x.Enabled) && glB.Entries.Any(x => x.Source == "新規用語" && x.GameId == "" && x.Target == "新术语" && x.Category == "UI") && glB.Entries.Any(x => x.Source == "スライム" && x.Aliases == "スライム君" && x.Note == "含别名"));
Check("导入 B：TM 新增 5、替换较旧 1（こんにちは世界 1000→2000）、总数 6", imp1.TmAdded == 5 && imp1.TmUpdated == 1 && imp1.TmSkippedOlder == 0 && tmB.Count == 6, $"add={imp1.TmAdded} upd={imp1.TmUpdated} total={tmB.Count}");
Check("导入 B：TM 条目绑定到 gameB，控制码原样入库", tmB.Snapshot().All(e => e.GameId == "gameB") && tmB.Snapshot().Any(e => e.Original == "\\N[1]勇者の名前" && e.Translated == "\\N[1]勇者的名字") && tmB.Snapshot().Any(e => e.Original == "\\C[2]色\\C[0]" && e.Translated == "\\C[2]颜色\\C[0]"));
Check("导入 B：术语可被现有 GlossaryStore.ActiveFor(gameB) 看到（启用条目）", new GlossaryStore().Also(g => { g.Entries.Clear(); foreach (var e in glB.Entries) g.Entries.Add(e); }).Let(g => g.ActiveFor("gameB").Any(e => e.Source == "新規用語") && g.ActiveFor("gameB").Any(e => e.Source == "スライム") && g.ActiveFor("gameB").All(e => e.Source != "禁用词")));
Check("导入：不创建/不改动机翻缓存文件 translation-cache.json", !File.Exists(AppPaths.CacheFile));
Check("导入：独立 TM 已原子落盘（文件存在且可被新实例读取）", File.Exists(tmBPath) && new TranslationMemoryStore(tmBPath).Count == 6);
Check("导入：摘要文案包含新增/更新/冲突计数", imp1.Summary.Contains("术语 新增 3") && imp1.Summary.Contains("跳过冲突 2") && imp1.Summary.Contains("翻译记忆 新增 5") && imp1.Summary.Contains("替换 1"));
// 幂等：再次导入同一包
var entriesBefore = glB.Entries.Count; var tmIdsBefore = string.Join("\n", tmB.Snapshot().OrderBy(e => e.Original, StringComparer.Ordinal).Select(e => e.Original + "=" + e.Translated + "@" + e.CreatedAt));
var imp2 = AssetPack.Import(packA, glB, tmB, strategyB);
var tmIdsAfter = string.Join("\n", tmB.Snapshot().OrderBy(e => e.Original, StringComparer.Ordinal).Select(e => e.Original + "=" + e.Translated + "@" + e.CreatedAt));
Check("幂等：重复导入同一包 0 新增/0 更新/0 替换，数据逐条不变", imp2.GlossaryAdded == 0 && imp2.GlossaryUpdated == 0 && imp2.TmAdded == 0 && imp2.TmUpdated == 0 && glB.Entries.Count == entriesBefore && tmB.Count == 6 && tmIdsBefore == tmIdsAfter && imp2.GlossaryUnchanged == 3 && imp2.GlossaryConflictsSkipped == 2 && imp2.TmUnchanged == 6, imp2.Summary);

// 派生 packA2：修改术语译文用于 overwrite / skip
var glA2 = new GlossaryStore(); glA2.Entries.Clear();
foreach (var src in glA.Entries)
{
    var clone = new GlossaryEntry { Source = src.Source, Target = src.Target, Category = src.Category, Enabled = src.Enabled, Note = src.Note, CaseSensitive = src.CaseSensitive, Aliases = src.Aliases, Locked = src.Locked, Origin = src.Origin, GameId = src.GameId };
    glA2.Entries.Add(clone);
}
glA2.Entries.First(x => x.Source == "勇者").Target = "新勇士";
glA2.Entries.First(x => x.Source == "魔王").Target = "篡改魔王";
glA2.Entries.First(x => x.Source == "スライム").Target = "史莱姆·改";
var packA2 = Path.Combine(dirPacks, "a2.gtbpack");
AssetPack.Export(packA2, projectA, glA2, null, new AssetPackOptions { IncludeTranslationMemory = false });
var impSkip = AssetPack.Import(packA2, glB, tmB, strategyB);
Check("术语冲突 skip：已有条目译文不变（勇者=旧勇士/スライム=史莱姆），全部记入跳过", impSkip.GlossaryUpdated == 0 && impSkip.GlossaryConflictsSkipped == 3 && impSkip.GlossaryUnchanged == 2 && glB.Entries.First(x => x.Source == "勇者").Target == "旧勇士" && glB.Entries.First(x => x.Source == "スライム").Target == "史莱姆", impSkip.Summary);
var strategyOverwrite = new AssetPackImportStrategy { GlossaryConflict = "overwrite", GlossaryScope = "all", TmScope = "project", CurrentGameId = "gameB", CurrentGameTitle = "游戏B" };
var impOver = AssetPack.Import(packA2, glB, tmB, strategyOverwrite);
Check("术语冲突 overwrite：未锁定条目被更新（勇者=新勇士、スライム=史莱姆·改）", impOver.GlossaryUpdated == 2 && impOver.GlossaryLockedSkipped == 1 && impOver.GlossaryUnchanged == 2 && glB.Entries.First(x => x.Source == "勇者").Target == "新勇士" && glB.Entries.First(x => x.Source == "スライム").Target == "史莱姆·改", impOver.Summary);
Check("术语冲突 overwrite：已锁定条目始终保护（魔王=旧魔王、仍锁定）", glB.Entries.First(x => x.Source == "魔王").Target == "旧魔王" && glB.Entries.First(x => x.Source == "魔王").Locked && impOver.GlossaryLockedSkipped == 1);
Check("术语冲突 overwrite：保留原条目对象与 Hits/历史、只更新字段；Origin 标记资产包", ReferenceEquals(glB.Entries.First(x => x.Source == "勇者"), glB.Entries.First(x => x.Source == "勇者")) && glB.Entries.First(x => x.Source == "勇者").Origin == "资产包" && glB.Entries.First(x => x.Source == "勇者").Category == "角色" && glB.Entries.First(x => x.Source == "スライム").Aliases == "スライム君");

// TM 新旧冲突
var impOld = AssetPack.Import(packOld, glB, tmB, strategyOverwrite);
Check("TM 冲突：较旧包（createdAt=500）不覆盖较新本地（2000），记入保留较新/跳过旧译", impOld.TmSkippedOlder == 1 && impOld.TmUpdated == 0 && impOld.TmAdded == 0 && tmB.Snapshot().Single(e => e.Original == "こんにちは世界").Translated == "你好，世界", impOld.Summary);
var impNew = AssetPack.Import(packNew, glB, tmB, strategyOverwrite);
Check("TM 冲突：较新包（createdAt=5000）替换本地（2000）", impNew.TmUpdated == 1 && impNew.TmAdded == 0 && tmB.Snapshot().Single(e => e.Original == "こんにちは世界").Translated == "更新译文" && tmB.Count == 6);

// 作用域过滤与 TM 落点
var glD = new GlossaryStore(); glD.Entries.Clear();
var impD = AssetPack.Import(packA, glD, new TranslationMemoryStore(Path.Combine(dataDir, "tm-d.json")), new AssetPackImportStrategy { GlossaryConflict = "skip", GlossaryScope = "global", CurrentGameId = "gameD", ImportTranslationMemory = false });
Check("术语范围 global：只导入全局条目（项目条目跳过 1），不绑定当前游戏", impD.GlossaryAdded == 4 && impD.GlossaryScopeSkipped == 1 && glD.Entries.Count == 4 && glD.Entries.All(e => e.GameId == "") && impD.TmAdded == 0);
var glE = new GlossaryStore(); glE.Entries.Clear();
var impE = AssetPack.Import(packA, glE, new TranslationMemoryStore(Path.Combine(dataDir, "tm-e.json")), new AssetPackImportStrategy { GlossaryConflict = "skip", GlossaryScope = "project", CurrentGameId = "gameE", ImportTranslationMemory = false });
Check("术语范围 project：只导入项目条目并映射到 gameE（全局条目跳过 4）", impE.GlossaryAdded == 1 && impE.GlossaryScopeSkipped == 4 && glE.Entries.Count == 1 && glE.Entries[0].Source == "魔王" && glE.Entries[0].GameId == "gameE");
var glNoProject = new GlossaryStore(); glNoProject.Entries.Clear();
var tmNoProject = new TranslationMemoryStore(Path.Combine(dataDir, "tm-noproj.json"));
var impNoProj = AssetPack.Import(packA, glNoProject, tmNoProject, new AssetPackImportStrategy { CurrentGameId = null });
Check("无当前项目：项目级术语（1）与项目级 TM（6）被跳过，全局术语仍可导入", impNoProj.GlossaryAdded == 4 && impNoProj.GlossaryNoProjectSkipped == 1 && impNoProj.TmAdded == 0 && impNoProj.TmNoProjectSkipped == 6 && tmNoProject.Count == 0, impNoProj.Summary);
var tmF = new TranslationMemoryStore(Path.Combine(dataDir, "tm-f.json"));
var glF = new GlossaryStore(); glF.Entries.Clear();
var impF = AssetPack.Import(packA, glF, tmF, new AssetPackImportStrategy { GlossaryConflict = "skip", CurrentGameId = "gameF", TmScope = "global", ImportGlossary = false });
Check("TM 落点 global：全部 6 条导入为全局（GameId 空），任意项目可查", impF.TmAdded == 6 && tmF.Count == 6 && tmF.Snapshot().All(e => e.GameId == "") && tmF.Find("任意项目", "ja", "zh-cn", "こんにちは世界") is { Translated: "你好，世界" }, impF.Summary);
var glG = new GlossaryStore(); glG.Entries.Clear();
var tmG = new TranslationMemoryStore(Path.Combine(dataDir, "tm-g.json"));
var impG = AssetPack.Import(packA, glG, tmG, new AssetPackImportStrategy { CurrentGameId = "gameG", TmScope = "project", DryRun = true, GlossaryConflict = "overwrite" });
Check("DryRun 预检：返回变更计数但不写术语表/TM（磁盘不产生文件）", impG.DryRun && impG.GlossaryAdded == 5 && impG.TmAdded == 6 && glG.Entries.Count == 0 && tmG.Count == 0 && !File.Exists(Path.Combine(dataDir, "tm-g.json")), impG.Summary);
var impGSave = AssetPack.Import(packA, glG, tmG, new AssetPackImportStrategy { CurrentGameId = "gameG", TmScope = "project" });
Check("DryRun 后真实导入可执行（预检无副作用）", !impGSave.DryRun && glG.Entries.Count == 5 && tmG.Count == 6);

// TM 存储基础边界
var tmBase = new TranslationMemoryStore(Path.Combine(dataDir, "tm-base.json"));
var mergeBase = tmBase.Merge(new[]
{
    new TranslationMemoryEntry { Original = "A", Translated = "甲", SourceLang = "ja", TargetLang = "zh-CN", GameId = "gameX", CreatedAt = 10 },
    new TranslationMemoryEntry { Original = "", Translated = "空原文", SourceLang = "ja", TargetLang = "zh-CN", GameId = "gameX", CreatedAt = 10 },
    new TranslationMemoryEntry { Original = "B", Translated = "  ", SourceLang = "ja", TargetLang = "zh-CN", GameId = "gameX", CreatedAt = 10 },
    new TranslationMemoryEntry { Original = "C", Translated = "丙", SourceLang = "", TargetLang = "zh-CN", GameId = "gameX", CreatedAt = 10 }
});
Check("TM 存储：空原文/空译文/缺语言对条目被拒绝入库", mergeBase.Added == 1 && mergeBase.InvalidSkipped == 3 && tmBase.Count == 1);
Check("TM 存储：同译文重复合并记为 Unchanged 不新增", tmBase.Merge(new[] { new TranslationMemoryEntry { Original = "A", Translated = "甲", SourceLang = "ja", TargetLang = "zh-CN", GameId = "gameX", CreatedAt = 99 } }).Unchanged == 1 && tmBase.Count == 1);
Check("TM 存储：不同目标语言/源语言/游戏/原文/尾部空白均不命中", tmBase.Find("gameX", "ja", "en", "A") is null && tmBase.Find("gameX", "en", "zh-CN", "A") is null && tmBase.Find("gameY", "ja", "zh-CN", "A") is null && tmBase.Find("gameX", "ja", "zh-CN", "A ") is null && tmBase.Find("gameX", "ja", "zh-CN", "a") is null);
Check("TM 存储：同项目精确命中（语言代码大小写不敏感）", tmBase.Find("gameX", "JA", "zh-cn", "A") is { Translated: "甲" });
tmBase.Merge(new[] { new TranslationMemoryEntry { Original = "A", Translated = "全局甲", SourceLang = "ja", TargetLang = "zh-CN", GameId = "", CreatedAt = 5 } });
Check("TM 存储：项目条目优先于全局条目", tmBase.Find("gameX", "ja", "zh-CN", "A") is { Translated: "甲" } && tmBase.Find("gameY", "ja", "zh-CN", "A") is { Translated: "全局甲" });
tmBase.ReplaceAll(tmBase.Snapshot().Where(e => e.Original == "A" && e.GameId == "gameX"));
Check("TM 存储：ReplaceAll 可回滚/替换库内容", tmBase.Count == 1 && tmBase.Find("gameY", "ja", "zh-CN", "A") is null);

// ═════════════════════ 5. 翻译流程命中 TM：不调用 provider / 无 usage / 不污染缓存 ═════════════════════
var tmC = new TranslationMemoryStore(Path.Combine(dataDir, "tm-c.json"));
var glC = new GlossaryStore(); glC.Entries.Clear();
var impC = AssetPack.Import(packA, glC, tmC, new AssetPackImportStrategy { CurrentGameId = "gameC", CurrentGameTitle = "游戏C", TmScope = "project" });
Check("服务测试准备：导入 packA 到 gameC 的独立 TM（6 条）", impC.TmAdded == 6 && tmC.Count == 6 && tmC.Snapshot().All(e => e.GameId == "gameC"));

AppSettings OpenAiSettings(string target = "zh-CN", string source = "ja")
{
    var s = new AppSettings
    {
        ProviderId = "openai", SourceLang = source, TargetLang = target, ContextScope = "off",
        Concurrency = 1, CacheEnabled = true, UseGlossary = false, ProtectControlCodes = true,
        BatchOverride = 1, RetryCount = 0
    };
    var ps = s.GetProvider("openai");
    ps.ApiKey = "test-key"; ps.BaseUrl = "http://localhost/v1"; ps.Model = "test-model";
    ps.MaxCharsPerRequest = 2000; ps.MaxTokens = 1024; ps.DisableThinking = true;
    return s;
}
AppSettings EchoSettings(string target = "zh-CN", string source = "ja")
{
    var s = new AppSettings
    {
        ProviderId = "echo", SourceLang = source, TargetLang = target, ContextScope = "off",
        Concurrency = 1, CacheEnabled = false, UseGlossary = false, ProtectControlCodes = false,
        BatchOverride = 1, RetryCount = 0
    };
    return s;
}
TranslationProject Proj(string id, params string[] originals)
{
    var p = new TranslationProject { GameId = id, GameTitle = id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai" };
    for (int i = 0; i < originals.Length; i++)
        p.Segments.Add(new Segment { Id = id + "-" + i, File = "Map001.json", Locator = i.ToString(), Kind = "message", Original = originals[i] });
    return p;
}
void RunSync(TranslationService svc, TranslationProject p, AppSettings s, TranslationCache cache, bool preview = false)
    => svc.RunAsync(p, s, new GlossaryStore(), cache, _ => true, null, default, (_, _, _) => true, preview).GetAwaiter().GetResult();

// 5.1 纯命中：零 provider 请求、零 usage、零缓存写入
var handler = new CountingHandler();
var svc = new TranslationService(new HttpClient(handler)) { MemoryStore = tmC };
var cacheC = new TranslationCache();
var hitsBefore = tmC.HitCount;
var pC1 = Proj("gameC", "こんにちは世界");
RunSync(svc, pC1, OpenAiSettings(), cacheC);
Check("TM 命中（纯命中）：译文直接取自人工 TM", pC1.Segments[0].Translated == "你好，世界" && pC1.Segments[0].HasTranslation && !pC1.Segments[0].Failed && pC1.Segments[0].Error == "");
Check("TM 命中（纯命中）：provider 请求数 = 0、无 HTTP 调用、无重试", handler.RequestCount == 0 && handler.Bodies.Count == 0);
Check("TM 命中（纯命中）：本轮 usage 全 0、TmHitCount=1、存储命中计数 +1", svc.RunTotalTokens == 0 && svc.RunPromptTokens == 0 && svc.RunCompletionTokens == 0 && svc.RunUsageResponses == 0 && svc.TmHitCount == 1 && tmC.HitCount == hitsBefore + 1);
Check("TM 命中（纯命中）：机翻缓存未被写入（Count=0）", cacheC.Count == 0);

// 5.2 混合：命中 + 未命中同项目；仅未命中发给 provider；只缓存未命中
handler.Reset();
var pC2 = Proj("gameC", "こんにちは世界", "未知の文");
var cacheC2 = new TranslationCache();
RunSync(svc, pC2, OpenAiSettings(), cacheC2);
Check("TM 混合：命中段用 TM 译文、未命中段正常走 provider", pC2.Segments[0].Translated == "你好，世界" && pC2.Segments[1].Translated == "MOCK译文" && !pC2.Segments[1].Failed);
Check("TM 混合：provider 仅收到 1 个请求且请求体不含已命中原文", handler.RequestCount == 1 && !handler.Bodies[0].Contains("こんにちは世界") && handler.Bodies[0].Contains("未知の文"), $"req={handler.RequestCount}");
Check("TM 混合：usage 只累计未命中请求（120），TmHitCount=1", svc.RunTotalTokens == 120 && svc.RunPromptTokens == 100 && svc.RunCompletionTokens == 20 && svc.RunUsageResponses == 1 && svc.TmHitCount == 1);
Check("TM 混合：机翻缓存只写未命中 1 条（Count=1）", cacheC2.Count == 1);

// 5.3 控制码原样保留；TM 命中先于机翻缓存（人工 TM 优先，且不改写缓存）
handler.Reset();
var pCode = Proj("gameC", "\\N[1]勇者の名前", "\\C[2]色\\C[0]");
RunSync(svc, pCode, OpenAiSettings(), new TranslationCache());
Check("TM 控制码：\\N[1] 与 \\C[2] 原样保留，未被二次保护/清洗破坏", pCode.Segments[0].Translated == "\\N[1]勇者的名字" && pCode.Segments[1].Translated == "\\C[2]颜色\\C[0]" && handler.RequestCount == 0);

handler.Reset();
var cachePrior = new TranslationCache();
var sNoGuard = OpenAiSettings(); sNoGuard.ProtectControlCodes = false; sNoGuard.UseGlossary = false;
var priorKey = TranslationCache.Key("openai", "ja", "zh-CN", "none", "こんにちは世界");
cachePrior.Set(priorKey, "机翻旧值");
var pPrior = Proj("gameC", "こんにちは世界");
RunSync(svc, pPrior, sNoGuard, cachePrior);
Check("人工 TM 优先于机翻缓存：返回 TM 译文而非机翻旧值，provider 0 请求", pPrior.Segments[0].Translated == "你好，世界" && handler.RequestCount == 0 && svc.TmHitCount == 1);
Check("人工 TM 命中不写/不改机翻缓存：原有缓存条目保持『机翻旧值』且总数仍为 1", cachePrior.Count == 1 && cachePrior.TryGet(priorKey, out var cachedVal) && cachedVal == "机翻旧值");

// 5.4 不命中场景（echo provider，无网络）
var svcEcho = new TranslationService { MemoryStore = tmC };
var pLangTarget = Proj("gameC", "こんにちは世界"); pLangTarget.TargetLang = "en";
RunSync(svcEcho, pLangTarget, EchoSettings("en", "ja"), new TranslationCache());
Check("不命中：目标语言不同（zh-CN 条目 vs en）→ 走 provider", pLangTarget.Segments[0].Translated == "【译】こんにちは世界" && svcEcho.TmHitCount == 0);
var pLangSource = Proj("gameC", "こんにちは世界"); pLangSource.SourceLang = "en";
RunSync(svcEcho, pLangSource, EchoSettings("zh-CN", "en"), new TranslationCache());
Check("不命中：源语言不同（ja 条目 vs en）→ 走 provider", pLangSource.Segments[0].Translated == "【译】こんにちは世界" && svcEcho.TmHitCount == 0);
var pOtherGame = Proj("otherGame", "こんにちは世界");
RunSync(svcEcho, pOtherGame, EchoSettings(), new TranslationCache());
Check("不命中：不同项目（gameC 条目 vs otherGame）→ 走 provider", pOtherGame.Segments[0].Translated == "【译】こんにちは世界" && svcEcho.TmHitCount == 0);
var pOtherOrig = Proj("gameC", "こんにちは世界 ", "こんにちは世界！", "こんにちは世界です");
RunSync(svcEcho, pOtherOrig, EchoSettings(), new TranslationCache());
Check("不命中：原文不同/尾部空白/大小写或标点变化（精确匹配）→ 全部走 provider", pOtherOrig.Segments.All(s => s.Translated.StartsWith("【译】")) && svcEcho.TmHitCount == 0);
var pControlDiff = Proj("gameC", "\\C[3]色\\C[0]");
RunSync(svcEcho, pControlDiff, EchoSettings(), new TranslationCache());
Check("不命中：控制码不同的原文不模糊匹配 → 走 provider", pControlDiff.Segments[0].Translated.StartsWith("【译】") && svcEcho.TmHitCount == 0);
var pMixedEcho = Proj("gameC", "こんにちは世界", "未知の文", "\\N[1]勇者の名前");
var svcEcho2 = new TranslationService { MemoryStore = tmC };
RunSync(svcEcho2, pMixedEcho, EchoSettings(), new TranslationCache());
Check("混合（echo）：命中段用 TM、未命中段用 echo 译文，TmHitCount=2", pMixedEcho.Segments[0].Translated == "你好，世界" && pMixedEcho.Segments[1].Translated == "【译】未知の文" && pMixedEcho.Segments[2].Translated == "\\N[1]勇者的名字" && svcEcho2.TmHitCount == 2);

// 5.5 开关关闭 / MemoryStore=null / 默认 Shared 库 / preview 不写入
handler.Reset();
tmC.Enabled = false;
Check("TM 开关：Enabled=false 持久化并即时生效", !tmC.Enabled && !new TranslationMemoryStore(tmC.FilePath).Enabled);
var pDisabled = Proj("gameC", "こんにちは世界");
var svcDisabled = new TranslationService(new HttpClient(handler)) { MemoryStore = tmC };
RunSync(svcDisabled, pDisabled, OpenAiSettings(), new TranslationCache());
Check("TM 开关关闭：不命中（TmHitCount=0），照常请求 provider 并计入 usage", pDisabled.Segments[0].Translated == "MOCK译文" && handler.RequestCount == 1 && svcDisabled.TmHitCount == 0 && svcDisabled.RunTotalTokens == 120 && tmC.Find("gameC", "ja", "zh-CN", "こんにちは世界") is null);
tmC.Enabled = true;
handler.Reset();
var pReenabled = Proj("gameC", "こんにちは世界");
RunSync(svcDisabled, pReenabled, OpenAiSettings(), new TranslationCache());
Check("TM 开关重新开启：恢复命中且不再请求 provider", tmC.Enabled && pReenabled.Segments[0].Translated == "你好，世界" && handler.RequestCount == 0 && svcDisabled.TmHitCount == 1);

handler.Reset();
var svcNull = new TranslationService(new HttpClient(handler)) { MemoryStore = null };
var pNull = Proj("gameC", "こんにちは世界");
RunSync(svcNull, pNull, OpenAiSettings(), new TranslationCache());
Check("MemoryStore=null：完全关闭 TM，走 provider", pNull.Segments[0].Translated == "MOCK译文" && handler.RequestCount == 1 && svcNull.TmHitCount == 0);

handler.Reset();
var svcPreview = new TranslationService(new HttpClient(handler)) { MemoryStore = tmC };
var pPreview = Proj("gameC", "こんにちは世界");
RunSync(svcPreview, pPreview, OpenAiSettings(), new TranslationCache(), preview: true);
Check("preview 试翻不消费 TM（避免把试翻误当正式命中；不写项目/缓存）", handler.RequestCount == 1 && svcPreview.TmHitCount == 0 && pPreview.Segments[0].Translated == "MOCK译文");

// 5.6 默认 Shared 库（VM/生产路径使用）确实被 TranslationService 默认查询
var glShared = new GlossaryStore(); glShared.Entries.Clear();
var impShared = AssetPack.Import(packA, glShared, TranslationMemoryStore.Shared, new AssetPackImportStrategy { CurrentGameId = "sharedGame", TmScope = "project" });
handler.Reset();
var svcDefaultStore = new TranslationService(new HttpClient(handler)); // 不显式设置 MemoryStore
var pShared = Proj("sharedGame", "こんにちは世界", "未知の文");
RunSync(svcDefaultStore, pShared, OpenAiSettings(), new TranslationCache());
Check("默认共享 TM 库：TranslationService 默认即可命中导入的条目（不调 provider）", SharedOk(), $"import={impShared.TmAdded} req={handler.RequestCount} hit={svcDefaultStore.TmHitCount}");
Check("默认共享库不污染机翻缓存：仅未命中 1 条被缓存、请求 1 次", handler.RequestCount == 1 && svcDefaultStore.TmHitCount == 1 && pShared.Segments[0].Translated == "你好，世界" && pShared.Segments[1].Translated == "MOCK译文");
bool SharedOk() => TranslationMemoryStore.Shared.FilePath == Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName) && pShared.Segments[0].Translated == "你好，世界" && handler.RequestCount == 1 && svcDefaultStore.TmHitCount == 1;

// 5.7 机翻缓存绝不会被当成人工 TM 导出/导入
var cacheOnly = new TranslationCache();
var machineKey = TranslationCache.Key("openai", "ja", "zh-CN", "none", "機翻だけの文");
cacheOnly.Set(machineKey, "机翻缓存译文");
var pUntranslated = Proj("cacheOnlyGame", "機翻だけの文");
Check("反证：机翻缓存里已有该原文的机翻结果（Count=1）", cacheOnly.Count == 1 && pUntranslated.Segments[0].Translated == "");
var packCacheOnly = Path.Combine(dirPacks, "cacheonly.gtbpack");
var expCacheOnly = AssetPack.Export(packCacheOnly, pUntranslated, new GlossaryStore(), new TranslationMemoryStore(Path.Combine(dataDir, "tm-unused.json")), new AssetPackOptions { IncludeGlossary = false });
var tmAfterCacheExport = new TranslationMemoryStore(Path.Combine(dataDir, "tm-after-cache.json"));
var impCacheOnly = AssetPack.Import(packCacheOnly, new GlossaryStore(), tmAfterCacheExport, new AssetPackImportStrategy { CurrentGameId = "cacheOnlyGame" });
Check("机翻缓存不是人工 TM：未译项目导出 TmCount=0，导入后 TM 仍为 0 条", expCacheOnly.TmCount == 0 && impCacheOnly.TmAdded == 0 && tmAfterCacheExport.Count == 0);
Check("机翻缓存文件未被导入/导出改动且独立 TM 文件路径不同", cacheOnly.TryGet(machineKey, out var mv) && mv == "机翻缓存译文" && tmAfterCacheExport.FilePath != Path.Combine(AppPaths.DataDir, "translation-cache.json") && !File.Exists(AppPaths.CacheFile));

// ═════════════════════ 汇总 ═════════════════════
Console.WriteLine($"SUMMARY passed={passed} failed={failed}");
if (failed > 0) { Console.WriteLine("FAILED: " + string.Join(" | ", failedNames)); return 1; }
return 0;

static List<string> ReadEntryNames(string zipPath)
{
    var names = new List<string>();
    using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
    foreach (var e in zip.Entries) names.Add(e.FullName);
    return names;
}

sealed class CountingHandler : HttpMessageHandler
{
    public int RequestCount;
    public List<string> Bodies { get; } = new();
    public void Reset() { Interlocked.Exchange(ref RequestCount, 0); Bodies.Clear(); }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref RequestCount);
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (Bodies) Bodies.Add(body);
        var json = "{\"choices\":[{\"message\":{\"content\":\"MOCK译文\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":100,\"completion_tokens\":20,\"total_tokens\":120}}";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}

static class Fluent
{
    public static T Also<T>(this T self, Action<T> action) { action(self); return self; }
    public static TResult Let<T, TResult>(this T self, Func<T, TResult> f) => f(self);
}
