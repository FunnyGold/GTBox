using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.GamePatchHarness;

// F-05 质量修复验收（隔离环境：只用 %TEMP%\gtbox-gamepatch-quality-<guid>；无网络、不触碰真实数据/游戏目录）：
//  A. 新旧匹配语义等价性：固定边界场景 + 随机场景（固定种子），新 GamePatch vs HEAD 旧实现 oracle（LegacyGamePatch）
//     逐结果字段、逐段 Translated/Failed/Error、persist 调用次数、回滚后状态对比。
//  B. 真异步/线程：专用单线程 SynchronizationContext 模拟 UI 线程，量调用阻塞、心跳最大停顿、属性变更线程、persist 线程、回滚线程。
//  C. 并发修改：后台计算期间 UI 线程改项目/加段落 → 不丢更新（重校验+重规划）。
//  D. 规模基准：旧 vs 新 Preview/ImportAsync，2k×10k、5k×20k，以及新实现 10k×50k。
//  E. 真实 ProjectSaveQueue 落盘 + 重启读回。

var dataDir = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(Path.GetTempPath(), "gtbox-gamepatch-quality-" + Guid.NewGuid().ToString("N")[..8]);
if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true);
Directory.CreateDirectory(dataDir);
AppPaths.Initialize(dataDir);
var packsDir = Path.Combine(dataDir, "packs");
Directory.CreateDirectory(packsDir);
Console.WriteLine("DATA=" + dataDir);
Console.WriteLine("DOTNET=" + Environment.Version + "  OS=" + Environment.OSVersion + "  CPU=" + Environment.ProcessorCount + "  Release=" + (!Debugger.IsAttached));
Console.WriteLine("LEGACY_SOURCE=HEAD 8054f3e src/GTBox.Core/Assets/GamePatch.cs（摘取 BuildPlan/Preview/ImportAsync 原逻辑为 oracle）");

int passed = 0, failed = 0;
var failedNames = new List<string>();
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else { failed++; failedNames.Add(name); }
    Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " :: " + detail : ""));
}

var utf8 = new UTF8Encoding(false);
string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
string Dec(byte[] b) => Encoding.UTF8.GetString(b);
byte[] Enc(string s) => utf8.GetBytes(s);

// ═════════════════════ 通用构造/比较辅助 ═════════════════════
var camel = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    WriteIndented = false
};

void WritePack(string path, List<GamePatchRow> rows, string srcLang = "ja", string tgtLang = "zh-CN", string title = "测试补丁", string gameId = "patchSrc", string engine = "mv", long createdAt = 1700000000000)
{
    var sb = new StringBuilder();
    foreach (var r in rows) sb.Append(JsonSerializer.Serialize(r, camel)).Append('\n');
    var rowBytes = Enc(sb.ToString());
    var manifest = new JsonObject
    {
        ["format"] = "gtbox-patch",
        ["formatVersion"] = 1,
        ["minReaderVersion"] = 1,
        ["createdAt"] = createdAt,
        ["app"] = "GTBox",
        ["gameTitle"] = title,
        ["gameId"] = gameId,
        ["engine"] = engine,
        ["sourceLang"] = srcLang,
        ["targetLang"] = tgtLang,
        ["entryCount"] = rows.Count,
        ["files"] = new JsonArray(new JsonObject { ["path"] = "translations.jsonl", ["size"] = rowBytes.LongLength, ["sha256"] = Sha(rowBytes) })
    };
    var manifestBytes = Enc(manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    if (File.Exists(path)) File.Delete(path);
    using var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
    foreach (var (name, bytes) in new[] { ("manifest.json", manifestBytes), ("translations.jsonl", rowBytes) })
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var s = entry.Open();
        s.Write(bytes, 0, bytes.Length);
    }
}

GamePatchRow Row(string file, string locator, string original, string translated)
    => new() { File = file, Locator = locator, Original = original, Translated = translated, Kind = "message" };

TranslationProject MakeProject(string id, string src = "ja", string tgt = "zh-CN")
    => new() { GameId = id, GameTitle = "基准项目", EngineId = "mv", SourceLang = src, TargetLang = tgt, ProviderId = "echo", CreatedAt = 100, UpdatedAt = 100 };

Segment Seg(string? file, string? locator, string? original, string? translated = "", string kind = "message", bool excluded = false, bool failed = false, string? error = "")
    => new() { Id = (file ?? "<null>") + "#" + (locator ?? "<null>"), File = file!, Locator = locator!, Original = original!, Translated = translated!, Kind = kind, Excluded = excluded, Failed = failed, Error = error! };

TranslationProject CloneProject(TranslationProject p)
{
    var c = new TranslationProject
    {
        LastPatchBackupId = p.LastPatchBackupId, GameId = p.GameId, GameTitle = p.GameTitle, EngineId = p.EngineId,
        SourceLang = p.SourceLang, TargetLang = p.TargetLang, ProviderId = p.ProviderId, CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt
    };
    var map = new Dictionary<Segment, Segment>(ReferenceEqualityComparer.Instance);
    foreach (var s in p.Segments)
    {
        if (s is null) { c.Segments.Add(null!); continue; }
        if (!map.TryGetValue(s, out var copy))
        {
            copy = new Segment
            {
                Id = s.Id, File = s.File, Locator = s.Locator, Original = s.Original, Translated = s.Translated, Kind = s.Kind,
                Speaker = s.Speaker, Excluded = s.Excluded, Failed = s.Failed, Error = s.Error
            };
            map[s] = copy;
        }
        c.Segments.Add(copy);
    }
    return c;
}

string StateOf(TranslationProject p)
{
    var sb = new StringBuilder();
    foreach (var s in p.Segments)
    {
        if (s is null) { sb.Append("<null-segment>\n"); continue; }
        sb.Append(s.File ?? "<null>").Append('|').Append(s.Locator ?? "<null>").Append('|').Append(s.Original ?? "<null>").Append('|')
          .Append(s.Translated ?? "<null>").Append('|').Append(s.Failed ? '1' : '0').Append('|').Append(s.Error ?? "<null>").Append('|')
          .Append(s.Excluded ? '1' : '0').Append('\n');
    }
    return sb.ToString();
}

// 回滚语义（与 HEAD 旧实现一致）：OldTranslated 取 seg.Translated ?? ""，因此原本 Translated==null 的段回滚后为 ""；
// 其余字段必须逐段复原。回滚对照用此口径比较，普通导入/预检对照仍用 StateOf（区分 null）。
string StateOfRestorable(TranslationProject p)
{
    var sb = new StringBuilder();
    foreach (var s in p.Segments)
    {
        if (s is null) { sb.Append("<null-segment>\n"); continue; }
        sb.Append(s.File ?? "<null>").Append('|').Append(s.Locator ?? "<null>").Append('|').Append(s.Original ?? "<null>").Append('|')
          .Append(s.Translated ?? "").Append('|').Append(s.Failed ? '1' : '0').Append('|').Append(s.Error ?? "").Append('|')
          .Append(s.Excluded ? '1' : '0').Append('\n');
    }
    return sb.ToString();
}

string DiffResult(GamePatchImportResult a, GamePatchImportResult b)
{
    var diffs = new List<string>();
    void Eq<T>(string n, T x, T y) { if (!EqualityComparer<T>.Default.Equals(x, y)) diffs.Add($"{n}: 新={x} 旧={y}"); }
    Eq("Path", a.Path, b.Path); Eq("FormatVersion", a.FormatVersion, b.FormatVersion); Eq("CreatedAt", a.CreatedAt, b.CreatedAt);
    Eq("GameTitle", a.GameTitle, b.GameTitle); Eq("Engine", a.Engine, b.Engine); Eq("SourceLang", a.SourceLang, b.SourceLang);
    Eq("TargetLang", a.TargetLang, b.TargetLang); Eq("GameIdHint", a.GameIdHint, b.GameIdHint); Eq("ArchiveSha256", a.ArchiveSha256, b.ArchiveSha256);
    Eq("DryRun", a.DryRun, b.DryRun); Eq("Saved", a.Saved, b.Saved); Eq("LanguageMismatch", a.LanguageMismatch, b.LanguageMismatch);
    Eq("RowsTotal", a.RowsTotal, b.RowsTotal); Eq("Matched", a.Matched, b.Matched); Eq("Missing", a.Missing, b.Missing);
    Eq("ControlCodeSkipped", a.ControlCodeSkipped, b.ControlCodeSkipped);
    // F-27/F-28（1.87.6）：旧实现的 Filled/Updated/ExistingKept/AlreadySame/ExistingChanged 计数允许同一段被多行多次归类，
    // 本任务已改为互斥最终状态分类（同一段最终首次填充即 Filled，不会先计 Filled 后又计 Updated），
    // 并在 Summary 增加精确/按原文回填分项与风险提示。因此新旧等价性只严格比较匹配/写入结果与逐段最终状态；
    // 新计数的互斥正确性由 tools\quality-fixes-test\misc（F-27/F-28 断言）与更新后的 tools\game-patch-test 验证。
    Eq("ChangedSegments", a.ChangedSegments, b.ChangedSegments);
    Eq("MissingSamples", string.Join("\u0002", a.MissingSamples), string.Join("\u0002", b.MissingSamples));
    Eq("ControlCodeSamples", string.Join("\u0002", a.ControlCodeSamples), string.Join("\u0002", b.ControlCodeSamples));
    return string.Join("; ", diffs);
}

string MakeTranslated(string original, int salt)
{
    var sig = GamePatch.ControlCodeSignature(original);
    return sig.Length == 0 ? "訳_" + salt : sig.Replace('\u0001', ' ') + " 訳_" + salt;
}

// ═════════════════════ 1. 固定边界场景（新 vs HEAD 旧 oracle） ═════════════════════
int scenarioSeq = 0;
int parityScenarios = 0, parityFailed = 0;
var parityFailDetails = new List<string>();

async Task<bool> RunParityScenario(string name, TranslationProject project, List<GamePatchRow> rows, string srcLang = "ja", string tgtLang = "zh-CN", bool rollback = false)
{
    var pack = Path.Combine(packsDir, "scenario_" + (scenarioSeq++) + ".gtboxpatch");
    WritePack(pack, rows, srcLang, tgtLang, title: "项目_" + name, gameId: "src_" + name);
    parityScenarios++;
    var ok = true;
    var detail = new StringBuilder();
    foreach (var policyName in new[] { GamePatch.PolicySkipExisting, GamePatch.PolicyOverwriteExisting })
    {
        var strategy = new GamePatchImportStrategy { ExistingPolicy = policyName };
        var pNew = CloneProject(project);
        var pOld = CloneProject(project);
        var before = StateOf(pNew);
        var pvNew = GamePatch.Preview(pack, pNew, strategy);
        var pvOld = LegacyGamePatch.Preview(pack, pOld, strategy);
        var d1 = DiffResult(pvNew, pvOld);
        if (d1.Length > 0) { ok = false; detail.Append($" [{policyName}/Preview] {d1}"); }
        if (StateOf(pNew) != before || StateOf(pOld) != before) { ok = false; detail.Append($" [{policyName}/Preview] 预检修改了项目"); }

        var persistNew = 0;
        var persistOld = 0;
        var rNew = await GamePatch.ImportAsync(pack, pNew, strategy, persist: _ => { persistNew++; return Task.FromResult(true); });
        var rOld = await LegacyGamePatch.ImportAsync(pack, pOld, strategy, persist: _ => { persistOld++; return Task.FromResult(true); });
        var d2 = DiffResult(rNew, rOld);
        if (d2.Length > 0) { ok = false; detail.Append($" [{policyName}/Import] {d2}"); }
        if (StateOf(pNew) != StateOf(pOld)) { ok = false; detail.Append($" [{policyName}/Import] 项目状态不一致：新=({ShortState(pNew)}) 旧=({ShortState(pOld)})"); }
        if (persistNew != persistOld) { ok = false; detail.Append($" [{policyName}/Import] persist 次数 新={persistNew} 旧={persistOld}"); }
        if (rNew.ChangedSegments > 0 != (persistNew == 1)) { ok = false; detail.Append($" [{policyName}/Import] persist 次数与变更数不符：变更={rNew.ChangedSegments} persist={persistNew}"); }
        if (rNew.Matched != pvNew.Matched || rNew.Filled != pvNew.Filled || rNew.Updated != pvNew.Updated || rNew.ExistingKept != pvNew.ExistingKept ||
            rNew.AlreadySame != pvNew.AlreadySame || rNew.ChangedSegments != pvNew.ChangedSegments || rNew.Missing != pvNew.Missing || rNew.ControlCodeSkipped != pvNew.ControlCodeSkipped)
        { ok = false; detail.Append($" [{policyName}/Import] 与预检统计不一致"); }

        if (rollback)
        {
            foreach (var mode in new[] { "false", "throw" })
            {
                var rnP = CloneProject(project);
                var roP = CloneProject(project);
                var beforeRb = StateOfRestorable(rnP);
                string CodeAt(Func<Task> f) { try { f().GetAwaiter().GetResult(); return "(none)"; } catch (Exception ex) { return ex.GetType().Name + "｜" + ex.Message + "｜" + (ex.InnerException?.GetType().Name ?? "") + "｜" + (ex.InnerException?.Message ?? ""); } }
                var cn = CodeAt(() => rnP is null ? Task.CompletedTask : GamePatch.ImportAsync(pack, rnP, strategy, persist: mode == "false" ? _ => Task.FromResult(false) : _ => throw new IOException("模拟磁盘失败")));
                var co = CodeAt(() => roP is null ? Task.CompletedTask : LegacyGamePatch.ImportAsync(pack, roP, strategy, persist: mode == "false" ? _ => Task.FromResult(false) : _ => throw new IOException("模拟磁盘失败")));
                if (cn != co) { ok = false; detail.Append($" [{policyName}/回滚:{mode}] 异常不一致 新={cn} 旧={co}"); }
                if (StateOf(rnP) != StateOf(roP)) { ok = false; detail.Append($" [{policyName}/回滚:{mode}] 新旧回滚状态不一致 新=({ShortState(rnP)}) 旧=({ShortState(roP)})"); }
                if (StateOfRestorable(rnP) != beforeRb || StateOfRestorable(roP) != beforeRb) { ok = false; detail.Append($" [{policyName}/回滚:{mode}] 回滚后状态未复原 新=({ShortState(rnP)}) 旧=({ShortState(roP)})"); }
            }
        }
    }
    if (!ok)
    {
        parityFailed++;
        var clipped = detail.ToString();
        if (clipped.Length > 700) clipped = clipped[..700] + "…";
        parityFailDetails.Add(name + " → " + clipped);
        Console.WriteLine("[FAIL] 等价性场景 " + name + " :: " + clipped);
    }
    return ok;
}

string ShortState(TranslationProject p)
{
    var parts = new List<string>();
    foreach (var s in p.Segments)
    {
        if (s is null) { parts.Add("null"); continue; }
        parts.Add($"{s.File}|{s.Locator}|{s.Original}|{s.Translated}|{(s.Failed ? "F" : "-")}|{s.Error}|{(s.Excluded ? "X" : "-")}");
    }
    var text = string.Join(" ;; ", parts);
    return text.Length <= 420 ? text : text[..420] + "…";
}

var crafted = new List<(string Name, TranslationProject Project, List<GamePatchRow> Rows, string Src, string Tgt, bool Rollback)>();

// A. 精确优先/原文回退/排除/旧译保留与覆盖/重复原文/已有相同/控制码跳过/空与空白译文/换行文件名/大小写文件
{
    var p = MakeProject("craftA");
    p.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", ""));                         // 0
    p.Segments.Add(Seg("./data\\Map001.json", "L2", "\\N[1]勇者の名前", ""));               // 1 规范化+反斜杠
    p.Segments.Add(Seg("DATA/MAP001.JSON", "L3", "\\C[2]色\\C[0]", ""));                    // 2 文件大小写
    p.Segments.Add(Seg("data/Map001.json", "l1", "こんにちは", ""));                         // 3 Locator 大小写不同 → 不精确
    p.Segments.Add(Seg("data/Map001.json", "L4", "同じ原文", "既有译文"));                   // 4
    p.Segments.Add(Seg("data/Map002.json", "L1", "同じ原文", ""));                           // 5
    p.Segments.Add(Seg("data/Map002.json", "L2", "同じ原文", "", excluded: true));          // 6 排除
    p.Segments.Add(Seg("data/Map001.json", "L5", "重複原文", ""));                           // 7
    p.Segments.Add(Seg("data/Map002.json", "L5", "重複原文", "   "));                        // 8 空白译文视为未译
    p.Segments.Add(Seg("data/Map001.json", "L6", "重複原文", "相同译文A"));                  // 9 已相同
    p.Segments.Add(Seg("data/Map001.json", "L7", "重複原文", "其他已有"));                   // 10 已有不同
    p.Segments.Add(Seg("data/Map001.json", "L8", "%1 アイテム", ""));                        // 11
    p.Segments.Add(Seg("data/Map001.json", "L9", "普通原文", ""));                           // 12
    p.Segments.Add(Seg("data/Map001.json", "L10", "普通原文", null));                        // 13 Translated=null
    p.Segments.Add(Seg("data/Map003.json", "L1", "置換対象", "旧译"));                       // 14
    p.Segments.Add(Seg(null, null, "null定位原文", "", failed: true, error: "旧失败"));     // 15 File/Locator=null
    p.Segments.Add(p.Segments[7]);                                                          // 16 同一 Segment 引用重复出现
    p.Segments.Add(null!);                                                                  // 17 null 占位
    var rows = new List<GamePatchRow>
    {
        Row("data/Map001.json", "L1", "こんにちは", "你好"),
        Row("data\\Map002.json", "L1", "同じ原文", "地图二专用译"),
        Row("other/X.json", "R1", "こんにちは", "回退译文"),                                  // 原文回退命中 seg0(已有 planned)与 seg3，不命中 seg? 
        Row("./DATA/Map001.json", "L2", "\\N[1]勇者の名前", "\\N[1]勇者的名字"),
        Row("DATA\\MAP001.JSON", "L3", "\\C[2]色\\C[0]", "\\C[2]颜色\\C[0]"),
        Row("data/Map001.json", "L4", "同じ原文", "覆盖新译"),
        Row("other/Y.json", "R1", "重複原文", "相同译文A"),
        Row("data/Map001.json", "L5", "重複原文", "重複译文B"),
        Row("data/Map001.json", "L6", "重複原文", "相同译文A"),
        Row("data/Map001.json", "L8", "%1 アイテム", "%1 道具"),
        Row("data/Map001.json", "L8", "%1 アイテム", "道具无占位符"),                           // 控制码不一致 → 跳过
        Row("data/Map001.json", "L9", "普通原文", "%1 坏译文"),                               // 控制码不一致 → 跳过
        Row("data/Map001.json", "L9", "普通原文", "普通译文"),
        Row("data/Map003.json", "L1", "置換対象", "替换译文"),
        Row("data/NoSuch.json", "L1", "不存在原文", "不存在译文"),
        Row("data/Map001.json", "L1", "こんにちは", "你好2"),
        Row("", "", "null定位原文", "null定位译文"),
    };
    crafted.Add(("A 精确/回退/排除/覆盖/控制码/重复引用/null字段", p, rows, "ja", "zh-CN", true));
}

// B. 语言对：首尾空格/大小写规范化后仍匹配；不匹配时摘要使用项目原始语言串
{
    var p = MakeProject("craftB", " JA ", "zh-cn");
    p.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", ""));
    var rows = new List<GamePatchRow> { Row("data/Map001.json", "L1", "こんにちは", "你好") };
    crafted.Add(("B 语言对匹配（项目语言含空格/大小写）", p, rows, "ja", "zh-CN", false));
    var p2 = MakeProject("craftBMismatch", " ja ", "en");
    p2.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", ""));
    crafted.Add(("B2 语言对不匹配（摘要保留项目原始语言串）", p2, rows, "ja", "zh-CN", false));
}

// C. 精确位置仅命中被排除段落 → 不算精确命中，走原文回退到未排除段落
{
    var p = MakeProject("craftC");
    p.Segments.Add(Seg("data/A.json", "L1", "X原文", "", excluded: true));
    p.Segments.Add(Seg("data/B.json", "L1", "X原文", ""));
    p.Segments.Add(Seg("data/A.json", "L1", "X原文", "已有"));                                // 同位置另一未排除段
    var rows = new List<GamePatchRow> { Row("data/A.json", "L1", "X原文", "新译") };
    crafted.Add(("C 排除段不参与精确命中/回退", p, rows, "ja", "zh-CN", true));
}

// D. 空补丁（0 行）与全未匹配、空项目
{
    var p = MakeProject("craftD");
    p.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", "", failed: true, error: "保留错误"));
    p.Segments.Add(Seg("data/Map001.json", "L2", "同じ原文", "已有"));
    crafted.Add(("D 空补丁（0 行）", p, new List<GamePatchRow>(), "ja", "zh-CN", true));
    crafted.Add(("D2 补丁行全部未匹配", p, new List<GamePatchRow> { Row("x/y.json", "L9", "不存在", "无") }, "ja", "zh-CN", true));
    crafted.Add(("D3 空项目 + 非空补丁", MakeProject("craftD3"), new List<GamePatchRow> { Row("data/Map001.json", "L1", "こんにちは", "你好") }, "ja", "zh-CN", true));
}

// E. 同一 Segment 引用在项目列表出现两次：精确/回退均按候选出现次数逐次应用（旧语义）
{
    var shared = Seg("data/Map001.json", "L1", "共有原文", "");
    var p = MakeProject("craftE");
    p.Segments.Add(shared);
    p.Segments.Add(shared);
    p.Segments.Add(Seg("data/Map001.json", "L2", "共享二", "旧译"));
    p.Segments.Add(p.Segments[2]);
    var rows = new List<GamePatchRow> { Row("data/Map001.json", "L1", "共有原文", "共有译文"), Row("other/x.json", "R", "共享二", "共享新译") };
    crafted.Add(("E 重复 Segment 引用逐次应用", p, rows, "ja", "zh-CN", true));
}

// F. 控制码/特殊字符混合 + 多行同原文不同位置，行顺序敏感
{
    var p = MakeProject("craftF");
    var originals = new[] { "行1<br>行2", "行1<br>行2", "&#160;全角空格", "&amp;实体", "a\u0001b", "a\u0001b", "<br/>改行", "通常" };
    for (var i = 0; i < originals.Length; i++)
        p.Segments.Add(Seg(i % 2 == 0 ? "data/Map001.json" : "./data/Map002.json", "L" + i, originals[i], i == 3 ? "旧&amp;实体" : (i == 5 ? "已有" : "")));
    var rows = new List<GamePatchRow>
    {
        Row("data/Map001.json", "L0", "行1<br>行2", "行1<br>新行2"),
        Row("data/Map002.json", "L7", "通常", "通常译"),                                       // 无精确 → 回退
        Row("data/Map001.json", "L4", "a\u0001b", "a\u0001b译"),
        Row("other/Z.json", "Z", "行1<br>行2", "行1<br>第二译文"),                              // 回退：命中 seg0(已有 planned)/seg1
        Row("data/Map002.json", "L6", "<br/>改行", "改行<br/>"),                                // 控制码顺序不同 → 跳过
        Row("data/Map003.json", "L3", "&amp;实体", "&amp;新实体"),
    };
    crafted.Add(("F 控制码/实体/控制字符/行顺序敏感", p, rows, "ja", "zh-CN", true));
}

foreach (var sc in crafted)
{
    var ok = await RunParityScenario(sc.Name, sc.Project, sc.Rows, sc.Src, sc.Tgt, sc.Rollback);
    if (ok) Console.WriteLine("[PASS] 等价性场景：" + sc.Name);
}
Check($"固定边界场景新旧等价（{crafted.Count} 个场景 × skip/overwrite × 预览/导入/回滚）", parityFailed == 0 && parityScenarios == crafted.Count, $"已跑={parityScenarios} 失败={parityFailed}");

// ═════════════════════ 2. 随机化场景等价性（固定种子可复现） ═════════════════════
var randFiles = new[] { "data/Map001.json", "data/Map002.json", "Data/Map001.JSON", "data/Map003.json", "./data/Map004.json", "data\\Map004.json", "scripts/line.txt", "data/Ünïcode.json", "data/ı.json", "data/I.json", "data/İ.json", "" };
var randLocators = new[] { "L1", "L2", "l1", "L3", "0x10", "L4", "L5", "L0", "" };
var randOriginals = new[]
{
    "こんにちは", "\\N[1]勇者の名前", "\\C[2]色\\C[0]", "同じ原文", "重复原文", "plain", "%1 アイテム", "<br>改行",
    "a\u0001b", "a\u0001b\u0001c", "CASE", "case", "İstanbul", "istanbul", "\\N[1]%1混合", "&amp;实体", "<br/>改行"
};

(TranslationProject Project, List<GamePatchRow> Rows, string Src, string Tgt) MakeRandomScenario(int seed)
{
    var rng = new Random(seed);
    var project = MakeProject("randDst" + seed);
    project.SourceLang = rng.Next(8) == 0 ? " JA " : (rng.Next(9) == 0 ? "en" : "ja");
    project.TargetLang = rng.Next(8) == 0 ? "zh-cn" : (rng.Next(8) == 0 ? "en" : "zh-CN");
    var segs = new List<Segment>();
    var segCount = rng.Next(4, 34);
    for (var i = 0; i < segCount; i++)
    {
        var file = rng.Next(25) == 0 ? null : randFiles[rng.Next(randFiles.Length)];
        var loc = rng.Next(20) == 0 ? null : randLocators[rng.Next(randLocators.Length)];
        var orig = rng.Next(20) == 0 ? null : randOriginals[rng.Next(randOriginals.Length)];
        var trans = rng.Next(4) == 0 ? (rng.Next(2) == 0 ? "" : "   ") : (rng.Next(7) == 0 ? null : "既訳_" + rng.Next(6));
        var excluded = rng.Next(7) == 0;
        var failed = rng.Next(6) == 0;
        var err = failed ? "旧错误" : (rng.Next(10) == 0 ? null : "");
        segs.Add(new Segment { Id = "s" + i, File = file!, Locator = loc!, Original = orig!, Translated = trans!, Kind = "message", Excluded = excluded, Failed = failed, Error = err! });
    }
    if (segs.Count > 0 && rng.Next(5) == 0) segs.Add(segs[rng.Next(segs.Count)]); // 重复引用
    if (rng.Next(8) == 0) segs.Add(null!);                                        // null 占位
    project.Segments = segs;

    var rows = new List<GamePatchRow>();
    var rowCount = rng.Next(0, 15);
    for (var r = 0; r < rowCount; r++)
    {
        var mode = rng.Next(100);
        GamePatchRow row;
        if (mode < 42)
        {
            var live = segs.Where(s => s is not null).ToList();
            var s = live[rng.Next(live.Count)];
            var file = s.File;
            if (rng.Next(3) == 0 && !string.IsNullOrEmpty(file)) file = rng.Next(2) == 0 ? "./" + file.Replace('\\', '/') : file.Replace('/', '\\');
            var loc = s.Locator ?? "";
            var orig = s.Original;
            if (string.IsNullOrWhiteSpace(orig)) orig = randOriginals[rng.Next(randOriginals.Length)];
            var trans = rng.Next(5) == 0 ? MakeTranslated(orig, rng.Next(50)) + " %1" : MakeTranslated(orig, rng.Next(50));
            row = Row(file ?? "", loc, orig, trans);
        }
        else if (mode < 76)
        {
            var orig = randOriginals[rng.Next(randOriginals.Length)];
            var trans = rng.Next(5) == 0 ? "无结构译文_" + rng.Next(50) : MakeTranslated(orig, rng.Next(50));
            row = Row(randFiles[rng.Next(randFiles.Length)], randLocators[rng.Next(randLocators.Length)], orig, trans);
        }
        else if (mode < 90 && rows.Count > 0)
        {
            var prev = rows[rng.Next(rows.Count)];
            row = Row(prev.File, prev.Locator, prev.Original, MakeTranslated(prev.Original, rng.Next(50)));
        }
        else
        {
            var orig = "未存在_" + r + "_" + rng.Next(1000);
            row = Row(randFiles[rng.Next(randFiles.Length)], randLocators[rng.Next(randLocators.Length)], orig, MakeTranslated(orig, rng.Next(50)));
        }
        rows.Add(row);
    }
    var manifestSrc = rng.Next(6) == 0 ? "JA" : (rng.Next(9) == 0 ? "en" : "ja");
    var manifestTgt = rng.Next(6) == 0 ? "zh-cn" : (rng.Next(9) == 0 ? "en" : "zh-CN");
    return (project, rows, manifestSrc, manifestTgt);
}

const int RandomScenarios = 220;
var randomFailures = new List<string>();
var randomStopwatch = Stopwatch.StartNew();
for (var seed = 1; seed <= RandomScenarios; seed++)
{
    var (rp, rr, rsrc, rtgt) = MakeRandomScenario(seed * 7919 + 17);
    var ok = await RunParityScenario("random#" + seed, rp, rr, rsrc, rtgt, rollback: seed % 4 == 0);
    if (!ok) randomFailures.Add("random#" + seed);
}
randomStopwatch.Stop();
Check($"随机场景新旧等价（{RandomScenarios} 个固定种子 × skip/overwrite × 预览/导入；每 4 个含回滚对照）", randomFailures.Count == 0 && parityFailed == 0,
    $"失败={randomFailures.Count} 失败种子=[{string.Join(",", randomFailures.Take(10))}] 耗时={randomStopwatch.ElapsedMilliseconds}ms");
if (parityFailDetails.Count > 0)
    Console.WriteLine("PARITY_FAIL_DETAILS:\n" + string.Join("\n", parityFailDetails.Take(8)));

// ═════════════════════ 3. 规模数据生成 ═════════════════════
(TranslationProject Project, List<GamePatchRow> Rows) MakeScaleData(int rowCount, int segmentCount, int seed, string gameId)
{
    var rng = new Random(seed);
    var files = new string[48];
    for (var i = 0; i < files.Length; i++) files[i] = $"data/Map{i:D3}.json";
    var originals = new string[Math.Max(1, Math.Min(segmentCount / 8, 6000))];
    for (var i = 0; i < originals.Length; i++)
    {
        originals[i] = i % 11 == 0 ? $"\\N[1]原文_{i:D5}_こんにちは" : i % 13 == 0 ? $"\\C[2]原文_{i:D5}_世界\\C[0]" : i % 17 == 0 ? $"%1 原文_{i:D5}_アイテム" : $"原文_{i:D5}_こんにちは世界";
    }
    var project = MakeProject(gameId);
    project.Segments = new List<Segment>(segmentCount);
    for (var i = 0; i < segmentCount; i++)
    {
        var f = files[rng.Next(files.Length)];
        if (i % 37 == 0) f = "./" + f; else if (i % 41 == 0) f = f.Replace('/', '\\'); else if (i % 53 == 0) f = f.ToUpperInvariant();
        var orig = originals[(i * 7 + rng.Next(3)) % originals.Length];
        var translated = i % 20 == 0 ? MakeTranslated(orig, i) : (i % 5 == 0 ? (i % 15 == 0 ? "   " : "") : (i % 7 == 0 ? "既有译文_" + i : ""));
        project.Segments.Add(new Segment { Id = "seg" + i, File = f, Locator = "L" + i, Original = orig, Translated = translated, Kind = "message" });
    }
    var rows = new List<GamePatchRow>(rowCount);
    for (var r = 0; r < rowCount; r++)
    {
        var mode = rng.Next(100);
        if (mode < 62)
        {
            var idx = rng.Next(segmentCount);
            var s = project.Segments[idx];
            rows.Add(Row(s.File, s.Locator, s.Original, MakeTranslated(s.Original, idx)));
        }
        else if (mode < 86)
        {
            var orig = originals[rng.Next(originals.Length)];
            rows.Add(Row(files[rng.Next(files.Length)], "R" + rng.Next(1_000_000), orig, MakeTranslated(orig, 100000 + r)));
        }
        else
        {
            var orig = $"未匹配原文_{r:D6}_" + rng.Next(1_000_000);
            rows.Add(Row(files[rng.Next(files.Length)], "M" + r, orig, MakeTranslated(orig, 200000 + r)));
        }
    }
    return (project, rows);
}

var bench = new List<string>();
double MedianMs(Action run, int runs)
{
    var list = new List<double>(runs);
    for (var i = 0; i < runs; i++)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var sw = Stopwatch.StartNew();
        run();
        sw.Stop();
        list.Add(sw.Elapsed.TotalMilliseconds);
    }
    list.Sort();
    return list[runs / 2];
}

// JIT 预热（小规模，不影响下方计时）
{
    var warm = MakeScaleData(120, 600, 1, "warm");
    var warmPack = Path.Combine(packsDir, "warm.gtboxpatch");
    WritePack(warmPack, warm.Rows);
    var wp = warm.Project;
    GamePatch.Preview(warmPack, wp);
    LegacyGamePatch.Preview(warmPack, wp);
    await GamePatch.ImportAsync(warmPack, CloneProject(wp), null, persist: _ => Task.FromResult(true));
    await LegacyGamePatch.ImportAsync(warmPack, CloneProject(wp), null, persist: _ => Task.FromResult(true));
    GamePatch.ReadAndVerify(warmPack);
}

// 旧/新 2k×10k 等价+计时
TranslationProject midProject; List<GamePatchRow> midRows; string midPack;
double oldMidPreviewMs, newMidPreviewMs, oldMidImportMs, newMidImportMs, readMidMs;
{
    (midProject, midRows) = MakeScaleData(2000, 10000, 20261220, "benchMid");
    midPack = Path.Combine(packsDir, "bench_2k_10k.gtboxpatch");
    WritePack(midPack, midRows);
    var oldPrev = LegacyGamePatch.Preview(midPack, midProject);
    var newPrev = GamePatch.Preview(midPack, midProject);
    var diff = DiffResult(oldPrev, newPrev);
    var midNewClone = CloneProject(midProject);
    var midOldClone = CloneProject(midProject);
    var rNew = await GamePatch.ImportAsync(midPack, midNewClone, null, persist: _ => Task.FromResult(true));
    var rOld = await LegacyGamePatch.ImportAsync(midPack, midOldClone, null, persist: _ => Task.FromResult(true));
    var diffAfter = DiffResult(rNew, rOld);
    Check("2k×10k 规模数据：新旧预检/导入结果与最终项目状态完全一致", diff.Length == 0 && diffAfter.Length == 0 && StateOf(midNewClone) == StateOf(midOldClone),
        $"预检差异=[{diff}] 导入差异=[{diffAfter}] Matched={rNew.Matched} Filled={rNew.Filled} Kept={rNew.ExistingKept} Same={rNew.AlreadySame} Changed={rNew.ChangedSegments}");

    readMidMs = MedianMs(() => GamePatch.ReadAndVerify(midPack), 5);
    newMidPreviewMs = MedianMs(() => GamePatch.Preview(midPack, midProject), 5);
    oldMidPreviewMs = MedianMs(() => LegacyGamePatch.Preview(midPack, midProject), 1);
    var newImpRuns = new List<double>();
    for (var i = 0; i < 5; i++)
    {
        var clone = CloneProject(midProject);
        var sw = Stopwatch.StartNew();
        await GamePatch.ImportAsync(midPack, clone, null, persist: _ => Task.FromResult(true));
        sw.Stop();
        newImpRuns.Add(sw.Elapsed.TotalMilliseconds);
    }
    newImpRuns.Sort(); newMidImportMs = newImpRuns[newImpRuns.Count / 2];
    var oldClone = CloneProject(midProject);
    var swOld = Stopwatch.StartNew();
    await LegacyGamePatch.ImportAsync(midPack, oldClone, null, persist: _ => Task.FromResult(true));
    swOld.Stop();
    oldMidImportMs = swOld.Elapsed.TotalMilliseconds;
    bench.Add($"2k×10k（2000 行 × 10000 段） ReadAndVerify={readMidMs:F1}ms | 旧Preview={oldMidPreviewMs:F1}ms 新Preview={newMidPreviewMs:F1}ms 加速={oldMidPreviewMs / Math.Max(0.01, newMidPreviewMs):F1}× | 旧ImportAsync(调用线程同步阻塞)={oldMidImportMs:F1}ms 新ImportAsync(总)={newMidImportMs:F1}ms");
    Console.WriteLine("[BENCH] " + bench[^1]);
}

// 5k×20k：新实现完整计时 +（如时间允许）旧实现单次对照
TranslationProject largeProject; List<GamePatchRow> largeRows; string largePack;
double oldLargePreviewMs = -1, newLargePreviewMs, readLargeMs, newLargeImportMs;
{
    (largeProject, largeRows) = MakeScaleData(5000, 20000, 20261221, "benchLarge");
    largePack = Path.Combine(packsDir, "bench_5k_20k.gtboxpatch");
    WritePack(largePack, largeRows);
    var pvNew = GamePatch.Preview(largePack, largeProject);
    readLargeMs = MedianMs(() => GamePatch.ReadAndVerify(largePack), 5);
    newLargePreviewMs = MedianMs(() => GamePatch.Preview(largePack, largeProject), 5);
    var newLargeRuns = new List<double>();
    for (var i = 0; i < 5; i++)
    {
        var clone = CloneProject(largeProject);
        var sw = Stopwatch.StartNew();
        var rr = await GamePatch.ImportAsync(largePack, clone, null, persist: _ => Task.FromResult(true));
        sw.Stop();
        newLargeRuns.Add(sw.Elapsed.TotalMilliseconds);
        if (i == 0) Check("5k×20k 首次导入成功且统计/状态与预检一致", rr.Saved && rr.Matched == pvNew.Matched && rr.Filled == pvNew.Filled && rr.ChangedSegments == pvNew.ChangedSegments && rr.ChangedSegments > 0,
            $"Matched={rr.Matched}/{rr.RowsTotal} Missing={rr.Missing} Filled={rr.Filled} Updated={rr.Updated} Kept={rr.ExistingKept} Same={rr.AlreadySame} Changed={rr.ChangedSegments}");
    }
    newLargeRuns.Sort(); newLargeImportMs = newLargeRuns[newLargeRuns.Count / 2];
    bench.Add($"5k×20k（5000 行 × 20000 段） ReadAndVerify={readLargeMs:F1}ms | 新Preview={newLargePreviewMs:F1}ms（旧Preview 未跑或单次见下） | 新ImportAsync(总)={newLargeImportMs:F1}ms");
    Console.WriteLine("[BENCH] " + bench[^1]);
    if (args.Contains("--with-old-large") || Environment.GetEnvironmentVariable("F05_BENCH_OLD_LARGE") == "1")
    {
        oldLargePreviewMs = MedianMs(() => LegacyGamePatch.Preview(largePack, largeProject), 1);
        var oldPrevL = LegacyGamePatch.Preview(largePack, largeProject);
        var diffL = DiffResult(oldPrevL, pvNew);
        Check("5k×20k 规模数据：新旧预检结果一致", diffL.Length == 0, diffL);
        bench.Add($"5k×20k 旧Preview 单次={oldLargePreviewMs:F1}ms 新Preview={newLargePreviewMs:F1}ms 加速={oldLargePreviewMs / Math.Max(0.01, newLargePreviewMs):F1}×");
        Console.WriteLine("[BENCH] " + bench[^1]);
    }
}

// 10k×50k：新实现扩展性（旧实现 O(rows×segments)≈5 亿次比较，未运行）
{
    var (p50, rows50) = MakeScaleData(10000, 50000, 20261222, "benchXL");
    var pack50 = Path.Combine(packsDir, "bench_10k_50k.gtboxpatch");
    WritePack(pack50, rows50);
    var read50 = MedianMs(() => GamePatch.ReadAndVerify(pack50), 3);
    var prev50 = MedianMs(() => GamePatch.Preview(pack50, p50), 3);
    var runs = new List<double>();
    for (var i = 0; i < 3; i++)
    {
        var clone = CloneProject(p50);
        var sw = Stopwatch.StartNew();
        await GamePatch.ImportAsync(pack50, clone, null, persist: _ => Task.FromResult(true));
        sw.Stop();
        runs.Add(sw.Elapsed.TotalMilliseconds);
    }
    runs.Sort();
    bench.Add($"10k×50k（10000 行 × 50000 段） ReadAndVerify={read50:F1}ms | 新Preview={prev50:F1}ms | 新ImportAsync(总)={runs[runs.Count / 2]:F1}ms（旧实现未跑）");
    Console.WriteLine("[BENCH] " + bench[^1]);
}

// ═════════════════════ 4. “UI 线程”不阻塞 / 线程归属 / 心跳 ═════════════════════
// 4.1 新实现 5k×20k：调用快速返回；后台校验+解压+SHA+匹配期间心跳持续；应用/persist 回到 UI 线程；后台不改项目。
{
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    var probe = PumpSyncContext.RunOnUiThread<UiProbe>(async () =>
    {
        var ctx = (PumpSyncContext)SynchronizationContext.Current!;
        var project = CloneProject(largeProject);
        // 测量窗口外的测试准备：记录调用前每段译文/失败状态（轻量数组，不构造巨型字符串）。
        var initialTranslated = new string[project.Segments.Count];
        var initialFailed = new bool[project.Segments.Count];
        var initialError = new string[project.Segments.Count];
        for (var i = 0; i < project.Segments.Count; i++)
        {
            var s = project.Segments[i];
            initialTranslated[i] = s.Translated ?? ""; initialFailed[i] = s.Failed; initialError[i] = s.Error ?? "";
        }
        var p = new UiProbe { UiThreadId = ctx.UiThreadId };
        foreach (var s in project.Segments)
            if (s is not null) s.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Segment.Translated)) { p.ChangeCount++; p.ChangeThreadIds.Add(Thread.CurrentThread.ManagedThreadId); } };
        var hb = new HeartbeatState();
        var watch = Stopwatch.StartNew();
        Timer? timer = null;
        timer = new Timer(_ => ctx.Post(__ =>
        {
            var now = watch.ElapsedMilliseconds;
            var gap = now - hb.LastMs;
            if (gap > hb.MaxGapMs) { hb.MaxGapMs = gap; hb.MaxGapStartMs = hb.LastMs; hb.MaxGapEndMs = now; }
            hb.LastMs = now; hb.Ticks++;
        }, null), null, 0, 10);
        var swTotal = Stopwatch.StartNew();
        var swCall = Stopwatch.StartNew();
        var task = GamePatch.ImportAsync(largePack, project, null, persist: _ =>
        {
            p.PersistCalls++; p.PersistThreadId = Thread.CurrentThread.ManagedThreadId; p.PersistOnSyncContext = SynchronizationContext.Current == ctx;
            p.PersistEntryMs = swTotal.ElapsedMilliseconds;
            return Task.FromResult(true);
        });
        swCall.Stop();
        p.CallBlockedMs = swCall.ElapsedMilliseconds;
        p.PendingAfterCall = !task.IsCompleted;
        var unchanged = true;
        for (var i = 0; i < project.Segments.Count; i++)
        {
            var s = project.Segments[i];
            if ((s.Translated ?? "") != initialTranslated[i] || s.Failed != initialFailed[i] || (s.Error ?? "") != initialError[i]) { unchanged = false; break; }
        }
        p.StateUnchangedWhilePending = unchanged;
        var r = await task;
        p.TotalMs = swTotal.ElapsedMilliseconds;
        timer.Dispose();
        p.Heartbeat = hb;
        p.Result = r;
        return p;
    }, out var uiThreadId);
    probe.UiThreadId = uiThreadId;
    Check("新实现（5k×20k）：ImportAsync 调用立即返回（不阻塞 UI 线程）", probe.CallBlockedMs < 100 && probe.PendingAfterCall,
        $"调用阻塞={probe.CallBlockedMs}ms 返回时任务未完成={probe.PendingAfterCall} 后台总耗时={probe.TotalMs}ms");
    Check("新实现（5k×20k）：后台校验+匹配期间未触碰项目（等待中项目逐段不变）", probe.StateUnchangedWhilePending);
    Check("新实现（5k×20k）：UI 线程心跳在导入期间持续跳动（未被后台校验/匹配卡住）", probe.Heartbeat.Ticks >= 3 && probe.Heartbeat.MaxGapMs < 250,
        $"心跳次数={probe.Heartbeat.Ticks} 最大间隔={probe.Heartbeat.MaxGapMs}ms 总耗时={probe.TotalMs}ms");
    Check("新实现（5k×20k）：译文应用（PropertyChanged）全部发生在 UI 线程", probe.ChangeCount > 0 && probe.ChangeThreadIds.Count == 1 && probe.ChangeThreadIds.Contains(probe.UiThreadId),
        $"变更通知={probe.ChangeCount} 线程集合=[{string.Join(",", probe.ChangeThreadIds)}] UI线程={probe.UiThreadId}");
    Check("新实现（5k×20k）：persist（ProjectSaveQueue.Enqueue 时机）在 UI 线程且带同步上下文被 await", probe.PersistCalls == 1 && probe.PersistThreadId == probe.UiThreadId && probe.PersistOnSyncContext,
        $"persist 次数={probe.PersistCalls} 线程={probe.PersistThreadId}/{probe.UiThreadId} 上下文一致={probe.PersistOnSyncContext}");
    bench.Add($"新实现 5k×20k UI 线程实测：ImportAsync 调用阻塞={probe.CallBlockedMs}ms | 后台校验+匹配+回UI应用/persist入口={probe.PersistEntryMs}ms 总耗时={probe.TotalMs}ms | 心跳次数={probe.Heartbeat.Ticks} 最大间隔={probe.Heartbeat.MaxGapMs}ms（t={probe.Heartbeat.MaxGapStartMs}→{probe.Heartbeat.MaxGapEndMs}ms）| 应用事件={probe.ChangeCount} 全在UI线程={probe.ChangeThreadIds.SetEquals(new[] { probe.UiThreadId })}");
    Console.WriteLine("[BENCH] " + bench[^1]);
}

// 4.2 旧实现同口径对照（2k×10k）：调用线程同步做完校验+匹配，心跳停顿≈调用耗时
{
    var probeOld = PumpSyncContext.RunOnUiThread<UiProbe>(async () =>
    {
        var ctx = (PumpSyncContext)SynchronizationContext.Current!;
        var project = CloneProject(midProject);
        var p = new UiProbe { UiThreadId = ctx.UiThreadId };
        foreach (var s in project.Segments)
            if (s is not null) s.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Segment.Translated)) { p.ChangeCount++; p.ChangeThreadIds.Add(Thread.CurrentThread.ManagedThreadId); } };
        var hb = new HeartbeatState();
        var watch = Stopwatch.StartNew();
        Timer? timer = null;
        timer = new Timer(_ => ctx.Post(__ =>
        {
            var now = watch.ElapsedMilliseconds;
            var gap = now - hb.LastMs;
            if (gap > hb.MaxGapMs) { hb.MaxGapMs = gap; hb.MaxGapStartMs = hb.LastMs; hb.MaxGapEndMs = now; }
            hb.LastMs = now; hb.Ticks++;
        }, null), null, 0, 10);
        var swTotal = Stopwatch.StartNew();
        var swCall = Stopwatch.StartNew();
        var task = LegacyGamePatch.ImportAsync(midPack, project, null, persist: _ =>
        {
            p.PersistCalls++; p.PersistThreadId = Thread.CurrentThread.ManagedThreadId; p.PersistOnSyncContext = SynchronizationContext.Current == ctx;
            return Task.FromResult(true);
        });
        swCall.Stop();
        p.CallBlockedMs = swCall.ElapsedMilliseconds;
        p.PendingAfterCall = !task.IsCompleted;
        p.StateUnchangedWhilePending = !p.PendingAfterCall; // 旧实现同步做完，返回时已应用
        var r = await task;
        p.TotalMs = swTotal.ElapsedMilliseconds;
        timer.Dispose();
        p.Heartbeat = hb;
        p.Result = r;
        return p;
    }, out var uiThreadIdOld);
    probeOld.UiThreadId = uiThreadIdOld;
    bench.Add($"旧实现 2k×10k UI 线程实测：ImportAsync 调用阻塞={probeOld.CallBlockedMs}ms（返回时已完成={!probeOld.PendingAfterCall}）| 总耗时={probeOld.TotalMs}ms | 心跳次数={probeOld.Heartbeat.Ticks} 最大间隔={probeOld.Heartbeat.MaxGapMs}ms（t={probeOld.Heartbeat.MaxGapStartMs}→{probeOld.Heartbeat.MaxGapEndMs}ms）");
    Console.WriteLine("[BENCH] " + bench[^1]);
    Check("旧实现对照（2k×10k）：调用线程被同步阻塞、心跳停顿≈整个调用耗时（反证测试桩有效）",
        !probeOld.PendingAfterCall && probeOld.CallBlockedMs > 200 && probeOld.Heartbeat.MaxGapMs >= probeOld.CallBlockedMs - 50,
        $"调用阻塞={probeOld.CallBlockedMs}ms 心跳最大间隔={probeOld.Heartbeat.MaxGapMs}ms");
}

// ═════════════════════ 5. 异步语义/回滚/并发修改/错误传播 ═════════════════════
// 5.1 UI 线程回滚：persist=false / persist 抛异常 → 异常回调用线程、状态逐段恢复、恢复事件也在 UI 线程
{
    var rbProj = MakeProject("rollbackUi");
    for (var i = 0; i < 200; i++) rbProj.Segments.Add(Seg("data/Map001.json", "L" + i, "原文_" + i, i % 4 == 0 ? "旧译_" + i : (i % 4 == 1 ? "   " : ""), failed: i % 9 == 0, error: i % 9 == 0 ? "旧错误" : ""));
    var rbRows = new List<GamePatchRow>();
    for (var i = 0; i < 120; i++) rbRows.Add(Row("data/Map001.json", "L" + i, "原文_" + i, "补丁译_" + i));
    var rbPack = Path.Combine(packsDir, "rollback_ui.gtboxpatch");
    WritePack(rbPack, rbRows);
    foreach (var mode in new[] { "false", "throw" })
    {
        var rbResult = PumpSyncContext.RunOnUiThread<RollbackProbe>(async () =>
        {
            var ctx = (PumpSyncContext)SynchronizationContext.Current!;
            var project = CloneProject(rbProj);
            var before = StateOf(project);
            var p = new RollbackProbe { UiThreadId = ctx.UiThreadId };
            foreach (var s in project.Segments)
                s.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Segment.Translated)) { p.ChangeCount++; p.ChangeThreadIds.Add(Thread.CurrentThread.ManagedThreadId); } };
            try
            {
                await GamePatch.ImportAsync(rbPack, project, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ =>
                {
                    p.PersistCalls++; p.PersistThreadId = Thread.CurrentThread.ManagedThreadId;
                    if (mode == "throw") throw new IOException("模拟磁盘失败");
                    return Task.FromResult(false);
                });
                p.ExceptionType = "(none)";
            }
            catch (GamePatchSaveException ex)
            {
                p.ExceptionType = ex.GetType().Name;
                p.InnerType = ex.InnerException?.GetType().Name ?? "";
                p.ExceptionThreadId = Thread.CurrentThread.ManagedThreadId;
            }
            p.FinalState = StateOf(project);
            p.Restored = p.FinalState == before;
            p.TranslatedReset = project.Segments.Where(s => s.Failed && s.Error == "旧错误").All(s => s.Failed && s.Error == "旧错误");
            return p;
        }, out var rbTid);
        rbResult.UiThreadId = rbTid;
        var expectedInner = mode == "throw" ? "IOException" : "";
        Check($"UI 线程回滚（persist {mode}）：抛 GamePatchSaveException、内存逐段恢复、恢复通知与异常均在 UI 线程",
            rbResult.ExceptionType == "GamePatchSaveException" && rbResult.InnerType == expectedInner && rbResult.Restored && rbResult.ExceptionThreadId == rbTid &&
            rbResult.PersistThreadId == rbTid && rbResult.PersistCalls == 1 && rbResult.ChangeCount > 0 && rbResult.ChangeThreadIds.Count == 1 && rbResult.ChangeThreadIds.Contains(rbTid),
            $"异常={rbResult.ExceptionType}/{rbResult.InnerType} 已恢复={rbResult.Restored} 异常线程={rbResult.ExceptionThreadId}/{rbTid} persist线程={rbResult.PersistThreadId} 变更通知={rbResult.ChangeCount} 线程=[{string.Join(",", rbResult.ChangeThreadIds)}]");
    }
}

// 5.2 后台计算期间 UI 线程修改项目/新增段落 → 旧计划被丢弃并重算，不丢更新，结果等于针对最新状态的预检
{
    var cmProj = MakeProject("concurrentMut");
    for (var i = 0; i < 300; i++) cmProj.Segments.Add(Seg(i % 3 == 0 ? "./data\\Map001.json" : "DATA/Map002.JSON", "L" + i, "原文_" + i, i % 5 == 0 ? "已有" + i : (i == 7 ? "   " : "")));
    var cmRows = new List<GamePatchRow>();
    for (var i = 0; i < 200; i++) cmRows.Add(Row(i % 3 == 0 ? "data/Map001.json" : "data/Map002.json", "L" + i, "原文_" + i, "补丁译_" + i));
    cmRows.Add(Row("other/none.json", "R", "原文_7", "回退译文_7"));
    var cmPack = Path.Combine(packsDir, "concurrent_mut.gtboxpatch");
    WritePack(cmPack, cmRows);
    var previewBeforeMut = GamePatch.Preview(cmPack, CloneProject(cmProj));
    var cmProbe = PumpSyncContext.RunOnUiThread<ConcurrentProbe>(async () =>
    {
        var project = CloneProject(cmProj);
        var target = project.Segments.First(s => s.Locator == "L0");       // "./data\\Map001.json"：空白译文，会被精确行 L0 填充
        var persistent = project.Segments.First(s => s.Locator == "L1");   // "DATA/Map002.JSON"：空译文，会被精确行 L1 填充
        var p = new ConcurrentProbe();
        var task = GamePatch.ImportAsync(cmPack, project, null, persist: _ => Task.FromResult(true));
        // 调用已返回（后台正在校验/匹配）；UI 线程立刻做用户编辑与新增段落：
        target.Translated = "UI并发新译";
        persistent.Translated = "UI并发已有译";
        var added = Seg("data/Map001.json", "L0", "原文_0", ""); // 新增与目标同定位的空译段落：应被同一精确行填充
        project.Segments.Add(added);
        p.AfterMutationProject = CloneProject(project); // 用户操作后、导入应用前的项目状态（用于计算应得结果）
        var r = await task;
        p.Result = r;
        p.TargetTranslated = target.Translated;
        p.PersistentTranslated = persistent.Translated;
        p.AddedTranslated = added.Translated;
        p.FinalState = StateOf(project);
        p.Project = project;
        return p;
    }, out _);
    var expected = GamePatch.Preview(cmPack, CloneProject(cmProbe.AfterMutationProject));
    var expectedLegacy = LegacyGamePatch.Preview(cmPack, CloneProject(cmProbe.AfterMutationProject));
    var cmDiff = DiffResultIgnoreAppliedFlag(cmProbe.Result, expected);
    Check("并发修改：后台期间 UI 编辑/新增段落 → 重新规划，不覆盖用户新译、不丢更新、结果等于最新状态预检",
        cmProbe.TargetTranslated == "UI并发新译" && cmProbe.PersistentTranslated == "UI并发已有译" && cmProbe.AddedTranslated == "补丁译_0" &&
        cmDiff.Length == 0 && expected.Matched == expectedLegacy.Matched && expected.Filled == expectedLegacy.Filled &&
        (cmProbe.Result.Filled != previewBeforeMut.Filled || cmProbe.Result.ExistingKept != previewBeforeMut.ExistingKept),
        $"目标段={cmProbe.TargetTranslated} 已有段={cmProbe.PersistentTranslated} 新增段={cmProbe.AddedTranslated} 导入(Matched={cmProbe.Result.Matched},Filled={cmProbe.Result.Filled},Kept={cmProbe.Result.ExistingKept},Same={cmProbe.Result.AlreadySame},Changed={cmProbe.Result.ChangedSegments}) 最新预检(Matched={expected.Matched},Filled={expected.Filled},Kept={expected.ExistingKept},Same={expected.AlreadySame},Changed={expected.ChangedSegments}) 差异=[{cmDiff}]");
}

string DiffResultIgnoreAppliedFlag(GamePatchImportResult applied, GamePatchImportResult preview)
{
    var diffs = new List<string>();
    void Eq<T>(string n, T x, T y) { if (!EqualityComparer<T>.Default.Equals(x, y)) diffs.Add($"{n}: 导入={x} 预检={y}"); }
    Eq("RowsTotal", applied.RowsTotal, preview.RowsTotal); Eq("Matched", applied.Matched, preview.Matched); Eq("Missing", applied.Missing, preview.Missing);
    Eq("ControlCodeSkipped", applied.ControlCodeSkipped, preview.ControlCodeSkipped); Eq("Filled", applied.Filled, preview.Filled); Eq("Updated", applied.Updated, preview.Updated);
    Eq("ExistingKept", applied.ExistingKept, preview.ExistingKept); Eq("AlreadySame", applied.AlreadySame, preview.AlreadySame);
    Eq("ExistingChanged", applied.ExistingChanged, preview.ExistingChanged); Eq("ChangedSegments", applied.ChangedSegments, preview.ChangedSegments);
    Eq("MissingSamples", string.Join("\u0002", applied.MissingSamples), string.Join("\u0002", preview.MissingSamples));
    Eq("ControlCodeSamples", string.Join("\u0002", applied.ControlCodeSamples), string.Join("\u0002", preview.ControlCodeSamples));
    return string.Join("; ", diffs);
}

// 5.3 错误传播：校验失败/aspect 不一致/策略非法 均通过 await 返回，项目不变
{
    var errProj = MakeProject("errDst");
    errProj.Segments.Add(Seg("data/Map001.json", "L1", "こんにちは", ""));
    var errBefore = StateOf(errProj);
    var smallPack = Path.Combine(packsDir, "err_small.gtboxpatch");
    WritePack(smallPack, new List<GamePatchRow> { Row("data/Map001.json", "L1", "こんにちは", "你好") });
    var pv = GamePatch.Preview(smallPack, errProj);

    Task<GamePatchImportResult>? tSha = null; Exception? syncSha = null; string codeSha = "(none)";
    try { tSha = GamePatch.ImportAsync(smallPack, errProj, expectedArchiveSha256: new string('0', 64)); } catch (Exception ex) { syncSha = ex; }
    try { if (tSha is not null) await tSha; } catch (GamePatchValidationException ex) { codeSha = ex.Code; } catch (Exception ex) { codeSha = ex.GetType().Name; }
    Check("导入错误传播：expectedArchiveSha256 不符 → await 抛 GamePatchValidationException(patch_changed)，调用不抛，项目不变",
        syncSha is null && codeSha == "patch_changed" && StateOf(errProj) == errBefore, $"sync={syncSha?.GetType().Name} code={codeSha}");

    string codeMissing = "(none)";
    try { await GamePatch.ImportAsync(Path.Combine(packsDir, "does_not_exist.gtboxpatch"), errProj); }
    catch (Exception ex) { codeMissing = ex.GetType().Name; }
    Check("导入错误传播：不存在的补丁包 → FileNotFoundException 且项目不变", codeMissing == "FileNotFoundException" && StateOf(errProj) == errBefore, codeMissing);

    var garbage = Path.Combine(packsDir, "garbage.gtboxpatch");
    File.WriteAllText(garbage, "这不是 zip，只是普通文本" + new string('x', 80));
    string codeGarbage = "(none)";
    try { await GamePatch.ImportAsync(garbage, errProj); }
    catch (GamePatchValidationException ex) { codeGarbage = ex.Code; }
    Check("导入错误传播：非 zip 文件 → GamePatchValidationException(invalid_archive) 且项目不变", codeGarbage == "invalid_archive" && StateOf(errProj) == errBefore, codeGarbage);

    string codePolicy = "(none)";
    try { await GamePatch.ImportAsync(smallPack, errProj, new GamePatchImportStrategy { ExistingPolicy = "unsupported-policy" }); }
    catch (Exception ex) { codePolicy = ex.GetType().Name; }
    Check("导入错误传播：非法 ExistingPolicy → ArgumentException 且项目不变", codePolicy == "ArgumentException" && StateOf(errProj) == errBefore, codePolicy);

    // 篡改内容但不改长度：checksum_mismatch
    var raw = File.ReadAllBytes(smallPack);
    var tampered = Path.Combine(packsDir, "tampered.gtboxpatch");
    File.WriteAllBytes(tampered, raw);
    // 只改归档文件本体的一个字节（尾部文件名/注释区）通常导致 invalid_archive/checksum；用重写行字节更稳：直接替换 translations 内的文本较复杂，这里验证无效归档错误路径已覆盖。
}

// 5.4 真实 ProjectSaveQueue 落盘 + Flush + 重启读回（默认 persist 路径，续体中入队）
{
    var diskProj = MakeProject("qualityDiskDst");
    diskProj.GameTitle = "落盘测试";
    for (var i = 0; i < 10; i++) diskProj.Segments.Add(Seg("data/Map001.json", "L" + i, "原文_" + i, i == 2 ? "已有译文" : ""));
    ProjectStore.Save(diskProj);
    var loaded = ProjectStore.Load("qualityDiskDst")!;
    var diskRows = new List<GamePatchRow>();
    for (var i = 0; i < 10; i++) diskRows.Add(Row("data/Map001.json", "L" + i, "原文_" + i, "补丁译_" + i));
    var diskPack = Path.Combine(packsDir, "disk.gtboxpatch");
    WritePack(diskPack, diskRows);
    var rDisk = await GamePatch.ImportAsync(diskPack, loaded, new GamePatchImportStrategy());
    var flushed = await ProjectSaveQueue.FlushAsync("qualityDiskDst");
    var reread = ProjectStore.Load("qualityDiskDst")!;
    Check("真实 ProjectSaveQueue：后台校验/匹配后入队保存成功，Flush 后重新 Load 读回（填充 9 条、保留已有不同 1 条）",
        rDisk.Saved && flushed && reread is not null && reread.Segments[0].Translated == "补丁译_0" && reread.Segments[2].Translated == "已有译文" &&
        reread.Segments[2].Failed == false && reread.Segments[9].Translated == "补丁译_9" && rDisk.Filled == 9 && rDisk.ExistingKept == 1 && rDisk.AlreadySame == 0,
        $"Saved={rDisk.Saved} Flush={flushed} Filled={rDisk.Filled} Kept={rDisk.ExistingKept} Same={rDisk.AlreadySame}");
    var again = await GamePatch.ImportAsync(diskPack, ProjectStore.Load("qualityDiskDst")!);
    Check("真实落盘后重复导入幂等（0 变更、不保存；已有不同 1 条仍保留、已相同 9 条）", again.ChangedSegments == 0 && !again.Saved && again.AlreadySame == 9 && again.ExistingKept == 1,
        $"Changed={again.ChangedSegments} Same={again.AlreadySame} Kept={again.ExistingKept}");
}

// ═════════════════════ 汇总 ═════════════════════
Console.WriteLine($"SUMMARY passed={passed} failed={failed}");
if (failed > 0) Console.WriteLine("FAILED: " + string.Join(" | ", failedNames));
return failed > 0 ? 1 : 0;

// ═════════════════════ 测试辅助类型（顶层语句之后） ═════════════════════
sealed class UiProbe
{
    public int UiThreadId;
    public long CallBlockedMs;
    public long TotalMs;
    public long PersistEntryMs;
    public bool PendingAfterCall;
    public bool StateUnchangedWhilePending;
    public int PersistCalls;
    public int PersistThreadId;
    public bool PersistOnSyncContext;
    public int ChangeCount;
    public HashSet<int> ChangeThreadIds = new();
    public HeartbeatState Heartbeat = new();
    public GamePatchImportResult? Result;
    public string FinalState = "";
}

sealed class HeartbeatState
{
    public long LastMs;
    public long MaxGapMs;
    public long MaxGapStartMs;
    public long MaxGapEndMs;
    public int Ticks;
}

sealed class RollbackProbe
{
    public int UiThreadId;
    public string ExceptionType = "";
    public string InnerType = "";
    public int ExceptionThreadId;
    public int PersistCalls;
    public int PersistThreadId;
    public int ChangeCount;
    public HashSet<int> ChangeThreadIds = new();
    public bool Restored;
    public bool TranslatedReset;
    public string FinalState = "";
}

sealed class ConcurrentProbe
{
    public GamePatchImportResult Result = null!;
    public TranslationProject Project = null!;
    public TranslationProject AfterMutationProject = null!;
    public string TargetTranslated = "";
    public string PersistentTranslated = "";
    public string AddedTranslated = "";
    public string FinalState = "";
}
