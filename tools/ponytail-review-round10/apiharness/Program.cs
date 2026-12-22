using System.Reflection;
using System.Text;
using System.Net.Http;
using System.Text.Json;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Translation;
using GTBox.Core.Runtime;

static void Header(string s) => Console.WriteLine("\n=== " + s + " ===");
var mode = args.Length > 0 ? args[0] : "";

if (mode == "dump")
{
    var dict = new Dictionary<string,string> {
        ["Play now Patreon"] = "现在开始支持 Patreon",
        ["Play now"] = "立即",
        ["Click here to continue"] = "点击这里继续",
        ["here"] = "这里",
        ["Continue"] = "继续",
        ["Hello there, traveler. Welcome to the town!"] = "你好，旅行者。欢迎来到小镇！",
        ["Goodbye for now."] = "暂时再见。"
    };
    var js = JsonSerializer.Serialize(dict);
    var script = RuntimeInjection.BuildScript(js, js, false);
    var outDir = args[1];
    Directory.CreateDirectory(outDir);
    File.WriteAllText(Path.Combine(outDir, "injection_head.js"), script, new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(outDir, "boot_sync_shim.js"), MvMzInjector.WebViewMvBootSyncShim, new UTF8Encoding(false));
    Console.WriteLine($"scriptLen={script.Length} hasInlineOwned={script.Contains("inlineOwned")} hasTypeOverlay={script.Contains("__gtbox_type_overlay")} shimLen={MvMzInjector.WebViewMvBootSyncShim.Length}");
}
else if (mode == "renpy")
{
    Header("RenPy combos after 1.87.29 (HEAD a33dc0e)");
    var root = Path.Combine(Path.GetTempPath(), "gtbox-ponytail-r10-renpy");
    if (Directory.Exists(root)) Directory.Delete(root, true);
    Directory.CreateDirectory(Path.Combine(root, "game"));
    File.WriteAllText(Path.Combine(root, "game.exe"), "x");
    var game = new GameEntry { Id = "t", RootDir = root, ExePath = Path.Combine(root, "game.exe"), EngineId = "renpy", EngineName = "Ren'Py", Title = "t" };
    RenpyOverlayPlan Make(params (string kind,string orig,string tr)[] rows)
    {
        var p = new TranslationProject { GameId = "t", GameTitle = "t", EngineId = "renpy" };
        int i = 0;
        foreach (var r in rows) p.Segments.Add(new Segment { Id = "s" + (i++), File = r.kind == "ui" ? "rpyc|game/screen.rpy" : "game/script.rpy", Locator = "1", Original = r.orig, Translated = r.tr, Kind = r.kind });
        return RenpyTranslationOverlay.PlanForProject(game, p);
    }
    var plans = new Dictionary<string,RenpyOverlayPlan> {
        ["uiOnly"] = Make(("ui", "Start Game", "开始游戏")),
        ["runtimeOnly"] = Make(("runtime", "Enter your name:", "输入你的名字：")),
        ["sayOnly"] = Make(("message", "Hello there.", "你好。")),
        ["sayPlusUi"] = Make(("message", "Hello there.", "你好。"), ("ui", "Start Game", "开始游戏")),
        ["sayPlusRuntime"] = Make(("message", "Hello there.", "你好。"), ("runtime", "Enter your name:", "输入你的名字：")),
    };
    foreach (var (name, pl) in plans)
    {
        var c = pl.Content;
        int defTypes = c.IndexOf("_gtbox_string_types = ");
        int defFont = c.IndexOf("def _gtbox_wrap_font");
        int firstUseType = c.IndexOf("isinstance(", StringComparison.Ordinal);
        Console.WriteLine($"{name}: Say={pl.SayEntries} String={pl.StringEntries} Runtime={pl.RuntimeEntries} len={c.Length} FontGroup={c.Contains("FontGroup")} wrapFontDef={defFont>=0} stringTypesDef={defTypes>=0} " +
            $"typesBeforeUse={(defTypes>=0 && (firstUseType<0 || defTypes<firstUseType))} init999Blocks={System.Text.RegularExpressions.Regex.Matches(c, "init 999 python:").Count} hasPy2Compat={c.Contains("(str, unicode)")} hasStrOnly={c.Contains("isinstance(text, str)")}");
        File.WriteAllText(Path.Combine(args[1], $"renpy_{name}.txt"), c, new UTF8Encoding(false));
    }
}
else if (mode == "xunity")
{
    Header("UnityXUnity escape roundtrip after 1.87.29 (HEAD a33dc0e)");
    var dir = Path.Combine(Path.GetTempPath(), "gtbox-ponytail-r10-xunity");
    if (Directory.Exists(dir)) Directory.Delete(dir, true);
    Directory.CreateDirectory(dir);
    string[] keys = {
        "Ends with backslash \\", "Double backslash end \\\\", "Has \\= inside", "Triple \\\\\\= inside",
        "Normal <sprite=5> key", "Literal \\n sequence", "Real newline\nkey", "Trailing space ", "Plain"
    };
    string[] values = {
        "译文尾反斜杠\\", "译文 \\= 和 \\\\", "译文\n第二行", "译文\r\n第三行", "译文\r孤立回车", "Plain译", "译文=", "译文\\\\=", "译文尾空格 "
    };
    var p = new TranslationProject { GameId = "t", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
    for (int i = 0; i < keys.Length; i++) p.Segments.Add(new Segment { Id = "s" + i, File = "x", Locator = i.ToString(), Original = keys[i], Translated = values[i], Kind = "message" });
    var (count, path) = UnityXUnity.Export(p, dir);
    Console.WriteLine($"exported count={count}");
    foreach (var line in File.ReadAllLines(path))
    {
        if (line.StartsWith("//")) continue;
        Console.WriteLine("  LINE: " + line.Replace("\r", "<CR>").Replace("\n", "<LF>"));
    }
    var rawBytes = File.ReadAllBytes(path);
    Console.WriteLine($"file contains raw CR (0x0D) bytes (excluding CRLF): {CountLoneCr(rawBytes)}");
    var back = new TranslationProject { GameId = "t", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
    var (matched, entries, files) = UnityXUnity.Import(back, dir, out var added);
    Console.WriteLine($"imported: matched={matched} entries={entries} added={added}");
    foreach (var s in back.Segments) Console.WriteLine($"  recovered original=[{Esc(s.Original)}] translated=[{Esc(s.Translated)}]");
    int bad = 0;
    foreach (var i in Enumerable.Range(0, keys.Length))
    {
        var s = back.Segments.FirstOrDefault(x => x.Original == keys[i]);
        if (s is null || s.Translated != values[i]) { bad++; Console.WriteLine($"  MISMATCH #{i}: key=[{Esc(keys[i])}] expected=[{Esc(values[i])}] actual=[{Esc(s?.Translated ?? "<missing>")}]"); }
    }
    Console.WriteLine($"roundtrip mismatches={bad}/{keys.Length}");
    // Purge self-cached lines containing backslashes / '='.
    var adir = Path.Combine(dir, "auto"); Directory.CreateDirectory(Path.Combine(adir, "Text"));
    var af = Path.Combine(adir, "Text", "_AutoGeneratedTranslations.txt");
    var autoKeys = new[] { "Self \\", "Self \\= x", "Self <sprite=5>", "Real key" };
    var sb = new StringBuilder();
    foreach (var k in autoKeys) sb.Append(k.Replace("\\", "\\\\").Replace("=", "\\=")).Append('=').Append(k.Replace("\\", "\\\\").Replace("=", "\\=")).AppendLine();
    File.WriteAllText(af, sb.ToString(), new UTF8Encoding(false));
    var purged = UnityXUnity.PurgeSelfCachedAutoGenerated(adir);
    var left = File.ReadAllLines(af).Count(l => l.Trim().Length > 0);
    Console.WriteLine($"auto purge removed={purged} expected={autoKeys.Length} remainingLines={left}");
    static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
    static int CountLoneCr(byte[] b) { int n = 0; for (int i = 0; i < b.Length; i++) if (b[i] == 13 && (i + 1 >= b.Length || b[i + 1] != 10)) n++; return n; }
}
else if (mode == "xunityserver")
{
    Header("XUnityBackendServer bounded history after 1.87.30");
    var p = new TranslationProject { GameId = "t", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
    for (int i = 0; i < 3; i++) p.Segments.Add(new Segment { Id = "s" + i, File = "x", Locator = i.ToString(), Original = "Line " + i, Translated = "译文" + i, Kind = "message" });
    using var srv = new XUnityBackendServer { MissStatus = 200 };
    srv.Load(p); srv.Start(0);
    using var http = new HttpClient();
    for (int i = 0; i < 600; i++) await http.GetStringAsync(srv.Url + "?from=en&to=zh&text=" + Uri.EscapeDataString("Unseen " + i));
    for (int i = 0; i < 600; i++) await http.GetStringAsync(srv.Url + "?from=en&to=zh&text=" + Uri.EscapeDataString("Line " + (i % 3)));
    int QC(string field) { var q = typeof(XUnityBackendServer).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(srv)!; return (int)q.GetType().GetProperty("Count")!.GetValue(q)!; }
    Console.WriteLine($"Hits={srv.Hits} Misses={srv.Misses} queuedHits={QC("_hitHistory")} queuedMisses={QC("_missHistory")}");
    int drainedHits = 0, drainedMiss = 0; while (srv.TryTakeHit(out _)) drainedHits++; while (srv.TryTakeMiss(out _)) drainedMiss++;
    Console.WriteLine($"drainedHits={drainedHits} drainedMiss={drainedMiss} (both should be 512 if bounded)");
}
else if (mode == "unity")
{
    Header("UnityAdapter.Extract noise filter after 1.87.30");
    var root = Path.Combine(Path.GetTempPath(), "gtbox-ponytail-r10-unity");
    if (Directory.Exists(root)) Directory.Delete(root, true);
    var dataDir = Path.Combine(root, "Game_Data"); Directory.CreateDirectory(dataDir);
    File.WriteAllText(Path.Combine(root, "Game.exe"), "x");
    static byte[] Block(params string[] items) { using var ms = new MemoryStream(); foreach (var s in items) { var b = Encoding.UTF8.GetBytes(s); ms.Write(BitConverter.GetBytes((uint)b.Length)); ms.Write(b); } return ms.ToArray(); }
    var samples = new[] {
        "Press X to continue.", "Press Z to interact with objects.", "Visit example.com for more information.",
        "Attack Enemy", "Visit the old cabin tonight.", "Plan B failed, but we keep moving.", "Do you know what e.g. means?",
        "Take the A train downtown.", "She graded it a C yesterday.", "Press X", "Plan B", "Key Z", "Save/Load", "BGM/SFX",
        "OK/Cancel", "Yes/No", "Play/Stop", "Chapter 1", "Stage B", "Grade A", "Sample B file", "Chapter One",
        "Base Layer.switch view", "Base Layer.switch view is active", "Font Material", "Main Camera", "Text title", "wet floor", "Orc pair"
    };
    File.WriteAllBytes(Path.Combine(dataDir, "resources.assets"), Block(samples));
    File.WriteAllBytes(Path.Combine(dataDir, "level0"), Block(samples));
    var game = new GameEntry { Id = "unity-test", RootDir = root, ExePath = Path.Combine(root, "Game.exe"), EngineId = "unity", EngineName = "Unity", Title = "UnityTest" };
    var res = new UnityAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
    var got = res.Segments.Select(s => s.Original).ToHashSet();
    foreach (var s in samples) Console.WriteLine($"  [{(got.Contains(s) ? "KEPT" : "DROPPED")}] {s}");
}
else if (mode == "electron")
{
    Header("ElectronAdapter.ExtractTemplateUiTexts after 1.87.29 (HEAD a33dc0e)");
    var mi = typeof(ElectronAdapter).GetMethod("ExtractTemplateUiTexts", BindingFlags.NonPublic | BindingFlags.Static)!;
    string Run(string js) => string.Join(" | ", (List<string>)mi.Invoke(null, new object[] { js, new ExtractionOptions() })!);
    Console.WriteLine("A html attr fold: " + Run("const h = (id) => `<div>Player ${id} joined</div>` + `<div id=\"app\">Welcome</div>`;"));
    Console.WriteLine("B commented assignment before real: " + Run("// const xn = \"0.0.0\";\\nconst xn = \"0.38.2\"; r.innerHTML=`<div>A GAME v${xn}</div>`;"));
    Console.WriteLine("C block comment stale assignment: " + Run("/* var xn = '1.2.3'; */\\nvar xn = '4.5.6'; r.innerHTML=`<div>Build v${xn}</div>`;"));
    Console.WriteLine("D multiline assignment: " + Run("const xn =\\n  \"0.38.2\"; r.innerHTML=`<div>Build v${xn}</div>`;"));
    Console.WriteLine("E amp-lt double decode: " + Run("const x = `<div>Use &amp;lt;b&amp;gt; to make bold</div>`;"));
    Console.WriteLine("F normal folding: " + Run("const xn=`0.38.2`; r.innerHTML=`<div>Build v${xn}</div>`;"));
    Console.WriteLine("G string containing assignment before real: " + Run("const doc = \"xn = '9.9.9'\"; const xn = \"0.38.2\"; r.innerHTML=`<div>Build v${xn}</div>`;"));
}
