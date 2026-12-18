using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Server;
using GTBox.Core.Translation;

// P1-B 隔离验收：只用临时数据目录 + 本机假 HTTP 服务，不访问外网、不触碰真实用户数据。
var dataDir = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "gtbox-p1b-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(dataDir);
AppPaths.Initialize(dataDir);
Console.WriteLine("DATA=" + dataDir);

int passed = 0, failed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else failed++;
    Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " :: " + detail : ""));
}

string UsageJson(string content, string finishReason, int prompt, int completion, int? total, string reasoning = "")
{
    static string Esc(string s) => JsonSerializer.Serialize(s);
    var totalText = total.HasValue ? total.Value.ToString() : "null";
    return "{\"choices\":[{\"message\":{\"content\":" + Esc(content) +
           ",\"reasoning_content\":" + Esc(reasoning) + "},\"finish_reason\":" + Esc(finishReason) +
           "}],\"usage\":{\"prompt_tokens\":" + prompt + ",\"completion_tokens\":" + completion +
           ",\"total_tokens\":" + totalText + "}}";
}

AppSettings OpenAiSettings(bool disableThinking = false, int maxTokens = 1024)
{
    var s = new AppSettings
    {
        ProviderId = "openai", SourceLang = "ja", TargetLang = "zh-CN", ContextScope = "off",
        Concurrency = 1, CacheEnabled = false, UseGlossary = false, ProtectControlCodes = false,
        BatchOverride = 1, RetryCount = 0
    };
    var ps = s.GetProvider("openai");
    ps.ApiKey = "test-key";
    ps.BaseUrl = "http://localhost/v1";
    ps.Model = "test-model";
    ps.MaxCharsPerRequest = 2000;
    ps.MaxTokens = maxTokens;
    ps.DisableThinking = disableThinking;
    return s;
}

TranslationProject Project(string id, int count = 1)
{
    var p = new TranslationProject
    {
        GameId = id, GameTitle = id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai"
    };
    for (int i = 0; i < count; i++)
        p.Segments.Add(new Segment
        {
            Id = id + "-" + i, File = "Map001.json", Locator = i.ToString(), Kind = "message", Original = "こんにちは"
        });
    return p;
}

// ───────────────────── 1. usage 边角：total=0 / 缺字段 ─────────────────────
try
{
    var ps = new ProviderSettings();
    var ctx = new ProviderContext { Settings = ps, Http = new HttpClient() };
    ctx.AddUsage(100, 50, 0);       // total 显式 0 → 用 p+c=150 兜底
    ctx.AddUsage(10, 5, null);      // 缺字段 → p+c=15
    ctx.AddUsage(null, 7, 12);      // 只给 total=12
    ctx.AddUsage(0, 0, 0);          // 真没有用量：不计次数
    Check("usage 边角：total_tokens=0/缺字段不丢用量，全 0 不计次数",
        ctx.AccumulatedPromptTokens == 110 && ctx.AccumulatedCompletionTokens == 62
        && ctx.AccumulatedTotalTokens == 177 && ctx.UsageResponseCount == 3,
        $"{ctx.AccumulatedPromptTokens}/{ctx.AccumulatedCompletionTokens}/{ctx.AccumulatedTotalTokens}/{ctx.UsageResponseCount}");

    var h = new ScriptedHandler((HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 0)));
    var svc = new TranslationService(new HttpClient(h));
    var settings = OpenAiSettings();
    var project = Project("usage-zero");
    svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    Check("usage 边角：OpenAI 返回 total_tokens=0 时本轮仍计 140、1 次响应",
        svc.RunHasTokenUsage && svc.RunPromptTokens == 100 && svc.RunCompletionTokens == 40
        && svc.RunTotalTokens == 140 && svc.RunUsageResponses == 1 && project.Segments[0].HasTranslation,
        $"total={svc.RunTotalTokens} n={svc.RunUsageResponses}");
}
catch (Exception ex) { Check("usage 边角自测不崩", false, ex.ToString()); }

// ───────────────────── 2. Extra JSON 不覆盖 /no_think 与自动放大 max_tokens ─────────────────────
try
{
    var settings = OpenAiSettings(disableThinking: true, maxTokens: 1024);
    settings.GetProvider("openai").Extra = "{\"max_tokens\":32,\"model\":\"evil-model\",\"messages\":[],\"stream\":true,\"seed\":42,\"temperature\":0.9}";
    var h = new ScriptedHandler(
        (HttpStatusCode.OK, UsageJson("", "length", 100, 900, 0, "思考把额度吃光")),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 50, 150)));
    var svc = new TranslationService(new HttpClient(h));
    var project = Project("extra-protect");
    svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    var first = h.RequestBodies.Count > 0 ? h.RequestBodies[0] : "";
    var second = h.RequestBodies.Count > 1 ? h.RequestBodies[1] : "";
    Check("Extra 保护：max_tokens/model/messages/stream 不覆盖显式协议字段，合法 seed 保留",
        h.RequestBodies.Count == 2 && first.Contains("\"seed\":42") && first.Contains("\"temperature\":0.9")
        && first.Contains("\"model\":\"test-model\"") && !first.Contains("evil-model")
        && first.Contains("\"max_tokens\":1024") && !first.Contains("\"max_tokens\":32")
        && !first.Contains("\"stream\"") && !first.Contains("\"messages\":[]")
        && first.Contains("/no_think"),
        "first=" + Short(first));
    Check("Extra 保护：放大 max_tokens 重试真实发出 2048 且 /no_think 仍在",
        second.Contains("\"max_tokens\":2048") && second.Contains("/no_think")
        && !second.Contains("evil-model") && svc.EscalatedTokens == 2048
        && svc.RunTotalTokens == 1150 && svc.RunUsageResponses == 2,
        $"escalated={svc.EscalatedTokens} total={svc.RunTotalTokens} second={Short(second)}");

    // 未开 DisableThinking：Extra 里的 messages 不得阻止 WithoutThinking 追加 /no_think。
    var s2 = OpenAiSettings(disableThinking: false, maxTokens: 1024);
    s2.GetProvider("openai").Extra = "{\"messages\":[{\"role\":\"user\",\"content\":\"hacked\"}]}";
    var h2 = new ScriptedHandler(
        (HttpStatusCode.OK, UsageJson("", "stop", 100, 10, 110, "先思考")),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 120, 10, 130)));
    var svc2 = new TranslationService(new HttpClient(h2));
    svc2.RunAsync(Project("extra-nothink"), s2, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    Check("Extra 保护：自动 /no_think 重试不被 Extra.messages 覆盖",
        h2.RequestBodies.Count == 2 && !h2.RequestBodies[0].Contains("hacked")
        && !h2.RequestBodies[1].Contains("hacked") && h2.RequestBodies[1].Contains("/no_think")
        && svc2.UsedThinkingFallback && svc2.RunTotalTokens == 240,
        $"count={h2.RequestBodies.Count} fallback={svc2.UsedThinkingFallback} total={svc2.RunTotalTokens}");
}
catch (Exception ex) { Check("Extra 保护自测不崩", false, ex.ToString()); }

// ───────────────────── 3. 队列复用 service：诊断按 run 清零 ─────────────────────
try
{
    var settings = OpenAiSettings(disableThinking: true, maxTokens: 1024);
    var h = new ScriptedHandler(
        (HttpStatusCode.OK, UsageJson("", "length", 100, 900, 1000, "思考把额度吃光")),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 50, 150)),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)),
        (HttpStatusCode.OK, UsageJson("", "stop", 100, 10, 110, "先思考")),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 120, 10, 130)),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)));
    var svc = new TranslationService(new HttpClient(h));
    svc.RunAsync(Project("diag-1", 2), settings, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    var firstOk = svc.EscalatedTokens == 2048 && svc.ChunkTimings.Count == 2;
    // 第二次 run 换成“未关思考”设置：只吐思考 → 自动 /no_think；上一轮的 EscalatedTokens 必须已清零。
    var settingsFallback = OpenAiSettings(disableThinking: false, maxTokens: 1024);
    var p2 = Project("diag-2", 1);
    svc.RunAsync(p2, settingsFallback, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    Check("队列诊断：同一 service 第二次 run 不带出上次 EscalatedTokens，且本轮 fallback 正确",
        firstOk && svc.EscalatedTokens == 0 && svc.UsedThinkingFallback && !svc.BudgetStopped
        && p2.Segments[0].HasTranslation && svc.RunTotalTokens == 240 && svc.ChunkTimings.Count == 1,
        $"firstOk={firstOk} esc={svc.EscalatedTokens} fallback={svc.UsedThinkingFallback} total={svc.RunTotalTokens} timings={svc.ChunkTimings.Count}");
    // 第三次 run 被预算取消（异常退出）：UsedThinkingFallback 清零、ChunkTimings 不残留上一次的数据。
    var settings3 = OpenAiSettings(disableThinking: false, maxTokens: 1024);
    settings3.UsageBudgetTokens = 1;
    var p3 = Project("diag-3", 2);
    Exception? err3 = null;
    try
    {
        svc.RunAsync(p3, settings3, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
            (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    }
    catch (Exception ex) { err3 = ex; }
    Check("队列诊断：异常退出 run 后不残留上次 UsedThinkingFallback/ChunkTimings",
        err3 is OperationCanceledException && svc.BudgetStopped && !svc.UsedThinkingFallback && svc.EscalatedTokens == 0
        && svc.ChunkTimings.Count == 0 && svc.RunTotalTokens == 15 && svc.RunUsageResponses == 1,
        $"err={err3?.GetType().Name} fallback={svc.UsedThinkingFallback} timings={svc.ChunkTimings.Count} total={svc.RunTotalTokens}");
}
catch (Exception ex) { Check("队列诊断自测不崩", false, ex.ToString()); }

// ───────────────────── 4. usage 总账 + 服务层预算（含 preview 试翻） ─────────────────────
try
{
    var settings = OpenAiSettings();
    settings.UsageBudgetTokens = 100;
    var h = new ScriptedHandler(
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 140)),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)));
    var svc = new TranslationService(new HttpClient(h));
    var p = Project("budget-preview", 2);
    Exception? err = null;
    try
    {
        svc.RunAsync(p, settings, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
            (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    }
    catch (Exception ex) { err = ex; }
    var accumulated = UsageLedger.Accumulate(settings, svc);
    Check("预算：preview 试翻在第一 chunk 达预算后取消后续请求（只发 1 次）",
        err is OperationCanceledException && svc.BudgetStopped && h.RequestBodies.Count == 1
        && svc.RunTotalTokens == 140 && p.Segments.Count(s => s.HasTranslation) == 1,
        $"err={err?.GetType().Name} stopped={svc.BudgetStopped} req={h.RequestBodies.Count} total={svc.RunTotalTokens}");
    Check("预算：取消后本轮 usage 仍入总账 100/40/140、1 次",
        accumulated && settings.UsagePromptTokensTotal == 100 && settings.UsageCompletionTokensTotal == 40
        && settings.UsageRequestsTotal == 1 && UsageLedger.IsBudgetReached(settings),
        $"{settings.UsagePromptTokensTotal}/{settings.UsageCompletionTokensTotal}/{settings.UsageRequestsTotal}");

    // 新 run 起始即超预算：服务层预检直接拒绝，不发请求。
    err = null;
    var svc2 = new TranslationService(new HttpClient(h));
    try
    {
        svc2.RunAsync(Project("budget-pre"), settings, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
            (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    }
    catch (Exception ex) { err = ex; }
    Check("预算：已有累计达上限时服务层入口直接取消、0 请求",
        err is OperationCanceledException && svc2.BudgetStopped && h.RequestBodies.Count == 1
        && svc2.RunTotalTokens == 0,
        $"err={err?.GetType().Name} stopped={svc2.BudgetStopped} req={h.RequestBodies.Count}");

    // 未达预算：两批都发出。
    var s3 = OpenAiSettings();
    s3.UsageBudgetTokens = 1000;
    var h3 = new ScriptedHandler(
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 140)),
        (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)));
    var svc3 = new TranslationService(new HttpClient(h3));
    svc3.RunAsync(Project("budget-ok", 2), s3, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
    Check("预算：未达上限时正常完成两批且不误取消",
        !svc3.BudgetStopped && h3.RequestBodies.Count == 2 && svc3.RunTotalTokens == 155,
        $"req={h3.RequestBodies.Count} total={svc3.RunTotalTokens}");
}
catch (Exception ex) { Check("预算自测不崩", false, ex.ToString()); }

// ───────────────────── 5. 术语读取并发 + 动态刷新 ─────────────────────
try
{
    var g = new GlossaryStore();
    g.Entries.Clear();
    for (int i = 0; i < 30; i++)
        g.Entries.Add(new GlossaryEntry { Source = "Term" + i, Target = "术语" + i, Enabled = true });
    var errors = 0;
    using var stop = new CancellationTokenSource();
    var readers = Enumerable.Range(0, 6).Select(t => Task.Run(() =>
    {
        try
        {
            for (int i = 0; i < 1500 && !stop.IsCancellationRequested; i++)
            {
                var (_, map) = g.Protect("Term1 和 Term5 与 Term29", "game-a");
                _ = g.HitsAny("Term2");
                _ = g.VersionFor("game-a");
                _ = g.Enforce("Term1 / Term3", "game-a", out _);
                _ = g.FindConflicts();
                _ = g.Hint("game-a");
                if (map.Count != 3) Interlocked.Increment(ref errors);
                _ = g.Restore("术语1 和 术语5 与 术语29", map, "game-a");
            }
        }
        catch (Exception ex) { Console.WriteLine("  reader ex: " + ex.GetType().Name + ": " + ex.Message); Interlocked.Increment(ref errors); }
    })).ToArray();
    var writer = Task.Run(() =>
    {
        try
        {
            for (int i = 0; i < 800; i++)
            {
                g.Entries.Add(new GlossaryEntry { Source = "Tmp" + i, Target = "临时" + i, Enabled = true });
                if (g.Entries.Count > 45) g.Entries.RemoveAt(g.Entries.Count - 1);
            }
        }
        catch (Exception ex) { Console.WriteLine("  writer ex: " + ex.GetType().Name + ": " + ex.Message); Interlocked.Increment(ref errors); }
    });
    Task.WaitAll(readers.Append(writer).ToArray());
    Check("术语并发：UI 边增删、后台 Protect/Restore/Enforce 不抛集合已修改", errors == 0, "errors=" + errors);

    // 动态刷新：磁盘术语表被另一实例保存后，本机服务持有的旧实例能按文件时间戳重载最新术语。
    var path = AppPaths.GlossaryFile;
    var ga = new GlossaryStore();
    ga.Entries.Clear();
    ga.Entries.Add(new GlossaryEntry { Source = "Hero", Target = "英雄", Enabled = true });
    ga.Save();
    var gb = new GlossaryStore();
    gb.Load();
    var before = gb.ActiveFor("").Count == 1 && gb.ActiveFor("")[0].Target == "英雄";
    Thread.Sleep(40);
    ga.Entries[0].Target = "勇士";
    ga.Save();
    var changed = gb.RefreshIfChanged();
    var after = gb.ActiveFor("").Count == 1 && gb.ActiveFor("")[0].Target == "勇士"
                && gb.Hint("").Contains("Hero → 勇士");
    var again = gb.RefreshIfChanged();
    Check("术语动态刷新：文件被另一实例改后 RefreshIfChanged 重载最新术语，未变时不重读",
        before && changed && after && !again, $"before={before} changed={changed} after={after} again={again}");
}
catch (Exception ex) { Check("术语并发/动态刷新自测不崩", false, ex.ToString()); }

// ───────────────────── 5b. GlossaryStore 跨实例三方合并（真实双进程见 twoproc/） ─────────────────────
try
{
    var gpath = AppPaths.GlossaryFile;
    if (File.Exists(gpath)) File.Delete(gpath);
    if (File.Exists(gpath + ".bak")) File.Delete(gpath + ".bak");
    var seed = new GlossaryStore();
    seed.Entries.Clear();
    seed.Entries.Add(new GlossaryEntry { Source = "Hero", Target = "英雄", Note = "orig", Enabled = true });
    seed.Entries.Add(new GlossaryEntry { Source = "Keep", Target = "保留", Enabled = true });
    seed.Save();
    List<GlossaryEntry> Reload()
    {
        var r = new GlossaryStore();
        r.Load();
        return r.Entries.ToList();
    }

    // 两个实例都 Load 同一基线，各新增一条：两条不同新增都要保留（不能互相覆盖/合并成一条）。
    var ma = new GlossaryStore(); ma.Load();
    var mb = new GlossaryStore(); mb.Load();
    ma.Entries.Add(new GlossaryEntry { Source = "FromA", Target = "甲", Enabled = true });
    ma.Save();
    mb.Entries.Add(new GlossaryEntry { Source = "FromB", Target = "乙", Enabled = true });
    mb.Save();
    var afterAdds = Reload();
    Check("术语合并：两实例并发各新增一条 → 双方新增都保留、旧条目不变",
        afterAdds.Count == 4 && afterAdds.Any(e => e.Source == "FromA" && e.Target == "甲")
        && afterAdds.Any(e => e.Source == "FromB" && e.Target == "乙")
        && afterAdds.Any(e => e.Source == "Hero" && e.Target == "英雄")
        && mb.Entries.Any(e => e.Source == "FromA"),
        "count=" + afterAdds.Count + " keys=" + string.Join(",", afterAdds.Select(e => e.Source)));

    // 同一条目不同字段并发修改：A 改 Target，B 改 Note/Enabled → 都保留。
    var fa = new GlossaryStore(); fa.Load();
    var fb = new GlossaryStore(); fb.Load();
    fa.Entries.First(e => e.Source == "Hero").Target = "勇者";
    fa.Save();
    var bh = fb.Entries.First(e => e.Source == "Hero");
    bh.Note = "B备注"; bh.Enabled = false;
    fb.Save();
    var afterFields = Reload();
    var hero = afterFields.FirstOrDefault(e => e.Source == "Hero");
    Check("术语合并：同一条目不同字段并发修改都保留（Target + Note/Enabled）",
        afterFields.Count == 4 && hero is not null && hero.Target == "勇者" && hero.Note == "B备注" && !hero.Enabled,
        hero is null ? "hero missing" : $"Target={hero.Target} Note={hero.Note} Enabled={hero.Enabled}");

    // 同一字段双方改成不同值：后写者胜（本地为准），其余字段不回退。
    var ca = new GlossaryStore(); ca.Load();
    var cb = new GlossaryStore(); cb.Load();
    ca.Entries.First(e => e.Source == "Hero").Target = "A值";
    ca.Save();
    cb.Entries.First(e => e.Source == "Hero").Target = "B值";
    cb.Save();
    hero = Reload().First(e => e.Source == "Hero");
    Check("术语合并：同字段冲突后写者胜且不丢其它字段",
        hero.Target == "B值" && hero.Note == "B备注" && !hero.Enabled,
        $"Target={hero.Target} Note={hero.Note} Enabled={hero.Enabled}");

    // 删除 vs 修改：A 删除 Hero，B 改 Note → 保留 B 的修改（改胜过删）；A 删除 Keep，B 未改 → 删除生效。
    var da = new GlossaryStore(); da.Load();
    var db = new GlossaryStore(); db.Load();
    da.Entries.RemoveAll(e => e.Source == "Hero");
    da.Entries.RemoveAll(e => e.Source == "Keep");
    da.Save();
    db.Entries.First(e => e.Source == "Hero").Note = "改后保留";
    db.Save();
    var afterDel = Reload();
    var heroKept = afterDel.FirstOrDefault(e => e.Source == "Hero");
    Check("术语合并：删除 vs 修改时保留修改方；双方都未改的删除生效",
        afterDel.All(e => e.Source != "Keep") && heroKept is not null && heroKept.Note == "改后保留"
        && afterDel.Any(e => e.Source == "FromA") && afterDel.Any(e => e.Source == "FromB"),
        "keys=" + string.Join(",", afterDel.Select(e => e.Source)));

    // 新实例未 Load 直接 Save 仍是“全量写出”旧语义（自测大量这样建临时表），不会误并进旧文件。
    if (File.Exists(gpath)) File.Delete(gpath);
    var fresh = new GlossaryStore();
    fresh.Entries.Clear();
    fresh.Entries.Add(new GlossaryEntry { Source = "OnlyMe", Target = "唯一", Enabled = true });
    fresh.Save();
    var afterFresh = Reload();
    Check("术语合并：未 Load 的新实例直接 Save 保持旧的全量写出语义",
        afterFresh.Count == 1 && afterFresh[0].Source == "OnlyMe", "count=" + afterFresh.Count);
    if (File.Exists(gpath)) File.Delete(gpath);
    if (File.Exists(gpath + ".bak")) File.Delete(gpath + ".bak");
}
catch (Exception ex) { Check("术语合并自测不崩", false, ex.ToString()); }

// ───────────────────── 6. TranslationCache：旧格式、合并、Clear 不复活、容量上限 ─────────────────────
try
{
    var path = AppPaths.CacheFile;
    var genPath = path + ".gen";
    if (File.Exists(path)) File.Delete(path);
    if (File.Exists(genPath)) File.Delete(genPath);

    // 旧格式（纯字典、无代次旁路文件）兼容。
    File.WriteAllText(path, "{\"legacy\":\"旧缓存\"}", new UTF8Encoding(false));
    var legacy = new TranslationCache();
    legacy.Load();
    Check("缓存兼容：无代次旁路文件的旧格式纯字典可读", legacy.Count == 1 && legacy.TryGet("legacy", out var lv) && lv == "旧缓存",
        "count=" + legacy.Count);

    // Clear 跨实例不复活（audit T8）。
    if (File.Exists(path)) File.Delete(path);
    if (File.Exists(genPath)) File.Delete(genPath);
    var a = new TranslationCache();
    var b = new TranslationCache();
    a.Set("old", "旧值");
    a.Save(true);
    b.Load();
    var bLoadedOld = b.TryGet("old", out var oldV) && oldV == "旧值";
    a.Clear();
    var fileDeleted = !File.Exists(path);
    b.Set("new", "新值");
    b.Save(true);
    var disk = ReadDict(path);
    Check("缓存 Clear：A 清空后旧实例 B 保存不再复活 old，且保留 B 的新键",
        bLoadedOld && fileDeleted && !disk.ContainsKey("old") && disk.GetValueOrDefault("new") == "新值" && disk.Count == 1,
        "keys=" + string.Join(",", disk.Keys.OrderBy(k => k)));
    var c = new TranslationCache();
    c.Load();
    Check("缓存 Clear：新实例加载后也看不到 old（文件+代次一致）",
        !c.TryGet("old", out _) && c.TryGet("new", out var nv) && nv == "新值", "count=" + c.Count);
    // 旧实例 B 在 Clear 之后、Set 之前的旧内存不能被 TryGet 当命中。
    var a2 = new TranslationCache();
    var b2 = new TranslationCache();
    a2.Set("stale", "旧");
    a2.Save(true);
    b2.Load();
    a2.Clear();
    Check("缓存 Clear：旧实例 TryGet 立即不再命中旧键（观察代次）",
        !b2.TryGet("stale", out _), "count=" + b2.Count);

    // 普通跨实例合并 + 同 key 后写者胜（SelfTest.Fixes 场景回归）。
    if (File.Exists(path)) File.Delete(path);
    if (File.Exists(genPath)) File.Delete(genPath);
    var ca = new TranslationCache();
    var cb = new TranslationCache();
    ca.Set("a-1", "A"); ca.Save(true);
    cb.Set("b-1", "B"); cb.Save(true);
    var both = ReadDict(path);
    var mergedOk = both.GetValueOrDefault("a-1") == "A" && both.GetValueOrDefault("b-1") == "B";
    var backA = cb.TryGet("a-1", out var backAv) && backAv == "A";
    ca.Set("a-2", "A2"); ca.Save(true);
    both = ReadDict(path);
    var keepBoth = both.ContainsKey("b-1") && both.ContainsKey("a-2");
    ca.Set("shared", "first"); ca.Save(true);
    cb.Load();
    ca.Set("shared", "second-by-A"); ca.Save(true);
    cb.Set("b-2", "B2"); cb.Save(true);
    both = ReadDict(path);
    var shareOk = both.GetValueOrDefault("shared") == "second-by-A" && both.ContainsKey("b-2");
    cb.Set("shared", "third-by-B"); cb.Save(true);
    ca.Set("a-3", "A3"); ca.Save(true);
    both = ReadDict(path);
    Check("缓存回归：跨实例合并/同 key 未改不覆盖/本次改动方胜出",
        mergedOk && backA && keepBoth && shareOk && both.GetValueOrDefault("shared") == "third-by-B"
        && both.ContainsKey("a-3") && both.GetValueOrDefault("b-2") == "B2",
        $"merged={mergedOk} backA={backA} keepBoth={keepBoth} share={shareOk} shared={both.GetValueOrDefault("shared")}");

    // 容量上限：同轮新写入不淘汰；后续保存淘汰最旧；新一轮写入不被误删。
    if (File.Exists(path)) File.Delete(path);
    if (File.Exists(genPath)) File.Delete(genPath);
    var cap = new TranslationCache();
    for (int i = 0; i < TranslationCache.MaxEntries + 50; i++) cap.Set("k" + i.ToString("D6"), "v" + i);
    cap.Save(true);
    var firstDisk = ReadDict(path);
    Check("缓存容量：首次保存同一轮新写入全部保留（不为上限误删本轮结果）",
        firstDisk.Count == TranslationCache.MaxEntries + 50 && firstDisk.ContainsKey("k000000") && firstDisk.ContainsKey("k" + (TranslationCache.MaxEntries + 49).ToString("D6")),
        "count=" + firstDisk.Count);
    cap.Save(true);
    var trimmed = ReadDict(path);
    Check("缓存容量：后续保存把总量淘汰到 MaxEntries，保留最新条目",
        trimmed.Count == TranslationCache.MaxEntries && !trimmed.ContainsKey("k000000")
        && !trimmed.ContainsKey("k000049") && trimmed.ContainsKey("k000050")
        && trimmed.ContainsKey("k" + (TranslationCache.MaxEntries + 49).ToString("D6")),
        $"count={trimmed.Count} has0={trimmed.ContainsKey("k000000")} has49={trimmed.ContainsKey("k000049")} has50={trimmed.ContainsKey("k000050")}");
    var d = new TranslationCache();
    d.Load();
    for (int i = 0; i < 100; i++) d.Set("new" + i.ToString("D3"), "nv" + i);
    d.Save(true);
    var afterNew = ReadDict(path);
    var newKept = Enumerable.Range(0, 100).All(i => afterNew.ContainsKey("new" + i.ToString("D3")));
    Check("缓存容量：新一轮 100 个新键全部保留，淘汰的是最旧的 100 个旧键",
        afterNew.Count == TranslationCache.MaxEntries && newKept
        && !afterNew.ContainsKey("k000050") && !afterNew.ContainsKey("k000149") && afterNew.ContainsKey("k000150"),
        $"count={afterNew.Count} newKept={newKept}");

    // 清理，避免影响后续（本 harness 使用独立目录）。
    if (File.Exists(path)) File.Delete(path);
    if (File.Exists(genPath)) File.Delete(genPath);
}
catch (Exception ex) { Check("缓存自测不崩", false, ex.ToString()); }

// ───────────────────── 7. 本机翻译服务：真实 usage、预算、动态术语 ─────────────────────
try
{
    if (File.Exists(AppPaths.CacheFile)) File.Delete(AppPaths.CacheFile);
    if (File.Exists(AppPaths.CacheFile + ".gen")) File.Delete(AppPaths.CacheFile + ".gen");

    // 假 OpenAI 服务（仅本机 loopback）。
    using var fake = new FakeOpenAiServer();
    fake.Respond("英雄 来了", 11, 7, 18);
    fake.Respond("勇士", 12, 5, 0);     // total=0 边角：应回 17 并计入总账
    fake.Respond("你好", 12, 5, 0);     // TranslateOneWithUsageAsync 直接用

    var settings = OpenAiSettings();
    var ps = settings.GetProvider("openai");
    ps.BaseUrl = $"http://127.0.0.1:{fake.Port}/v1";
    settings.CacheEnabled = false;
    settings.UseGlossary = true;
    settings.TimeoutSeconds = 5;

    var glossary = new GlossaryStore();
    glossary.Load();
    glossary.Entries.Clear();
    glossary.Entries.Add(new GlossaryEntry { Source = "Hero", Target = "英雄", Enabled = true });
    glossary.Save();

    var port = FreePort();
    var callbacks = 0;
    AppSettings? callbackSettings = null;
    var server = new LocalTranslationServer(port, settings, glossary, new TranslationCache(),
        s => { Interlocked.Increment(ref callbacks); callbackSettings = s; });
    var (ok, msg) = server.Start();
    Check("本机服务：启动", ok, msg);
    if (ok)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var baseUrl = $"http://127.0.0.1:{port}";
            var chat1 = await http.PostAsync(baseUrl + "/v1/chat/completions",
                new StringContent("{\"model\":\"gtbox\",\"messages\":[{\"role\":\"user\",\"content\":\"Hero 来了\"}]}", Encoding.UTF8, "application/json"));
            var chatText1 = await chat1.Content.ReadAsStringAsync();
            var node1 = JsonNode.Parse(chatText1);
            Check("本机服务：/v1/chat/completions 返回真实 usage 11/7/18 并记入共享总账",
                chat1.IsSuccessStatusCode
                && node1?["usage"]?["prompt_tokens"]?.GetValue<long>() == 11
                && node1?["usage"]?["completion_tokens"]?.GetValue<long>() == 7
                && node1?["usage"]?["total_tokens"]?.GetValue<long>() == 18
                && settings.UsagePromptTokensTotal == 11 && settings.UsageCompletionTokensTotal == 7
                && settings.UsageRequestsTotal == 1 && callbacks == 1 && ReferenceEquals(callbackSettings, settings),
                $"status={(int)chat1.StatusCode} usage={node1?["usage"]?.ToJsonString()} ledger={settings.UsagePromptTokensTotal}/{settings.UsageCompletionTokensTotal}/{settings.UsageRequestsTotal} cb={callbacks}");

            // 动态术语：另一实例改术语并保存 → 本机服务无需重启，下一次请求使用“勇士”。
            Thread.Sleep(40);
            var editor = new GlossaryStore();
            editor.Load();
            editor.Entries.First(e => e.Source == "Hero").Target = "勇士";
            editor.Save();
            var plain = await http.GetStringAsync(baseUrl + "/translate?text=" + WebUtility.UrlEncode("Hero"));
            var lastBody = fake.Bodies.LastOrDefault() ?? "";
            Check("本机服务：术语表文件更新后动态读取最新术语（无需重启）",
                plain == "勇士" && lastBody.Contains("Hero → 勇士") && settings.UsageRequestsTotal == 2,
                $"plain={plain} hintOk={lastBody.Contains("Hero → 勇士")} reqs={settings.UsageRequestsTotal}");

            // total=0 的响应：回给调用方的是 p+c=17，总账也加 17。
            var zeroUsage = await server.TranslateOneWithUsageAsync("Hero 二", settings.SourceLang, settings.TargetLang, default);
            Check("本机服务：provider total_tokens=0 时返回并计入 p+c=17",
                zeroUsage.Ok && zeroUsage.PromptTokens == 12 && zeroUsage.CompletionTokens == 5 && zeroUsage.TotalTokens == 17
                && settings.UsagePromptTokensTotal == 35 && settings.UsageCompletionTokensTotal == 17
                && settings.UsageRequestsTotal == 3,
                $"ok={zeroUsage.Ok} usage={zeroUsage.PromptTokens}/{zeroUsage.CompletionTokens}/{zeroUsage.TotalTokens} ledger={settings.UsagePromptTokensTotal}/{settings.UsageCompletionTokensTotal}/{settings.UsageRequestsTotal}");

            // 预算：把上限设为当前累计 → 下一次未命中缓存的请求被拦截且不发往 provider。
            var beforeCount = fake.Bodies.Count;
            settings.UsageBudgetTokens = settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal;
            var blocked = await server.TranslateOneWithUsageAsync("新文本", settings.SourceLang, settings.TargetLang, default);
            Check("本机服务：预算达上限时拒绝新请求且不调用 provider、总账不变",
                !blocked.Ok && blocked.Error.Contains("预算上限") && fake.Bodies.Count == beforeCount
                && settings.UsagePromptTokensTotal == 35 && settings.UsageCompletionTokensTotal == 17,
                $"ok={blocked.Ok} err={blocked.Error} providerCalls={fake.Bodies.Count - beforeCount}");
            var blockedHttp = await http.GetAsync(baseUrl + "/translate?text=" + WebUtility.UrlEncode("新文本"));
            Check("本机服务：预算拦截经 HTTP 返回 502 与预算提示",
                (int)blockedHttp.StatusCode == 502 && (await blockedHttp.Content.ReadAsStringAsync()).Contains("预算上限"),
                "status=" + (int)blockedHttp.StatusCode);
        }
        finally { server.Stop(); server.Dispose(); }
    }
    Check("本机服务：停止", !server.Running);
}
catch (Exception ex) { Check("本机服务自测不崩", false, ex.ToString()); }

Console.WriteLine($"SUMMARY passed={passed} failed={failed}");
return failed == 0 ? 0 : 1;

static Dictionary<string, string> ReadDict(string path)
    => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path, Encoding.UTF8)) ?? new();

static string Short(string s) => s.Length <= 220 ? s : s[..220] + "…";

static int FreePort()
{
    var l = new TcpListener(IPAddress.Loopback, 0);
    l.Start();
    var port = ((IPEndPoint)l.LocalEndpoint).Port;
    l.Stop();
    return port;
}

sealed class ScriptedHandler : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Json)> _responses;
    public List<string> RequestBodies { get; } = new();

    public ScriptedHandler(params (HttpStatusCode Status, string Json)[] responses)
        => _responses = new Queue<(HttpStatusCode, string)>(responses);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestBodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
        if (_responses.Count == 0) throw new InvalidOperationException("脚本化响应已用尽");
        var (status, json) = _responses.Dequeue();
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}

/// <summary>仅监听 127.0.0.1 的极简假 OpenAI 服务：读一个 POST 请求体，按队列回 /chat/completions JSON。</summary>
sealed class FakeOpenAiServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Queue<(string Content, int Prompt, int Completion, int? Total)> _replies = new();
    public int Port { get; }
    public List<string> Bodies { get; } = new();

    public FakeOpenAiServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoop);
    }

    public void Respond(string content, int prompt, int completion, int? total)
    {
        lock (_replies) _replies.Enqueue((content, prompt, completion, total));
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); } catch { break; }
            _ = Task.Run(() => Handle(client));
        }
    }

    private async Task Handle(TcpClient client)
    {
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                var buffer = new byte[8192];
                var ms = new MemoryStream();
                int headerEnd = -1;
                while (headerEnd < 0)
                {
                    var n = await stream.ReadAsync(buffer);
                    if (n <= 0) return;
                    ms.Write(buffer, 0, n);
                    var text = Encoding.ASCII.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                    headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (ms.Length > 1 << 20) return;
                }
                var head = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEnd);
                var len = 0;
                foreach (var line in head.Split("\r\n"))
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(line[15..].Trim(), out len);
                var bodyStart = headerEnd + 4;
                while (ms.Length < bodyStart + len)
                {
                    var n = await stream.ReadAsync(buffer);
                    if (n <= 0) break;
                    ms.Write(buffer, 0, n);
                }
                var body = Encoding.UTF8.GetString(ms.GetBuffer(), bodyStart, Math.Max(0, (int)ms.Length - bodyStart));
                string content; int prompt, completion; int? total;
                lock (_replies)
                {
                    Bodies.Add(body);
                    if (_replies.Count == 0) { content = "[\"你好\"]"; prompt = 1; completion = 1; total = 2; }
                    else (content, prompt, completion, total) = _replies.Dequeue();
                }
                var totalText = total.HasValue ? total.Value.ToString() : "null";
                var json = "{\"choices\":[{\"message\":{\"content\":" + JsonSerializer.Serialize(content) +
                           "},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":" + prompt +
                           ",\"completion_tokens\":" + completion + ",\"total_tokens\":" + totalText + "}}";
                var bytes = Encoding.UTF8.GetBytes(json);
                var responseHead = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + bytes.Length +
                                   "\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(responseHead));
                await stream.WriteAsync(bytes);
                await stream.FlushAsync();
            }
        }
        catch { /* 测试替身：忽略单个连接异常 */ }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        _cts.Dispose();
    }
}
