using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Proofread;
using GTBox.Core.Server;
using GTBox.Core.Translation;

// GTBox 1.86.0–1.87.2 只读质量审查的隔离 PoC：只引用生产 GTBox.Core（不改任何生产文件），
// 全部数据落在本目录 _runtime 下的临时隔离目录，不访问外网/真实数据/真实 Key。
var root = Path.Combine(AppContext.BaseDirectory, "_runtime");
if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
Directory.CreateDirectory(root);
var lines = new List<string>();
void Log(string s) { Console.WriteLine(s); lines.Add(s); }

// ───────────────────────────── PoC A：TM 瞬时读取失败后下一次合并清空原库 ─────────────────────────────
try
{
    var dirA = Path.Combine(root, "A");
    Directory.CreateDirectory(dirA);
    AppPaths.Initialize(dirA);
    var tm = TranslationMemoryStore.ForDataDir(dirA);
    TranslationMemoryEntry E(string o, string t) => new() { Original = o, Translated = t, SourceLang = "ja", TargetLang = "zh-CN", GameId = "g1", CreatedAt = 100 };
    tm.ReplaceAll(new[] { E("勇者よ", "勇者啊"), E("薬草", "药草") });
    var before = tm.Snapshot().Select(x => x.Original).OrderBy(x => x).ToArray();
    Log($"[A] 初始写入 {before.Length} 条：{string.Join(" / ", before)}");
    // 模拟“库已落盘 → 另一进程/备份工具/杀软瞬时独占该文件（FileShare.None）→ 此时新建 Store（如重启/自测/其它模块）首次查询”
    foreach (var share in new[] { FileShare.None, FileShare.Delete, FileShare.Read })
    {
        var dirShare = Path.Combine(root, "A-" + share);
        Directory.CreateDirectory(dirShare);
        var tmShare = TranslationMemoryStore.ForDataDir(dirShare);
        tmShare.ReplaceAll(new[] { E("勇者よ", "勇者啊"), E("薬草", "药草") });
        using (var lockFs = new FileStream(tmShare.FilePath, FileMode.Open, FileAccess.ReadWrite, share))
        {
            var fresh = TranslationMemoryStore.ForDataDir(dirShare); // 没有缓存戳的实例：EnsureFreshLocked 会尝试读盘
            var c = fresh.Count;
            Log($"[A/{share}] 独占期间新实例 Count 返回 {c}（读失败被当作空库）");
            lockFs.Dispose();      // 先释放锁，再用同一实例继续（期间文件未变化，戳一致时不会重读）
            var merge = fresh.Merge(new[] { E("回復", "回复") });
            var afterMem = fresh.Snapshot().Select(x => x.Original).OrderBy(x => x).ToArray();
            var diskJson = File.ReadAllText(fresh.FilePath);
            var afterDisk = System.Text.Json.JsonDocument.Parse(diskJson).RootElement.GetProperty("Entries").GetArrayLength();
            Log($"[A/{share}] 解锁后同一实例 Merge：Added={merge.Added}；内存现存 {afterMem.Length} 条 [{string.Join(" / ", afterMem)}]；磁盘现存 {afterDisk} 条");
            Log($"[A/{share}] 结论（数据丢失）={(afterMem.Length == 1 && afterMem[0] == "回復" && afterDisk == 1)}");
        }
    }
}
catch (Exception ex) { Log("[A] 异常：" + ex); }

// ───────────────────────────── PoC B：资产包导入在术语落盘失败时仍报告成功 ─────────────────────────────
try
{
    var dirB = Path.Combine(root, "B");
    Directory.CreateDirectory(dirB);
    AppPaths.Initialize(dirB);
    var project = new TranslationProject
    {
        GameId = "g1", GameTitle = "PoC", EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo",
        Segments = new List<Segment> { new() { Id = "s1", File = "Map001.json", Locator = "events[0]", Original = "こんにちは", Translated = "你好" } }
    };
    var exportGlossary = new GlossaryStore();
    exportGlossary.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "勇士", Enabled = true });
    var exportTm = TranslationMemoryStore.ForDataDir(dirB);
    var pack = Path.Combine(dirB, "sample.gtbpack");
    var exp = AssetPack.Export(pack, project, exportGlossary, exportTm, new AssetPackOptions { IncludeGameTitle = true, GameTitle = "PoC" });
    Log($"[B] 导出成功：glossary={exp.GlossaryCount} tm={exp.TmCount} bytes={exp.Bytes}");

    // 场景 B1：目标 glossary.json 路径不可写（被目录占用/权限损坏）
    var glossaryPath = AppPaths.GlossaryFile;
    Directory.CreateDirectory(glossaryPath);
    var importGlossary = new GlossaryStore();
    var importTm = new TranslationMemoryStore(Path.Combine(dirB, "tm-target.json"));
    var res = AssetPack.Import(pack, importGlossary, importTm, new AssetPackImportStrategy { CurrentGameId = "g1", TmScope = "project", GlossaryConflict = "skip" });
    Log($"[B1] Import 返回：GlossaryAdded={res.GlossaryAdded} GlossaryUpdated={res.GlossaryUpdated} TmAdded={res.TmAdded} Summary={res.Summary}");
    Log($"[B1] 内存 Glossary.Entries={importGlossary.Entries.Count}；磁盘 glossary.json 存在文件={File.Exists(glossaryPath)}（实际是目录吗={Directory.Exists(glossaryPath)}）；TM 落盘条目={importTm.Count}");
    Log($"[B1] 结论（假成功）={(res.GlossaryAdded == 1 && importGlossary.Entries.Count == 1 && !File.Exists(glossaryPath) && importTm.Count == 1)}：报告已新增术语，但 glossary.json 未写出；重启后术语丢失而 TM 保留");
    Directory.Delete(glossaryPath);

    // 场景 B2：glossary.json 只读（权限/只读属性）
    var g2 = new GlossaryStore();
    g2.Entries.Add(new GlossaryEntry { Source = "既存", Target = "已有", Enabled = true });
    g2.Save(); // baseline 建立，写出磁盘
    File.SetAttributes(glossaryPath, FileAttributes.ReadOnly);
    var res2 = AssetPack.Import(pack, g2, new TranslationMemoryStore(Path.Combine(dirB, "tm-target2.json")), new AssetPackImportStrategy { CurrentGameId = "g1", TmScope = "project" });
    var diskSources2 = System.Text.Json.JsonDocument.Parse(File.ReadAllText(glossaryPath)).RootElement.EnumerateArray().Select(x => x.GetProperty("Source").GetString()).ToArray();
    Log($"[B2] 只读 glossary.json 时 Import 返回：GlossaryAdded={res2.GlossaryAdded}；内存条数={g2.Entries.Count}；磁盘条目=[{string.Join(" / ", diskSources2)}]");
    Log($"[B2] 结论（假成功）={(res2.GlossaryAdded == 1 && g2.Entries.Count == 2 && diskSources2.Length == 1)}：内存新增成功、磁盘未写入，Import 未抛异常/未回滚");
    File.SetAttributes(glossaryPath, FileAttributes.Normal);
}
catch (Exception ex) { Log("[B] 异常：" + ex); }

// ───────────────────────────── PoC C：查找替换正则每段独立超时、无全局上限 ─────────────────────────────
try
{
    var segs = Enumerable.Range(0, 12).Select(i => new Segment { Id = "s" + i, File = "f", Original = "orig", Translated = new string('a', 28) + "!" }).ToList();
    var proj = new TranslationProject { GameId = "g1", Segments = segs };
    var sw = Stopwatch.StartNew();
    var pv = FindReplaceEngine.Preview(proj, null, new FindReplaceOptions { Find = "(a+)+$", ReplaceWith = "x", UseRegex = true, RegexTimeoutMs = 100 });
    sw.Stop();
    Log($"[C] 12 段文本、单段正则超时 100ms：总耗时 {sw.ElapsedMilliseconds}ms，HasError={pv.HasError}，Error={pv.Error}");
    Log($"[C] 结论：首次段超时即整体返回 ErrorPreview（总耗时约 {sw.ElapsedMilliseconds}ms，非 12×100ms）；未发现按段线性放大，反向验证通过（仍无取消令牌，单次预览最坏≈一次超时时间）");

    // C2：受保护标记保护有效性抽查（正常行为，作为对照）
    var seg = new Segment { Id = "p", File = "f", Original = "orig", Translated = "\\N[1] 你好 世界" };
    var p = new TranslationProject { GameId = "g2", Segments = new List<Segment> { seg } };
    var p1 = FindReplaceEngine.Preview(p, null, new FindReplaceOptions { Find = "\\N[1]", ReplaceWith = "X" });
    var p2 = FindReplaceEngine.Preview(p, null, new FindReplaceOptions { Find = "你好", ReplaceWith = "您好" });
    var p3 = FindReplaceEngine.Preview(p, null, new FindReplaceOptions { Find = "世界", ReplaceWith = "{0}" });
    Log($"[C2] 替换控制码本身：CanApply={p1.Entries.FirstOrDefault()?.CanApply} 原因={p1.Entries.FirstOrDefault()?.Reason}");
    Log($"[C2] 替换普通文本：CanApply={p2.Entries.FirstOrDefault()?.CanApply} After={p2.Entries.FirstOrDefault()?.After}");
    Log($"[C2] 替换引入新占位符：CanApply={p3.Entries.FirstOrDefault()?.CanApply} 原因={p3.Entries.FirstOrDefault()?.Reason}");
}
catch (Exception ex) { Log("[C] 异常：" + ex); }

// ───────────────────────────── PoC D：本机服务回退成功时返回 usage 不含失败尝试（界面少报 tokens） ─────────────────────────────
try
{
    var dirD = Path.Combine(root, "D");
    Directory.CreateDirectory(dirD);
    AppPaths.Initialize(dirD);
    var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var port = ((IPEndPoint)listener.LocalEndpoint).Port;
    _ = Task.Run(async () =>
    {
        while (true)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(); } catch { break; }
            _ = Task.Run(async () =>
            {
                using (client)
                {
                    try
                    {
                        var stream = client.GetStream();
                        var buf = new byte[65536];
                        var sb = new StringBuilder();
                        int n;
                        while ((n = await stream.ReadAsync(buf)) > 0)
                        {
                            sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                            var s = sb.ToString();
                            var he = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (he < 0) continue;
                            var headers = s[..he];
                            var cl = 0;
                            foreach (var line in headers.Split("\r\n"))
                                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(line[15..].Trim(), out cl);
                            if (Encoding.UTF8.GetByteCount(s[(he + 4)..]) < cl) continue;
                            var path = headers.Split("\r\n")[0].Split(' ')[1];
                            string json = path.StartsWith("/v1/chat/completions", StringComparison.Ordinal)
                                ? "{\"choices\":[{\"message\":{\"content\":\"\",\"reasoning_content\":\"先想一想……\"},\"finish_reason\":\"length\"}],\"usage\":{\"prompt_tokens\":50,\"completion_tokens\":10,\"total_tokens\":60}}"
                                : "{\"translatedText\":\"备用译文\"}";
                            var body = Encoding.UTF8.GetBytes(json);
                            var head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                            await stream.WriteAsync(head);
                            await stream.WriteAsync(body);
                            await stream.FlushAsync();
                            break;
                        }
                    }
                    catch { }
                }
            });
        }
    });
    var st = AppSettings.CreateDefault();
    st.ProviderId = "openai";
    st.SourceLang = "zh-CN"; st.TargetLang = "en";
    st.UseGlossary = false; st.ProtectControlCodes = false; st.CacheEnabled = false; st.TimeoutSeconds = 30;
    st.FallbackProviderIds = new List<string> { "libretranslate" };
    var oa = st.GetProvider("openai");
    oa.BaseUrl = $"http://127.0.0.1:{port}/v1"; oa.ApiKey = "poc-key"; oa.Model = "poc"; oa.DisableThinking = true;
    var lt = st.GetProvider("libretranslate");
    lt.Enabled = true; lt.BaseUrl = $"http://127.0.0.1:{port}/libre";
    var server = new LocalTranslationServer(0, st, new GlossaryStore(), new TranslationCache()) { GameId = "g1" };
    var r = await server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", CancellationToken.None);
    var ledger = UsageLedger.CumulativeTokens(st);
    Log($"[D] Ok={r.Ok} Text={r.Text} FallbackUsed={r.FallbackUsed} Attempts={r.Attempts} FallbackAttempts={r.FallbackAttempts}");
    Log($"[D] 返回给调用方/浮窗的 tokens：Prompt={r.PromptTokens} Completion={r.CompletionTokens} Total={r.TotalTokens}；账本实际入账={ledger}；请求数={st.UsageRequestsTotal}");
    Log($"[D] 结论（少报）={(r.Ok && r.FallbackUsed && r.TotalTokens == 0 && ledger == 60)}：主引擎失败尝试已产生并计入 60 tokens，但结果对象为 0，剪贴板/OCR 浮窗会显示“0 tokens”");
    listener.Stop();
}
catch (Exception ex) { Log("[D] 异常：" + ex); }

File.WriteAllText(Path.Combine(root, "..", "results.txt"), string.Join(Environment.NewLine, lines), new UTF8Encoding(false));
return 0;
