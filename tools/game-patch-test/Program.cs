using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Storage;

// 可分享汉化补丁包 .gtboxpatch 隔离验收：只用 %TEMP%\gtbox-gamepatch-<guid> 临时数据目录；
// 无网络、无真实 Key、不触碰 H 真实数据/游戏目录；不修改任何真实游戏文件。
var dataDir = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(Path.GetTempPath(), "gtbox-gamepatch-" + Guid.NewGuid().ToString("N")[..8]);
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
List<string> EntryNames(string zipPath)
{
    var list = new List<string>();
    using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
    foreach (var e in zip.Entries) list.Add(e.FullName);
    return list;
}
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
    if (entries.TryGetValue("translations.jsonl", out var tb))
    {
        man["files"] = new JsonArray(new JsonObject { ["path"] = "translations.jsonl", ["size"] = tb.LongLength, ["sha256"] = Sha(tb) });
        man["entryCount"] = Dec(tb).Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(l => !string.IsNullOrWhiteSpace(l));
    }
    entries["manifest.json"] = Enc(man.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
}
List<JsonObject> ReadRows(string packPath)
    => Dec(ReadEntry(packPath, "translations.jsonl")).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!.AsObject()).ToList();
byte[] RowsBytes(List<JsonObject> rows)
    => Enc(string.Join("\n", rows.Select(r => r.ToJsonString())) + (rows.Count > 0 ? "\n" : ""));

TranslationProject MakeProject(string id, string title = "接收项目", string src = "ja", string tgt = "zh-CN")
    => new() { GameId = id, GameTitle = title, EngineId = "mv", SourceLang = src, TargetLang = tgt, ProviderId = "echo", CreatedAt = 100, UpdatedAt = 100 };
Segment Seg(string file, string locator, string original, string translated = "", string kind = "message", bool excluded = false, bool failed = false, string error = "")
{
    var s = new Segment { Id = file + "#" + locator, File = file, Locator = locator, Original = original, Translated = translated, Kind = kind, Excluded = excluded, Failed = failed, Error = error };
    return s;
}
TranslationProject CloneProject(TranslationProject p, string? newId = null)
{
    var c = new TranslationProject { GameId = newId ?? p.GameId, GameTitle = p.GameTitle, EngineId = p.EngineId, SourceLang = p.SourceLang, TargetLang = p.TargetLang, UpdatedAt = p.UpdatedAt };
    foreach (var s in p.Segments)
        c.Segments.Add(new Segment { Id = s.Id, File = s.File, Locator = s.Locator, Original = s.Original, Translated = s.Translated, Kind = s.Kind, Excluded = s.Excluded, Failed = s.Failed, Error = s.Error });
    return c;
}
string StateOf(TranslationProject p)
    => string.Join("\n", p.Segments.Select(s => $"{s.File}|{s.Locator}|{s.Original}|{s.Translated}|{s.Failed}|{s.Error}|{s.Excluded}"));

var packsDir = Path.Combine(dataDir, "packs");
Directory.CreateDirectory(packsDir);

// ═════════════════════ 1. 源项目 + 导出 ═════════════════════
var source = MakeProject("patchSrc", "分享游戏标题");
source.UpdatedAt = 5000;
source.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", "你好"));
source.Segments.Add(Seg("data/Map001.json", "L2", "\\N[1]勇者の名前", "\\N[1]勇者的名字"));
source.Segments.Add(Seg("data/Map001.json", "L3", "既存の文", "补丁译文-skip"));
source.Segments.Add(Seg("data/Map001.json", "L4", "上書きの文", "补丁译文-overwrite"));
source.Segments.Add(Seg("data/Map001.json", "L5", "同じ訳の文", "相同译文"));
source.Segments.Add(Seg("data/Map002.json", "L1", "同じ原文", "地图二专用译"));
source.Segments.Add(Seg("data/Map001.json", "L9", "重复原文", "第一处"));
source.Segments.Add(Seg("data/Map001.json", "L10", "重复原文", "第一处"));
source.Segments.Add(Seg("data/Map001.json", "L11", "未翻訳", ""));
source.Segments.Add(Seg("data/Map001.json", "L12", "空訳", "   "));
source.Segments.Add(Seg("data/Map001.json", "L13", "制御なし原文", "\\N[1]多了控制码"));
source.Segments.Add(Seg("data/Map001.json", "L14", "\\C[2]色\\C[0]", "\\C[2]颜色\\C[0]"));
source.Segments.Add(Seg("C:\\Users\\secret\\game\\Map003.json", "L1", "絶対パス原文", "不应导出"));
source.Segments.Add(Seg("data/Map001.json", "L15", "除外原文", "排除译文", excluded: true));
source.Segments.Add(Seg("data/Map001.json", "L20", "重複定位", "旧重复"));
source.Segments.Add(Seg("data/Map001.json", "L20", "重複定位", "新重复"));

var pack = Path.Combine(packsDir, "share.gtboxpatch");
var exp = GamePatch.Export(pack, source);
Console.WriteLine("EXPORT=" + exp.Summary);
Check("导出：文件存在、大小与结果一致、摘要 SHA 一致", File.Exists(pack) && new FileInfo(pack).Length == exp.Bytes && exp.ArchiveSha256 == Sha(File.ReadAllBytes(pack)));
Check("导出：ZIP 白名单仅 manifest.json + translations.jsonl（manifest 在首位）", EntryNames(pack).SequenceEqual(new[] { "manifest.json", "translations.jsonl" }));
var all = ReadAllEntries(pack);
var manifest = JsonNode.Parse(Dec(all["manifest.json"]))!.AsObject();
Check("manifest：format=gtbox-patch、版本 1、minReader 1、app=GTBox", (string?)manifest["format"] == "gtbox-patch" && (int)manifest["formatVersion"]! == 1 && (int)manifest["minReaderVersion"]! == 1 && (string?)manifest["app"] == "GTBox");
Check("manifest：元数据（游戏标题/引擎/语言对/GameId 仅提示）", (string?)manifest["gameTitle"] == "分享游戏标题" && (string?)manifest["engine"] == "mv" && (string?)manifest["sourceLang"] == "ja" && (string?)manifest["targetLang"] == "zh-CN" && (string?)manifest["gameId"] == "patchSrc" && (long)manifest["createdAt"]! > 0);
var fileRef = manifest["files"]!.AsArray().Single()!;
Check("manifest.files：translations.jsonl 大小与 SHA-256 吻合", (string?)fileRef["path"] == "translations.jsonl" && (long)fileRef["size"]! == all["translations.jsonl"].LongLength && (string?)fileRef["sha256"] == Sha(all["translations.jsonl"]));
var rows = ReadRows(pack);
Check("导出：只含已译非空行，10 行（未译/空白/排除/控制码不一致/绝对路径/重复定位均按规则处理）", rows.Count == 10 && exp.RowCount == 10 && (int)manifest["entryCount"]! == 10, "rows=" + rows.Count);
Check("导出：所有行原文/译文非空白", rows.All(r => !string.IsNullOrWhiteSpace((string?)r["original"]) && !string.IsNullOrWhiteSpace((string?)r["translated"])));
Check("导出：不含未译/空译/排除/控制码不一致/绝对路径原文", !Dec(all["translations.jsonl"]).Contains("未翻訳") && !Dec(all["translations.jsonl"]).Contains("空訳") && !Dec(all["translations.jsonl"]).Contains("除外原文") && !Dec(all["translations.jsonl"]).Contains("制御なし原文") && !Dec(all["translations.jsonl"]).Contains("絶対パス原文"));
Check("导出：绝对路径/用户目录/数据目录均未泄露到包内", !Dec(all["translations.jsonl"]).Contains("Users") && !Dec(all["translations.jsonl"]).Contains("secret") && !Dec(all["translations.jsonl"]).Contains("C:") && !Dec(all["manifest.json"]).Contains(dataDir) && !Dec(all["translations.jsonl"]).Contains(dataDir));
Check("导出：跳过计数（空 2、排除 1、控制码不一致 1、不安全路径 1、去重 1）", exp.SkippedEmpty == 2 && exp.SkippedExcluded == 1 && exp.SkippedControlCodeMismatch == 1 && exp.SkippedUnsafePath == 1 && exp.DuplicatesRemoved == 1, $"empty={exp.SkippedEmpty} excl={exp.SkippedExcluded} ctrl={exp.SkippedControlCodeMismatch} unsafe={exp.SkippedUnsafePath} dup={exp.DuplicatesRemoved}");
var dupRows = rows.Where(r => (string?)r["original"] == "重複定位").ToList();
Check("导出：同 File+Locator+Original 去重保留靠后的已译条目（新重复）", dupRows.Count == 1 && (string?)dupRows[0]!["translated"] == "新重复");
Check("导出：控制码原样保留（\\N[1] / \\C[2]…\\C[0]）", rows.Any(r => (string?)r["original"] == "\\N[1]勇者の名前" && (string?)r["translated"] == "\\N[1]勇者的名字") && rows.Any(r => (string?)r["original"] == "\\C[2]色\\C[0]" && (string?)r["translated"] == "\\C[2]颜色\\C[0]"));
Check("导出：每行包含 Original/Translated/File/Locator/Kind 且 File 均为安全相对路径", rows.All(r => r["original"] is not null && r["translated"] is not null && r["file"] is not null && r["locator"] is not null && r["kind"] is not null && !((string)r["file"]!).StartsWith("/") && !((string)r["file"]!).Contains(":") && !((string)r["file"]!).Split('/').Contains("..")));
var sortedKeys = rows.Select(r => ((string)r["file"]!).ToLowerInvariant() + "\u0001" + ((string)r["locator"]!).PadLeft(40, '0') + "\u0001" + (string)r["original"]!).ToList();
var expectedOrder = rows.OrderBy(r => (string)r["file"]!, StringComparer.OrdinalIgnoreCase).ThenBy(r => (string)r["locator"]!, StringComparer.Ordinal).ThenBy(r => (string)r["original"]!, StringComparer.Ordinal).Select(r => ((string)r["file"]!).ToLowerInvariant() + "\u0001" + ((string)r["locator"]!).PadLeft(40, '0') + "\u0001" + (string)r["original"]!).ToList();
Check("导出：行按 File、Locator、Original 稳定排序（重复导出字节可复现）", rows.Select(r => (string)r["file"]! + "|" + (string)r["locator"]! + "|" + (string)r["original"]!).SequenceEqual(rows.OrderBy(r => (string)r["file"]!, StringComparer.OrdinalIgnoreCase).ThenBy(r => (string)r["locator"]!, StringComparer.Ordinal).ThenBy(r => (string)r["original"]!, StringComparer.Ordinal).Select(r => (string)r["file"]! + "|" + (string)r["locator"]! + "|" + (string)r["original"]!)));

var packFiltered = Path.Combine(packsDir, "map2.gtboxpatch");
var expFiltered = GamePatch.Export(packFiltered, source, new GamePatchOptions { FileFilter = "data\\Map002.json" });
Check("导出选项：FileFilter（当前地图/文件）只导出该文件条目", expFiltered.RowCount == 1 && ReadRows(packFiltered).Single()["original"]!.ToString() == "同じ原文");
var packNoHint = Path.Combine(packsDir, "nohint.gtboxpatch");
GamePatch.Export(packNoHint, source, new GamePatchOptions { IncludeGameIdHint = false });
Check("导出选项：IncludeGameIdHint=false 时 manifest.gameId 缺省/null", JsonNode.Parse(Dec(ReadEntry(packNoHint, "manifest.json")))!["gameId"] is null);
var emptyProj = MakeProject("emptySrc", "空项目");
var packEmpty = Path.Combine(packsDir, "empty.gtboxpatch");
var expEmpty = GamePatch.Export(packEmpty, emptyProj);
var emptyRead = GamePatch.ReadAndVerify(packEmpty);
Check("导出：空项目生成合法 0 行补丁（translations.jsonl 0 字节、仍列在 manifest）", expEmpty.RowCount == 0 && emptyRead.Rows.Count == 0 && ReadEntry(packEmpty, "translations.jsonl").Length == 0 && JsonNode.Parse(Dec(ReadEntry(packEmpty, "manifest.json")))!["files"]!.AsArray().Count == 1);
var expOver = GamePatch.Export(pack, source);
Check("导出：覆盖已有包原子替换、无临时残留", expOver.RowCount == 10 && Directory.GetFiles(packsDir, "*.tmp").Length == 0 && GamePatch.ReadAndVerify(pack).Rows.Count == 10);
Check("导出：不含 API Key 字段/翻译缓存内容（包内只有补丁行与元数据）", !Dec(all["translations.jsonl"]).Contains("apiKey") && !Dec(all["manifest.json"]).Contains("apiKey") && !Dec(all["translations.jsonl"]).Contains("\\\\N[1]多了控制码"));

// 导出源写入项目文件，供后续"保存冲突"测试复用
Check("导出：不写游戏文件（源项目非 ProjectStore 管理对象也不产生游戏目录文件）", !Directory.Exists(Path.Combine(dataDir, "game")));

// ═════════════════════ 2. 目标项目（内存）与导出/导入基础测试 ═════════════════════
TranslationProject FreshTarget(string id = "patchDst")
{
    var p = MakeProject(id);
    p.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", ""));                          // 0 精确填充
    p.Segments.Add(Seg("data/Map001.json", "L2", "\\N[1]勇者の名前", ""));                     // 1 精确填充（控制码）
    p.Segments.Add(Seg("data/Map001.json", "L3", "既存の文", "已有译文"));                      // 2 冲突保留/覆盖
    p.Segments.Add(Seg("data/Map001.json", "L4", "上書きの文", "旧译文"));                      // 3 冲突保留/覆盖
    p.Segments.Add(Seg("data/Map001.json", "L5", "同じ訳の文", "相同译文"));                    // 4 已相同
    p.Segments.Add(Seg("data/Map002.json", "L1", "同じ原文", ""));                             // 5 精确填充；不应波及 index 12 的同原文
    p.Segments.Add(Seg("data/Map001.json", "L7", "重复原文", ""));                             // 6 原文回退填充
    p.Segments.Add(Seg("data/Map002.json", "L8", "重复原文", ""));                             // 7 原文回退填充（多处）
    p.Segments.Add(Seg("data/Map003.json", "L99", "制御なし原文", ""));                        // 8 无对应补丁行（导出时已跳过）→ 保持空
    p.Segments.Add(Seg("data/Map001.json", "L14", "\\C[2]色\\C[0]", ""));                      // 9 精确填充（控制码）
    p.Segments.Add(Seg("data/Map001.json", "L20", "重複定位", "占位旧译"));                    // 10 冲突保留/覆盖为"新重复"
    p.Segments.Add(Seg("data/Map009.json", "L1", "未知の文", ""));                             // 11 补丁无此行 → 保持空
    p.Segments.Add(Seg("data/Map002.json", "L50", "こんにちは", ""));                          // 12 同原文但 File+Locator 非精确：不应被 a1 填充
    p.Segments.Add(Seg("data/Map001.json", "L99", "同じ原文", ""));                            // 13 同原文但非精确：不应被 a6 填充
    return p;
}

var target = FreshTarget();
var beforePreview = StateOf(target);
var preview = GamePatch.Preview(pack, target);
Check("预检：DryRun=true、Saved=false、不修改项目（内存逐条不变）", preview.DryRun && !preview.Saved && StateOf(target) == beforePreview);
Check("预检：元数据来自 manifest（标题/引擎/语言对/GameId 提示/SHA）", preview.GameTitle == "分享游戏标题" && preview.Engine == "mv" && preview.SourceLang == "ja" && preview.TargetLang == "zh-CN" && preview.GameIdHint == "patchSrc" && preview.ArchiveSha256 == Sha(File.ReadAllBytes(pack)));
Check("预检（skipExisting）：Matched=10、Missing=0、Filled=6、Updated=0、ExistingKept=3、AlreadySame=1、ExistingChanged=3（F-27：四类互斥，唯一命中 10 段=6+3+1；回填行二次命中已填充段不再重复计 Same）", preview.RowsTotal == 10 && preview.Matched == 10 && preview.Missing == 0 && preview.Filled == 6 && preview.Updated == 0 && preview.ExistingKept == 3 && preview.AlreadySame == 1 && preview.ExistingChanged == 3 && preview.ChangedSegments == 6 && preview.Filled + preview.Updated + preview.ExistingKept + preview.AlreadySame == 10, $"M={preview.Matched} F={preview.Filled} U={preview.Updated} K={preview.ExistingKept} S={preview.AlreadySame} EC={preview.ExistingChanged}");
Check("预检：摘要含预检/匹配/保留等可确认信息", preview.Summary.StartsWith("预检汉化补丁") && preview.Summary.Contains("补丁匹配 10/10") && preview.Summary.Contains("6 条未译将被填充") && preview.Summary.Contains("3 条已有译文将被保留"));
var previewOver = GamePatch.Preview(pack, target, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" });
Check("预检（overwriteExisting）：Filled=6、Updated=3、ExistingKept=0、AlreadySame=1、ExistingChanged=3（F-27：互斥计数，回填行二次命中已填充段不再残留 Same）", previewOver.Filled == 6 && previewOver.Updated == 3 && previewOver.ExistingKept == 0 && previewOver.AlreadySame == 1 && previewOver.ExistingChanged == 3 && previewOver.ChangedSegments == 9 && previewOver.Filled + previewOver.Updated + previewOver.ExistingKept + previewOver.AlreadySame == 10);
Check("预检：overwriteExisting 也不修改内存", StateOf(target) == beforePreview);

// 实际导入 skipExisting（persist 替身成功）
int persistCalls = 0;
var imp = await GamePatch.ImportAsync(pack, target, new GamePatchImportStrategy(), persist: _ => { persistCalls++; return Task.FromResult(true); });
var t = target.Segments;
Check("导入 skipExisting：统计与预检一致（F-27 互斥：Filled 6+Kept 3+AlreadySame 1=10 段）、Saved=true、persist 被 await 1 次", imp.Saved && !imp.DryRun && persistCalls == 1 && imp.Filled == 6 && imp.Updated == 0 && imp.ExistingKept == 3 && imp.AlreadySame == 1 && imp.ExistingChanged == 3 && imp.ChangedSegments == 6 && imp.Filled + imp.Updated + imp.ExistingKept + imp.AlreadySame == 10, imp.Summary);
Check("导入 skipExisting：精确匹配填充未译条目（含控制码原样）", t[0].Translated == "你好" && t[1].Translated == "\\N[1]勇者的名字" && t[9].Translated == "\\C[2]颜色\\C[0]" && t[5].Translated == "地图二专用译");
Check("导入 skipExisting：File+Locator 精确匹配优先，不波及同原文的非精确条目", t[5].Translated == "地图二专用译" && t[13].Translated == "" && t[0].Translated == "你好" && t[12].Translated == "");
Check("导入：重复原文无精确命中时回退按原文填充全部同原文出现处", t[6].Translated == "第一处" && t[7].Translated == "第一处" && t[8].Translated == "" && t[11].Translated == "");
Check("导入 skipExisting：已有译文不同时保留原样（t3/t4/t11）", t[2].Translated == "已有译文" && t[3].Translated == "旧译文" && t[10].Translated == "占位旧译");
Check("导入：已有译文与补丁相同不重复写入", t[4].Translated == "相同译文");
Check("导入：控制码结构保持正确（\\N[1] 与 \\C[2]…\\C[0] 与对应原文一致）", GamePatch.ControlStructurePreserved(t[1].Original, t[1].Translated) && GamePatch.ControlStructurePreserved(t[9].Original, t[9].Translated) && GamePatch.ControlStructurePreserved("\\N[1]勇者の名前", t[1].Translated));
Check("导入：摘要以已导入开头并包含匹配/新填/保留计数", imp.Summary.StartsWith("已导入汉化补丁") && imp.Summary.Contains("补丁匹配 10/10") && imp.Summary.Contains("新填充 6 条") && imp.Summary.Contains("保留已有 3"));

// 幂等：重复导入同包 skipExisting
persistCalls = 0;
var stateAfter1 = StateOf(target);
var impAgain = await GamePatch.ImportAsync(pack, target, new GamePatchImportStrategy(), persist: _ => { persistCalls++; return Task.FromResult(true); });
Check("幂等（skipExisting 重复导入）：0 填充/0 覆盖/不触发保存/数据逐条不变", impAgain.Filled == 0 && impAgain.Updated == 0 && impAgain.ChangedSegments == 0 && !impAgain.Saved && persistCalls == 0 && StateOf(target) == stateAfter1 && impAgain.ExistingKept == 3 && impAgain.AlreadySame == 7 && impAgain.Matched == 10, impAgain.Summary);

// overwriteExisting
var targetOver = FreshTarget();
var impOver = await GamePatch.ImportAsync(pack, targetOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => Task.FromResult(true));
var o = targetOver.Segments;
Check("导入 overwriteExisting：填充 6 + 覆盖 3、Saved=true、统计与预检一致（F-27 互斥：AlreadySame=1，不再与 Filled 重叠）", impOver.Saved && impOver.Filled == 6 && impOver.Updated == 3 && impOver.ExistingKept == 0 && impOver.AlreadySame == 1 && impOver.ExistingChanged == 3 && impOver.ChangedSegments == 9 && impOver.Filled + impOver.Updated + impOver.ExistingKept + impOver.AlreadySame == 10, impOver.Summary);
Check("导入 overwriteExisting：已有译文被补丁替换（L3/L4/L20）", o[2].Translated == "补丁译文-skip" && o[3].Translated == "补丁译文-overwrite" && o[10].Translated == "新重复");
Check("导入 overwriteExisting：相同译文保持、非精确同原文仍不被波及", o[4].Translated == "相同译文" && o[12].Translated == "" && o[13].Translated == "");
persistCalls = 0;
var stateOver1 = StateOf(targetOver);
var impOver2 = await GamePatch.ImportAsync(pack, targetOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => { persistCalls++; return Task.FromResult(true); });
Check("幂等（overwriteExisting 重复导入）：0 变更、不保存、数据不变、已相同 10", impOver2.ChangedSegments == 0 && impOver2.Filled == 0 && impOver2.Updated == 0 && impOver2.ExistingKept == 0 && impOver2.AlreadySame == 10 && persistCalls == 0 && !impOver2.Saved && StateOf(targetOver) == stateOver1);

// 未匹配忽略并报告 + 部分匹配
var targetPartial = MakeProject("partialDst");
targetPartial.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", ""));
targetPartial.Segments.Add(Seg("other/File.json", "X1", "存在しない文", ""));
var impPartial = await GamePatch.ImportAsync(pack, targetPartial, null, persist: _ => Task.FromResult(true));
Check("未匹配忽略并报告：仅匹配 1/10、Missing=9、Filled=1、MissingSamples 有示例", impPartial.Matched == 1 && impPartial.Missing == 9 && impPartial.Filled == 1 && impPartial.MissingSamples.Count > 0 && targetPartial.Segments[0].Translated == "你好" && targetPartial.Segments[1].Translated == "", impPartial.Summary);
var targetNone = MakeProject("noneDst");
targetNone.Segments.Add(Seg("data/X.json", "0", "完全に無関係", ""));
var impNone = await GamePatch.ImportAsync(pack, targetNone, null, persist: _ => { persistCalls++; return Task.FromResult(true); });
Check("全部未匹配：0 变更、不保存、原样忽略、Missing=10", impNone.Matched == 0 && impNone.Missing == 10 && impNone.Filled == 0 && impNone.ChangedSegments == 0 && !impNone.Saved && impNone.MissingSamples.Count == 5 && targetNone.Segments[0].Translated == "", impNone.Summary);

// 语言对不匹配
var targetLang = FreshTarget("langDst");
targetLang.TargetLang = "en";
var beforeLang = StateOf(targetLang);
var previewLang = GamePatch.Preview(pack, targetLang);
var impLang = await GamePatch.ImportAsync(pack, targetLang, null, persist: _ => { persistCalls++; return Task.FromResult(true); });
Check("语言对不匹配：预检 LanguageMismatch、0 匹配/0 填充，摘要提示语言对", previewLang.LanguageMismatch && previewLang.Matched == 0 && previewLang.Filled == 0 && previewLang.Missing == 10 && previewLang.Summary.Contains("语言对不匹配") && previewLang.Summary.Contains("ja→zh-CN"));
Check("语言对不匹配：导入 0 变更、不保存、项目原样不变", impLang.LanguageMismatch && impLang.ChangedSegments == 0 && !impLang.Saved && StateOf(targetLang) == beforeLang);
var targetSrcLang = FreshTarget("srcLangDst"); targetSrcLang.SourceLang = "en";
Check("源语言不匹配同样拒绝匹配（LanguageMismatch）", GamePatch.Preview(pack, targetSrcLang).LanguageMismatch);

// GameId 仅提示：不同 GameId 仍按原文匹配；相同/不同不影响
var otherId = FreshTarget("otherGameId");
var impOther = await GamePatch.ImportAsync(pack, otherId, null, persist: _ => Task.FromResult(true));
Check("GameId 仅提示不作信任门槛：不同 GameId 的项目仍按语言对+原文填充 6 条", impOther.GameIdHint == "patchSrc" && impOther.Filled == 6 && impOther.Saved && otherId.Segments[0].Translated == "你好");

// 补丁包在预检后被替换
var targetChanged = FreshTarget("changedDst");
var pv = GamePatch.Preview(pack, targetChanged);
var packChanged = Path.Combine(packsDir, "other.gtboxpatch");
var changedSource = MakeProject("patchSrc2", "另一来源");
changedSource.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", "另一译文"));
GamePatch.Export(packChanged, changedSource);
var changedCode = "(none)";
try { await GamePatch.ImportAsync(packChanged, targetChanged, null, persist: _ => Task.FromResult(true), expectedArchiveSha256: pv.ArchiveSha256); }
catch (GamePatchValidationException ex) { changedCode = ex.Code; }
Check("预检后包被替换：expectedArchiveSha256 不符 → patch_changed 且项目不变", changedCode == "patch_changed" && StateOf(targetChanged) == StateOf(FreshTarget()));

// ═════════════════════ 3. 坏包/篡改/越界：先拒且项目不变 ═════════════════════
var guard = FreshTarget("guardDst");
var guardState = StateOf(guard);
var guardFile = ProjectStore.PathFor("guardDst");
var guardBytesBefore = File.Exists(guardFile) ? Sha(File.ReadAllBytes(guardFile)) : "";
string MakeVariant(string name, Action<Dictionary<string, byte[]>> mutate)
{
    var e = ReadAllEntries(pack);
    mutate(e);
    var p = Path.Combine(packsDir, name);
    WriteZip(p, e);
    return p;
}
string MakeRowsVariant(string name, Func<List<JsonObject>, List<JsonObject>> mutate)
{
    var e = ReadAllEntries(pack);
    var r = Dec(e["translations.jsonl"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!.AsObject()).ToList();
    r = mutate(r);
    e["translations.jsonl"] = RowsBytes(r);
    RefreshManifest(e);
    var p = Path.Combine(packsDir, name);
    WriteZip(p, e);
    return p;
}
void ExpectReject(string name, string path, string expectedCode, GamePatchLimits? limits = null)
{
    string actual = "(none)";
    try { GamePatch.Preview(path, guard, null, limits); }
    catch (GamePatchValidationException ex) { actual = ex.Code; }
    catch (Exception ex) { actual = ex.GetType().Name + ":" + ex.Message; }
    Check($"拒绝坏包：{name} → {expectedCode}", actual == expectedCode, "实际=" + actual);
    Check("拒绝后：目标项目逐条状态不变、未写项目文件", StateOf(guard) == guardState && !File.Exists(guardFile));
}

// 篡改译文（同长度替换避免只触发 size）
var pTamper = MakeVariant("tamper.gtboxpatch", e => { e["translations.jsonl"] = Enc(Dec(e["translations.jsonl"]).Replace("你好", "恶意")); });
ExpectReject("translations.jsonl 内容被篡改（大小不变）", pTamper, "checksum_mismatch");
var pExtra = MakeVariant("extra.gtboxpatch", e => { e["evil.exe"] = Enc("MZ"); });
ExpectReject("包含未允许条目 evil.exe（可执行/资源一律拒）", pExtra, "unexpected_entry");
var pExtra2 = MakeVariant("extra2.gtboxpatch", e => { e["README.txt"] = Enc("hello"); });
ExpectReject("包含白名单外额外条目 README.txt", pExtra2, "unexpected_entry");
var pTrav = Path.Combine(packsDir, "traversal.zip");
WriteZip(pTrav, new Dictionary<string, byte[]> { ["manifest.json"] = all["manifest.json"], ["../evil.txt"] = Enc("evil") });
ExpectReject("路径穿越条目 ../evil.txt", pTrav, "path_traversal");
Check("路径穿越：未在数据目录外/上级写出 evil.txt", !File.Exists(Path.Combine(dataDir, "evil.txt")) && !File.Exists(Path.Combine(Path.GetDirectoryName(dataDir)!, "evil.txt")));
var pAbs = Path.Combine(packsDir, "abs.zip");
WriteZip(pAbs, new Dictionary<string, byte[]> { ["manifest.json"] = all["manifest.json"], ["/abs.txt"] = Enc("evil") });
ExpectReject("绝对路径条目 /abs.txt", pAbs, "path_traversal");
var pNested = MakeVariant("nested.zip", e => { e["sub/translations.jsonl"] = e["translations.jsonl"]; });
ExpectReject("目录嵌套条目 sub/translations.jsonl", pNested, "path_traversal");
// 行内路径
var pRowAbsFile = MakeRowsVariant("rowabsfile.gtboxpatch", r => { r[0]["file"] = "C:\\Windows\\System32\\evil.json"; return r; });
ExpectReject("行内 File 为绝对路径（重算哈希）", pRowAbsFile, "unsafe_path");
var pRowDotDot = MakeRowsVariant("rowdotdot.gtboxpatch", r => { r[0]["file"] = "../outside.json"; return r; });
ExpectReject("行内 File 含 .. 穿越", pRowDotDot, "unsafe_path");
var pRowSlash = MakeRowsVariant("rowslash.gtboxpatch", r => { r[0]["file"] = "/etc/passwd"; return r; });
ExpectReject("行内 File 以 / 开头", pRowSlash, "unsafe_path");
var pRowLocator = MakeRowsVariant("rowlocator.gtboxpatch", r => { r[0]["locator"] = "C:\\Users\\x\\Map001.json"; return r; });
ExpectReject("行内 Locator 像绝对路径", pRowLocator, "unsafe_path");
// 大小/数量/压缩比限制
ExpectReject("条目数超过 MaxEntries=1", pack, "too_many_entries", new GamePatchLimits { MaxEntries = 1 });
ExpectReject("归档大小超过 MaxArchiveBytes=100", pack, "archive_too_large", new GamePatchLimits { MaxArchiveBytes = 100 });
ExpectReject("单条目声明超过 MaxEntryUncompressedBytes=100", pack, "entry_too_large", new GamePatchLimits { MaxEntryUncompressedBytes = 100 });
ExpectReject("解压总量超过 MaxTotalUncompressedBytes=100", pack, "archive_too_large", new GamePatchLimits { MaxTotalUncompressedBytes = 100 });
ExpectReject("压缩比超过 MaxCompressionRatio=1", pack, "compression_ratio_exceeded", new GamePatchLimits { MaxCompressionRatio = 1 });
ExpectReject("行数超过 MaxRows=3", pack, "too_many_entries", new GamePatchLimits { MaxRows = 3 });
ExpectReject("字段长度超过 MaxFieldChars=4", pack, "field_too_long", new GamePatchLimits { MaxFieldChars = 4 });
// 版本/格式
var pVer = MakeVariant("version2.gtboxpatch", e => { var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["formatVersion"] = 2; e["manifest.json"] = Enc(m.ToJsonString()); });
ExpectReject("formatVersion=2 未来版本", pVer, "unsupported_version");
var pMinVer = MakeVariant("minver2.gtboxpatch", e => { var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["minReaderVersion"] = 2; e["manifest.json"] = Enc(m.ToJsonString()); });
ExpectReject("minReaderVersion=2", pMinVer, "unsupported_version");
var pFmt = MakeVariant("badformat.gtboxpatch", e => { var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["format"] = "gtbox-asset-pack"; e["manifest.json"] = Enc(m.ToJsonString()); });
ExpectReject("format 不是 gtbox-patch（例如把资产包当补丁）", pFmt, "bad_format");
// 损坏归档
var rawPack = File.ReadAllBytes(pack);
var pTrunc = Path.Combine(packsDir, "trunc.gtboxpatch"); File.WriteAllBytes(pTrunc, rawPack[..40]);
ExpectReject("截断的 zip", pTrunc, "invalid_archive");
var pGarbage = Path.Combine(packsDir, "garbage.gtboxpatch"); File.WriteAllText(pGarbage, "这不是 zip，只是普通文本" + new string('x', 80));
ExpectReject("非 zip 文本", pGarbage, "invalid_archive");
var pEmpty = Path.Combine(packsDir, "zero.gtboxpatch"); File.WriteAllBytes(pEmpty, Array.Empty<byte>());
ExpectReject("空文件", pEmpty, "invalid_archive");
var pNoManifest = MakeVariant("nomanifest.gtboxpatch", e => e.Remove("manifest.json"));
ExpectReject("缺少 manifest.json", pNoManifest, "missing_manifest");
var pNoRows = MakeVariant("norows.gtboxpatch", e => e.Remove("translations.jsonl"));
ExpectReject("缺少 translations.jsonl", pNoRows, "missing_entry");
var pUnlisted = MakeVariant("unlisted.gtboxpatch", e => { var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["files"] = new JsonArray(); e["manifest.json"] = Enc(m.ToJsonString()); });
ExpectReject("translations.jsonl 未列入 manifest.files", pUnlisted, "unlisted_entry");
var pBadSha = MakeVariant("badsha.gtboxpatch", e => { var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["files"]![0]!["sha256"] = "zz" + new string('0', 62); e["manifest.json"] = Enc(m.ToJsonString()); });
ExpectReject("manifest sha256 非法十六进制", pBadSha, "invalid_manifest");
var pBadManifest = MakeVariant("badmanifest.gtboxpatch", e => e["manifest.json"] = Enc("{ not json"));
ExpectReject("manifest.json 非法 JSON", pBadManifest, "invalid_manifest");
var pBadCount = MakeVariant("badcount.gtboxpatch", e => { var m = JsonNode.Parse(Dec(e["manifest.json"]))!.AsObject(); m["entryCount"] = (int)m["entryCount"]! + 1; e["manifest.json"] = Enc(m.ToJsonString()); });
ExpectReject("manifest.entryCount 与实际行数不一致", pBadCount, "count_mismatch");
// 行内容非法（均重算哈希）
var pEmptyTrans = MakeRowsVariant("emptytrans.gtboxpatch", r => { r[0]["translated"] = "   "; return r; });
ExpectReject("译文为空白的行（重算哈希）", pEmptyTrans, "invalid_row");
var pEmptyOrig = MakeRowsVariant("emptyorig.gtboxpatch", r => { r[0]["original"] = ""; return r; });
ExpectReject("原文为空白的行", pEmptyOrig, "invalid_row");
var pBadJsonLine = MakeVariant("badjsonline.gtboxpatch", e => { e["translations.jsonl"] = Enc(Dec(e["translations.jsonl"]) + "{ broken json }\n"); RefreshManifest(e); });
ExpectReject("translations.jsonl 含非法 JSON 行", pBadJsonLine, "invalid_translations");
var pBadUtf8 = MakeVariant("badutf8.gtboxpatch", e => { var b = e["translations.jsonl"]; var nb = new byte[b.Length + 2]; b.CopyTo(nb, 0); nb[^2] = 0xFF; nb[^1] = (byte)'\n'; e["translations.jsonl"] = nb; RefreshManifest(e); });
ExpectReject("translations.jsonl 非法 UTF-8 字节", pBadUtf8, "invalid_translations");
var pDupZip = Path.Combine(packsDir, "dupentries.zip");
{
    using var fs = new FileStream(pDupZip, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
    foreach (var n in new[] { "manifest.json", "manifest.json", "translations.jsonl" })
    { var en = zip.CreateEntry(n); using var s = en.Open(); var b = all[n]; s.Write(b, 0, b.Length); }
}
ExpectReject("zip 内重复条目名", pDupZip, "duplicate_entry");
Check("全部坏包拒绝后：guard 项目仍逐条不变", StateOf(guard) == guardState && !File.Exists(guardFile));

// ═════════════════════ 4. 控制码结构：跳过/不破坏 ═════════════════════
// 构造含"译文控制码与原文不一致"行的有效包（哈希已重算）：import 必须跳过该行而不是写入坏控制码
var packCtrlBad = MakeRowsVariant("ctrlbad.gtboxpatch", r =>
{
    var row = r.First(x => (string?)x["original"] == "こんにちは");
    row["translated"] = "\\N[1]坏控制码译文";
    return r;
});
var ctrlTargetSkip = MakeProject("ctrlDstSkip");
ctrlTargetSkip.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", "原有译文"));
ctrlTargetSkip.Segments.Add(Seg("data/Map001.json", "L2", "\\N[1]勇者の名前", "\\N[1]旧控制码译文"));
var pvCtrl = GamePatch.Preview(packCtrlBad, ctrlTargetSkip);
Check("控制码：预检识别译文控制码结构与原文不一致的行并跳过（ControlCodeSkipped=1、有示例）", pvCtrl.ControlCodeSkipped == 1 && pvCtrl.ControlCodeSamples.Count == 1 && pvCtrl.ControlCodeSamples[0].Contains("控制码结构不一致"));
var impCtrlSkip = await GamePatch.ImportAsync(packCtrlBad, ctrlTargetSkip, new GamePatchImportStrategy { ExistingPolicy = "skipExisting" }, persist: _ => Task.FromResult(true));
Check("控制码：skipExisting 不写入结构不一致的行，已有译文原样保留且结构未变、坏控制码未落库", ctrlTargetSkip.Segments[0].Translated == "原有译文" && ctrlTargetSkip.Segments[1].Translated == "\\N[1]旧控制码译文" && !StateOf(ctrlTargetSkip).Contains("坏控制码") && impCtrlSkip.ControlCodeSkipped == 1 && GamePatch.ControlStructurePreserved(ctrlTargetSkip.Segments[1].Original, ctrlTargetSkip.Segments[1].Translated));
var ctrlTargetOver = MakeProject("ctrlDstOver");
ctrlTargetOver.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", "原有译文"));
ctrlTargetOver.Segments.Add(Seg("data/Map001.json", "L2", "\\N[1]勇者の名前", "\\N[1]旧控制码译文"));
var impCtrlOver = await GamePatch.ImportAsync(packCtrlBad, ctrlTargetOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => Task.FromResult(true));
Check("控制码：overwriteExisting 仍跳过结构不一致行（L1 原有译文不被破坏），合法行正常覆盖且结构保持", ctrlTargetOver.Segments[0].Translated == "原有译文" && !StateOf(ctrlTargetOver).Contains("坏控制码") && impCtrlOver.ControlCodeSkipped == 1 && impCtrlOver.Updated >= 1 && ctrlTargetOver.Segments[1].Translated == "\\N[1]勇者的名字" && GamePatch.ControlStructurePreserved(ctrlTargetOver.Segments[1].Original, ctrlTargetOver.Segments[1].Translated));

// 合法补丁行纠正已有坏控制码译文：overwrite 后目标控制码结构恢复与原文一致
var ctrlFixTarget = MakeProject("ctrlFixDst");
ctrlFixTarget.Segments.Add(Seg("data/Map001.json", "L2", "\\N[1]勇者の名前", "\\N[9]损坏的旧译文"));
var impFix = await GamePatch.ImportAsync(pack, ctrlFixTarget, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => Task.FromResult(true));
Check("控制码：overwriteExisting 用结构合法的补丁译文替换旧坏译文后结构与原文一致", ctrlFixTarget.Segments[0].Translated == "\\N[1]勇者的名字" && GamePatch.ControlStructurePreserved(ctrlFixTarget.Segments[0].Original, ctrlFixTarget.Segments[0].Translated) && impFix.Updated >= 1);
Check("控制码签名：结构一致（顺序/种类/数量）返回 true，多/少/改序返回 false", GamePatch.ControlStructurePreserved("\\C[1]A\\C[0]", "\\C[1]甲\\C[0]") && !GamePatch.ControlStructurePreserved("\\C[1]A\\C[0]", "\\C[1]甲\\C[0]\\C[2]") && !GamePatch.ControlStructurePreserved("\\N[1]A", "\\N[2]甲") && !GamePatch.ControlStructurePreserved("\\C[1]A\\C[2]B", "\\C[2]甲\\C[1]乙") && GamePatch.ControlStructurePreserved("普通文本", "普通译文") && !GamePatch.ControlStructurePreserved("普通文本", "%1译文"));

// ═════════════════════ 5. 落盘持久化、失败回滚、真实保存冲突 ═════════════════════
// 5.1 真实 ProjectSaveQueue 落盘 + 重启读回
var diskTarget = FreshTarget("patchDiskDst");
diskTarget.GameTitle = "落盘测试";
ProjectStore.Save(diskTarget);
var diskLoaded = ProjectStore.Load("patchDiskDst")!;
var fakeGameDir = Path.Combine(dataDir, "fakeGame");
Directory.CreateDirectory(fakeGameDir);
var fakeMap = Path.Combine(fakeGameDir, "Map001.json");
File.WriteAllText(fakeMap, "{\"originalGameResource\":true}");
var fakeMapHash = Sha(File.ReadAllBytes(fakeMap));
var impDisk = await GamePatch.ImportAsync(pack, diskLoaded, new GamePatchImportStrategy());
Check("落盘：默认经 ProjectSaveQueue await 保存成功（Saved=true、6 条已填充）", impDisk.Saved && impDisk.Filled == 6 && diskLoaded.Segments[0].Translated == "你好");
var diskFlush = await ProjectSaveQueue.FlushAsync("patchDiskDst");
var reread = ProjectStore.Load("patchDiskDst")!;
Check("落盘：FlushAsync=true，重启（重新 Load）读回译文生效", diskFlush && reread is not null && reread!.Segments[0].Translated == "你好" && reread.Segments[1].Translated == "\\N[1]勇者的名字" && reread.Segments[9].Translated == "\\C[2]颜色\\C[0]" && reread.Segments[2].Translated == "已有译文" && reread.Segments[2].Failed == false);
Check("落盘：再次 Load 后重复导入幂等（0 变更、不保存）", (await GamePatch.ImportAsync(pack, ProjectStore.Load("patchDiskDst")!)).ChangedSegments == 0);
Check("落盘：导入不修改游戏文件（假游戏资源字节未变、无新游戏文件产生）", Sha(File.ReadAllBytes(fakeMap)) == fakeMapHash && Directory.GetFiles(fakeGameDir).Length == 1);

// 5.2 持久化回调失败/异常：回滚内存并抛 GamePatchSaveException，不假成功
var failTarget = FreshTarget("failDst");
failTarget.Segments[3].Failed = true; failTarget.Segments[3].Error = "旧错误";
var failBefore = StateOf(failTarget);
string failCode = "(none)";
var persistCallsFail = 0;
try { await GamePatch.ImportAsync(pack, failTarget, null, persist: _ => { persistCallsFail++; return Task.FromResult(false); }); }
catch (GamePatchSaveException) { failCode = "GamePatchSaveException"; }
Check("保存失败回滚：persist 返回 false → 抛 GamePatchSaveException、内存逐条（含 Failed/Error）回滚", failCode == "GamePatchSaveException" && StateOf(failTarget) == failBefore && persistCallsFail == 1 && failTarget.Segments[0].Translated == "" && failTarget.Segments[3].Failed && failTarget.Segments[3].Error == "旧错误");
failCode = "(none)";
try { await GamePatch.ImportAsync(pack, failTarget, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => throw new IOException("磁盘坏了")); }
catch (GamePatchSaveException ex) { failCode = ex.InnerException is IOException ? "GamePatchSaveException(IOException)" : "GamePatchSaveException"; }
Check("保存异常回滚：persist 抛异常 → 包装为 GamePatchSaveException、内存完全回滚、不假成功", failCode == "GamePatchSaveException(IOException)" && StateOf(failTarget) == failBefore);

// 5.3 真实项目版本冲突：另一次保存把磁盘版本推进，再导入旧基线项目 → 队列返回 false → 回滚 + 磁盘保留外部新译
var conflictProj = MakeProject("patchConflictDst");
conflictProj.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", ""));
conflictProj.Segments.Add(Seg("data/Map001.json", "L2", "\\N[1]勇者の名前", ""));
ProjectStore.Save(conflictProj);
var staleLocal = ProjectStore.Load("patchConflictDst")!;
var external = ProjectStore.Load("patchConflictDst")!;
external.Segments[0].Translated = "外部新译";
Check("冲突测试准备：外部实例保存成功", ProjectStore.Save(external));
var staleBefore = StateOf(staleLocal);
var conflictEx = "(none)";
var queueFailures = 0;
ProjectSaveQueue.ConflictDetected += OnConflict;
void OnConflict(ProjectSaveConflict _) { queueFailures++; }
try { await GamePatch.ImportAsync(pack, staleLocal, new GamePatchImportStrategy()); }
catch (GamePatchSaveException) { conflictEx = "GamePatchSaveException"; }
finally { ProjectSaveQueue.ConflictDetected -= OnConflict; }
var diskAfterConflict = ProjectStore.Load("patchConflictDst")!;
Check("真实保存冲突：旧基线导入被项目队列拒绝 → 抛 GamePatchSaveException、内存回滚、不假成功", conflictEx == "GamePatchSaveException" && StateOf(staleLocal) == staleBefore && staleLocal.Segments[0].Translated == "" && staleLocal.Segments[1].Translated == "", "conflictEx=" + conflictEx);
Check("真实保存冲突：磁盘项目未被补丁覆盖（保留外部新译，未写入补丁其余译文）", diskAfterConflict is not null && diskAfterConflict!.Segments[0].Translated == "外部新译" && diskAfterConflict.Segments[1].Translated == "");

Console.WriteLine($"SUMMARY passed={passed} failed={failed}");
if (failed > 0) { Console.WriteLine("FAILED: " + string.Join(" | ", failedNames)); return 1; }
return 0;
