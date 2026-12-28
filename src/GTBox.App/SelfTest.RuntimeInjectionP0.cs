using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// P0-3 自测：运行时注入的真实回执/失败分类。
/// 真正的“关→开”JS 行为回归在 tools\runtime-injection-p0-tests\run-injection-js-tests.mjs（Node vm 执行生产脚本）；
/// 这里补 C# 侧对 WebView2 返回值解包、already/超时/错误分类与 __gtboxStats 回执解析的断言。
/// </summary>
public static partial class SelfTest
{
    private static void TestRuntimeInjectionP0(string root)
    {
        // 1) 注入脚本返回类别：只有 ok/reinstalled 可能成功；already/timeout/error 都不是成功
        Check("P0-3 注入回执：ok 分类为成功",
            RuntimeInjectionReceipt.ClassifyReply("\"ok\"") == RuntimeInjectionReplyKind.Ok, "ok");
        Check("P0-3 注入回执：already 绝不算成功",
            RuntimeInjectionReceipt.ClassifyReply("\"already\"") == RuntimeInjectionReplyKind.Already &&
            RuntimeInjectionReceipt.DescribeReply(RuntimeInjectionReplyKind.Already).Contains("already"),
            RuntimeInjectionReceipt.DescribeReply(RuntimeInjectionReplyKind.Already));
        Check("P0-3 注入回执：timeout / exceptionDetails / isError 分类为失败",
            RuntimeInjectionReceipt.ClassifyReply("\"timeout\"") == RuntimeInjectionReplyKind.Timeout &&
            RuntimeInjectionReceipt.ClassifyReply("\"{\\\"exceptionDetails\\\":{\\\"text\\\":\\\"x\\\"}}\"") == RuntimeInjectionReplyKind.Error &&
            RuntimeInjectionReceipt.ClassifyReply("\"{\\\"isError\\\":true,\\\"message\\\":\\\"boom\\\"}\"") == RuntimeInjectionReplyKind.Error &&
            RuntimeInjectionReceipt.ClassifyReply("\"err:ReferenceError\"") == RuntimeInjectionReplyKind.Error,
            "timeout/error 分类");
        Check("P0-3 注入回执：无法识别/空结果不默认为成功",
            RuntimeInjectionReceipt.ClassifyReply("") == RuntimeInjectionReplyKind.Unknown &&
            RuntimeInjectionReceipt.ClassifyReply("\"wat\"") == RuntimeInjectionReplyKind.Unknown &&
            RuntimeInjectionReceipt.ClassifyReply("\"reinstalled\"") == RuntimeInjectionReplyKind.Reinstalled,
            "unknown/reinstalled 分类");

        // 2) __gtboxStats 真实回执解析（WebView2 会把 JSON 字符串再包一层引号/转义）
        const string rawStats = "\"{\\\"installed\\\":true,\\\"enabled\\\":true,\\\"enginePatchRequested\\\":true,\\\"enginePatched\\\":true,\\\"windowBasePatched\\\":true,\\\"bitmapPatched\\\":true,\\\"messageWrapped\\\":true,\\\"cheatInstalled\\\":true,\\\"hits\\\":3,\\\"engineHits\\\":2,\\\"messageHits\\\":1,\\\"misses\\\":4,\\\"nodes\\\":9,\\\"scriptVersion\\\":\\\"p0-3\\\"}\"";
        var parsed = RuntimeInjectionReceipt.TryParseStats(rawStats, out var st, out var parseError);
        Check("P0-3 统计回执：双层 JSON 字符串可解析出真实能力",
            parsed && st.Installed && st.Enabled && st.EnginePatched && st.WindowBasePatched && st.BitmapPatched &&
            st.MessageWrapped && st.CheatInstalled && st.Hits == 3 && st.EngineHits == 2 && st.Misses == 4 && st.ScriptVersion == "p0-3",
            parseError.Length > 0 ? parseError : "ok");
        Check("P0-3 统计回执：installed/能力为 false 时不得当成功",
            RuntimeInjectionReceipt.TryParseStats("{\"installed\":false,\"enabled\":true,\"bitmapPatched\":false}", out var stOff, out _) &&
            !stOff.Installed && !stOff.BitmapPatched,
            "installed=false");
        Check("P0-3 统计回执：空/缺失/非 JSON 一律判失败",
            !RuntimeInjectionReceipt.TryParseStats("", out _, out _) &&
            !RuntimeInjectionReceipt.TryParseStats("\"\"", out _, out _) &&
            !RuntimeInjectionReceipt.TryParseStats("\"null\"", out _, out _) &&
            !RuntimeInjectionReceipt.TryParseStats("\"not-json\"", out _, out _),
            "缺失/损坏回执拒绝");

        // 3) 注入脚本结构：重新注入有拆除入口；开启分支不再依赖 enginePatched==true 才补挂
        var d = RuntimeDictionary.FromSegments(new List<Segment>
        {
            new() { Original = "Start Game", Translated = "开始游戏" }
        });
        var jsPatch = RuntimeInjection.BuildScript(d, enginePatch: true);
        Check("P0-3 注入脚本：有 __gtboxDispose 拆除入口，且不再以 already 提前返回",
            jsPatch.Contains("window.__gtboxDispose") && !jsPatch.Contains("if (window.__gtbox) return 'already'") &&
            jsPatch.Contains("ensureEnginePatch()") && jsPatch.Contains("engineHooksPresent()"),
            "dispose/re-patch");
        Check("P0-3 注入脚本：开启时无条件尝试重挂引擎补丁并带 installed 回执字段",
            jsPatch.Contains("if (!engineHooksPresent()) ensureEnginePatch();") &&
            jsPatch.Contains("installed: stats.installed === true") && jsPatch.Contains("stats.installed = true;") &&
            jsPatch.Contains("开始游戏"),
            "toggle/installed");
        var jsNoEngine = RuntimeInjection.BuildScript(d, enginePatch: false);
        Check("P0-3 注入脚本：非引擎宿主模板内联 enginePatch=false",
            jsNoEngine.Contains("const enginePatch = false;") && !jsNoEngine.Contains("const enginePatch = true;"),
            "enginePatch=false");
        var fbStatsOk = RuntimeInjectionReceipt.TryParseStats("{\"installed\":true,\"fontFallbackInstalled\":true,\"fontFallbackCalls\":5}", out var stFb, out _) &&
                        stFb.FontFallbackInstalled && stFb.FontFallbackCalls == 5;
        Check("G7/P0-3 MV/MZ 运行时字体 fallback：主字体链追加 CJK/Emoji 回退并暴露回执字段",
            jsPatch.Contains("const withCjkFallback") && jsPatch.Contains("Microsoft YaHei") && jsPatch.Contains("Segoe UI Emoji") &&
            jsPatch.Contains("gp.__gtboxOrigMainFontFace") && jsPatch.Contains("proto.__gtboxOrigStandardFontFace") &&
            jsPatch.Contains("fontFallbackInstalled: stats.fontFallbackInstalled === true") &&
            jsPatch.Contains("fontFallbackCalls: stats.fontFallbackCalls || 0") && fbStatsOk,
            "fontFallbackInstalled/standardFontFace/mainFontFace");
        var domFbStatsOk = RuntimeInjectionReceipt.TryParseStats("{\"installed\":true,\"fontFallbackInstalled\":true,\"domFontFallbackApplied\":3,\"canvasFontFallbackCalls\":2}", out var stDom, out _) &&
                           stDom.FontFallbackInstalled && stDom.DomFontFallbackApplied == 3 && stDom.CanvasFontFallbackCalls == 2;
        Check("G7 运行时字体 fallback：DOM 翻译节点/Canvas 译文绘制追加回退并暴露统计/禁用还原",
            jsNoEngine.Contains("const applyFontFallback") && jsNoEngine.Contains("const restoreFontFallback") &&
            jsNoEngine.Contains("data-gtbox-fontfallback") && jsNoEngine.Contains("withCjkFallback(oldFont)") &&
            jsNoEngine.Contains("domFontFallbackApplied: stats.domFontFallbackApplied || 0") &&
            jsNoEngine.Contains("canvasFontFallbackCalls: stats.canvasFontFallbackCalls || 0") &&
            jsNoEngine.Contains("restoreFontFallback();") && domFbStatsOk,
            "DOM/Canvas fallback + stats");
    }
}
