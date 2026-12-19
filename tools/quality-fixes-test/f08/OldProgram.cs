using System.Collections.Concurrent;
using System.Diagnostics;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Translation;

// F-08 旧实现竞态 PoC：链接审查留档的旧版 GTBox.Core（AssetPack.Import 在锁外逐个 Entries.Add，
// 回滚在锁外 Clear/AddRange）。后台“翻译线程”反复调用旧版公开的 ActiveFor/Protect（内部 SnapshotEntries），
// 导入线程导入含大量新术语的资产包；只要读取端观察到既非导入前也非导入后的条目数/术语结果，即为半列表。
// 全部数据位于 %TEMP%\gtbox-f08-old-*（或 args[0]），不触碰 H 真实数据/外网/真实 Key。

var baseDir = args.Length > 0
    ? Path.GetFullPath(args[0])
    : Path.Combine(Path.GetTempPath(), "gtbox-f08-old-" + Guid.NewGuid().ToString("N")[..8]);
var addCount = args.Length > 1 && int.TryParse(args[1], out var parsed) ? parsed : 45000;
var maxAttempts = args.Length > 2 && int.TryParse(args[2], out var parsedAttempts) ? parsedAttempts : 6;
if (Directory.Exists(baseDir)) Directory.Delete(baseDir, true);
Directory.CreateDirectory(baseDir);
const int BaseCount = 20;
var fullCount = BaseCount + addCount;

var limits = new AssetPackLimits
{
    MaxArchiveBytes = 128L * 1024 * 1024,
    MaxEntryUncompressedBytes = 128L * 1024 * 1024,
    MaxTotalUncompressedBytes = 128L * 1024 * 1024,
    MaxGlossaryEntries = addCount + 100
};

// 1) 生成旧版资产包（不涉及 AppPaths）
var src = new GlossaryStore();
src.Entries.Add(new GlossaryEntry { Source = "F08ALPHA", Target = "甲译", Enabled = true });
for (var i = 0; i < addCount - 2; i++)
    src.Entries.Add(new GlossaryEntry { Source = $"f08-old-{i:D5}", Target = $"旧包译{i}", Enabled = true });
src.Entries.Add(new GlossaryEntry { Source = "F08BETA", Target = "乙译", Enabled = true });
var packPath = Path.Combine(baseDir, "old-f08.gtbpack");
var export = AssetPack.Export(packPath, null, src, null, new AssetPackOptions
{
    IncludeGlossary = true, IncludeTranslationMemory = false, GlossaryScope = "all", Limits = limits
});
Console.WriteLine($"[OLD] 旧版 Core 编译时间戳={typeof(GlossaryStore).Assembly.Location}");
Console.WriteLine($"[OLD] 包：术语={export.GlossaryCount} bytes={export.Bytes}；目标库基线={BaseCount}，完整导入后应为 {fullCount}");

var reproduced = false;
for (var attempt = 1; attempt <= maxAttempts && !reproduced; attempt++)
{
    var attemptDir = Path.Combine(baseDir, "attempt-" + attempt);
    Directory.CreateDirectory(attemptDir);
    AppPaths.Initialize(attemptDir);
    if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(attemptDir), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("AppPaths 隔离目录设置失败：" + AppPaths.DataDir);

    var target = new GlossaryStore();
    target.Entries.Add(new GlossaryEntry { Source = "F08OLD", Target = "旧标记", Enabled = true });
    for (var i = 1; i < BaseCount; i++)
        target.Entries.Add(new GlossaryEntry { Source = $"f08-old-base-{i:D3}", Target = $"基础译{i}", Enabled = true });
    target.Save();
    var tm = new TranslationMemoryStore(Path.Combine(attemptDir, "tm.json"));
    var state = new OldProbeState();
    const int ReaderCount = 4;
    var threads = new List<Thread>();
    for (var t = 0; t < ReaderCount; t++)
    {
        var useProtect = t % 2 == 1;
        var th = new Thread(() => ReaderLoop(state, target, BaseCount, fullCount, useProtect))
        { IsBackground = true, Name = "old-reader-" + t };
        th.Start();
        threads.Add(th);
    }
    Thread.Sleep(30);   // 让读取线程先热起来
    var sw = Stopwatch.StartNew();
    AssetPackImportResult? res = null;
    Exception? importError = null;
    try
    {
        res = AssetPack.Import(packPath, target, tm, new AssetPackImportStrategy
        {
            GlossaryConflict = "skip", GlossaryScope = "all", TmScope = "project",
            ImportGlossary = true, ImportTranslationMemory = false, CurrentGameId = "f08"
        }, limits);
    }
    catch (Exception ex) { importError = ex; }
    sw.Stop();
    Volatile.Write(ref state.Stop, 1);
    foreach (var th in threads) th.Join(5000);

    var partialCounts = state.Counts.Where(kv => kv.Key != BaseCount && kv.Key != fullCount)
        .OrderBy(kv => kv.Key).Take(12).Select(kv => $"{kv.Key}×{kv.Value}").ToList();
    var totalPartialCountHits = state.Counts.Where(kv => kv.Key != BaseCount && kv.Key != fullCount).Sum(kv => (long)kv.Value);
    Console.WriteLine($"[OLD][尝试 {attempt}] 导入耗时={sw.ElapsedMilliseconds}ms 读取={state.Reads} 异常={state.Exceptions} " +
                      $"partialActive={state.PartialActive} partialMarker={state.PartialMarker} unexpectedMarker={state.UnexpectedMarker}");
    Console.WriteLine($"[OLD][尝试 {attempt}] 结果：{(importError is not null ? "抛错 " + importError.GetType().Name + ": " + importError.Message : $"Added={res!.GlossaryAdded} Updated={res.GlossaryUpdated} 最终条目={target.Entries.Count}")}");
    Console.WriteLine($"[OLD][尝试 {attempt}] 读取到的 ActiveFor 条目数分布：{string.Join(", ", state.Counts.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}×{kv.Value}"))}");
    if (partialCounts.Count > 0) Console.WriteLine($"[OLD][尝试 {attempt}] 半列表条目数样例(计数×次数)：{string.Join("，", partialCounts)}；落在此区间的读取共 {totalPartialCountHits} 次");
    if (state.SamplePartial is not null) Console.WriteLine($"[OLD][尝试 {attempt}] 半列表样例：ActiveFor 返回 {state.SamplePartial} 条（应为 {BaseCount} 或 {fullCount}）");
    if (state.SampleMarker is not null) Console.WriteLine($"[OLD][尝试 {attempt}] 半列表样例：Protect 仅保护了 {state.SampleMarker}（应为 1 个旧术语或 3 个完整术语）");
    if (state.FirstError is not null) Console.WriteLine($"[OLD][尝试 {attempt}] 读取异常样例：{state.FirstError}");
    if (state.Errors.Count > 0)
        foreach (var kv in state.Errors.OrderByDescending(kv => kv.Value).Take(4)) Console.WriteLine($"[OLD][尝试 {attempt}]   异常×{kv.Value}: {kv.Key}");

    var finalCount = target.Entries.Count;
    if (finalCount != fullCount) Console.WriteLine($"[OLD][尝试 {attempt}] 注意：导入结束后条目数={finalCount} 不等于预期 {fullCount}");
    if (state.Exceptions > 0 || state.PartialActive > 0 || state.PartialMarker > 0 || state.UnexpectedMarker > 0)
    {
        reproduced = true;
        Console.WriteLine($"[OLD][尝试 {attempt}] 结论：旧实现竞态已复现（读取端看到半更新列表或异常）");
    }
    else Console.WriteLine($"[OLD][尝试 {attempt}] 本轮未命中窗口，继续");
}

try { Directory.Delete(baseDir, true); } catch { }
Console.WriteLine(reproduced ? "[OLD] RESULT: REPRODUCED" : "[OLD] RESULT: NOT_REPRODUCED");
return reproduced ? 0 : 2;

static void ReaderLoop(OldProbeState st, GlossaryStore gl, int baseCount, int fullCount, bool useProtect)
{
    while (Volatile.Read(ref st.Stop) == 0)
    {
        try
        {
            if (!useProtect)
            {
                var active = gl.ActiveFor(null);
                var c = active.Count;
                Interlocked.Increment(ref st.Reads);
                st.Counts.AddOrUpdate(c, 1, (_, v) => v + 1);
                if (c != baseCount && c != fullCount)
                {
                    Interlocked.Increment(ref st.PartialActive);
                    if (st.SamplePartial is null) st.SamplePartial = c;
                }
            }
            else
            {
                var (_, map) = gl.Protect("F08OLD F08ALPHA F08BETA", null, false);
                var m = map.Count;
                Interlocked.Increment(ref st.Reads);
                st.MarkerCounts.AddOrUpdate(m, 1, (_, v) => v + 1);
                if (m == 2)
                {
                    Interlocked.Increment(ref st.PartialMarker);
                    if (st.SampleMarker is null) st.SampleMarker = string.Join("+", map.Keys);
                }
                else if (m != 1 && m != 3)
                {
                    Interlocked.Increment(ref st.UnexpectedMarker);
                    if (st.SampleUnexpected is null) st.SampleUnexpected = m;
                }
            }
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref st.Exceptions);
            var key = ex.GetType().Name + ": " + ex.Message;
            st.Errors.AddOrUpdate(key, 1, (_, v) => v + 1);
            if (st.FirstError is null) st.FirstError = key;
        }
    }
}

sealed class OldProbeState
{
    public int Stop;
    public long Reads;
    public long Exceptions;
    public long PartialActive;
    public long PartialMarker;
    public long UnexpectedMarker;
    public int? SamplePartial;
    public string? SampleMarker;
    public int? SampleUnexpected;
    public string? FirstError;
    public readonly ConcurrentDictionary<int, int> Counts = new();
    public readonly ConcurrentDictionary<int, int> MarkerCounts = new();
    public readonly ConcurrentDictionary<string, int> Errors = new();
}
