using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using GTBox.App;
using GTBox.App.Ocr;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

// GTBox 1.87.11 补测 harness（Release，进程内，不启动任何真实 WPF 窗口）：
//   A) F-25：3005 条已译项目在界面筛选范围（3000 条）下的截断警告，以及全项目范围 3005 条无截断警告；
//   B) F-07：反射 ConstructivistShellWindow.FormatTokenPart / FormatOcrTranslationInfo，核对普通/回退/缓存状态行 token 文案；
//   C) F-23：占用 MainViewModel._clipboardTranslateGate 后在当前测试线程调用 OnClosing()，计量有界等待 ~2000ms 与安全 detach 日志。
namespace GTBox.QualityFixes.F25Large;

internal static class Program
{
    private static int _pass;
    private static int _fail;
    private static readonly StringBuilder Report = new();

    private static void Line(string s = "")
    {
        Console.WriteLine(s);
        Report.AppendLine(s);
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Line((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " | " + detail : ""));
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var outDir = args.Length > 0 ? Path.GetFullPath(args[0]) : AppContext.BaseDirectory;
        var root = Path.Combine(Path.GetTempPath(), "GTBoxF25LargeVerify-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(root);
        AppPaths.Initialize(root);
        Line("== GTBox F25/F07/F23 补测（Release 进程内 harness） ==");
        Line($"time={DateTime.Now:yyyy-MM-dd HH:mm:ss} runtime={Environment.Version} os={Environment.OSVersion} arch={System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        Line($"apartment={Thread.CurrentThread.GetApartmentState()} isolatedRoot={root}");
        Line($"process={Environment.ProcessPath}");
        Line($"GTBox.App assembly={typeof(MainViewModel).Assembly.Location} ver={typeof(MainViewModel).Assembly.GetName().Version}");
        Line();

        try
        {
            RunF25();
            Line();
            RunF07(outDir);
            Line();
            RunF23(outDir);
        }
        catch (Exception ex)
        {
            _fail++;
            Line("[FAIL] 未处理异常：" + ex);
        }
        finally
        {
            try
            {
                if (Directory.Exists(root) && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(root, true);
            }
            catch { }
        }

        Line();
        Line($"SUMMARY passed={_pass} failed={_fail}");
        try { File.WriteAllText(Path.Combine(outDir, "f25-results.txt"), Report.ToString(), new UTF8Encoding(false)); } catch { }
        return _fail == 0 ? 0 : 1;
    }

    private static void SetProject(MainViewModel vm, TranslationProject p)
        => typeof(MainViewModel).GetProperty(nameof(MainViewModel.Project))!.SetValue(vm, p);

    private static string Sha256File(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    private static void RunF25()
    {
        Line("== A) F-25：3005 条项目，界面列表 3000 条截断警告 / 全项目 3005 条 ==");
        const string id = "f25-large-3005";
        const string find = "苹果";
        const string replace = "梨";
        const int total = 3005;
        const int shown = 3000;
        var p = new TranslationProject
        {
            GameId = id, GameTitle = "F25-Large-3005", EngineId = "mv",
            SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
        };
        for (var i = 0; i < total; i++)
        {
            p.Segments.Add(new Segment
            {
                Id = "s" + i, File = "Map001.json", Locator = "L" + i,
                Original = "源_" + i, Translated = find + "_" + i, Kind = "message"
            });
        }
        var savedPath = ProjectStore.PathFor(id);
        ProjectStore.Save(p);
        Check("F25-01 已保存 3005 条已译项目到隔离临时目录", File.Exists(savedPath) && p.Segments.Count == total, $"path={savedPath}");
        var hash0 = Sha256File(savedPath);
        var write0 = File.GetLastWriteTimeUtc(savedPath);
        var len0 = new FileInfo(savedPath).Length;

        var loaded = ProjectStore.Load(id)!;
        Check("F25-02 重新加载项目含 3005 条且译文均为查找词命中", loaded.Segments.Count == total
            && loaded.Segments.All(s => s.Translated?.Contains(find, StringComparison.Ordinal) == true)
            && loaded.Segments[0].Translated == "苹果_0" && loaded.Segments[3004].Translated == "苹果_3004",
            $"segments={loaded.Segments.Count} first={loaded.Segments[0].Translated} last={loaded.Segments[^1].Translated}");

        var vm = new MainViewModel(new HarnessUi());
        try
        {
            SetProject(vm, loaded);
            vm.FindReplaceFind = find;
            vm.FindReplaceWith = replace;
            vm.SetFindReplaceCurrentFilteredCount(shown);
            var scopeCountBefore = vm.Segments.Count;
            Check("F25-03 界面筛选后的 Segments 受 3000 条显示上限截断", scopeCountBefore == shown,
                $"Segments.Count={scopeCountBefore} project.Segments.Count={loaded.Segments.Count}");

            vm.FindReplaceScopeAllProject = false;
            var scopeTextFiltered = vm.FindReplaceScopeText;
            Check("F25-04 切到当前筛选范围后范围说明为 3,000/3,005", scopeTextFiltered.Contains("当前筛选范围：3,000/3,005 条"),
                scopeTextFiltered);

            // 显式按界面当前筛选列表（前 3000 条）预览，只读不应用。
            var pvFiltered = vm.FindReplacePreviewForDefaultScope(loaded.Segments.Take(shown));
            var warnings = pvFiltered.Warnings;
            var actualWarning = warnings.Count > 0 ? warnings[0] : "";
            const string expectedWarning =
                "当前范围是界面筛选后的前 3,000 条（项目共 3,005 条，列表已截断）；如需处理全部条目请先清除筛选，或恢复默认的整个项目范围。";
            var vmWarn = vm.FindReplaceScopeWarning;
            var summary = vm.FindReplaceSummary;
            Line("  实际 warnings[0]=" + actualWarning);
            Line("  FindReplaceScopeWarning=" + vmWarn);
            Check("F25-05 筛选范围预览 ScannedSegments==3000", pvFiltered.ScannedSegments == shown, $"ScannedSegments={pvFiltered.ScannedSegments}");
            Check("F25-06 筛选范围预览 AffectedSegments==3000", pvFiltered.AffectedSegments == shown, $"AffectedSegments={pvFiltered.AffectedSegments}");
            Check("F25-07 筛选范围预览 TotalMatches==3000 且 HasError=false", pvFiltered.TotalMatches == shown && !pvFiltered.HasError,
                $"TotalMatches={pvFiltered.TotalMatches} HasError={pvFiltered.HasError} Error={pvFiltered.Error}");
            Check("F25-08 Warnings 含规定的 3000 截断提示（精确文案）", warnings.Count == 1 && actualWarning == expectedWarning,
                $"warningCount={warnings.Count} exact={actualWarning == expectedWarning}");
            Check("F25-09 VM.FindReplaceScopeWarning 与摘要同步展示截断警告",
                vmWarn.Contains("当前范围是界面筛选后的前 3,000 条（项目共 3,005 条，列表已截断）") && summary.Contains("注意：") && summary.Contains("列表已截断"),
                $"scopeWarningLen={vmWarn.Length} summary={summary}");
            Check("F25-10 筛选预览未修改内存译文", loaded.Segments.All(s => s.Translated!.StartsWith("苹果_", StringComparison.Ordinal)),
                $"first={loaded.Segments[0].Translated} last={loaded.Segments[3004].Translated}");
            Check("F25-11 筛选预览未改磁盘项目文件（SHA-256/大小/mtime 不变）",
                Sha256File(savedPath) == hash0 && new FileInfo(savedPath).Length == len0 && File.GetLastWriteTimeUtc(savedPath) == write0,
                $"sha256={hash0[..16]}…");

            // 切回默认整个项目范围：即使界面列表仍是 3000 条，也扫描全项目 3005 条且无截断警告。
            vm.FindReplaceScopeAllProject = true;
            Check("F25-12 切回整个项目范围使旧待应用预览失效且范围说明为 3,005 条",
                !vm.HasPendingFindReplacePreview && vm.FindReplaceScopeText.Contains("整个项目：3,005 条"), vm.FindReplaceScopeText);
            var pvAll = vm.FindReplacePreviewForDefaultScope();
            var warnAll = vm.FindReplaceScopeWarning;
            Line("  全项目 preview: " + pvAll.Summary);
            Line("  全项目 scopeText=" + vm.FindReplaceScopeText);
            Check("F25-13 全项目范围预览 ScannedSegments==3005", pvAll.ScannedSegments == total, $"ScannedSegments={pvAll.ScannedSegments}");
            Check("F25-14 全项目范围预览 AffectedSegments==3005 且 TotalMatches==3005", pvAll.AffectedSegments == total && pvAll.TotalMatches == total,
                $"AffectedSegments={pvAll.AffectedSegments} TotalMatches={pvAll.TotalMatches}");
            Check("F25-15 全项目范围预览无截断/子集警告", pvAll.Warnings.Count == 0 && warnAll.Length == 0 && !vm.FindReplaceSummary.Contains("截断"),
                $"warningCount={pvAll.Warnings.Count} scopeWarning='{warnAll}'");
            Check("F25-16 全项目预览仍只读：内存译文未变、磁盘 SHA-256/大小/mtime 不变",
                loaded.Segments.All(s => s.Translated!.StartsWith("苹果_", StringComparison.Ordinal))
                && Sha256File(savedPath) == hash0 && new FileInfo(savedPath).Length == len0 && File.GetLastWriteTimeUtc(savedPath) == write0,
                $"last={loaded.Segments[3004].Translated}");
            var reloaded = ProjectStore.Load(id)!;
            Check("F25-17 从磁盘重读仍为原译文（两次预览均未落盘替换）",
                reloaded.Segments.Count == total && reloaded.Segments[0].Translated == "苹果_0" && reloaded.Segments[3004].Translated == "苹果_3004",
                $"first={reloaded.Segments[0].Translated} last={reloaded.Segments[3004].Translated}");

            // 额外：全项目预览后再切回筛选范围，确认警告随范围切换重新出现（只读）。
            vm.FindReplaceScopeAllProject = false;
            var pvFilteredAgain = vm.FindReplacePreviewForDefaultScope(loaded.Segments.Take(shown));
            Check("F25-18 再次切回筛选范围时 3000 截断警告重新出现且不误报全项目",
                pvFilteredAgain.ScannedSegments == shown && pvFilteredAgain.Warnings.Count == 1
                && pvFilteredAgain.Warnings[0] == expectedWarning && pvFilteredAgain.AffectedSegments == shown,
                $"scanned={pvFilteredAgain.ScannedSegments} affected={pvFilteredAgain.AffectedSegments} warn={pvFilteredAgain.Warnings.FirstOrDefault()}");
        }
        finally
        {
            try { vm.OnClosing(); } catch (Exception ex) { Line("  OnClosing 清理异常（不影响 F25 断言）：" + ex.Message); }
        }
    }

    private static string InvokeFormatTokenPart(MethodInfo m, long totalTokens, long billedTotal, int billedRequests, int attempts, bool fallbackUsed, bool cacheHit)
        => (string)m.Invoke(null, new object[] { totalTokens, billedTotal, billedRequests, attempts, fallbackUsed, cacheHit })!;

    private static string FormatClipboard(MethodInfo m, ClipboardTranslateResult r)
        => InvokeFormatTokenPart(m, r.TotalTokens, r.BilledTotalTokens, r.BilledRequests, r.Attempts, r.FallbackUsed, r.CacheHit);

    private static void RunF07(string outDir)
    {
        var p0 = _pass;
        var f0 = _fail;
        var offset0 = Report.Length;
        var f07 = new StringBuilder();
        void L(string s = "") { Line(s); f07.AppendLine(s); }
        L("== B) F-07：反射 ConstructivistShellWindow.FormatTokenPart / FormatOcrTranslationInfo ==");
        var appAsm = typeof(MainViewModel).Assembly;
        var shellType = appAsm.GetType("GTBox.App.Views.ConstructivistShellWindow", throwOnError: true)!;
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var fmt = shellType.GetMethod("FormatTokenPart", flags);
        L($"type={shellType.FullName} assembly={shellType.Assembly.GetName().Name} ver={shellType.Assembly.GetName().Version}");
        if (fmt is null)
        {
            Check("F07-00 找到私有静态方法 FormatTokenPart", false, "GetMethod 返回 null");
            try { File.WriteAllText(Path.Combine(outDir, "f07-output.txt"), Report.ToString(offset0, Report.Length - offset0), new UTF8Encoding(false)); } catch { }
            return;
        }
        var ps = fmt.GetParameters();
        L("FormatTokenPart signature: private static " + fmt.ReturnType.Name + " FormatTokenPart(" + string.Join(", ", ps.Select(p => p.ParameterType.Name + " " + p.Name)) + ")");
        var sigOk = fmt.IsStatic && fmt.ReturnType == typeof(string)
                    && ps.Length == 6
                    && ps[0].ParameterType == typeof(long) && ps[1].ParameterType == typeof(long)
                    && ps[2].ParameterType == typeof(int) && ps[3].ParameterType == typeof(int)
                    && ps[4].ParameterType == typeof(bool) && ps[5].ParameterType == typeof(bool);
        Check("F07-00 反射得到 FormatTokenPart(long totalTokens, long billedTotal, int billedRequests, int attempts, bool fallbackUsed, bool cacheHit) -> string", sigOk);
        if (!sigOk)
        {
            try { File.WriteAllText(Path.Combine(outDir, "f07-output.txt"), Report.ToString(offset0, Report.Length - offset0), new UTF8Encoding(false)); } catch { }
            return;
        }

        // 1) 普通单引擎：billedPrompt=50 + billedCompletion=10 = billedTotal 60；billedRequests=1、attempts=1、无回退。
        var normal = new ClipboardTranslateResult
        {
            Ok = true, Text = "译", SourceText = "源", CacheHit = false, IsCanceled = false, IsBudgetBlocked = false,
            PromptTokens = 50, CompletionTokens = 10, TotalTokens = 60,
            BilledPromptTokens = 50, BilledCompletionTokens = 10, BilledTotalTokens = 60, BilledRequests = 1,
            Attempts = 1, FallbackAttempts = 0, FallbackUsed = false,
            ActualProviderName = "主引擎", ProviderName = "主引擎"
        };
        var o1 = FormatClipboard(fmt, normal);
        Check("F07-01 普通单引擎 50+10=60 / billedRequests=1 / attempts=1 / fallback=false 显示“60 tokens”", o1 == "60 tokens",
            $"input(total=60,billed=60,requests=1,attempts=1,fallback=false,hit=false) => '{o1}'");

        // 2) 回退成功：TotalTokens 只含最后一次尝试；BilledTotalTokens=60 为所有尝试入账；attempts=2、fallbackUsed=true、billedRequests=2。
        ClipboardTranslateResult FallbackVariant(int attempts, int fallbackAttempts, bool fallbackUsed, int billedRequests, long totalTokens) => new()
        {
            Ok = true, Text = "译", SourceText = "源", CacheHit = false, IsCanceled = false, IsBudgetBlocked = false,
            PromptTokens = totalTokens > 0 ? 50 : 0, CompletionTokens = totalTokens > 0 ? 10 : 0, TotalTokens = totalTokens,
            BilledPromptTokens = 50, BilledCompletionTokens = 10, BilledTotalTokens = 60, BilledRequests = billedRequests,
            Attempts = attempts, FallbackAttempts = fallbackAttempts, FallbackUsed = fallbackUsed,
            ActualProviderName = fallbackUsed ? "备用引擎" : "主引擎", ProviderName = "主引擎"
        };
        var fallback = FallbackVariant(2, 1, true, 2, 60);
        var o2 = FormatClipboard(fmt, fallback);
        Check("F07-02 回退场景 billedTotal=60 / attempts=2 / fallbackUsed=true / billedRequests=2 显示“共 60 tokens（含回退尝试）”",
            o2 == "共 60 tokens（含回退尝试）", $"=> '{o2}'");

        // 3) 回退成功但旧 TotalTokens=0（最后成功尝试无 usage 上报），仅 billedTotal=60 有值：不能显示 0。
        var fallbackOldZero = FallbackVariant(2, 1, true, 1, 0);
        var o3 = FormatClipboard(fmt, fallbackOldZero);
        Check("F07-03 回退场景旧 TotalTokens=0 但 billedTotal=60 时显示“共 60 tokens（含回退尝试）”而不是 0",
            o3 == "共 60 tokens（含回退尝试）", $"input(total=0,billed=60,requests=1,attempts=2,fallback=true,hit=false) => '{o3}'");

        // 4) 单独 billedRequests=2（其余标志为普通值）也应判定含回退尝试。
        var onlyRequests2 = FallbackVariant(1, 0, false, 2, 60);
        var o4 = FormatClipboard(fmt, onlyRequests2);
        Check("F07-04 单独 billedRequests=2 也显示“共 60 tokens（含回退尝试）”", o4 == "共 60 tokens（含回退尝试）", $"=> '{o4}'");

        // 5) 单独 attempts=2 也应判定含回退尝试。
        var onlyAttempts2 = FallbackVariant(2, 0, false, 1, 60);
        var o5 = FormatClipboard(fmt, onlyAttempts2);
        Check("F07-05 单独 attempts=2 也显示“共 60 tokens（含回退尝试）”", o5 == "共 60 tokens（含回退尝试）", $"=> '{o5}'");

        // 6) 缓存命中：billed=0/requests=0/total=0，仍显示缓存命中（0 token）。
        var cache = new ClipboardTranslateResult
        {
            Ok = true, Text = "译", SourceText = "源", CacheHit = true,
            TotalTokens = 0, BilledTotalTokens = 0, BilledRequests = 0, Attempts = 1, FallbackUsed = false
        };
        var o6 = FormatClipboard(fmt, cache);
        Check("F07-06 缓存场景仍显示“缓存命中（0 token）”", o6 == "缓存命中（0 token）", $"=> '{o6}'");

        // 7) 即使缓存结果残留非零旧计数/回退标志，缓存分支优先，不显示为计费 tokens。
        var cacheStale = new ClipboardTranslateResult
        {
            Ok = true, Text = "译", SourceText = "源", CacheHit = true,
            TotalTokens = 999, BilledTotalTokens = 120, BilledRequests = 2, Attempts = 2, FallbackUsed = true
        };
        var o7 = FormatClipboard(fmt, cacheStale);
        Check("F07-07 缓存命中分支优先于 billed/回退标志：有残留计数仍显示“缓存命中（0 token）”", o7 == "缓存命中（0 token）", $"=> '{o7}'");

        // 8) 旧结果无 billed 字段（billed=0/requests=0/attempts=1）回退到 TotalTokens。
        var legacy = new ClipboardTranslateResult
        {
            Ok = true, Text = "译", SourceText = "源", CacheHit = false,
            PromptTokens = 50, CompletionTokens = 10, TotalTokens = 60,
            BilledPromptTokens = 0, BilledCompletionTokens = 0, BilledTotalTokens = 0, BilledRequests = 0,
            Attempts = 1, FallbackAttempts = 0, FallbackUsed = false,
            ActualProviderName = "主引擎", ProviderName = "主引擎"
        };
        var o8 = FormatClipboard(fmt, legacy);
        Check("F07-08 旧结果 billedTotal=0 时回退使用 TotalTokens=60 显示“60 tokens”", o8 == "60 tokens", $"=> '{o8}'");

        var legacyFallback = new ClipboardTranslateResult
        {
            Ok = true, Text = "译", SourceText = "源", CacheHit = false,
            PromptTokens = 50, CompletionTokens = 10, TotalTokens = 60,
            BilledPromptTokens = 0, BilledCompletionTokens = 0, BilledTotalTokens = 0, BilledRequests = 0,
            Attempts = 2, FallbackAttempts = 1, FallbackUsed = true,
            ActualProviderName = "备用引擎", ProviderName = "主引擎"
        };
        var o9 = FormatClipboard(fmt, legacyFallback);
        Check("F07-09 旧结果无 billed 但有回退标志时显示“共 60 tokens（含回退尝试）”", o9 == "共 60 tokens（含回退尝试）", $"=> '{o9}'");

        // 9) OCR 状态行 FormatOcrTranslationInfo 同样使用 FormatTokenPart（反射核对实际输出）。
        var ocrFmt = shellType.GetMethod("FormatOcrTranslationInfo", flags);
        L("FormatOcrTranslationInfo: " + (ocrFmt is null ? "未找到" : "private static " + ocrFmt.ReturnType.Name + " FormatOcrTranslationInfo(" + string.Join(", ", ocrFmt.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name)) + ")"));
        if (ocrFmt is not null)
        {
            var ocrNormal = new OcrTranslateResult
            {
                Ok = true, UsedLanguage = "ja-JP", CaptureElapsedMs = 12, OcrElapsedMs = 34, TranslateElapsedMs = 56,
                ProviderName = "主引擎", ActualProviderName = "主引擎", FallbackUsed = false,
                TotalTokens = 60, BilledTotalTokens = 60, BilledRequests = 1, Attempts = 1
            };
            var ocr1 = (string)ocrFmt.Invoke(null, new object[] { ocrNormal, "ja-JP" })!;
            var expectOcr1 = "完成 · OCR ja-JP · 截图 12ms · 识别 34ms · 翻译 56ms · 主引擎 · 60 tokens";
            Check("F07-10 FormatOcrTranslationInfo 普通单引擎状态行末尾为“· 60 tokens”", ocr1 == expectOcr1, $"actual='{ocr1}'");

            var ocrFallback = new OcrTranslateResult
            {
                Ok = true, UsedLanguage = "ja-JP", CaptureElapsedMs = 12, OcrElapsedMs = 34, TranslateElapsedMs = 56,
                ProviderName = "主引擎", ActualProviderName = "备用引擎", FallbackUsed = true, Attempts = 2, FallbackAttempts = 1,
                BilledRequests = 2, TotalTokens = 0, BilledTotalTokens = 60
            };
            var ocr2 = (string)ocrFmt.Invoke(null, new object[] { ocrFallback, "ja-JP" })!;
            var expectOcr2 = "完成 · OCR ja-JP · 截图 12ms · 识别 34ms · 翻译 56ms · 备用引擎 · 共 60 tokens（含回退尝试）";
            Check("F07-11 FormatOcrTranslationInfo 回退成功显示备用引擎且 token 段为“共 60 tokens（含回退尝试）”", ocr2 == expectOcr2, $"actual='{ocr2}'");

            var ocrCache = new OcrTranslateResult
            {
                Ok = true, UsedLanguage = "ja-JP", CaptureElapsedMs = 12, OcrElapsedMs = 34, TranslateElapsedMs = 56,
                ProviderName = "主引擎", ActualProviderName = "主引擎", FallbackUsed = false,
                CacheHit = true, TotalTokens = 0, BilledTotalTokens = 0, BilledRequests = 0, Attempts = 1
            };
            var ocr3 = (string)ocrFmt.Invoke(null, new object[] { ocrCache, "ja-JP" })!;
            var expectOcr3 = "完成 · OCR ja-JP · 截图 12ms · 识别 34ms · 翻译 56ms · 主引擎 · 缓存命中（0 token）";
            Check("F07-12 FormatOcrTranslationInfo 缓存命中状态行末尾为“· 缓存命中（0 token）”", ocr3 == expectOcr3, $"actual='{ocr3}'");
        }
        else
        {
            Check("F07-10 找到 FormatOcrTranslationInfo 以核对 OCR 状态行", false, "未找到（仅核心 FormatTokenPart 已核对）");
        }

        L();
        L($"F07 SUMMARY passed={_pass - p0} failed={_fail - f0}");
        File.WriteAllText(Path.Combine(outDir, "f07-output.txt"), Report.ToString(offset0, Report.Length - offset0), new UTF8Encoding(false));
    }

    private static void RunF23(string outDir)
    {
        var p0 = _pass;
        var f0 = _fail;
        var offset0 = Report.Length;
        var f23 = new StringBuilder();
        void L(string s = "") { Line(s); f23.AppendLine(s); }
        L("== C) F-23：占用 _clipboardTranslateGate 后调用 MainViewModel.OnClosing() 的 2000ms 强制超时 detach 分支 ==");
        var gateField = typeof(MainViewModel).GetField("_clipboardTranslateGate", BindingFlags.NonPublic | BindingFlags.Instance);
        Check("F23-00 反射找到 MainViewModel._clipboardTranslateGate 字段", gateField is not null && gateField.FieldType == typeof(SemaphoreSlim),
            gateField is null ? "null" : $"{gateField.FieldType.FullName} {gateField.Name}");
        if (gateField is null)
        {
            File.WriteAllText(Path.Combine(outDir, "f23-output.txt"), Report.ToString(offset0, Report.Length - offset0), new UTF8Encoding(false));
            return;
        }

        // 日志增量基线（隔离 root 下的 LogsDir）。
        var logFile = Path.Combine(AppPaths.LogsDir, $"gtbox-{DateTime.Now:yyyyMMdd}.log");
        long LogLength() => File.Exists(logFile) ? new FileInfo(logFile).Length : 0;
        string NewLog(long from)
        {
            if (!File.Exists(logFile)) return "";
            var bytes = File.ReadAllBytes(logFile);
            return Encoding.UTF8.GetString(bytes, (int)Math.Min(from, bytes.Length), (int)(bytes.Length - Math.Min(from, bytes.Length)));
        }

        // ── 场景 1：gate 被占用且不释放 → 强制超时 detach ──
        {
            var vm = new MainViewModel(new HarnessUi());
            var gate = (SemaphoreSlim)gateField.GetValue(vm)!;
            Check("F23-01 新 VM 的翻译闸门初始可用（CurrentCount==1）", gate.CurrentCount == 1, $"CurrentCount={gate.CurrentCount}");
            var logFrom = LogLength();
            var shutdownFired = 0;
            long shutdownAtMs = -1;
            var sw = Stopwatch.StartNew();
            vm.ClipboardOperationShutdownRequested += () =>
            {
                Interlocked.Increment(ref shutdownFired);
                Interlocked.Exchange(ref shutdownAtMs, sw.ElapsedMilliseconds);
            };
            // 模拟在途剪贴板/OCR 翻译占用闸门且尚未释放。
            var acquired = gate.Wait(0);
            Check("F23-02 测试预先占用闸门模拟在途请求（Wait(0)=true，CurrentCount==0）", acquired && gate.CurrentCount == 0,
                $"acquired={acquired} CurrentCount={gate.CurrentCount}");

            Exception? closingEx = null;
            long elapsedMs = -1;
            sw.Restart();
            try
            {
                // 与产品相同的测试线程（STA）直接调用；不启动任何 WPF 窗口/消息循环。
                vm.OnClosing();
            }
            catch (Exception ex) { closingEx = ex; }
            elapsedMs = sw.ElapsedMilliseconds;
            var deltaLog = NewLog(logFrom);
            Line($"  OnClosing 返回耗时 elapsedMs={elapsedMs}（预期约 2000ms，容差 ±500ms）");
            Line($"  ClipboardOperationShutdownRequested fired={shutdownFired} atMs={shutdownAtMs}");
            foreach (var ln in deltaLog.Split('\n', StringSplitOptions.RemoveEmptyEntries)) Line("  LOG " + ln.TrimEnd('\r'));
            Check("F23-03 强制超时分支 OnClosing 不抛异常", closingEx is null, closingEx?.ToString() ?? "no exception");
            Check("F23-04 gate 被占用不释放时 OnClosing 有界等待约 2000ms（1500..2500ms）", elapsedMs >= 1500 && elapsedMs <= 2500,
                $"elapsedMs={elapsedMs}");
            Check("F23-05 返回前已先触发 ClipboardOperationShutdownRequested（取消在途操作）", shutdownFired == 1 && shutdownAtMs >= 0 && shutdownAtMs < 500,
                $"fired={shutdownFired} atMs={shutdownAtMs}");
            Check("F23-06 超时分支写 WARN 日志含“超时”“2000ms”“安全 detach”及后续结果不再写 UI 的说明",
                deltaLog.Contains("WARN", StringComparison.Ordinal) && deltaLog.Contains("超时", StringComparison.Ordinal)
                && deltaLog.Contains("2000ms", StringComparison.Ordinal) && deltaLog.Contains("安全 detach", StringComparison.Ordinal)
                && deltaLog.Contains("不再写入窗口或 UI", StringComparison.Ordinal),
                $"logDeltaLen={deltaLog.Length}");
            Check("F23-07 超时返回时测试仍持有闸门（未强杀/未提前 Release：在途任务可继续收尾）", gate.CurrentCount == 0,
                $"CurrentCount={gate.CurrentCount}");
            // 模拟在途任务最终收尾释放闸门：计数归还且可再次进入。
            gate.Release();
            var reusable = gate.Wait(0);
            if (reusable) gate.Release();
            Check("F23-08 在途任务收尾 Release 后闸门计数正常可复用（CurrentCount==1，可再次 Wait(0)）", reusable && gate.CurrentCount == 1,
                $"reusable={reusable} CurrentCount={gate.CurrentCount}");
        }

        // ── 场景 2（对照）：在途任务 300ms 后自行释放 → OnClosing 提前返回且不写超时日志 ──
        Line();
        Line("-- 对照：在途任务 300ms 后完成并释放闸门 --");
        {
            var vm = new MainViewModel(new HarnessUi());
            var gate = (SemaphoreSlim)gateField.GetValue(vm)!;
            var logFrom = LogLength();
            gate.Wait(0);
            var releaser = Task.Run(async () => { await Task.Delay(300); gate.Release(); });
            var sw = Stopwatch.StartNew();
            Exception? ex = null;
            try { vm.OnClosing(); } catch (Exception e) { ex = e; }
            var elapsedMs = sw.ElapsedMilliseconds;
            releaser.Wait(2000);
            var deltaLog = NewLog(logFrom);
            Line($"  对照 OnClosing elapsedMs={elapsedMs}（预期约 300ms，应明显小于 2000ms）");
            Check("F23-09 对照：在途任务 300ms 内释放时 OnClosing 等待其完成并提前返回（约 250..1500ms）且不抛异常",
                ex is null && elapsedMs >= 250 && elapsedMs <= 1500, $"elapsedMs={elapsedMs} ex={ex?.Message ?? "none"}");
            var reusable = gate.Wait(0);
            if (reusable) gate.Release();
            Line("  对照 deltaLog=" + deltaLog.Replace("\r", "").Replace("\n", " | "));
            Check("F23-10 对照：提前释放路径不写超时日志，归还计数后闸门可用",
                !deltaLog.Contains("超时", StringComparison.Ordinal) && reusable && gate.CurrentCount == 1,
                $"reusable={reusable} CurrentCount={gate.CurrentCount}");
        }

        // ── 场景 3（对照）：无在途请求 → OnClosing 立即返回 ──
        Line();
        Line("-- 对照：无在途请求 --");
        {
            var vm = new MainViewModel(new HarnessUi());
            var gate = (SemaphoreSlim)gateField.GetValue(vm)!;
            var sw = Stopwatch.StartNew();
            Exception? ex = null;
            try { vm.OnClosing(); } catch (Exception e) { ex = e; }
            var elapsedMs = sw.ElapsedMilliseconds;
            Line($"  对照 OnClosing elapsedMs={elapsedMs}（预期 < 500ms）");
            Check("F23-11 对照：无在途请求时 OnClosing 立即返回且闸门保持可用",
                ex is null && elapsedMs < 500 && gate.CurrentCount == 1, $"elapsedMs={elapsedMs} CurrentCount={gate.CurrentCount} ex={ex?.Message ?? "none"}");
        }

        L();
        L($"F23 SUMMARY passed={_pass - p0} failed={_fail - f0}");
        File.WriteAllText(Path.Combine(outDir, "f23-output.txt"), Report.ToString(offset0, Report.Length - offset0), new UTF8Encoding(false));
    }
}

internal sealed class HarnessUi : IUiService
{
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") => false;
    public void Info(string message) { }
    public void Error(string message) { }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}
