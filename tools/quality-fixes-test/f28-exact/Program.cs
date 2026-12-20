using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Storage;

// F-28 可选“仅精确匹配（File+Locator）”开关回归：只用系统临时目录；不碰真实项目/游戏文件/外网/真实 Key。
Console.OutputEncoding = Encoding.UTF8;
var root = Path.Combine(Path.GetTempPath(), "GTBoxF28ExactOnlyTest-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(root);
AppPaths.Initialize(root);
int pass = 0, fail = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) { pass++; Console.WriteLine("[PASS] " + name + (detail.Length > 0 ? " | " + detail : "")); }
    else { fail++; Console.WriteLine("[FAIL] " + name + (detail.Length > 0 ? " | " + detail : "")); }
}
void SetProject(MainViewModel vm, TranslationProject p) => typeof(MainViewModel).GetProperty(nameof(MainViewModel.Project))!.SetValue(vm, p);
async Task RunInteractiveImport(MainViewModel vm)
{
    var m = typeof(MainViewModel).GetMethod("ImportGamePatchInteractiveAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
    await (Task)m.Invoke(vm, null)!;
}
string StateOf(TranslationProject p) => string.Join("\n", p.Segments.Select(s => $"{s.Id}|{s.File}|{s.Locator}|{s.Original}|{s.Translated}|{(s.Failed ? 1 : 0)}|{(s.Excluded ? 1 : 0)}"));
TranslationProject CloneProject(TranslationProject p)
{
    var c = new TranslationProject
    {
        GameId = p.GameId, GameTitle = p.GameTitle, EngineId = p.EngineId, SourceLang = p.SourceLang, TargetLang = p.TargetLang,
        ProviderId = p.ProviderId, CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt
    };
    foreach (var s in p.Segments)
        c.Segments.Add(new Segment { Id = s.Id, File = s.File, Locator = s.Locator, Original = s.Original, Translated = s.Translated, Kind = s.Kind, Speaker = s.Speaker, Excluded = s.Excluded, Failed = s.Failed, Error = s.Error });
    return c;
}
string TextOf(TranslationProject p, string id) => p.Segments.Single(s => s.Id == id).Translated;
bool Invariant(GamePatchImportResult r) =>
    r.Filled + r.Updated + r.ExistingKept + r.AlreadySame >= 0 &&
    r.Filled + r.Updated == r.ChangedSegments &&
    r.ExistingChanged == r.Updated + r.ExistingKept &&
    r.Matched == r.MatchedExact + r.MatchedByOriginalFallback &&
    r.Matched + r.Missing + r.ControlCodeSkipped == r.RowsTotal;

string Sha(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
byte[] Enc(string s) => new UTF8Encoding(false).GetBytes(s);
var packDir = Path.Combine(root, "packs");
Directory.CreateDirectory(packDir);
string MakePack(string name, params (string file, string locator, string original, string translated)[] rows)
{
    var path = Path.Combine(packDir, name + ".gtboxpatch");
    var seed = new TranslationProject
    {
        GameId = "f28-src-" + name, GameTitle = "F28-" + name, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
    };
    seed.Segments.Add(new Segment { Id = "seed", File = "Seed.json", Locator = "seed", Original = "种子", Translated = "种子译", Kind = "message" });
    GamePatch.Export(path, seed);
    var entries = new Dictionary<string, byte[]>();
    using (var zip = ZipFile.OpenRead(path))
        foreach (var e in zip.Entries)
        {
            using var ms = new MemoryStream(); using var es = e.Open(); es.CopyTo(ms); entries[e.FullName] = ms.ToArray();
        }
    var sb = new StringBuilder();
    foreach (var r in rows)
        sb.Append(new JsonObject { ["original"] = r.original, ["translated"] = r.translated, ["file"] = r.file, ["locator"] = r.locator, ["kind"] = "message" }.ToJsonString()).Append('\n');
    var tb = Enc(sb.ToString());
    entries["translations.jsonl"] = tb;
    var man = JsonNode.Parse(Encoding.UTF8.GetString(entries["manifest.json"]))!.AsObject();
    man["files"] = new JsonArray(new JsonObject { ["path"] = "translations.jsonl", ["size"] = tb.LongLength, ["sha256"] = Sha(tb) });
    man["entryCount"] = rows.Length;
    entries["manifest.json"] = Enc(man.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    if (File.Exists(path)) File.Delete(path);
    using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
    using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        foreach (var kv in entries) { var e = zip.CreateEntry(kv.Key, CompressionLevel.Optimal); using var s = e.Open(); s.Write(kv.Value, 0, kv.Value.Length); }
    return path;
}

TranslationProject MakeTarget(string id)
{
    var p = new TranslationProject { GameId = id, GameTitle = "F28-" + id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo" };
    void Add(string segId, string file, string loc, string orig, string trans) =>
        p.Segments.Add(new Segment { Id = segId, File = file, Locator = loc, Original = orig, Translated = trans, Kind = "message" });
    // s0 精确命中（File 反斜杠/大小写需规范化等价）；s1/s2 仅按原文回填候选；s3 精确命中；s4 Original 大小写不同（不得精确）；
    // s5 控制码结构不一致（匹配前跳过）。
    Add("s0", "Data\\Map001.json", "L1", "同じ", "");
    Add("s1", "Data/Map002.json", "L2", "同じ", "旧译一");
    Add("s2", "Data/Map001.json", "L3", "同じ", "旧译二");
    Add("s3", "Data/Map001.json", "L4", "別の", "");
    Add("s4", "Data/Map001.json", "L5", "SameText", "");
    Add("s5", "Data/Map001.json", "L6", "\\C[1]你好", "");
    return p;
}

try
{
    Console.WriteLine("== F-28：策略/结果默认值与接口兼容 ==");
    var defStrategy = new GamePatchImportStrategy();
    Check("策略默认：ExactOnly=false、ExistingPolicy=skipExisting（旧构造不变）", !defStrategy.ExactOnly && defStrategy.ExistingPolicy == GamePatch.PolicySkipExisting, $"ExactOnly={defStrategy.ExactOnly} policy={defStrategy.ExistingPolicy}");
    var oldStyleStrategy = new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" };
    Check("策略旧式对象初始化兼容：未写 ExactOnly 时仍为 false", !oldStyleStrategy.ExactOnly && oldStyleStrategy.ExistingPolicy == GamePatch.PolicyOverwriteExisting);
    Check("结果默认：ExactOnly=false", !new GamePatchImportResult().ExactOnly);

    var packA = MakePack("mixed-a",
        ("data/map001.json", "L1", "同じ", "新A"),
        ("Other/MapX.json", "LX", "同じ", "新A"),
        ("Data/Map002.json", "L9", "同じ", "新B"),
        ("Data/Map001.json", "L4", "別の", "新D"),
        ("Data/Map001.json", "L4", "別の", "新D2"),
        ("Data/Map001.json", "L5", "sametext", "错配"),
        ("Data/Map001.json", "L6", "\\C[1]你好", "坏\\C[2]"));

    Console.WriteLine("\n== F-28：默认 false 保持现有按原文回填行为 ==");
    {
        var tDefault = MakeTarget("f28-default");
        var before = StateOf(tDefault);
        var pvNull = GamePatch.Preview(packA, tDefault);
        var pvOldCtor = GamePatch.Preview(packA, tDefault, new GamePatchImportStrategy { ExistingPolicy = "skipExisting" });
        Check("默认 null/旧式策略：按原文回填仍工作（MatchedExact=3/回填=2/Filled=2/Kept=2/Changed=2）",
            pvNull.ExactOnly == false && pvNull.MatchedExact == 3 && pvNull.MatchedByOriginalFallback == 2 && pvNull.Matched == 5 &&
            pvNull.Filled == 2 && pvNull.Updated == 0 && pvNull.ExistingKept == 2 && pvNull.AlreadySame == 0 && pvNull.ChangedSegments == 2 && Invariant(pvNull),
            $"M={pvNull.Matched} exact={pvNull.MatchedExact} fb={pvNull.MatchedByOriginalFallback} F={pvNull.Filled} U={pvNull.Updated} K={pvNull.ExistingKept} S={pvNull.AlreadySame} C={pvNull.ChangedSegments} miss={pvNull.Missing} ctrl={pvNull.ControlCodeSkipped}");
        Check("默认 null 与旧式构造预检结果一致（不因新增字段改变现有路径）",
            pvNull.ExactOnly == pvOldCtor.ExactOnly && pvNull.Matched == pvOldCtor.Matched && pvNull.MatchedExact == pvOldCtor.MatchedExact &&
            pvNull.MatchedByOriginalFallback == pvOldCtor.MatchedByOriginalFallback && pvNull.Filled == pvOldCtor.Filled && pvNull.Updated == pvOldCtor.Updated &&
            pvNull.ExistingKept == pvOldCtor.ExistingKept && pvNull.FallbackChangedSegments == pvOldCtor.FallbackChangedSegments && pvNull.Summary == pvOldCtor.Summary);
        Check("F05 快照/规划只读：预检不改项目", StateOf(tDefault) == before);
        Check("F28 默认摘要保持原格式：无 ExactOnly 模式标签，含精确/回填分项与风险提示",
            !pvNull.Summary.Contains("仅精确匹配（File+Locator）模式") && pvNull.Summary.Contains("精确匹配(File+Locator) 3 行 / 按原文回填 2 行") && pvNull.Summary.Contains("风险提示"),
            pvNull.Summary);
        Check("F28 默认风险分项：跨文件2/位置不同2/一行多段2/同原文多译文2，回填命中3段其中预计写入1段",
            pvNull.FallbackCrossFileRows == 2 && pvNull.FallbackCrossLocatorRows == 2 && pvNull.FallbackMultiCandidateRows == 2 && pvNull.FallbackAmbiguousRows == 2 &&
            pvNull.FallbackMatchedSegments == 3 && pvNull.FallbackChangedSegments == 1 && pvNull.ExactMatchedSegments == 2 && pvNull.Missing == 1 && pvNull.ControlCodeSkipped == 1);

        var tDefImport = MakeTarget("f28-default-import");
        var imDef = await GamePatch.ImportAsync(packA, tDefImport, null, persist: _ => Task.FromResult(true));
        Check("默认导入 skipExisting：精确填充 s0/s3，泛匹配行保留 s1/s2 旧译文，s4/s5 原样",
            imDef.Saved && imDef.DryRun == false && imDef.ExactOnly == false && imDef.Filled == 2 && imDef.ExistingKept == 2 && imDef.ChangedSegments == 2 && Invariant(imDef) &&
            TextOf(tDefImport, "s0") == "新A" && TextOf(tDefImport, "s3") == "新D" && TextOf(tDefImport, "s1") == "旧译一" && TextOf(tDefImport, "s2") == "旧译二" &&
            TextOf(tDefImport, "s4") == "" && TextOf(tDefImport, "s5") == "",
            imDef.Summary);
        Check("默认导入摘要：已导入旧格式（无 ExactOnly 标签）、含风险提示", !imDef.Summary.Contains("仅精确匹配（File+Locator）模式") && imDef.Summary.Contains("风险提示") && imDef.Summary.Contains("按原文回填 2 行"), imDef.Summary);

        var tDefOver = MakeTarget("f28-default-overwrite");
        var pvDefOver = GamePatch.Preview(packA, tDefOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" });
        var imDefOver = await GamePatch.ImportAsync(packA, tDefOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => Task.FromResult(true));
        Check("默认 overwriteExisting：精确后回填覆盖同原文段 s0/s1/s2，重复精确行 s3 最终为新D2",
            pvDefOver.Filled == 2 && pvDefOver.Updated == 2 && pvDefOver.ChangedSegments == 4 && pvDefOver.FallbackChangedSegments == 3 && Invariant(pvDefOver) &&
            imDefOver.Filled == 2 && imDefOver.Updated == 2 && imDefOver.ExistingKept == 0 && imDefOver.FallbackChangedSegments == 3 && Invariant(imDefOver) &&
            TextOf(tDefOver, "s0") == "新B" && TextOf(tDefOver, "s1") == "新B" && TextOf(tDefOver, "s2") == "新B" && TextOf(tDefOver, "s3") == "新D2",
            $"F={pvDefOver.Filled} U={pvDefOver.Updated} fbChanged={pvDefOver.FallbackChangedSegments} | {imDefOver.Summary}");
    }

    Console.WriteLine("\n== F-28：ExactOnly=true 仅精确命中，跳过 Original 回退且不写段 ==");
    {
        var tExact = MakeTarget("f28-exact");
        var before = StateOf(tExact);
        var pvExact = GamePatch.Preview(packA, tExact, new GamePatchImportStrategy { ExactOnly = true });
        Check("仅精确预检：ExactOnly=true 且回填=0、未匹配=3、控制码跳过=1，行数互斥守恒",
            pvExact.ExactOnly && pvExact.MatchedExact == 3 && pvExact.MatchedByOriginalFallback == 0 && pvExact.Matched == 3 && pvExact.Missing == 3 &&
            pvExact.ControlCodeSkipped == 1 && pvExact.RowsTotal == 7 && Invariant(pvExact),
            $"M={pvExact.Matched} exact={pvExact.MatchedExact} fb={pvExact.MatchedByOriginalFallback} miss={pvExact.Missing} ctrl={pvExact.ControlCodeSkipped}");
        Check("仅精确预检：跳过后 F27 状态互斥（Filled=2/Updated=0/Kept=0/Same=0/Changed=2）且不变更项目",
            pvExact.Filled == 2 && pvExact.Updated == 0 && pvExact.ExistingKept == 0 && pvExact.AlreadySame == 0 && pvExact.ExistingChanged == 0 &&
            pvExact.ChangedSegments == 2 && pvExact.ExactMatchedSegments == 2 && StateOf(tExact) == before,
            $"F={pvExact.Filled} U={pvExact.Updated} K={pvExact.ExistingKept} S={pvExact.AlreadySame} changed={pvExact.ChangedSegments} exactSeg={pvExact.ExactMatchedSegments}");
        Check("仅精确预检：F28 回填风险字段全部归零（无回填命中/段/写入/跨文件/跨位置/多候选/多译文）",
            pvExact.FallbackMatchedSegments == 0 && pvExact.FallbackChangedSegments == 0 && pvExact.FallbackCrossFileRows == 0 && pvExact.FallbackCrossLocatorRows == 0 &&
            pvExact.FallbackMultiCandidateRows == 0 && pvExact.FallbackAmbiguousRows == 0);
        Check("仅精确摘要：明确标注“仅精确匹配（File+Locator）模式”且无回填风险提示",
            pvExact.Summary.Contains("预检汉化补丁：仅精确匹配（File+Locator）模式，未命中行不回退按原文回填；") &&
            pvExact.Summary.Contains("精确匹配(File+Locator) 3 行 / 按原文回填 0 行") && !pvExact.Summary.Contains("风险提示") &&
            pvExact.Summary.Contains("未匹配忽略 3 行"), pvExact.Summary);

        var tImport = MakeTarget("f28-exact-import");
        var imExact = await GamePatch.ImportAsync(packA, tImport, new GamePatchImportStrategy { ExactOnly = true }, persist: _ => Task.FromResult(true));
        Check("仅精确导入：只写精确命中的 s0/s3；s1/s2 旧译文与 s4/s5 未译原样保留，ExactKey 仍区分 Original 大小写",
            imExact.Saved && imExact.DryRun == false && imExact.ExactOnly && imExact.Filled == 2 && imExact.Updated == 0 && imExact.ExistingKept == 0 &&
            imExact.AlreadySame == 0 && imExact.ChangedSegments == 2 && imExact.Missing == 3 && imExact.MatchedByOriginalFallback == 0 && Invariant(imExact) &&
            TextOf(tImport, "s0") == "新A" && TextOf(tImport, "s3") == "新D" && TextOf(tImport, "s1") == "旧译一" && TextOf(tImport, "s2") == "旧译二" &&
            TextOf(tImport, "s4") == "" && TextOf(tImport, "s5") == "",
            imExact.Summary);
        Check("仅精确导入摘要：已导入含模式标注、按原文回填 0 行、已保存",
            imExact.Summary.StartsWith("已导入汉化补丁：仅精确匹配（File+Locator）模式，未命中行不回退按原文回填；") &&
            imExact.Summary.Contains("新填充 2 条、覆盖 0 条") && imExact.Summary.Contains("按原文回填 0 行") && imExact.Summary.Contains("已保存到项目文件"), imExact.Summary);
        Check("仅精确命中的精确行为与默认模式一致：s0=新A、s3=新D（首行填充），重复精确行不会重复填充",
            TextOf(tImport, "s0") == "新A" && TextOf(tImport, "s3") == "新D");

        // 幂等：已应用后再预检 ExactOnly → 0 变更、仍保留模式标注、不回退写段
        var pvAgain = GamePatch.Preview(packA, tImport, new GamePatchImportStrategy { ExactOnly = true });
        Check("仅精确再预检幂等：0 变更、s3 因重复行被保留计入 ExistingKept=1，其余精确行 AlreadySame=1，回填仍 0",
            pvAgain.ChangedSegments == 0 && pvAgain.Filled == 0 && pvAgain.Updated == 0 && pvAgain.ExistingKept == 1 && pvAgain.AlreadySame == 1 &&
            pvAgain.MatchedByOriginalFallback == 0 && pvAgain.FallbackChangedSegments == 0 && pvAgain.ExactOnly && pvAgain.Summary.Contains("仅精确匹配（File+Locator）模式"),
            pvAgain.Summary);

        var tOver = MakeTarget("f28-exact-overwrite");
        var pvOver = GamePatch.Preview(packA, tOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting", ExactOnly = true });
        var imOver = await GamePatch.ImportAsync(packA, tOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting", ExactOnly = true }, persist: _ => Task.FromResult(true));
        Check("仅精确 + overwriteExisting：不借回填覆盖 s1/s2 旧译文；精确 s0 填充、重复精确 s3 覆盖为 新D2",
            pvOver.ExactOnly && pvOver.Filled == 2 && pvOver.Updated == 0 && pvOver.ExistingKept == 0 && pvOver.ChangedSegments == 2 &&
            pvOver.FallbackMatchedSegments == 0 && pvOver.FallbackChangedSegments == 0 && pvOver.Missing == 3 && Invariant(pvOver) &&
            imOver.Saved && imOver.Filled == 2 && imOver.Updated == 0 && imOver.ExistingKept == 0 && imOver.ChangedSegments == 2 && Invariant(imOver) &&
            TextOf(tOver, "s0") == "新A" && TextOf(tOver, "s3") == "新D2" && TextOf(tOver, "s1") == "旧译一" && TextOf(tOver, "s2") == "旧译二" &&
            TextOf(tOver, "s4") == "" && TextOf(tOver, "s5") == "",
            imOver.Summary);
    }

    Console.WriteLine("\n== F-28：多候选/重复位置在 ExactOnly 下仍安全 ==");
    {
        TranslationProject MakeMulti(string id)
        {
            var p = new TranslationProject { GameId = id, GameTitle = "F28-" + id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo" };
            void Add(string segId, string file, string loc, string orig, string trans) =>
                p.Segments.Add(new Segment { Id = segId, File = file, Locator = loc, Original = orig, Translated = trans, Kind = "message" });
            Add("d1", "MapA.json", "L1", "同文", "旧A");
            Add("d2", "MapA.json", "L1", "同文", "旧A"); // 同 File+Locator+Original 的重复项目段
            Add("b1", "MapB.json", "L1", "同文", "");
            Add("c1", "MapA.json", "L2", "同文", "");
            return p;
        }
        var packB = MakePack("multi-b",
            ("mapa.json", "L1", "同文", "新1"),
            ("MapB.json", "L1", "同文", "新2"),
            ("MapC.json", "L9", "同文", "新3"),
            ("MapA.json", "L2", "同文", "新1"));

        var tDef = MakeMulti("f28-multi-default");
        var pvDef = GamePatch.Preview(packB, tDef, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" });
        Check("默认 overwrite：泛匹配行命中全部 4 段（多候选），d1/d2 重复精确段先被精确命中后仍被回填覆盖为 新3",
            pvDef.MatchedExact == 3 && pvDef.MatchedByOriginalFallback == 1 && pvDef.ExactMatchedSegments == 4 && pvDef.FallbackMatchedSegments == 4 &&
            pvDef.FallbackChangedSegments == 4 && pvDef.FallbackCrossFileRows == 1 && pvDef.FallbackCrossLocatorRows == 1 && pvDef.FallbackMultiCandidateRows == 1 &&
            pvDef.FallbackAmbiguousRows == 0 && pvDef.Filled == 2 && pvDef.Updated == 2 && pvDef.ChangedSegments == 4 && Invariant(pvDef),
            $"M={pvDef.Matched} exact={pvDef.MatchedExact} fb={pvDef.MatchedByOriginalFallback} exactSeg={pvDef.ExactMatchedSegments} fbSeg={pvDef.FallbackMatchedSegments} changed={pvDef.ChangedSegments}");
        var imDef = await GamePatch.ImportAsync(packB, tDef, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => Task.FromResult(true));
        Check("默认 overwrite 导入：4 段全部成为回填译文 新3", imDef.Saved && imDef.ChangedSegments == 4 && tDef.Segments.All(s => s.Translated == "新3"), $"d1={TextOf(tDef, "d1")} d2={TextOf(tDef, "d2")} b1={TextOf(tDef, "b1")} c1={TextOf(tDef, "c1")}");

        var tExact = MakeMulti("f28-multi-exact");
        var pvExact = GamePatch.Preview(packB, tExact, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting", ExactOnly = true });
        Check("ExactOnly overwrite：多候选回填行整行不命中（Missing=1），精确命中全部 4 段且计数互斥",
            pvExact.ExactOnly && pvExact.MatchedExact == 3 && pvExact.MatchedByOriginalFallback == 0 && pvExact.Missing == 1 && pvExact.RowsTotal == 4 &&
            pvExact.ExactMatchedSegments == 4 && pvExact.FallbackMatchedSegments == 0 && pvExact.FallbackChangedSegments == 0 &&
            pvExact.FallbackCrossFileRows == 0 && pvExact.FallbackCrossLocatorRows == 0 && pvExact.FallbackMultiCandidateRows == 0 && pvExact.FallbackAmbiguousRows == 0 &&
            pvExact.Filled == 2 && pvExact.Updated == 2 && pvExact.ChangedSegments == 4 && pvExact.Filled + pvExact.Updated == pvExact.ChangedSegments && Invariant(pvExact),
            $"M={pvExact.Matched} exact={pvExact.MatchedExact} fb={pvExact.MatchedByOriginalFallback} miss={pvExact.Missing} exactSeg={pvExact.ExactMatchedSegments} F={pvExact.Filled} U={pvExact.Updated}");
        Check("ExactOnly 多候选摘要：标注模式且无回填风险提示", pvExact.Summary.Contains("仅精确匹配（File+Locator）模式") && pvExact.Summary.Contains("按原文回填 0 行") && !pvExact.Summary.Contains("风险提示"), pvExact.Summary);
        var imExact = await GamePatch.ImportAsync(packB, tExact, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting", ExactOnly = true }, persist: _ => Task.FromResult(true));
        Check("ExactOnly overwrite 导入：重复精确段 d1/d2 均写为 新1，b1=新2，c1=新1；回填译文 新3 从未写入任何段",
            imExact.Saved && imExact.ExactOnly && imExact.ChangedSegments == 4 && TextOf(tExact, "d1") == "新1" && TextOf(tExact, "d2") == "新1" &&
            TextOf(tExact, "b1") == "新2" && TextOf(tExact, "c1") == "新1" && tExact.Segments.All(s => s.Translated != "新3"),
            $"d1={TextOf(tExact, "d1")} d2={TextOf(tExact, "d2")} b1={TextOf(tExact, "b1")} c1={TextOf(tExact, "c1")}");
        Check("ExactOnly 导入摘要：已导入模式 + 覆盖 2 条 + 无风险提示", imExact.Summary.StartsWith("已导入汉化补丁：仅精确匹配（File+Locator）模式") && imExact.Summary.Contains("新填充 2 条、覆盖 2 条") && !imExact.Summary.Contains("风险提示"), imExact.Summary);
    }

    Console.WriteLine("\n== F-28：重复精确行/仅精确包（无回填候选）安全 ==");
    {
        TranslationProject MakeDup(string id)
        {
            var p = new TranslationProject { GameId = id, GameTitle = "F28-" + id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo" };
            p.Segments.Add(new Segment { Id = "e1", File = "MapD.json", Locator = "L1", Original = "重复", Translated = "", Kind = "message" });
            p.Segments.Add(new Segment { Id = "e2", File = "MapE.json", Locator = "L1", Original = "重复", Translated = "", Kind = "message" });
            return p;
        }
        var packDup = MakePack("dup-exact",
            ("MapD.json", "L1", "重复", "译甲"),
            ("MapD.json", "L1", "重复", "译乙"));
        var tSkip = MakeDup("f28-dup-skip");
        var pvSkip = GamePatch.Preview(packDup, tSkip, new GamePatchImportStrategy { ExactOnly = true });
        Check("ExactOnly 重复精确行 + skipExisting：首行填充、次行因 skipExisting 不改写（最终互斥状态 Filled=1/Updated=0/Kept=0/Same=0/Changed=1，段去重计 1）",
            pvSkip.ExactOnly && pvSkip.MatchedExact == 2 && pvSkip.MatchedByOriginalFallback == 0 && pvSkip.ExactMatchedSegments == 1 && pvSkip.Filled == 1 && pvSkip.Updated == 0 &&
            pvSkip.ExistingKept == 0 && pvSkip.AlreadySame == 0 && pvSkip.ChangedSegments == 1 && pvSkip.Filled + pvSkip.Updated + pvSkip.ExistingKept + pvSkip.AlreadySame == 1 && Invariant(pvSkip),
            $"exact={pvSkip.MatchedExact} seg={pvSkip.ExactMatchedSegments} F={pvSkip.Filled} K={pvSkip.ExistingKept} S={pvSkip.AlreadySame} changed={pvSkip.ChangedSegments}");
        var imSkip = await GamePatch.ImportAsync(packDup, tSkip, new GamePatchImportStrategy { ExactOnly = true }, persist: _ => Task.FromResult(true));
        Check("ExactOnly 重复精确行导入 skipExisting：e1=译甲（首行生效），e2 同原文但不同文件不被回填，保持空",
            imSkip.Saved && TextOf(tSkip, "e1") == "译甲" && TextOf(tSkip, "e2") == "" && imSkip.FallbackChangedSegments == 0, $"e1={TextOf(tSkip, "e1")} e2={TextOf(tSkip, "e2")}");
        var tOver = MakeDup("f28-dup-over");
        var imOver = await GamePatch.ImportAsync(packDup, tOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting", ExactOnly = true }, persist: _ => Task.FromResult(true));
        Check("ExactOnly 重复精确行 overwriteExisting：e1 最终为次行 译乙，状态互斥为 Filled=1/Updated=0/Kept=0/Same=0/Changed=1；e2 不写",
            imOver.Saved && imOver.Filled == 1 && imOver.Updated == 0 && imOver.ExistingKept == 0 && imOver.AlreadySame == 0 && imOver.ChangedSegments == 1 &&
            imOver.MatchedExact == 2 && imOver.ExactMatchedSegments == 1 && Invariant(imOver) && TextOf(tOver, "e1") == "译乙" && TextOf(tOver, "e2") == "",
            $"F={imOver.Filled} U={imOver.Updated} K={imOver.ExistingKept} S={imOver.AlreadySame} e1={TextOf(tOver, "e1")}");

        var packOne = MakePack("single-exact", ("MapD.json", "L1", "重复", "译甲"));
        var tA = MakeDup("f28-single-default"); var tB = MakeDup("f28-single-exact");
        var pvA = GamePatch.Preview(packOne, tA); var pvB = GamePatch.Preview(packOne, tB, new GamePatchImportStrategy { ExactOnly = true });
        var imA = await GamePatch.ImportAsync(packOne, tA, null, persist: _ => Task.FromResult(true));
        var imB = await GamePatch.ImportAsync(packOne, tB, new GamePatchImportStrategy { ExactOnly = true }, persist: _ => Task.FromResult(true));
        Check("无回填候选时：默认 false 与 ExactOnly=true 译文/计数完全一致（仅 ExactOnly 标记与摘要模式标签不同）",
            !pvA.ExactOnly && pvB.ExactOnly && pvA.Matched == pvB.Matched && pvA.MatchedExact == pvB.MatchedExact && pvA.MatchedByOriginalFallback == pvB.MatchedByOriginalFallback &&
            pvA.Filled == pvB.Filled && pvA.Updated == pvB.Updated && pvA.Missing == pvB.Missing && pvA.Summary != pvB.Summary && pvB.Summary.Contains("仅精确匹配（File+Locator）模式") &&
            StateOf(tA) == StateOf(tB) && imA.Saved && imB.Saved && imA.ChangedSegments == imB.ChangedSegments && TextOf(tB, "e2") == "",
            $"default=[{pvA.Summary}] exact=[{pvB.Summary}]");
    }

    Console.WriteLine("\n== F-28：VM 属性/预览/导入/确认弹窗接线 ==");
    {
        var xamlDir = new DirectoryInfo(AppContext.BaseDirectory);
        while (xamlDir is not null && !File.Exists(Path.Combine(xamlDir.FullName, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml"))) xamlDir = xamlDir.Parent;
        var xamlPath = xamlDir is null ? "" : Path.Combine(xamlDir.FullName, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml");
        var xamlText = File.Exists(xamlPath) ? File.ReadAllText(xamlPath) : "";
        Check("XAML：补丁导入按钮附近存在双向绑定 GamePatchExactOnly 的 CheckBox（默认不勾选）",
            xamlText.Contains("x:Name=\"GamePatchExactOnlyCheckBox\"") && xamlText.Contains("IsChecked=\"{Binding GamePatchExactOnly, Mode=TwoWay}\"") && xamlText.Contains("Text=\"补丁仅精确匹配\""), xamlPath);

        var ui = new HarnessUi();
        var vm = new MainViewModel(ui);
        var changed = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Check("VM：GamePatchExactOnly 默认 false", !vm.GamePatchExactOnly);
        vm.GamePatchExactOnly = true;
        Check("VM：设置 true 触发 PropertyChanged(GamePatchExactOnly) 且值生效", vm.GamePatchExactOnly && changed.Contains(nameof(MainViewModel.GamePatchExactOnly)), string.Join(",", changed));
        changed.Clear(); vm.GamePatchExactOnly = true;
        Check("VM：相同值不重复通知", changed.Count == 0);
        var target = MakeTarget("f28-vm");
        SetProject(vm, target);
        var pvVmDefault = vm.PreviewGamePatchImport(packA);
        Check("VM PreviewGamePatchImport：会话属性为 true 时沿用 ExactOnly（回填 0、Missing=3、摘要含模式）",
            pvVmDefault.ExactOnly && pvVmDefault.MatchedByOriginalFallback == 0 && pvVmDefault.Missing == 3 && pvVmDefault.Summary.Contains("仅精确匹配（File+Locator）模式") &&
            ReferenceEquals(vm.LastGamePatchPreview, pvVmDefault) && vm.LastGamePatchSummary == pvVmDefault.Summary && StateOf(target).Contains("s1|Data/Map002.json|L2|同じ|旧译一"),
            pvVmDefault.Summary);
        var pvVmExplicitOld = vm.PreviewGamePatchImport(packA, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" });
        Check("VM PreviewGamePatchImport：显式传入未设 ExactOnly 的策略仍走默认回填（显式参数优先，旧调用兼容）",
            !pvVmExplicitOld.ExactOnly && pvVmExplicitOld.MatchedByOriginalFallback == 2 && pvVmExplicitOld.Updated == 2 && pvVmExplicitOld.FallbackChangedSegments == 3,
            $"ExactOnly={pvVmExplicitOld.ExactOnly} fb={pvVmExplicitOld.MatchedByOriginalFallback}");
        vm.GamePatchExactOnly = false;
        var pvVmFalse = vm.PreviewGamePatchImport(packA);
        Check("VM：关回 false 后预览恢复默认按原文回填（回填 2 行、风险提示）", !pvVmFalse.ExactOnly && pvVmFalse.MatchedByOriginalFallback == 2 && pvVmFalse.FallbackChangedSegments == 1 && pvVmFalse.Summary.Contains("风险提示"));
        vm.OnClosing();

        // 交互式默认模式：确认弹窗展示回填风险；用户取消则项目不变
        var pDefault = MakeTarget("f28-vm-interactive-default");
        ProjectStore.Save(pDefault);
        var loadedDefault = ProjectStore.Load(pDefault.GameId)!;
        var uiDecline = new HarnessUi { PickFileResult = packA, ConfirmResult = false };
        var vmDecline = new MainViewModel(uiDecline);
        SetProject(vmDecline, loadedDefault);
        var beforeDecline = StateOf(loadedDefault);
        await RunInteractiveImport(vmDecline);
        var confirmDefault = uiDecline.Confirms.FirstOrDefault() ?? "";
        Check("VM 交互默认模式：确认弹窗含精确/回填分项(3/2)与按原文回填风险提示，不出现仅精确模式文案；取消后项目不变",
            uiDecline.Confirms.Count == 1 && confirmDefault.Contains("精确匹配（File+Locator）3 行 / 按原文回填 2 行") && confirmDefault.Contains("风险提示：按原文回填") && confirmDefault.Contains("本次涉及：跨文件 2 行、位置(Locator)不同 2 行、一行命中多段 2 行、同原文已有多种译文 2 行") &&
            !confirmDefault.Contains("匹配模式：仅精确匹配") && StateOf(loadedDefault) == beforeDecline && uiDecline.Infos.Count == 0 && uiDecline.Errors.Count == 0 &&
            vmDecline.LastGamePatchPreview is { ExactOnly: false, MatchedByOriginalFallback: 2 },
            confirmDefault);
        vmDecline.OnClosing();

        // 交互式仅精确：确认弹窗显示模式；确认导入后只写精确命中段并保存到临时项目
        var pExact = MakeTarget("f28-vm-interactive-exact");
        ProjectStore.Save(pExact);
        var loadedExact = ProjectStore.Load(pExact.GameId)!;
        var uiAccept = new HarnessUi { PickFileResult = packA, ConfirmResult = true };
        var vmAccept = new MainViewModel(uiAccept);
        SetProject(vmAccept, loadedExact);
        vmAccept.GamePatchExactOnly = true;
        await RunInteractiveImport(vmAccept);
        var confirmExact = uiAccept.Confirms.FirstOrDefault() ?? "";
        Check("VM 交互仅精确模式：确认弹窗显示“仅精确匹配（File+Locator）”、不回退按原文回填、分项 3/0 且无风险提示",
            uiAccept.Confirms.Count == 1 && confirmExact.Contains("匹配模式：仅精确匹配（File+Locator），只接受 File+Locator+原文 精确命中的行；未精确命中的行保持未匹配、不回退按原文回填，也不会写入任何段") &&
            confirmExact.Contains("精确匹配（File+Locator）3 行 / 按原文回填 0 行") && !confirmExact.Contains("风险提示") &&
            vmAccept.LastGamePatchPreview is { ExactOnly: true, MatchedByOriginalFallback: 0 },
            confirmExact);
        Check("VM 交互仅精确模式：确认后只写精确命中的 s0/s3，s1/s2 旧译文与 s4/s5 未译保留，无错误弹窗",
            uiAccept.Errors.Count == 0 && uiAccept.Infos.Count == 1 && TextOf(loadedExact, "s0") == "新A" && TextOf(loadedExact, "s3") == "新D" &&
            TextOf(loadedExact, "s1") == "旧译一" && TextOf(loadedExact, "s2") == "旧译二" && TextOf(loadedExact, "s4") == "" && TextOf(loadedExact, "s5") == "" &&
            vmAccept.LastGamePatchImport is { Saved: true, ExactOnly: true, ChangedSegments: 2, MatchedByOriginalFallback: 0, FallbackChangedSegments: 0 },
            $"info=[{string.Join(" || ", uiAccept.Infos)}] errors=[{string.Join(" || ", uiAccept.Errors)}]");
        Check("VM 交互仅精确模式：导入提示使用含模式标注的摘要；落盘后重新加载项目 s1/s2 未被回填覆盖",
            uiAccept.Infos.Count == 1 && uiAccept.Infos[0].Contains("已导入汉化补丁：仅精确匹配（File+Locator）模式") && uiAccept.Infos[0].Contains("已保存到当前项目") &&
            ProjectStore.Load(pExact.GameId) is { } reloaded && TextOf(reloaded, "s0") == "新A" && TextOf(reloaded, "s3") == "新D" && TextOf(reloaded, "s1") == "旧译一" && TextOf(reloaded, "s2") == "旧译二",
            uiAccept.Infos.FirstOrDefault() ?? "");
        vmAccept.OnClosing();
    }
}
catch (Exception ex)
{
    fail++;
    Console.WriteLine("[FAIL] 未处理异常：" + ex);
}
finally
{
    try { if (Directory.Exists(root) && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true); } catch { }
}
Console.WriteLine();
Console.WriteLine($"SUMMARY passed={pass} failed={fail} root={root}");
return fail == 0 ? 0 : 1;

sealed class HarnessUi : IUiService
{
    public string? PickFileResult;
    public bool ConfirmResult;
    public List<string> Confirms = new();
    public List<string> Infos = new();
    public List<string> Errors = new();
    public string? PickFile(string filter, string title) => PickFileResult;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") { Confirms.Add(message); return ConfirmResult; }
    public void Info(string message) { Infos.Add(message); }
    public void Error(string message) { Errors.Add(message); }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}
