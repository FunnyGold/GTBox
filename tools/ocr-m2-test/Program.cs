using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GTBox.App;
using GTBox.App.Ocr;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Server;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace OcrM2Harness;

internal sealed class UiService : IUiService
{
    public readonly List<string> Infos = new();
    public readonly List<string> Errors = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") => true;
    public void Info(string message) { lock (Infos) Infos.Add(message); }
    public void Error(string message) { lock (Errors) Errors.Add(message); }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}

internal static class Program
{
    private static readonly List<string> _lines = new();
    private static readonly List<object> _checks = new();
    private static readonly List<object> _records = new();
    private static int _pass, _fail, _skip;
    private static string _root = "", _work = "", _data = "", _samples = "";
    private static MockOpenAiServer _mock = null!;
    private const string JaExpected = "勇者よ、目を覚ませ。\nこは始まりの村だ。\n宿屋で休んでいくかい?\n薬草を三つ持っている。";
    private const string EnExpected = "The quick brown fox jumps over the lazy dog.\nPress any key to continue.\nHP 120 / MP 45 / Gold 300";
    private const string ZhExpected = "勇者，你终于醒了。\n这里是起始之村，先休息一下吧。";

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var exit = 0;
        try
        {
            _root = Environment.GetEnvironmentVariable("OCR_M2_ROOT") ?? FindRoot()
                ?? throw new InvalidOperationException("找不到 tools/ocr-m2-test 工作目录；请设置 OCR_M2_ROOT。");
            _work = Environment.GetEnvironmentVariable("OCR_M2_WORK") ?? Path.Combine(_root, "work");
            _data = Path.Combine(_work, "data");
            if (!IsUnder(_data, _work)) throw new InvalidOperationException("隔离数据目录不在 harness work 下：" + _data);
            if (Directory.Exists(_data)) Directory.Delete(_data, true);
            Directory.CreateDirectory(_data);

            // 必须最先设置隔离数据目录，再初始化 AppPaths：不读真实 %LOCALAPPDATA%\GTBox。
            Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _data);
            AppPaths.Initialize();

            _samples = SampleImages.EnsureSamples(Path.Combine(_work, "samples"), Environment.GetEnvironmentVariable("OCR_M2_SAMPLES"));
            _mock = new MockOpenAiServer();
            SeedFixture();

            _lines.Add($"== H1-M2 OCR 取词后端隔离 harness  {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==");
            _lines.Add($"root={_root}");
            _lines.Add($"work={_work}");
            _lines.Add($"AppPaths.DataDir={AppPaths.DataDir} (isolated={IsUnder(AppPaths.DataDir, _work)}) warning={AppPaths.InitializeWarning ?? "(none)"}");
            _lines.Add($"samples={_samples} (composited synthetic images; not game captures)");
            _lines.Add($"MockOpenAI=http://127.0.0.1:{_mock.Port}/v1 (loopback only; mock usage prompt=30 completion=12 total=42; mock text is not real translation quality)");

            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.InvokeAsync(async () =>
            {
                try { exit = await RunAsync(); }
                catch (Exception ex) { _lines.Add("[FATAL] " + ex); exit = 3; }
                finally
                {
                    try { _mock.Dispose(); } catch { }
                    dispatcher.InvokeShutdown();
                }
            });
            Dispatcher.Run();
        }
        catch (Exception ex)
        {
            _lines.Add("[FATAL] " + ex);
            exit = 3;
        }
        finally
        {
            try { _mock?.Dispose(); } catch { }
            _lines.Add("");
            _lines.Add($"汇总：通过 {_pass} / {_pass + _fail + _skip}，失败 {_fail}，跳过 {_skip}（PASS+FAIL 断言 {_pass + _fail}）");
            var text = string.Join("\n", _lines) + "\n";
            try
            {
                Directory.CreateDirectory(_root);
                File.WriteAllText(Path.Combine(_root, "results.txt"), text, new UTF8Encoding(false));
                if (Directory.Exists(_work))
                {
                    File.WriteAllText(Path.Combine(_work, "results.txt"), text, new UTF8Encoding(false));
                    var jsonOpts = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
                    File.WriteAllText(Path.Combine(_work, "summary.json"), JsonSerializer.Serialize(new
                    {
                        time = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"),
                        isolatedDataDir = _data, samplesDir = _samples,
                        pass = _pass, fail = _fail, skip = _skip, checks = _checks, records = _records,
                    }, jsonOpts), new UTF8Encoding(false));
                }
            }
            catch (Exception ex) { _lines.Add("[WARN] 写结果文件失败：" + ex.Message); }
            try { Console.WriteLine(text); } catch { }
        }
        return exit;
    }

    private static string? FindRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var d = new DirectoryInfo(start);
            while (d is not null)
            {
                var cand = Path.Combine(d.FullName, "tools", "ocr-m2-test");
                if (Directory.Exists(cand) && File.Exists(Path.Combine(cand, "OcrM2Harness.csproj"))) return cand;
                d = d.Parent;
            }
        }
        return null;
    }

    private static bool IsUnder(string path, string dir)
    {
        var p = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var d = Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return p.StartsWith(d, StringComparison.OrdinalIgnoreCase);
    }

    private static void Out(string s) => _lines.Add(s);
    private static void Section(string title) { _lines.Add(""); _lines.Add("=== " + title + " ==="); }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        _lines.Add((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " | " + detail : ""));
        _checks.Add(new { name, ok, detail });
    }

    private static void Skip(string name, string why)
    {
        _skip++;
        _lines.Add("[SKIP] " + name + " | " + why);
        _checks.Add(new { name, ok = (bool?)null, detail = "SKIP: " + why });
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static byte[] Png(string name) => File.ReadAllBytes(Path.Combine(_samples, name));

    private static void RecordOcr(string label, OcrRecognitionResult r)
    {
        _lines.Add($"  [{label}] Ok={r.Ok} Code={r.ErrorCode} IsEmpty={r.IsEmpty} req={r.RequestedLanguage} used={r.UsedLanguage ?? "(null)"} lines={r.Lines.Count} ms={r.ElapsedMs} captureMs={r.CaptureElapsedMs} ocrMs={r.RecognitionElapsedMs} image={r.ImageWidth}x{r.ImageHeight} region={(r.Region is { } rg ? $"({rg.X},{rg.Y},{rg.Width},{rg.Height})" : "(png)")}");
        _lines.Add($"    raw=<<<{r.RawText}>>>");
        _lines.Add($"    norm=<<<{r.NormalizedText}>>>");
        if (r.Error.Length > 0) _lines.Add($"    error=<<<{r.Error}>>>");
        foreach (var l in r.Lines)
            _lines.Add($"    line raw=<<<{l.RawText}>>> norm=<<<{l.Text}>>> rect=({l.Left:0.0},{l.Top:0.0},{l.Width:0.0},{l.Height:0.0})");
        _records.Add(new
        {
            label, kind = "ocr", r.Ok, code = r.ErrorCode.ToString(), r.IsEmpty, r.RequestedLanguage, r.UsedLanguage,
            r.RawText, r.NormalizedText, r.Error, r.ElapsedMs, r.CaptureElapsedMs, r.RecognitionElapsedMs,
            r.ImageWidth, r.ImageHeight, region = r.Region, lines = r.Lines,
        });
    }

    private static void RecordTr(string label, OcrTranslateResult r)
    {
        _lines.Add($"  [{label}] Ok={r.Ok} Code={r.ErrorCode} Canceled={r.IsCanceled} BudgetBlocked={r.IsBudgetBlocked} CacheHit={r.CacheHit} req={r.RequestedLanguage} used={r.UsedLanguage ?? "(null)"} tokens={r.PromptTokens}/{r.CompletionTokens}/{r.TotalTokens} ms={r.ElapsedMs} translateMs={r.TranslateElapsedMs} provider=<<<{r.ProviderName}>>>");
        _lines.Add($"    raw=<<<{r.RawText}>>>");
        _lines.Add($"    norm=<<<{r.NormalizedText}>>>");
        _lines.Add($"    translated=<<<{r.TranslatedText}>>>");
        if (r.Error.Length > 0) _lines.Add($"    error=<<<{r.Error}>>>");
        _records.Add(new
        {
            label, kind = "translate", r.Ok, code = r.ErrorCode.ToString(), r.IsCanceled, r.IsBudgetBlocked, r.CacheHit,
            r.RequestedLanguage, r.UsedLanguage, r.RawText, r.NormalizedText, r.TranslatedText, r.Error,
            r.ElapsedMs, r.CaptureElapsedMs, r.OcrElapsedMs, r.TranslateElapsedMs,
            r.PromptTokens, r.CompletionTokens, r.TotalTokens, r.ProviderName,
        });
    }

    private static void SeedFixture()
    {
        var jsonOpts = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var glossary = new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "勇士", Enabled = true, GameId = "", Origin = "ocr-m2-test" },
            new() { Source = "薬草", Target = "药草", Enabled = true, GameId = "", Origin = "ocr-m2-test" },
        };
        File.WriteAllText(AppPaths.GlossaryFile, JsonSerializer.Serialize(glossary, jsonOpts));

        var settings = AppSettings.CreateDefault();
        settings.ProviderId = "openai";
        settings.SourceLang = "ja";
        settings.TargetLang = "zh-CN";
        settings.UseGlossary = true;
        settings.GlossaryEnforce = false;
        settings.ProtectControlCodes = true;
        settings.CacheEnabled = true;
        settings.TimeoutSeconds = 15;
        settings.RetryCount = 0;
        settings.UsagePromptTokensTotal = 0;
        settings.UsageCompletionTokensTotal = 0;
        settings.UsageRequestsTotal = 0;
        settings.UsageBudgetTokens = 1_000_000;
        settings.FallbackProviderIds = new List<string>();
        settings.FallbackAllowPaidProviders = false;
        settings.UpdateAutoCheck = false;
        settings.AutoScanGlossary = false;
        settings.AutoApplyAfterQueue = false;
        var openai = settings.GetProvider("openai");
        openai.Enabled = true;
        openai.ApiKey = "sk-local-mock-not-secret";
        openai.BaseUrl = $"http://127.0.0.1:{_mock.Port}/v1";
        openai.Model = "mock-local-translator";
        openai.MaxCharsPerRequest = 50000;
        openai.RequestsPerSecond = 100;
        openai.MaxTokens = 1024;
        openai.PromptPricePerMillion = 0;
        openai.CompletionPricePerMillion = 0;
        SettingsStore.Save(settings);
    }

    private static async Task<int> RunAsync()
    {
        var jaPng = Png("ja_dialog_white.png");
        var jaDarkPng = Png("ja_dialog_dark.png");
        var jaSmallPng = Png("ja_small.png");
        var jaVerticalPng = Png("ja_vertical.png");
        var enPng = Png("en_dialog.png");
        var zhPng = Png("zh_dialog.png");
        var mixedPng = Png("mixed_ja_en.png");
        foreach (var (name, bytes) in new[]
        {
            ("ja_dialog_white.png", jaPng), ("ja_dialog_dark.png", jaDarkPng), ("ja_small.png", jaSmallPng),
            ("ja_vertical.png", jaVerticalPng), ("en_dialog.png", enPng), ("zh_dialog.png", zhPng), ("mixed_ja_en.png", mixedPng),
        })
            Out($"sample {name} bytes={bytes.Length} sha256={Sha(bytes)}");

        // ─────────────────────────── A. 纯归一化规则 ───────────────────────────
        Section("A. OcrTextNormalizer 纯规则（不需要 OCR）");
        var nJa1 = OcrTextNormalizer.NormalizeLine("勇 者 よ 、 目 を 覚 ま せ 。");
        Out($"NormalizeLine(ja#1) = <<<{nJa1}>>>");
        Check("日文假名/汉字/全角标点间空格去掉：勇 者 よ 、 目 を 覚 ま せ 。 → 勇者よ、目を覚ませ。", nJa1 == "勇者よ、目を覚ませ。", nJa1);
        var nJaQ = OcrTextNormalizer.NormalizeLine("宿 屋 で 休 ん で い く か い ?");
        Check("日文句尾与 ASCII '?' 之间空格去掉且标点保留：→ 宿屋で休んでいくかい?", nJaQ == "宿屋で休んでいくかい?", nJaQ);
        var enLines = new[] { "The quick brown fox jumps over the lazy dog.", "Press any key to continue.", "HP 120 / MP 45 / Gold 300" };
        var nEn = enLines.Select(OcrTextNormalizer.NormalizeLine).ToArray();
        Out($"NormalizeLine(en) = {string.Join(" | ", nEn)}");
        Check("英文行原样保留单词间空格与标点（3 行逐字不变）", nEn.SequenceEqual(enLines), string.Join(" | ", nEn));
        var nZh1 = OcrTextNormalizer.NormalizeLine("勇 者 ， 你 终 于 醒 了 。");
        Check("中文全角标点间空格去掉：→ 勇者，你终于醒了。", nZh1 == "勇者，你终于醒了。", nZh1);
        var nMixed = OcrTextNormalizer.NormalizeLines(new[]
        {
            "勇 者 よ 、 目 を 覚 ま せ 。", "WeIcome to the village.", "薬 草 を 三 つ 持 っ て い る 。",
            "Press any key tO continue.", "  ", "",
        });
        Out($"NormalizeLines(mixed) = <<<{nMixed}>>>");
        Check("混排：日文行去空格，夹在其中的 ASCII 行（含 WeIcome/tO 原样）空格保留，空行丢弃",
            nMixed == "勇者よ、目を覚ませ。\nWeIcome to the village.\n薬草を三つ持っている。\nPress any key tO continue.", nMixed.Replace("\n", "\\n"));
        var nFull = OcrTextNormalizer.NormalizeLine("勇\u3000者\tよ");
        Check("全角空格/制表符位于 CJK 之间同样去掉：勇　者\\tよ → 勇者よ", nFull == "勇者よ", nFull);
        var nKeepEdge = OcrTextNormalizer.NormalizeLine("  日本語 English 単語  ");
        Check("CJK 与 ASCII 边界保留空格且两端 Trim：日本語 English 単語（不被粘连）", nKeepEdge == "日本語 English 単語", nKeepEdge);
        Check("NormalizeText 空/空白返回空串，不抛异常", OcrTextNormalizer.NormalizeText(null) == "" && OcrTextNormalizer.NormalizeText(" \r\n\t ") == "");

        // ─────────────────────────── B. 显式语言映射 ───────────────────────────
        Section("B. 显式语言解析（不静默回退）");
        var realTags = ScreenOcrService.AvailableWindowsLanguages();
        Out("AvailableWindowsLanguages=" + string.Join(",", realTags) + " | OcrService.AvailableLanguages=" + string.Join(",", OcrService.AvailableLanguages()) + " | SupportedRequest=" + string.Join(",", ScreenOcrService.SupportedRequestLanguages));
        Check("AvailableWindowsLanguages 直接委托现有 OcrService.AvailableLanguages", realTags.SequenceEqual(OcrService.AvailableLanguages()));
        Check("支持标签包含 ja-JP/en-US/zh-CN（及 ja/en/zh-Hans-CN）",
            new[] { "ja-JP", "en-US", "zh-CN", "ja", "en", "zh-Hans-CN" }.All(t => ScreenOcrService.SupportedRequestLanguages.Contains(t)),
            string.Join("/", ScreenOcrService.SupportedRequestLanguages));

        var fakeAvail = new[] { "en-US", "ja", "zh-Hans-CN" };
        var rJaMap = ScreenOcrService.ResolveLanguage("ja-JP", fakeAvail);
        Out($"Resolve(ja-JP, {string.Join("/", fakeAvail)}) => Ok={rJaMap.Ok} Known={rJaMap.Known} tag={rJaMap.WindowsTag} err=<<<{rJaMap.Error}>>>");
        Check("显式映射 ja-JP → 本机实际可用标签 ja（Ok=true, Known=true）", rJaMap.Ok && rJaMap.Known && rJaMap.WindowsTag == "ja", rJaMap.WindowsTag ?? "(null)");
        var rZhMap = ScreenOcrService.ResolveLanguage("zh-CN", fakeAvail);
        Out($"Resolve(zh-CN, {string.Join("/", fakeAvail)}) => Ok={rZhMap.Ok} Known={rZhMap.Known} tag={rZhMap.WindowsTag} err=<<<{rZhMap.Error}>>>");
        Check("显式映射 zh-CN → 本机实际可用标签 zh-Hans-CN", rZhMap.Ok && rZhMap.Known && rZhMap.WindowsTag == "zh-Hans-CN", rZhMap.WindowsTag ?? "(null)");
        var rEnMap = ScreenOcrService.ResolveLanguage("en", fakeAvail);
        Check("显式映射 en → 本机实际可用标签 en-US", rEnMap.Ok && rEnMap.WindowsTag == "en-US", rEnMap.WindowsTag ?? "(null)");
        var rTw = ScreenOcrService.ResolveLanguage("zh-TW", fakeAvail);
        Out($"Resolve(zh-TW, {string.Join("/", fakeAvail)}) => Ok={rTw.Ok} Known={rTw.Known} tag={rTw.WindowsTag ?? "(null)"} err=<<<{rTw.Error}>>>");
        Check("不支持的标签 zh-TW 被拒绝（Known=false, Ok=false, 无 WindowsTag，不映射成 zh-Hans-CN）",
            !rTw.Ok && !rTw.Known && rTw.WindowsTag is null && rTw.Error.Contains("不支持") && rTw.Error.Contains("不会猜测或回退"), rTw.Error);
        var rFr = ScreenOcrService.ResolveLanguage("fr-FR", fakeAvail);
        Check("未知标签 fr-FR 被拒绝（LanguageUnsupported 路径）", !rFr.Ok && !rFr.Known && rFr.WindowsTag is null, rFr.Error);
        var rEmpty = ScreenOcrService.ResolveLanguage("", fakeAvail);
        Check("空语言被拒绝（不猜测使用系统默认语言）", !rEmpty.Ok && !rEmpty.Known && rEmpty.WindowsTag is null && rEmpty.Error.Contains("未指定"), rEmpty.Error);
        var rMissingJa = ScreenOcrService.ResolveLanguage("ja-JP", new[] { "en-US", "zh-Hans-CN" });
        Out($"Resolve(ja-JP, en-US/zh-Hans-CN) => Ok={rMissingJa.Ok} Known={rMissingJa.Known} tag={rMissingJa.WindowsTag ?? "(null)"} err=<<<{rMissingJa.Error}>>>");
        Check("缺失 ja 语言包：Known=true, Ok=false, WindowsTag=null，错误提示不会回退（不回退到 zh/en）",
            !rMissingJa.Ok && rMissingJa.Known && rMissingJa.WindowsTag is null && rMissingJa.Error.Contains("本机没有") && rMissingJa.Error.Contains("不会回退"), rMissingJa.Error);
        var rHant = ScreenOcrService.ResolveLanguage("zh-CN", new[] { "en-US", "zh-Hant-TW" });
        Check("只装了繁体 zh-Hant-TW 时 zh-CN 仍明确失败（不跨脚本回退）", !rHant.Ok && rHant.Known && rHant.WindowsTag is null, rHant.Error);

        foreach (var lang in new[] { "ja-JP", "ja", "en-US", "en", "zh-CN", "zh-Hans-CN" })
        {
            var rr = ScreenOcrService.ResolveLanguage(lang);
            Out($"Resolve real ({lang}) => Ok={rr.Ok} tag={rr.WindowsTag ?? "(null)"} available=[{string.Join(",", rr.AvailableTags)}] err=<<<{rr.Error}>>>");
            Check($"真实机器：显式请求 {lang} 能解析到已安装 OCR 标签", rr.Ok && rr.WindowsTag is not null && realTags.Contains(rr.WindowsTag, StringComparer.OrdinalIgnoreCase), rr.WindowsTag ?? rr.Error);
        }
        var jaResolved = ScreenOcrService.ResolveLanguage("ja-JP");
        var enResolved = ScreenOcrService.ResolveLanguage("en-US");
        var zhResolved = ScreenOcrService.ResolveLanguage("zh-CN");
        Check("真实机器存在 ja / en / zh-Hans 三种 OCR 引擎（未漂移到其它语言）",
            jaResolved.Ok && enResolved.Ok && zhResolved.Ok
            && jaResolved.WindowsTag!.StartsWith("ja", StringComparison.OrdinalIgnoreCase)
            && enResolved.WindowsTag!.StartsWith("en", StringComparison.OrdinalIgnoreCase)
            && zhResolved.WindowsTag!.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase),
            $"ja={jaResolved.WindowsTag}, en={enResolved.WindowsTag}, zh={zhResolved.WindowsTag}");

        // ─────────────────────────── C. 真实 Windows OCR ───────────────────────────
        Section("C. 真实 Windows.Media.Ocr（合成样本，不是游戏实拍）");
        var recJa = await ScreenOcrService.RecognizePngAsync(jaPng, "ja-JP");
        RecordOcr("ja_dialog_white.png lang=ja-JP", recJa);
        Check("日文白底样本 zh/ja 显式引擎：Ok=true、ErrorCode=None、UsedLanguage 为解析到的真实标签、非空 Lines≥1",
            recJa.Ok && recJa.ErrorCode == OcrErrorCode.None && recJa.UsedLanguage == jaResolved.WindowsTag && recJa.Lines.Count >= 1 && !recJa.IsEmpty,
            $"Ok={recJa.Ok} used={recJa.UsedLanguage} lines={recJa.Lines.Count} error=<<<{recJa.Error}>>>");
        Check("日文原始输出保留 OCR 插入空格（RawText 含『目 を 覚 ま せ』），归一化后不含『目 を』",
            recJa.RawText.Contains("目 を 覚 ま せ") && !recJa.NormalizedText.Contains("目 を"),
            $"raw=<<<{recJa.RawText.Replace("\n", "\\n")}>>>");
        Check("日文归一化全文与逐条规则输出一致（去 CJK 空格、清点保留、空行无）", recJa.NormalizedText == JaExpected, recJa.NormalizedText.Replace("\n", "\\n"));
        Check("日文行级结果：RawText→Text 逐行等于 NormalizeLine(RawText)，坐标为有限正包围盒",
            recJa.Lines.Count >= 2 && recJa.Lines.All(l => l.Text == OcrTextNormalizer.NormalizeLine(l.RawText) && l.RawText.Length > 0
                && float.IsFinite(l.Left) && float.IsFinite(l.Top) && float.IsFinite(l.Width) && float.IsFinite(l.Height)
                && l.Width > 0 && l.Height > 0 && l.Left >= 0 && l.Top >= 0),
            string.Join("; ", recJa.Lines.Select(l => $"[{l.Text}] ({l.Left},{l.Top},{l.Width},{l.Height})")));
        Check("ElapsedMs/RecognitionElapsedMs 为实际测量值且非负；ImageWidth×Height=780×300",
            recJa.ElapsedMs >= 0 && recJa.RecognitionElapsedMs >= 0 && recJa.ImageWidth == 780 && recJa.ImageHeight == 300,
            $"elapsed={recJa.ElapsedMs} ocrMs={recJa.RecognitionElapsedMs} image={recJa.ImageWidth}x{recJa.ImageHeight}");

        var recEn = await ScreenOcrService.RecognizePngAsync(enPng, "en-US");
        RecordOcr("en_dialog.png lang=en-US", recEn);
        Check("英文 en-US：Ok=true、UsedLanguage=en-US、归一化文本与原文完全一致（ASCII 空格不被吞）",
            recEn.Ok && recEn.UsedLanguage == enResolved.WindowsTag && recEn.NormalizedText == EnExpected,
            recEn.NormalizedText.Replace("\n", "\\n"));
        Check("英文识别结果逐行边界：Lines.Count=3 且每行 NormalizeLine 不变",
            recEn.Lines.Count == 3 && recEn.Lines.Select(l => l.Text).SequenceEqual(enLines),
            string.Join("; ", recEn.Lines.Select(l => l.Text)));

        var recZh = await ScreenOcrService.RecognizePngAsync(zhPng, "zh-CN");
        RecordOcr("zh_dialog.png lang=zh-CN", recZh);
        Check("中文 zh-CN：映射到 zh-Hans-CN、Ok=true、RawText 含 OCR 空格、NormalizedText 等于预期",
            recZh.Ok && recZh.UsedLanguage == zhResolved.WindowsTag && recZh.RawText.Contains("勇 者") && recZh.NormalizedText == ZhExpected,
            recZh.NormalizedText.Replace("\n", "\\n"));
        Check("中文行级 Lines.Count=2，行文本等于『勇者，你终于醒了。』『这里是起始之村，先休息一下吧。』",
            recZh.Lines.Count == 2 && recZh.Lines[0].Text == "勇者，你终于醒了。" && recZh.Lines[1].Text == "这里是起始之村，先休息一下吧。",
            string.Join("; ", recZh.Lines.Select(l => l.Text)));

        var recMixed = await ScreenOcrService.RecognizePngAsync(mixedPng, "ja-JP");
        RecordOcr("mixed_ja_en.png lang=ja-JP", recMixed);
        Check("日英混排 ja-JP：4 行；日文行去空格、英文行（WeIcome to the village. / Press any key tO continue.）空格原样",
            recMixed.Ok && recMixed.NormalizedText == "勇者よ、目を覚ませ。\nWeIcome to the village.\n薬草を三つ持っている。\nPress any key tO continue.",
            recMixed.NormalizedText.Replace("\n", "\\n"));

        var recVert = await ScreenOcrService.RecognizePngAsync(jaVerticalPng, "ja-JP");
        RecordOcr("ja_vertical.png lang=ja-JP", recVert);
        Check("竖排样本 ja-JP：尽力而为——引擎返回纵向列行并保留坐标（至少 1 行，高显著大于宽），不做不可靠重排",
            recVert.Ok && recVert.Lines.Count >= 1 && recVert.Lines.Any(l => l.Height > l.Width * 2) && recVert.NormalizedText.Length > 0,
            $"lines={recVert.Lines.Count} norm=<<<{recVert.NormalizedText.Replace("\n", " | ")}>>>");

        // 同一图片换错语言：用显式不支持的/未映射标签验证绝不回退；另验证不同引擎输出差异（用错引擎乱码，不自动救场）。
        var recNoMap = await ScreenOcrService.RecognizePngAsync(jaPng, "zh-TW");
        RecordOcr("ja_dialog_white.png lang=zh-TW (unsupported)", recNoMap);
        Check("不支持的 zh-TW：识别前即失败 LanguageUnsupported、Lines 为空、Error 含『不支持』『不会猜测或回退』",
            !recNoMap.Ok && recNoMap.ErrorCode == OcrErrorCode.LanguageUnsupported && recNoMap.Lines.Count == 0
            && recNoMap.UsedLanguage is null && recNoMap.Error.Contains("不支持") && recNoMap.Error.Contains("不会猜测或回退"),
            recNoMap.Error);
        var recMissing = await ScreenOcrService.RecognizePngAsync(jaPng, "ko-KR");
        Check("未知 ko-KR：LanguageUnsupported、不产生任何识别文本", !recMissing.Ok && recMissing.ErrorCode == OcrErrorCode.LanguageUnsupported && recMissing.RawText.Length == 0 && recMissing.Lines.Count == 0);

        // 空图/坏图/超时/取消
        var blankPng = SampleImages.RenderBlank(640, 200);
        File.WriteAllBytes(Path.Combine(_work, "blank_640x200.png"), blankPng);
        var recBlank = await ScreenOcrService.RecognizePngAsync(blankPng, "en-US");
        RecordOcr("blank_640x200.png lang=en-US", recBlank);
        Check("纯白合法图片（空图）：Ok=true、ErrorCode=None、IsEmpty=true、Lines=0、Raw/Normalized 空串、不报错",
            recBlank.Ok && recBlank.ErrorCode == OcrErrorCode.None && recBlank.IsEmpty && recBlank.Lines.Count == 0
            && recBlank.RawText == "" && recBlank.NormalizedText == "" && recBlank.Error == "",
            $"Ok={recBlank.Ok} empty={recBlank.IsEmpty} image={recBlank.ImageWidth}x{recBlank.ImageHeight}");

        var recGarbage = await ScreenOcrService.RecognizePngAsync(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 1, 2, 3 }, "en-US");
        RecordOcr("garbage bytes lang=en-US", recGarbage);
        Check("坏图（随机字节）：Ok=false、ErrorCode=InvalidImage、Error 非空、Lines 为空",
            !recGarbage.Ok && recGarbage.ErrorCode == OcrErrorCode.InvalidImage && recGarbage.Error.Length > 0 && recGarbage.Lines.Count == 0,
            recGarbage.Error);
        var truncated = jaPng.Take(Math.Min(180, jaPng.Length / 2)).ToArray();
        var recTruncated = await ScreenOcrService.RecognizePngAsync(truncated, "ja-JP");
        RecordOcr("truncated PNG lang=ja-JP", recTruncated);
        Check("坏图（截断 PNG）：Ok=false、ErrorCode=InvalidImage、不返回半截文本",
            !recTruncated.Ok && recTruncated.ErrorCode == OcrErrorCode.InvalidImage && recTruncated.NormalizedText == "" && recTruncated.Error.Length > 0,
            recTruncated.Error);
        var recEmptyBytes = await ScreenOcrService.RecognizePngAsync(Array.Empty<byte>(), "ja-JP");
        Check("空字节数组：Ok=false、ErrorCode=InvalidImage、Error 含『输入为空』",
            !recEmptyBytes.Ok && recEmptyBytes.ErrorCode == OcrErrorCode.InvalidImage && recEmptyBytes.Error.Contains("输入为空"), recEmptyBytes.Error);
        var recNullBytes = await ScreenOcrService.RecognizePngAsync(null!, "ja-JP");
        Check("null PNG：Ok=false、ErrorCode=InvalidImage、不抛异常",
            !recNullBytes.Ok && recNullBytes.ErrorCode == OcrErrorCode.InvalidImage, recNullBytes.Error);

        var recTimeout = await ScreenOcrService.RecognizePngAsync(jaPng, "ja-JP", TimeSpan.Zero);
        RecordOcr("ja_dialog_white.png lang=ja-JP timeout=0", recTimeout);
        Check("超时（TimeSpan.Zero 确定性立即超时）：Ok=false、ErrorCode=Timeout、Error 含『超时』、无文本",
            !recTimeout.Ok && recTimeout.ErrorCode == OcrErrorCode.Timeout && recTimeout.Error.Contains("超时")
            && recTimeout.RawText == "" && recTimeout.Lines.Count == 0 && recTimeout.UsedLanguage == jaResolved.WindowsTag,
            recTimeout.Error);
        using var preCanceled = new CancellationTokenSource();
        preCanceled.Cancel();
        var recCanceled = await ScreenOcrService.RecognizePngAsync(jaPng, "ja-JP", preCanceled.Token);
        RecordOcr("ja_dialog_white.png lang=ja-JP pre-canceled", recCanceled);
        Check("取消（已取消 CancellationToken）：Ok=false、ErrorCode=Canceled、IsCanceled=true、Error 含『取消』",
            !recCanceled.Ok && recCanceled.ErrorCode == OcrErrorCode.Canceled && recCanceled.IsCanceled && recCanceled.Error.Contains("取消") && recCanceled.Lines.Count == 0,
            recCanceled.Error);

        // ─────────────────────────── D. 翻译编排（字符串委托） ───────────────────────────
        Section("D. OCR→归一化→翻译编排（注入字符串委托 mock）");
        int calls = 0;
        string? seen = null;
        var trMock = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", async (text, token) =>
        {
            calls++;
            seen = text;
            await Task.Yield();
            return "MOCK[" + text + "]";
        });
        RecordTr("ja_dialog_white.png -> string delegate", trMock);
        Check("字符串委托：Ok=true、委托恰好调用 1 次、Error 为空、UsedLanguage 正确",
            trMock.Ok && trMock.ErrorCode == OcrErrorCode.None && calls == 1 && trMock.Error == "" && trMock.UsedLanguage == jaResolved.WindowsTag,
            $"Ok={trMock.Ok} calls={calls} error=<<<{trMock.Error}>>>");
        Check("委托收到的是归一化全文（等于 recJa.NormalizedText，无 CJK 插入空格、多行用 '\\n'）",
            seen == JaExpected && trMock.NormalizedText == JaExpected && trMock.NormalizedText == recJa.NormalizedText && !seen!.Contains("目 を"),
            seen?.Replace("\n", "\\n") ?? "(null)");
        Check("返回 RawText 保留 OCR 原始空格、TranslatedText=MOCK[归一化全文]、Lines 透传",
            trMock.RawText == recJa.RawText && trMock.TranslatedText == "MOCK[" + JaExpected + "]" && trMock.Lines.Count == recJa.Lines.Count,
            $"tx=<<<{trMock.TranslatedText.Replace("\n", "\\n")}>>>");

        int blankCalls = 0;
        var trBlank = await ScreenOcrService.RecognizeAndTranslateAsync(blankPng, "en-US", (text, token) =>
        {
            blankCalls++;
            return Task.FromResult("SHOULD_NOT_CALL");
        });
        RecordTr("blank_640x200.png -> string delegate", trBlank);
        Check("空图 OCR 成功但未识别到文字：Ok=false、ErrorCode=NoText、Error=未识别到可翻译的文字、翻译委托调用 0 次",
            !trBlank.Ok && trBlank.ErrorCode == OcrErrorCode.NoText && trBlank.Error == "未识别到可翻译的文字。"
            && blankCalls == 0 && trBlank.TranslatedText == "" && trBlank.NormalizedText == "",
            $"code={trBlank.ErrorCode} calls={blankCalls} error=<<<{trBlank.Error}>>>");

        int badCalls = 0;
        var trBad = await ScreenOcrService.RecognizeAndTranslateAsync(new byte[] { 1, 2, 3 }, "en-US", (text, token) =>
        {
            badCalls++;
            return Task.FromResult("X");
        });
        Check("坏图：识别失败直接透传 InvalidImage，翻译委托调用 0 次", !trBad.Ok && trBad.ErrorCode == OcrErrorCode.InvalidImage && badCalls == 0, trBad.Error);

        int unsupportedCalls = 0;
        var trUnsupported = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "zh-TW", (text, token) =>
        {
            unsupportedCalls++;
            return Task.FromResult("X");
        });
        Check("语言不支持：透传 LanguageUnsupported，翻译委托调用 0 次（不拿错误引擎文本去翻译）",
            !trUnsupported.Ok && trUnsupported.ErrorCode == OcrErrorCode.LanguageUnsupported && unsupportedCalls == 0, trUnsupported.Error);

        int throwCalls = 0;
        Func<string, CancellationToken, Task<string>> throwingTranslator = (text, token) =>
        {
            throwCalls++;
            throw new InvalidOperationException("boom-from-translator");
        };
        var trThrow = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", throwingTranslator);
        RecordTr("ja_dialog_white.png -> delegate throws", trThrow);
        Check("翻译委托抛异常：Ok=false、ErrorCode=TranslationFailed、Error 含异常信息、保留 Raw/Normalized 供重试",
            !trThrow.Ok && trThrow.ErrorCode == OcrErrorCode.TranslationFailed && throwCalls == 1 && trThrow.Error.Contains("boom-from-translator")
            && trThrow.NormalizedText == JaExpected && trThrow.RawText == recJa.RawText && trThrow.TranslatedText == "",
            trThrow.Error);

        var trWhitespace = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", (text, token) => Task.FromResult("   \r\n "));
        Check("翻译委托返回空白译文：Ok=false、ErrorCode=TranslationFailed、Error 含『没有返回可用译文』",
            !trWhitespace.Ok && trWhitespace.ErrorCode == OcrErrorCode.TranslationFailed && trWhitespace.Error.Contains("没有返回可用译文") && trWhitespace.TranslatedText == "",
            trWhitespace.Error);

        using var midCts = new CancellationTokenSource();
        int midCalls = 0;
        Func<string, CancellationToken, Task<string>> cancelingTranslator = (text, token) =>
        {
            midCalls++;
            midCts.Cancel();
            throw new OperationCanceledException(token);
        };
        var trCancel = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", cancelingTranslator, midCts.Token);
        RecordTr("ja_dialog_white.png -> delegate cancels", trCancel);
        Check("翻译阶段取消：Ok=false、ErrorCode=Canceled、IsCanceled=true、Error=已取消翻译。、保留识别文本（委托确实被调用 1 次）",
            !trCancel.Ok && trCancel.ErrorCode == OcrErrorCode.Canceled && trCancel.IsCanceled && trCancel.Error == "已取消翻译。"
            && midCalls == 1 && trCancel.NormalizedText == JaExpected && trCancel.RawText == recJa.RawText,
            $"code={trCancel.ErrorCode} calls={midCalls} error=<<<{trCancel.Error}>>>");

        int preCalls = 0;
        var trPreCancel = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", (text, token) =>
        {
            preCalls++;
            return Task.FromResult("X");
        }, preCanceled.Token);
        Check("预取消：识别即返回 Canceled，翻译委托调用 0 次", !trPreCancel.Ok && trPreCancel.ErrorCode == OcrErrorCode.Canceled && preCalls == 0, trPreCancel.Error);

        int nullDelegateCalls = 0;
        var trNullDelegate = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", (Func<string, CancellationToken, Task<string>>)null!);
        Check("翻译委托为 null：Ok=false、ErrorCode=InvalidArgument、Error=翻译委托为空。、未产生副作用",
            !trNullDelegate.Ok && trNullDelegate.ErrorCode == OcrErrorCode.InvalidArgument && trNullDelegate.Error == "翻译委托为空。" && nullDelegateCalls == 0,
            trNullDelegate.Error);

        // 直接对已有识别结果调用 TranslateRecognizedAsync（UI 用户修正/重译可走同一路径）
        var trExisting = await ScreenOcrService.TranslateRecognizedAsync(recZh, (text, token) => Task.FromResult("ZH_MOCK[" + text + "]"));
        RecordTr("recZh -> TranslateRecognizedAsync", trExisting);
        Check("TranslateRecognizedAsync 复用识别结果：传入中文归一化文本、Ok=true、RawText/Lines/UsedLanguage 透传",
            trExisting.Ok && trExisting.TranslatedText == "ZH_MOCK[" + ZhExpected + "]" && trExisting.NormalizedText == ZhExpected
            && trExisting.RawText == recZh.RawText && trExisting.Lines.Count == recZh.Lines.Count && trExisting.UsedLanguage == zhResolved.WindowsTag,
            trExisting.TranslatedText.Replace("\n", "\\n"));
        var trExistingNull = await ScreenOcrService.TranslateRecognizedAsync(null, (text, token) => Task.FromResult("X"));
        Check("TranslateRecognizedAsync(null)：Ok=false、ErrorCode=InvalidArgument、Error=识别结果为空。",
            !trExistingNull.Ok && trExistingNull.ErrorCode == OcrErrorCode.InvalidArgument && trExistingNull.Error == "识别结果为空。", trExistingNull.Error);
        var trExistingEmpty = await ScreenOcrService.TranslateRecognizedAsync(recBlank, (text, token) => Task.FromResult("X"));
        Check("TranslateRecognizedAsync(空识别结果)：ErrorCode=NoText 且不调用委托", !trExistingEmpty.Ok && trExistingEmpty.ErrorCode == OcrErrorCode.NoText, trExistingEmpty.Error);

        // ─────────────────────────── E. 真实截屏区域 OCR ───────────────────────────
        Section("E. 屏幕指定区域截图→OCR→归一化→翻译（真实 GDI CopyFromScreen，短暂显示本进程测试窗口）");
        Check("PixelRect.FromDip(10,20,100,50, 1.25,1.5) 向外取整得到物理像素 (12,30,126,75)",
            PixelRect.FromDip(10, 20, 100, 50, 1.25, 1.5) == new PixelRect(12, 30, 126, 75),
            PixelRect.FromDip(10, 20, 100, 50, 1.25, 1.5).ToString());
        var virtualBounds = ScreenOcrService.GetVirtualScreenBounds();
        var primaryBounds = ScreenOcrService.GetPrimaryScreenBounds();
        Out($"PrimaryScreen={primaryBounds} | VirtualScreen={virtualBounds}");
        Check("主屏/虚拟桌面物理像素边界有效（宽高 > 0）", !primaryBounds.IsEmpty && !virtualBounds.IsEmpty, $"primary={primaryBounds} virtual={virtualBounds}");

        var emptyRectCap = await ScreenOcrService.CaptureScreenRegionAsync(new PixelRect(10, 10, 0, 50));
        Check("非法截图区域（宽=0）：Ok=false、ErrorCode=InvalidArgument、Error 含『截图区域无效』",
            !emptyRectCap.Ok && emptyRectCap.ErrorCode == OcrErrorCode.InvalidArgument && emptyRectCap.Png is null && emptyRectCap.Error.Contains("截图区域无效"), emptyRectCap.Error);
        var hugeRectCap = await ScreenOcrService.CaptureScreenRegionAsync(new PixelRect(0, 0, 10001, 100));
        Check("超大截图区域（宽 10001>上限 10000）：Ok=false、ErrorCode=InvalidArgument、Error 含『截图区域过大』",
            !hugeRectCap.Ok && hugeRectCap.ErrorCode == OcrErrorCode.InvalidArgument && hugeRectCap.Error.Contains("截图区域过大"), hugeRectCap.Error);
        var preCancelCap = await ScreenOcrService.CaptureScreenRegionAsync(new PixelRect(0, 0, 100, 100), preCanceled.Token);
        Check("预取消截图：Ok=false、ErrorCode=Canceled、Error=已取消截图。", !preCancelCap.Ok && preCancelCap.ErrorCode == OcrErrorCode.Canceled && preCancelCap.Error == "已取消截图。", preCancelCap.Error);

        var win = new Window
        {
            Title = "GTBox OCR M2 Harness Region Fixture", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Topmost = true, Width = 920, Height = 420, Left = 160, Top = 120,
            Background = Brushes.White, Content = BuildRegionCanvas(),
        };
        try
        {
            win.Show();
            win.UpdateLayout();
            await Task.Delay(500);
            win.UpdateLayout();
            var p0 = win.PointToScreen(new Point(0, 0));
            var p1 = win.PointToScreen(new Point(win.ActualWidth, win.ActualHeight));
            var dpi = VisualTreeHelper.GetDpi(win);
            var full = new PixelRect((int)Math.Round(p0.X), (int)Math.Round(p0.Y),
                (int)Math.Round(p1.X - p0.X), (int)Math.Round(p1.Y - p0.Y));
            var topRegion = new PixelRect(full.X + 8, full.Y + 8, full.Width - 16, Math.Max(20, full.Height / 2 - 12));
            Out($"test window: ActualW/H={win.ActualWidth:0.0}x{win.ActualHeight:0.0} dpiScale={dpi.DpiScaleX:0.00}x{dpi.DpiScaleY:0.00} PointToScreen=({p0.X:0},{p0.Y:0})-({p1.X:0},{p1.Y:0}) full={full} topRegion={topRegion}");

            var cap = await ScreenOcrService.CaptureScreenRegionAsync(full);
            if (cap.Ok && cap.Png is not null)
                File.WriteAllBytes(Path.Combine(_work, "capture_full_window.png"), cap.Png);
            Out($"  [capture full] Ok={cap.Ok} Code={cap.ErrorCode} bytes={cap.Png?.Length ?? 0} ms={cap.ElapsedMs} region={cap.Region} error=<<<{cap.Error}>>>");
            Check("真实区域截图（本进程测试窗口 920×420 物理像素）：Ok=true、PNG 魔数 89 50 4E 47、字节非空、Region=请求区域",
                cap.Ok && cap.Png is not null && cap.Png.Length > 1000 && cap.Png.Length > 8 && cap.Png[0] == 0x89 && cap.Png[1] == 0x50 && cap.Png[2] == 0x4E && cap.Png[3] == 0x47
                && cap.Region == full && cap.ImageWidth == full.Width && cap.ImageHeight == full.Height && cap.Error == "",
                $"Ok={cap.Ok} bytes={cap.Png?.Length ?? 0} region={cap.Region} error=<<<{cap.Error}>>>");

            if (!cap.Ok)
            {
                Skip("区域截图 OCR 与子区域裁切验证", "当前会话无法 GDI 截屏（见上方 CaptureFailed 原文），已用合成 PNG OCR 路径覆盖识别/翻译/错误断言");
            }
            else
            {
                var recRegion = await ScreenOcrService.RecognizeRegionAsync(full, "en-US");
                RecordOcr("capture full window -> RecognizeRegionAsync(en-US)", recRegion);
                Check("截图整窗→OCR：Ok=true、UsedLanguage=en-US、Region=full、识别包含上下两段文字 REGION/OCR/2468 与 OUTSIDE/OMEGA/9753",
                    recRegion.Ok && recRegion.UsedLanguage == enResolved.WindowsTag && recRegion.Region == full
                    && recRegion.ImageWidth == full.Width && recRegion.ImageHeight == full.Height
                    && recRegion.NormalizedText.Contains("REGION") && recRegion.NormalizedText.Contains("2468")
                    && recRegion.NormalizedText.Contains("OUTSIDE") && recRegion.NormalizedText.Contains("9753"),
                    recRegion.NormalizedText.Replace("\n", "\\n"));

                var recTop = await ScreenOcrService.RecognizeRegionAsync(topRegion, "en-US");
                RecordOcr("capture TOP half only -> RecognizeRegionAsync(en-US)", recTop);
                Check("指定子区域截图→OCR：只识别选区内的 REGION/OCR/2468，不包含选区外（下半窗）的 OUTSIDE/OMEGA/9753",
                    recTop.Ok && recTop.Region == topRegion && recTop.ImageWidth == topRegion.Width && recTop.ImageHeight == topRegion.Height
                    && recTop.NormalizedText.Contains("REGION") && recTop.NormalizedText.Contains("2468")
                    && !recTop.NormalizedText.Contains("OUTSIDE") && !recTop.NormalizedText.Contains("OMEGA") && !recTop.NormalizedText.Contains("9753"),
                    recTop.NormalizedText.Replace("\n", "\\n"));

                string? regionSeen = null;
                var trRegion = await ScreenOcrService.RecognizeRegionAndTranslateAsync(topRegion, "en-US", (text, token) =>
                {
                    regionSeen = text;
                    return Task.FromResult("EN_MOCK[" + text + "]");
                });
                RecordTr("capture TOP half -> RecognizeRegionAndTranslateAsync(en-US,string delegate)", trRegion);
                Check("区域→OCR→归一化→翻译 一行编排：Ok=true、委托收到仅选区英文（保留 ASCII 空格、无 OMEGA）、译文=MOCK、OcrElapsedMs≥0",
                    trRegion.Ok && regionSeen == recTop.NormalizedText && trRegion.TranslatedText == "EN_MOCK[" + recTop.NormalizedText + "]"
                    && regionSeen!.Contains("REGION OCR 2468") && !regionSeen.Contains("OMEGA") && trRegion.OcrElapsedMs >= 0 && trRegion.CaptureElapsedMs >= 0,
                    $"seen=<<<{regionSeen?.Replace("\n", "\\n")}>>> translated=<<<{trRegion.TranslatedText.Replace("\n", "\\n")}>>>");

                var recRegionBadLang = await ScreenOcrService.RecognizeRegionAsync(topRegion, "zh-TW");
                Check("区域识别不支持的 zh-TW：LanguageUnsupported，不截屏（CaptureElapsedMs=0）也不回退",
                    !recRegionBadLang.Ok && recRegionBadLang.ErrorCode == OcrErrorCode.LanguageUnsupported && recRegionBadLang.CaptureElapsedMs == 0 && recRegionBadLang.Error.Contains("不支持"),
                    $"code={recRegionBadLang.ErrorCode} captureMs={recRegionBadLang.CaptureElapsedMs} error=<<<{recRegionBadLang.Error}>>>");
            }
        }
        catch (Exception ex)
        {
            Out("[WARN] WPF 测试窗口/截屏阶段异常：" + ex);
            Skip("真实截屏区域验证", "测试窗口阶段异常：" + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { win.Close(); } catch { }
            await Task.Delay(150);
        }

        // ─────────────────────────── F. 真实 M1 VM → Core → 本地 Mock provider ───────────────────────────
        Section("F. 翻译复用真实 MainViewModel.TranslateClipboardTextAsync → GTBox.Core → 127.0.0.1 Mock（隔离数据目录）");
        var ui = new UiService();
        var vm = new MainViewModel(ui);
        var s = vm.Settings;
        Out($"VM settings snapshot: ProviderId={s.ProviderId} SourceLang={s.SourceLang} TargetLang={s.TargetLang} BaseUrl={s.GetProvider("openai").BaseUrl} Glossary={s.UseGlossary} Cache={s.CacheEnabled} Budget={s.UsageBudgetTokens} DataDir={AppPaths.DataDir}");
        Check("隔离环境：AppPaths.DataDir 位于 harness work/data 下，provider 指向 127.0.0.1 本地 Mock（非外网）",
            IsUnder(AppPaths.DataDir, _work) && s.GetProvider("openai").BaseUrl.StartsWith("http://127.0.0.1:", StringComparison.Ordinal),
            $"data={AppPaths.DataDir} baseUrl={s.GetProvider("openai").BaseUrl}");
        Check("VM 未启动本机翻译服务监听（TranslateClipboardTextAsync 单条管线）", !vm.LocalServerRunning, $"LocalServerRunning={vm.LocalServerRunning}");

        long usageBefore = UsageLedger.CumulativeTokens(vm.Settings);
        int reqBefore = _mock.RequestCount;
        // 关键集成：方法组直接传给 ScreenOcrService；编译期证明 ClipboardTranslateResult 重载可用。
        var real1 = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", vm.TranslateClipboardTextAsync);
        RecordTr("REAL VM ja_dialog_white.png -> vm.TranslateClipboardTextAsync", real1);
        var recv1 = _mock.ReceivedSnapshot();
        Out("Mock received (protected text sent to provider): " + string.Join(" ||| ", recv1.Select(t => $"{{{t}}}")));
        Check("真实 VM 委托：Ok=true、Error 为空、TranslatedText 非空、UsedLanguage 为 ja 实际标签、题头 Raw 保留 OCR 空格",
            real1.Ok && real1.ErrorCode == OcrErrorCode.None && real1.Error == "" && real1.TranslatedText.Length > 0
            && real1.UsedLanguage == jaResolved.WindowsTag && real1.RawText == recJa.RawText && real1.NormalizedText == JaExpected,
            $"Ok={real1.Ok} UsedLanguage={real1.UsedLanguage} Error=<<<{real1.Error}>>>");
        Check("OCR→归一化→VM→Core→Mock：发往 provider 恰好 1 次请求，真实 usage 30/12/42 与出参一致且已入账 +42",
            _mock.RequestCount == reqBefore + 1 && real1.PromptTokens == 30 && real1.CompletionTokens == 12 && real1.TotalTokens == 42
            && !real1.CacheHit && UsageLedger.CumulativeTokens(vm.Settings) == usageBefore + 42,
            $"requests {reqBefore}->{_mock.RequestCount} tokens={real1.PromptTokens}/{real1.CompletionTokens}/{real1.TotalTokens} usage {usageBefore}->{UsageLedger.CumulativeTokens(vm.Settings)}");
        Check("术语/占位保护复用：provider 收到的是含 ⟦…⟧ 占位符的受保护文本（不含原始『勇者』），最终译文恢复并强制为『勇士』且无残留占位符",
            recv1.Count > 0 && recv1.Any(t => t.Contains('⟦')) && recv1.All(t => !t.Contains("勇者"))
            && real1.TranslatedText.Contains("〔模拟译文〕") && real1.TranslatedText.Contains("勇士") && real1.TranslatedText.Contains("目を覚ませ")
            && !real1.TranslatedText.Contains('⟦') && !real1.NormalizedText.Contains("目 を"),
            $"translated=<<<{real1.TranslatedText.Replace("\n", "\\n")}>>>");
        Check("真实 VM 返回元数据透传：ProviderName 非空、IsBudgetBlocked=false、TranslateElapsedMs≥0、ElapsedMs≥OcrElapsedMs",
            real1.ProviderName.Length > 0 && !real1.IsBudgetBlocked && real1.TranslateElapsedMs >= 0 && real1.ElapsedMs >= real1.OcrElapsedMs,
            $"provider=<<<{real1.ProviderName}>>> translateMs={real1.TranslateElapsedMs} totalMs={real1.ElapsedMs} ocrMs={real1.OcrElapsedMs}");

        int reqAfter1 = _mock.RequestCount;
        long usageAfter1 = UsageLedger.CumulativeTokens(vm.Settings);
        var real2 = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", vm.TranslateClipboardTextAsync);
        RecordTr("REAL VM second identical OCR (cache expected) -> vm.TranslateClipboardTextAsync", real2);
        Check("二次相同 OCR：共享缓存命中（CacheHit=true、tokens=0/0/0），provider 请求数不变、usage 不重复入账、译文与首轮相同",
            real2.Ok && real2.CacheHit && real2.TranslatedText == real1.TranslatedText && real2.PromptTokens == 0 && real2.CompletionTokens == 0 && real2.TotalTokens == 0
            && _mock.RequestCount == reqAfter1 && UsageLedger.CumulativeTokens(vm.Settings) == usageAfter1,
            $"CacheHit={real2.CacheHit} requests={_mock.RequestCount} usage={UsageLedger.CumulativeTokens(vm.Settings)} translated=<<<{real2.TranslatedText.Replace("\n", "\\n")}>>>");
        Check("隔离数据目录已落盘共享翻译缓存文件（AppPaths.CacheFile），且缓存位于 harness work 下",
            File.Exists(AppPaths.CacheFile) && IsUnder(AppPaths.CacheFile, _work) && vm.Cache.Count >= 1,
            $"CacheFile={AppPaths.CacheFile} cacheCount={vm.Cache.Count}");

        // 预算熔断：把预算设为当前累计值，换一段新文本（ja_small，不在缓存中）必须被 VM/Core 拒绝，不发 provider 请求。
        long budgetBackup = vm.Settings.UsageBudgetTokens;
        long usedNow = UsageLedger.CumulativeTokens(vm.Settings);
        vm.Settings.UsageBudgetTokens = Math.Max(1, usedNow);
        int reqBeforeBudget = _mock.RequestCount;
        var blocked = await ScreenOcrService.RecognizeAndTranslateAsync(jaSmallPng, "ja-JP", vm.TranslateClipboardTextAsync);
        RecordTr("REAL VM ja_small.png under exhausted budget -> vm.TranslateClipboardTextAsync", blocked);
        vm.Settings.UsageBudgetTokens = budgetBackup;
        Check("预算熔断复用：预算用尽时新 OCR 文本被拒绝（Ok=false、ErrorCode=BudgetBlocked、IsBudgetBlocked=true、Error 含『预算上限』、无译文）",
            !blocked.Ok && blocked.ErrorCode == OcrErrorCode.BudgetBlocked && blocked.IsBudgetBlocked && blocked.Error.Contains("预算上限")
            && blocked.TranslatedText == "" && blocked.NormalizedText.Length > 0 && !blocked.CacheHit,
            $"code={blocked.ErrorCode} blocked={blocked.IsBudgetBlocked} error=<<<{blocked.Error}>>> norm=<<<{blocked.NormalizedText.Replace("\n", "\\n")}>>>");
        Check("预算熔断时 provider 请求数不变、usage 不增加（未发外呼/未计费），OCR 识别结果仍保留供界面展示原文",
            _mock.RequestCount == reqBeforeBudget && UsageLedger.CumulativeTokens(vm.Settings) == usedNow
            && blocked.UsedLanguage == jaResolved.WindowsTag && blocked.Lines.Count > 0 && blocked.Recognition is not null,
            $"requests={_mock.RequestCount} usage={UsageLedger.CumulativeTokens(vm.Settings)} usedNow={usedNow} used={blocked.UsedLanguage} lines={blocked.Lines.Count}");

        // 真实 VM 遇到识别为空：不应调用 translate（mock 请求数不增），返回 NoText。
        int reqBeforeBlankVm = _mock.RequestCount;
        var blankVm = await ScreenOcrService.RecognizeAndTranslateAsync(blankPng, "en-US", vm.TranslateClipboardTextAsync);
        Check("接真实 VM 时空图仍为 NoText，不触发 provider 请求且不产生翻译计费",
            !blankVm.Ok && blankVm.ErrorCode == OcrErrorCode.NoText && _mock.RequestCount == reqBeforeBlankVm && blankVm.TranslatedText == "",
            $"code={blankVm.ErrorCode} requests={_mock.RequestCount} error=<<<{blankVm.Error}>>>");

        // ─────────────────────────── G. H1 低项修复回归（F-11/F-12/F-13） ───────────────────────────
        Section("G. H1 低项修复（F-11 结构化 OCR 结果/超时隔离、F-12 空值校验、F-13 英文标点空格保留）");

        // F-13：英文标点后的空格保留；仅 CJK 字符/全角标点旁（或紧跟 CJK 的 ASCII 句读）收拢空格。
        var f13En1 = OcrTextNormalizer.NormalizeLine("Hello world. Next");
        Check("F-13 英文句子句号后的空格保留：Hello world. Next", f13En1 == "Hello world. Next", f13En1);
        var f13En2 = OcrTextNormalizer.NormalizeLine("Note: 日本語");
        Check("F-13 英文冒号标签后接日文的空格保留：Note: 日本語", f13En2 == "Note: 日本語", f13En2);
        var f13En3 = OcrTextNormalizer.NormalizeLine("Version 1.0, 世界");
        Check("F-13 版本/数值逗号后接中文的空格保留：Version 1.0, 世界", f13En3 == "Version 1.0, 世界", f13En3);
        var f13En4 = OcrTextNormalizer.NormalizeLine("Hello, world! 日本語");
        Check("F-13 英文逗号/感叹号后的空格保留：Hello, world! 日本語", f13En4 == "Hello, world! 日本語", f13En4);
        var f13Mix1 = OcrTextNormalizer.NormalizeLine("Note: 日本語 の 説 明");
        Check("F-13 英文标签保留原空格，仅其后的日文 CJK 空格收拢：Note: 日本語の説明", f13Mix1 == "Note: 日本語の説明", f13Mix1);
        var f13Mix2 = OcrTextNormalizer.NormalizeLine("日 本 語 : テスト");
        Check("F-13 CJK 后紧跟 ASCII 冒号贴合并保留冒号后空格：日本語: テスト", f13Mix2 == "日本語: テスト", f13Mix2);
        var f13Mix3 = OcrTextNormalizer.NormalizeLine("日本語 ！ Next");
        Check("F-13 全角感叹号贴 CJK，其后英文前空格保留：日本語！ Next", f13Mix3 == "日本語！ Next", f13Mix3);
        var f13Mix4 = OcrTextNormalizer.NormalizeLine("「 勇 者 」");
        Check("F-13 全角引号与 CJK 之间空格收拢：「勇者」", f13Mix4 == "「勇者」", f13Mix4);
        var f13Num = OcrTextNormalizer.NormalizeLine("価格 1,000 円");
        Check("F-13 数值千分位逗号与英文/数字空格保留：価格 1,000 円", f13Num == "価格 1,000 円", f13Num);
        var f13Ab = OcrTextNormalizer.NormalizeLine("A 日本 B 語 C");
        Check("F-13 ASCII 字母与 CJK 两侧边界空格保留：A 日本 B 語 C", f13Ab == "A 日本 B 語 C", f13Ab);
        var f13JaQ = OcrTextNormalizer.NormalizeLine("宿 屋 で 休 ん で い く か い ?");
        Check("F-13 回归：句尾 CJK 紧跟 ASCII '?' 仍贴合并保留感叹/疑问语义：宿屋で休んでいくかい?", f13JaQ == "宿屋で休んでいくかい?", f13JaQ);
        var f13En5 = OcrTextNormalizer.NormalizeLine("Well... What?! Yes; ok: fine.");
        Check("F-13 纯英文省略号/连续标点/分号冒号句号空格不变", f13En5 == "Well... What?! Yes; ok: fine.", f13En5);

        // F-12：TranslateRecognizedAsync（字符串委托重载）两个空值分别校验，不再出现两边相同的三元。
        var f12NullRec = await ScreenOcrService.TranslateRecognizedAsync((OcrRecognitionResult?)null,
            (Func<string, CancellationToken, Task<string>>)((text, token) => Task.FromResult("SHOULD_NOT_RUN")));
        Check("F-12 recognition=null → InvalidArgument 且错误为『识别结果为空。』，不调用委托",
            !f12NullRec.Ok && f12NullRec.ErrorCode == OcrErrorCode.InvalidArgument && f12NullRec.Error == "识别结果为空。", $"code={f12NullRec.ErrorCode} err=<<<{f12NullRec.Error}>>>");
        var f12NullDelegate = await ScreenOcrService.TranslateRecognizedAsync(recJa,
            (Func<string, CancellationToken, Task<string>>)null!);
        Check("F-12 translate=null（识别结果非空）→ InvalidArgument 且错误为『翻译委托为空。』",
            !f12NullDelegate.Ok && f12NullDelegate.ErrorCode == OcrErrorCode.InvalidArgument && f12NullDelegate.Error == "翻译委托为空。",
            $"code={f12NullDelegate.ErrorCode} err=<<<{f12NullDelegate.Error}>>>");
        var f12BothNull = await ScreenOcrService.TranslateRecognizedAsync((OcrRecognitionResult?)null,
            (Func<string, CancellationToken, Task<string>>)null!);
        Check("F-12 两者都为 null 时优先报告识别结果为空（顺序明确）",
            !f12BothNull.Ok && f12BothNull.ErrorCode == OcrErrorCode.InvalidArgument && f12BothNull.Error == "识别结果为空。",
            $"code={f12BothNull.ErrorCode} err=<<<{f12BothNull.Error}>>>");

        // F-11：OcrService 新增结构化结果（每次调用独立），且不依赖共享静态 LastError。
        var detOk = await OcrService.RecognizePngDetailedAsync(jaPng, jaResolved.WindowsTag);
        Check("F-11 RecognizePngDetailedAsync 有效日文图：Ok=true、Error 为 null、Lines 非空、Diagnostics 含 bitmap/lines 诊断",
            detOk.Ok && detOk.Error is null && detOk.Lines.Count >= 1 && detOk.Diagnostics.Contains("bitmap=") && detOk.Diagnostics.Contains("lines="),
            $"Ok={detOk.Ok} error=<<<{detOk.Error}>>> lines={detOk.Lines.Count} diag=<<<{detOk.Diagnostics}>>>");
        var detBlank = await OcrService.RecognizePngDetailedAsync(blankPng, enResolved.WindowsTag);
        Check("F-11 RecognizePngDetailedAsync 合法空图：Ok=true、Error 为 null、Lines=0（与引擎异常可区分）",
            detBlank.Ok && detBlank.Error is null && detBlank.Lines.Count == 0, $"Ok={detBlank.Ok} error=<<<{detBlank.Error}>>> lines={detBlank.Lines.Count}");
        var detLegacyWarm = await OcrService.RecognizePngAsync(blankPng, enResolved.WindowsTag);
        var legacyBeforeDetailed = OcrService.LastError;
        var detBad = await OcrService.RecognizePngDetailedAsync(new byte[] { 1, 2, 3, 4, 5 }, enResolved.WindowsTag);
        Check("F-11 RecognizePngDetailedAsync 坏图：Ok=false、Error/Diagnostics 以『识别异常』开头且包含异常类型，Lines 为空",
            !detBad.Ok && (detBad.Error ?? "").StartsWith("识别异常", StringComparison.Ordinal) && detBad.Error!.Contains("：")
            && detBad.Diagnostics == detBad.Error && detBad.Lines.Count == 0,
            $"Ok={detBad.Ok} error=<<<{detBad.Error}>>> lines={detBad.Lines.Count}");
        Check("F-11 结构化入口不写共享静态 OcrService.LastError（详细调用前后 LastError 不变）",
            detLegacyWarm.Count == 0 && OcrService.LastError == legacyBeforeDetailed && legacyBeforeDetailed is not null && legacyBeforeDetailed.Contains("lines=0"),
            $"before=<<<{legacyBeforeDetailed}>>> after=<<<{OcrService.LastError}>>>");

        // 场景 1：旧静态 LastError 仍是失败诊断时，另一个成功返回空列表的 ScreenOcrService 调用不得被误判为 EngineFailure。
        var legacyBad = await OcrService.RecognizePngAsync(new byte[] { 9, 8, 7 }, enResolved.WindowsTag);
        var staticFailure = OcrService.LastError ?? "";
        var blankAfterStaticFailure = await ScreenOcrService.RecognizePngAsync(blankPng, "en-US");
        Check("F-11 共享 LastError 残留『识别异常』时，合法空图仍为 Ok=true/IsEmpty=true（旧实现会误报 EngineFailure）",
            legacyBad.Count == 0 && staticFailure.StartsWith("识别异常", StringComparison.Ordinal)
            && blankAfterStaticFailure.Ok && blankAfterStaticFailure.IsEmpty && blankAfterStaticFailure.ErrorCode == OcrErrorCode.None,
            $"static=<<<{staticFailure}>>> Ok={blankAfterStaticFailure.Ok} code={blankAfterStaticFailure.ErrorCode} empty={blankAfterStaticFailure.IsEmpty}");

        // 场景 2：并发调用互不污染——坏图结构化识别与合法空图结构化识别同时在跑，各自结果/诊断独立。
        var concurrentBad = OcrService.RecognizePngDetailedAsync(new byte[] { 1, 3, 5, 7 }, enResolved.WindowsTag);
        var concurrentGood = OcrService.RecognizePngDetailedAsync(blankPng, enResolved.WindowsTag);
        await Task.WhenAll(concurrentBad, concurrentGood);
        Check("F-11 并发调用隔离：坏图结果失败、空图结果成功且诊断互不覆盖（不共享静态状态）",
            !concurrentBad.Result.Ok && concurrentBad.Result.Lines.Count == 0 && concurrentBad.Result.Diagnostics.StartsWith("识别异常", StringComparison.Ordinal)
            && concurrentGood.Result.Ok && concurrentGood.Result.Error is null && concurrentGood.Result.Lines.Count == 0,
            $"bad=Ok:{concurrentBad.Result.Ok} diag=<<<{concurrentBad.Result.Diagnostics}>>> good=Ok:{concurrentGood.Result.Ok} err=<<<{concurrentGood.Result.Error}>>> diag=<<<{concurrentGood.Result.Diagnostics}>>>");

        // 场景 3：超时后底层识别任务继续收尾，但不得写共享静态状态；等待足够时间后 LastError 仍保持原值，且后续调用正常。
        var legacyWarm2 = await OcrService.RecognizePngAsync(blankPng, enResolved.WindowsTag);
        var staticBeforeTimeout = OcrService.LastError;
        var timedOut = await ScreenOcrService.RecognizePngAsync(jaPng, jaResolved.WindowsTag, TimeSpan.FromMilliseconds(1));
        var immediateStaticAfter = OcrService.LastError;
        await Task.Delay(2500);
        var lateStaticAfter = OcrService.LastError;
        var blankAfterTimeout = await ScreenOcrService.RecognizePngAsync(blankPng, "en-US");
        Check("F-11 1ms 超时：调用方得到 Timeout（放弃等待）而非假成功/异常",
            !timedOut.Ok && timedOut.ErrorCode == OcrErrorCode.Timeout && timedOut.Error.Contains("超时"),
            $"Ok={timedOut.Ok} code={timedOut.ErrorCode} err=<<<{timedOut.Error}>>>");
        Check("F-11 超时后底层任务继续完成期间不再写 OcrService.LastError（立即/2.5s 后均与超时前一致），后续空图 OCR 仍为 Ok+IsEmpty",
            legacyWarm2.Count == 0 && immediateStaticAfter == staticBeforeTimeout && lateStaticAfter == staticBeforeTimeout
            && blankAfterTimeout.Ok && blankAfterTimeout.IsEmpty,
            $"before=<<<{staticBeforeTimeout}>>> immediate=<<<{immediateStaticAfter}>>> late=<<<{lateStaticAfter}>>> blankOk={blankAfterTimeout.Ok} code={blankAfterTimeout.ErrorCode}");

        return _fail == 0 ? 0 : 1;
    }

    private static Canvas BuildRegionCanvas()
    {
        var canvas = new Canvas { Background = Brushes.White };
        var top = new TextBlock
        {
            Text = "REGION OCR 2468", FontFamily = new FontFamily("Arial"), FontSize = 46, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
        };
        Canvas.SetLeft(top, 44); Canvas.SetTop(top, 30);
        var bottom = new TextBlock
        {
            Text = "OUTSIDE OMEGA 9753", FontFamily = new FontFamily("Arial"), FontSize = 42, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
        };
        Canvas.SetLeft(bottom, 44); Canvas.SetTop(bottom, 236);
        canvas.Children.Add(top);
        canvas.Children.Add(bottom);
        return canvas;
    }
}
