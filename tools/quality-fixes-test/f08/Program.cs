using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Translation;

// F-08 新实现并发回归 PoC（隔离临时数据，不触碰 H 真实数据/外网/真实 Key）：
// 场景 A：多轮成功导入（新增术语 + 覆盖更新未锁定术语），后台“翻译线程”持续调用
//         SnapshotEntries / ActiveFor / Protect / RefreshIfChanged，另有 SaveOrThrow 写入线程；
//         验证读取端只会看到导入前或导入后的完整术语表（成员指纹、Protect 结果），无半列表/异常。
// 场景 B：落盘失败的导入（glossary.json 路径被目录占用）在并发读取下回滚；
//         验证读取端只看到导入前的完整表，失败后内存/磁盘/TM 均回到导入前状态。
// 场景 C：DryRun 并发前后不改内存、磁盘、TM。

var baseDir = args.Length > 0
    ? Path.GetFullPath(args[0])
    : Path.Combine(Path.GetTempPath(), "gtbox-f08-new-" + Guid.NewGuid().ToString("N")[..8]);
if (Directory.Exists(baseDir)) Directory.Delete(baseDir, true);
Directory.CreateDirectory(baseDir);

int passed = 0, failed = 0;
var failedNames = new List<string>();
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else { failed++; failedNames.Add(name); }
    Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " :: " + detail : ""));
}

const int BaseCount = 400;
const int UpdateCount = 60;
const int Rounds = 6;
const int NewPerRound = 1200;
const int FailBaseCount = 200;
const int FailUpdateCount = 40;
const int FailNewCount = 1500;
var limits = new AssetPackLimits
{
    MaxArchiveBytes = 64L * 1024 * 1024,
    MaxEntryUncompressedBytes = 64L * 1024 * 1024,
    MaxTotalUncompressedBytes = 64L * 1024 * 1024,
    MaxGlossaryEntries = 30000
};

Console.WriteLine("=== 场景 A：成功导入循环 + 并发读取/保存 ===");
var dirA = Path.Combine(baseDir, "success");
Directory.CreateDirectory(dirA);
AppPaths.Initialize(dirA);
if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(dirA), StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("AppPaths 隔离目录设置失败：" + AppPaths.DataDir);

var glossary = new GlossaryStore();
var model = BuildBaseModel(BaseCount);
ApplyModelToEntries(glossary, model, "手填");
glossary.SaveOrThrow();
var tm = new TranslationMemoryStore(Path.Combine(dirA, "tm.json"));

var state = new ProbeState();
AddAllowed(state, model);
var stopwatch = Stopwatch.StartNew();
const int Readers = 6;
var threads = new List<Thread>();
for (var t = 0; t < Readers; t++)
{
    var mode = t < 3 ? 0 : t < 5 ? 1 : 2;   // 0: Snapshot+ActiveFor；1: Snapshot+Protect；2: RefreshIfChanged+Snapshot
    var th = new Thread(() => ReaderLoop(state, glossary, mode, refreshEnabled: true))
    { IsBackground = true, Name = "f08-reader-" + t };
    th.Start();
    threads.Add(th);
}
var writer = new Thread(() =>
{
    while (Volatile.Read(ref state.Stop) == 0)
    {
        try
        {
            glossary.SaveOrThrow();
            Interlocked.Increment(ref state.SaveCalls);
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref state.SaveExceptions);
            state.Errors.AddOrUpdate("SaveOrThrow " + ex.GetType().Name + ": " + ex.Message, 1, (_, v) => v + 1);
        }
        Thread.Sleep(10);
    }
}) { IsBackground = true, Name = "f08-writer" };
writer.Start();
Thread.Sleep(40);   // 读取/写入线程先热起来

for (var round = 1; round <= Rounds; round++)
{
    var packPath = Path.Combine(dirA, $"success-r{round}.gtbpack");
    var source = BuildRoundSource(round, UpdateCount, NewPerRound);
    var exp = AssetPack.Export(packPath, null, source, null, new AssetPackOptions
    {
        IncludeGlossary = true, IncludeTranslationMemory = false, GlossaryScope = "all", Limits = limits
    });
    var nextModel = ApplyRoundModel(model, round, UpdateCount, NewPerRound);
    var nextFp = Fingerprint(nextModel);
    AddAllowed(state, nextModel);
    Volatile.Write(ref state.MarkerRound, round);
    var beforeCount = glossary.Entries.Count;
    var sw = Stopwatch.StartNew();
    var res = AssetPack.Import(packPath, glossary, tm, new AssetPackImportStrategy
    {
        GlossaryConflict = "overwrite", GlossaryScope = "all", TmScope = "project",
        ImportGlossary = true, ImportTranslationMemory = false, CurrentGameId = "f08"
    }, limits);
    sw.Stop();
    var actualFp = glossary.WithGate(() => Fingerprint(glossary.Entries.Select(SigOf).ToList()));
    model = nextModel;
    Check($"A{round} 导入返回计数与摘要", exp.GlossaryCount == UpdateCount + NewPerRound
        && res.GlossaryAdded == NewPerRound && res.GlossaryUpdated == UpdateCount && res.GlossaryUnchanged == 0
        && res.GlossaryLockedSkipped == 0 && res.TmAdded == 0 && !res.DryRun,
        $"added={res.GlossaryAdded} updated={res.GlossaryUpdated} tm={res.TmAdded} 耗时={sw.ElapsedMilliseconds}ms");
    Check($"A{round} 导入后内存整体一致（全部字段/顺序）", actualFp == nextFp,
        $"条目 {beforeCount}→{glossary.Entries.Count}（模型 {nextModel.Count}）fp={actualFp}");
    Check($"A{round} 锁定前的更新项全部生效", UpdateCount == 0 || glossary.WithGate(() =>
        glossary.Entries.Where(e => e.Source.StartsWith("f08-base-", StringComparison.Ordinal))
            .Take(UpdateCount).All(e => e.Target == $"第{round}轮新译{e.Source[^3..]}"
                && e.Origin == "资产包" && e.Note == $"备注{round}" && e.Aliases == $"别名{round}-{e.Source[^3..]}")));
    Thread.Sleep(10);   // 留出下一轮之前的纯读取窗口
}

Volatile.Write(ref state.Stop, 1);
writer.Join(5000);
foreach (var th in threads) th.Join(5000);
stopwatch.Stop();

Check("A 并发读取端无异常", state.Reads > 0 && state.Exceptions == 0 && state.Errors.IsEmpty,
    $"读取 {state.Reads} 次，异常 {state.Exceptions} 次" + (state.FirstError is null ? "" : " 首个：" + state.FirstError));
Check("A 并发读取端从未看到半列表/未知状态", state.Violations == 0 && state.MarkerViolations == 0 && state.UnexpectedMarkers == 0,
    $"成员指纹违规={state.Violations} Protect违规={state.MarkerViolations + state.UnexpectedMarkers}；观测到的完整状态数={state.ObservedMemberships.Count}");
Check("A 读取端在导入期间确实观测到多个完整状态（旧→新）", state.ObservedMemberships.Count >= 2,
    string.Join(", ", state.ObservedCounts.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}条×{kv.Value}")));
Check("A Protect 始终返回完整结果（1 个旧术语或 3 个完整术语）",
    state.MarkerResults.Count > 0 && state.MarkerResults.Keys.All(k => k == 1 || k == 3),
    string.Join(", ", state.MarkerResults.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}个×{kv.Value}")));
Check("A 并发 SaveOrThrow 线程正常完成", state.SaveCalls > 0 && state.SaveExceptions == 0,
    $"保存 {state.SaveCalls} 次，异常 {state.SaveExceptions} 次");
Check("A RefreshIfChanged 并发调用正常", state.RefreshCalls > 0 && state.RefreshExceptions == 0,
    $"调用 {state.RefreshCalls} 次，返回重读 {state.RefreshReloads} 次，异常 {state.RefreshExceptions} 次");
var finalBeforeWriterStop = glossary.WithGate(() => Fingerprint(glossary.Entries.Select(SigOf).ToList()));
Check("A 全部停止后内存仍等于最终完整模型", finalBeforeWriterStop == Fingerprint(model) && glossary.Entries.Count == BaseCount + Rounds * NewPerRound,
    $"条目={glossary.Entries.Count}");
{
    var diskList = ReadDiskSignatures(AppPaths.GlossaryFile);
    Check("A 磁盘 glossary.json 等于最终完整模型，TM 未被写入", Fingerprint(diskList) == Fingerprint(model) && diskList.Count == model.Count && tm.Count == 0,
        $"磁盘条目={diskList.Count} TM={tm.Count}");
}

// 场景 C：DryRun（在成功场景数据集上）
Console.WriteLine("=== 场景 C：DryRun 无副作用 ===");
{
    var drySource = new GlossaryStore();
    for (var i = 0; i < 37; i++)
        drySource.Entries.Add(new GlossaryEntry { Source = $"f08-dry-{i:D3}", Target = $"预检译{i}", Enabled = true });
    var dryPack = Path.Combine(dirA, "dry.gtbpack");
    var expDry = AssetPack.Export(dryPack, null, drySource, null, new AssetPackOptions
    {
        IncludeGlossary = true, IncludeTranslationMemory = false, GlossaryScope = "all", Limits = limits
    });
    var beforeFp = glossary.WithGate(() => Fingerprint(glossary.Entries.Select(SigOf).ToList()));
    var beforeDisk = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(AppPaths.GlossaryFile)));
    var dryRes = AssetPack.Import(dryPack, glossary, tm, new AssetPackImportStrategy
    {
        GlossaryConflict = "overwrite", GlossaryScope = "all", TmScope = "project",
        ImportGlossary = true, ImportTranslationMemory = true, CurrentGameId = "f08", DryRun = true
    }, limits);
    var afterFp = glossary.WithGate(() => Fingerprint(glossary.Entries.Select(SigOf).ToList()));
    var afterDisk = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(AppPaths.GlossaryFile)));
    Check("C DryRun 返回预检计数但不改内存/磁盘/TM",
        dryRes.DryRun && dryRes.GlossaryAdded == 37 && beforeFp == afterFp && beforeDisk == afterDisk
        && tm.Count == 0 && glossary.Entries.Count == model.Count,
        $"added={dryRes.GlossaryAdded} 条目={glossary.Entries.Count} TM={tm.Count} diskSame={beforeDisk == afterDisk}");
}

// 场景 B：失败回滚 + 并发读取
Console.WriteLine("=== 场景 B：落盘失败导入的回滚并发 ===");
var dirB = Path.Combine(baseDir, "failure");
Directory.CreateDirectory(dirB);
AppPaths.Initialize(dirB);
if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(dirB), StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("AppPaths 隔离目录设置失败：" + AppPaths.DataDir);
var glossaryB = new GlossaryStore();
var modelB = BuildBaseModel(FailBaseCount);
ApplyModelToEntries(glossaryB, modelB, "手填");
glossaryB.SaveOrThrow();
var tmB = new TranslationMemoryStore(Path.Combine(dirB, "tm.json"));
var failPack = Path.Combine(dirB, "fail.gtbpack");
var failSource = BuildRoundSource(99, FailUpdateCount, FailNewCount);
var expFail = AssetPack.Export(failPack, null, failSource, null, new AssetPackOptions
{
    IncludeGlossary = true, IncludeTranslationMemory = false, GlossaryScope = "all", Limits = limits
});
// 令术语表落盘失败：目标路径被目录占用（原有文件移走，数据目录之外全部在隔离临时目录内）
File.Delete(AppPaths.GlossaryFile);
Directory.CreateDirectory(AppPaths.GlossaryFile);
var stateB = new ProbeState();
AddAllowed(stateB, modelB);
Volatile.Write(ref stateB.MarkerRound, 99);
var threadsB = new List<Thread>();
for (var t = 0; t < Readers; t++)
{
    // 0: Snapshot+ActiveFor；1: Snapshot+Protect。不调用 RefreshIfChanged，避免目录占位被 Load 当成首次运行播种
    var mode = t % 2;
    var th = new Thread(() => ReaderLoop(stateB, glossaryB, mode, refreshEnabled: false, protectAllowedCounts: new[] { 1 }))
    { IsBackground = true, Name = "f08-fail-reader-" + t };
    th.Start();
    threadsB.Add(th);
}
Thread.Sleep(30);
Exception? failError = null;
AssetPackImportResult? failRes = null;
var swFail = Stopwatch.StartNew();
try
{
    failRes = AssetPack.Import(failPack, glossaryB, tmB, new AssetPackImportStrategy
    {
        GlossaryConflict = "overwrite", GlossaryScope = "all", TmScope = "project",
        ImportGlossary = true, ImportTranslationMemory = false, CurrentGameId = "f08"
    }, limits);
}
catch (Exception ex) { failError = ex; }
swFail.Stop();
Volatile.Write(ref stateB.Stop, 1);
foreach (var th in threadsB) th.Join(5000);
Check("B 落盘失败时 Import 抛出 IOException（不假成功）", failError is IOException io
    && io.Message.Contains("资产包导入落盘失败", StringComparison.Ordinal) && failRes is null,
    failError is null ? "未抛异常" : failError.GetType().Name + ": " + failError.Message);
var restoredFp = glossaryB.WithGate(() => Fingerprint(glossaryB.Entries.Select(SigOf).ToList()));
Check("B 回滚后内存等于导入前的完整旧表（含被更新字段）",
    restoredFp == Fingerprint(modelB) && glossaryB.Entries.Count == FailBaseCount,
    $"条目={glossaryB.Entries.Count} fp={restoredFp}");
Check("B 回滚后磁盘路径仍为占位目录且未写出半成功文件", Directory.Exists(AppPaths.GlossaryFile));
Check("B TM 未被写入（回滚/未提交）", tmB.Count == 0, $"TM={tmB.Count}");
Check("B 回滚期间并发读取端无异常", stateB.Reads > 0 && stateB.Exceptions == 0 && stateB.Errors.IsEmpty,
    $"读取 {stateB.Reads} 次，异常 {stateB.Exceptions} 次" + (stateB.FirstError is null ? "" : " 首个：" + stateB.FirstError));
Check("B 回滚期间读取端只看到导入前的完整表（从未看到半列表/新术语）",
    stateB.Violations == 0 && stateB.MarkerViolations == 0 && stateB.UnexpectedMarkers == 0 && stateB.ObservedMemberships.Count == 1,
    $"成员指纹违规={stateB.Violations} Protect违规={stateB.MarkerViolations + stateB.UnexpectedMarkers} 观测状态数={stateB.ObservedMemberships.Count}；来源={string.Join(",", stateB.ObservedCounts.Select(kv => $"{kv.Key}条×{kv.Value}"))}");

Console.WriteLine($"SUMMARY passed={passed} failed={failed} elapsedMs={stopwatch.ElapsedMilliseconds}");
if (failed > 0) Console.WriteLine("FAILED: " + string.Join(" | ", failedNames));
try { Directory.Delete(baseDir, true); } catch { }
return failed == 0 ? 0 : 1;

static List<EntrySig> BuildBaseModel(int baseCount)
{
    var list = new List<EntrySig>
    {
        new("F08OLD", "旧标记", true, false, "", "", "", false, "手填", "")
    };
    for (var i = 1; i < baseCount; i++)
        list.Add(new($"f08-base-{i:D3}", $"旧译{i}", true, false, "", "", "", false, "手填", ""));
    return list;
}

static void ApplyModelToEntries(GlossaryStore store, List<EntrySig> model, string origin)
{
    store.Entries.Clear();
    foreach (var e in model)
        store.Entries.Add(new GlossaryEntry
        {
            Source = e.Source, Target = e.Target, Enabled = e.Enabled, CaseSensitive = e.CaseSensitive,
            Category = e.Category, Note = e.Note, Aliases = e.Aliases, Locked = e.Locked,
            Origin = origin, GameId = e.GameId
        });
}

static GlossaryStore BuildRoundSource(int round, int updateCount, int newCount)
{
    var src = new GlossaryStore();
    for (var i = 1; i <= updateCount; i++)
    {
        src.Entries.Add(new GlossaryEntry
        {
            Source = $"f08-base-{i:D3}", Target = $"第{round}轮新译{i:D3}", Enabled = true, CaseSensitive = false,
            Category = $"类别{round}", Note = $"备注{round}", Aliases = $"别名{round}-{i:D3}", Locked = false, Origin = "手填"
        });
    }
    src.Entries.Add(new GlossaryEntry { Source = $"F08MARK{round}ALPHA", Target = $"甲{round}", Enabled = true });
    for (var j = 0; j < newCount - 2; j++)
        src.Entries.Add(new GlossaryEntry { Source = $"f08-r{round}-new-{j:D4}", Target = $"新译{round}-{j}", Enabled = true });
    src.Entries.Add(new GlossaryEntry { Source = $"F08MARK{round}BETA", Target = $"乙{round}", Enabled = true });
    return src;
}

static List<EntrySig> ApplyRoundModel(List<EntrySig> previous, int round, int updateCount, int newCount)
{
    var next = new List<EntrySig>(previous);
    for (var i = 0; i < next.Count; i++)
    {
        var e = next[i];
        if (!e.Source.StartsWith("f08-base-", StringComparison.Ordinal)) continue;
        if (!int.TryParse(e.Source[^3..], out var idx) || idx < 1 || idx > updateCount) continue;
        next[i] = e with
        {
            Target = $"第{round}轮新译{idx:D3}", Enabled = true, CaseSensitive = false,
            Category = $"类别{round}", Note = $"备注{round}", Aliases = $"别名{round}-{idx:D3}",
            Locked = false, Origin = "资产包"
        };
    }
    next.Add(new EntrySig($"F08MARK{round}ALPHA", $"甲{round}", true, false, "", "", "", false, "资产包", ""));
    for (var j = 0; j < newCount - 2; j++)
        next.Add(new EntrySig($"f08-r{round}-new-{j:D4}", $"新译{round}-{j}", true, false, "", "", "", false, "资产包", ""));
    next.Add(new EntrySig($"F08MARK{round}BETA", $"乙{round}", true, false, "", "", "", false, "资产包", ""));
    return next;
}

static EntrySig SigOf(GlossaryEntry e) => new(
    e.Source ?? "", e.Target ?? "", e.Enabled, e.CaseSensitive, e.Category ?? "", e.Note ?? "",
    e.Aliases ?? "", e.Locked, e.Origin ?? "", e.GameId ?? "");

static string Fingerprint(IReadOnlyList<EntrySig> list)
{
    ulong h = 14695981039346656037UL;
    void Mix(string? s)
    {
        if (s is not null) foreach (var c in s) { h ^= c; h *= 1099511628211UL; }
        h ^= 0x1F; h *= 1099511628211UL;
    }
    foreach (var e in list)
    {
        Mix(e.Source); Mix(e.Target); Mix(e.Enabled ? "1" : "0"); Mix(e.CaseSensitive ? "1" : "0");
        Mix(e.Category); Mix(e.Note); Mix(e.Aliases); Mix(e.Locked ? "1" : "0"); Mix(e.Origin); Mix(e.GameId);
    }
    return list.Count.ToString() + ":" + h.ToString("X16");
}

static string MembershipFingerprint(IReadOnlyList<GlossaryEntry> list)
{
    ulong h = 14695981039346656037UL;
    void Mix(string? s)
    {
        if (s is not null) foreach (var c in s) { h ^= c; h *= 1099511628211UL; }
        h ^= 0x1F; h *= 1099511628211UL;
    }
    foreach (var e in list) { Mix(e.Source); Mix(e.GameId); }
    return list.Count.ToString() + ":" + h.ToString("X16");
}

static string MembershipOfModel(IReadOnlyList<EntrySig> list)
{
    ulong h = 14695981039346656037UL;
    void Mix(string? s)
    {
        if (s is not null) foreach (var c in s) { h ^= c; h *= 1099511628211UL; }
        h ^= 0x1F; h *= 1099511628211UL;
    }
    foreach (var e in list) { Mix(e.Source); Mix(e.GameId); }
    return list.Count.ToString() + ":" + h.ToString("X16");
}

static List<EntrySig> ReadDiskSignatures(string path)
{
    using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
    var list = new List<EntrySig>();
    foreach (var x in doc.RootElement.EnumerateArray())
    {
        string S(string name) => x.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        bool B(string name) => x.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        list.Add(new EntrySig(S("Source"), S("Target"), B("Enabled"), B("CaseSensitive"), S("Category"), S("Note"),
            S("Aliases"), B("Locked"), S("Origin"), S("GameId")));
    }
    return list;
}

static void AddAllowed(ProbeState state, List<EntrySig> model)
    => state.AllowedMemberships.TryAdd(MembershipOfModel(model), 0);

static void ReaderLoop(ProbeState st, GlossaryStore gl, int mode, bool refreshEnabled, int[]? protectAllowedCounts = null)
{
    int[] allowedMarkers = protectAllowedCounts ?? new[] { 1, 3 };
    while (Volatile.Read(ref st.Stop) == 0)
    {
        try
        {
            // 1) SnapshotEntries + ActiveFor：只校验成员（Source/GameId/顺序）与数量，二者在导入中永不被就地改写，
            //    因此返回的浅拷贝快照在锁外计算时也能稳定区分“旧完整表 / 新完整表 / 半列表”。
            var snap = gl.SnapshotEntries();
            var fpSnap = MembershipFingerprint(snap);
            Interlocked.Increment(ref st.Reads);
            st.ObservedCounts.AddOrUpdate(snap.Count, 1, (_, v) => v + 1);
            st.ObservedMemberships.AddOrUpdate(fpSnap, 1, (_, v) => v + 1);
            if (!st.AllowedMemberships.ContainsKey(fpSnap))
            {
                Interlocked.Increment(ref st.Violations);
                var key = $"SnapshotEntries count={snap.Count} fp={fpSnap}";
                st.ViolationSamples.Enqueue(key);
            }
            if (mode == 0)
            {
                var active = gl.ActiveFor(null);
                var fpActive = MembershipFingerprint(active);
                st.ObservedCounts.AddOrUpdate(active.Count, 1, (_, v) => v + 1);
                st.ObservedMemberships.AddOrUpdate(fpActive, 1, (_, v) => v + 1);
                if (!st.AllowedMemberships.ContainsKey(fpActive))
                {
                    Interlocked.Increment(ref st.Violations);
                    st.ViolationSamples.Enqueue($"ActiveFor count={active.Count} fp={fpActive}");
                }
            }

            // 2) Protect（内部 ActiveFor→SnapshotEntries）：检查旧术语 + 当前轮两个新术语的保护结果数量与目标。
            if (mode == 1)
            {
                var round = Volatile.Read(ref st.MarkerRound);
                var text = $"F08OLD F08MARK{round}ALPHA F08MARK{round}BETA";
                var (_, map) = gl.Protect(text, null, false);
                var mc = map.Count;
                st.MarkerResults.AddOrUpdate(mc, 1, (_, v) => v + 1);
                if (!allowedMarkers.Contains(mc))
                {
                    Interlocked.Increment(ref st.MarkerViolations);
                    st.ViolationSamples.Enqueue($"Protect count={mc} round={round} keys={string.Join("+", map.Keys)}");
                }
                else if (mc > 0 && !map.Values.Contains("旧标记"))
                {
                    Interlocked.Increment(ref st.UnexpectedMarkers);
                    st.ViolationSamples.Enqueue($"Protect 缺少旧术语 round={round}");
                }
                else if (mc == 3 && (!map.Values.Contains($"甲{round}") || !map.Values.Contains($"乙{round}")))
                {
                    Interlocked.Increment(ref st.UnexpectedMarkers);
                    st.ViolationSamples.Enqueue($"Protect 新术语目标不完整 round={round} values={string.Join("+", map.Values)}");
                }
            }

            // 3) RefreshIfChanged（仅成功场景）：文件戳变化时重读磁盘也必须得到已提交的完整表。
            if (refreshEnabled && mode == 2)
            {
                Interlocked.Increment(ref st.RefreshCalls);
                var reloaded = gl.RefreshIfChanged();
                if (reloaded) Interlocked.Increment(ref st.RefreshReloads);
                var afterRefresh = MembershipFingerprint(gl.SnapshotEntries());
                if (!st.AllowedMemberships.ContainsKey(afterRefresh))
                {
                    Interlocked.Increment(ref st.Violations);
                    st.ViolationSamples.Enqueue($"RefreshIfChanged 后未知状态 {afterRefresh}");
                }
                Thread.Sleep(1);
            }
        }
        catch (Exception ex)
        {
            if (refreshEnabled && mode == 2)
            {
                Interlocked.Increment(ref st.RefreshExceptions);
            }
            Interlocked.Increment(ref st.Exceptions);
            var key = ex.GetType().Name + ": " + ex.Message;
            st.Errors.AddOrUpdate(key, 1, (_, v) => v + 1);
            if (st.FirstError is null) st.FirstError = key;
        }
    }
}

record EntrySig(string Source, string Target, bool Enabled, bool CaseSensitive, string Category, string Note,
    string Aliases, bool Locked, string Origin, string GameId);

sealed class ProbeState
{
    public int Stop;
    public int MarkerRound;
    public long Reads;
    public long Exceptions;
    public long Violations;
    public long MarkerViolations;
    public long UnexpectedMarkers;
    public long SaveCalls;
    public long SaveExceptions;
    public long RefreshCalls;
    public long RefreshReloads;
    public long RefreshExceptions;
    public string? FirstError;
    public readonly ConcurrentDictionary<string, byte> AllowedMemberships = new();
    public readonly ConcurrentDictionary<string, int> ObservedMemberships = new();
    public readonly ConcurrentDictionary<int, int> ObservedCounts = new();
    public readonly ConcurrentDictionary<int, int> MarkerResults = new();
    public readonly ConcurrentDictionary<string, int> Errors = new();
    public readonly ConcurrentQueue<string> ViolationSamples = new();
}
