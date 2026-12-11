using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>注入脚本的自测：确保 canvas 文字（Bitmap）真的被挂上，而不只是 Window_Base。</summary>
public static partial class SelfTest
{
    private static void TestInjectionScripts(string root)
    {
        var withEngine = RuntimeInjection.BuildScript("window.__gtboxDictData", "window.__gtboxRawData", enginePatch: true);
        var withoutEngine = RuntimeInjection.BuildScript("window.__gtboxDictData", "window.__gtboxRawData", enginePatch: false);

        Check("注入脚本：MV/MZ 引擎补丁挂上 Bitmap.prototype.drawText",
            withEngine.Contains("window.Bitmap") && withEngine.Contains("Bitmap") && withEngine.Contains("drawText"),
            $"{withEngine.Length} 字符");

        // 消息窗/选项窗直接往 Bitmap 画字，只挂 Window_Base 会漏掉对话文本
        Check("注入脚本：Bitmap 补丁保留原始 drawText 以便还原",
            withEngine.Contains("__gtboxOrigDraw") && withEngine.Contains("__gtboxPatched"),
            "");

        Check("注入脚本：Window_Base 补丁仍在（菜单/状态窗走它）",
            withEngine.Contains("Window_Base") && withEngine.Contains("drawTextEx"), "");

        Check("注入脚本：非引擎模式不含引擎补丁调用",
            !withoutEngine.Contains("if (enginePatch)") || withoutEngine.Contains("enginePatch = false"),
            withoutEngine.Contains("enginePatch") ? "仍出现 enginePatch" : "已内联为 false");

        var mvmz = MvMzInjector.BuildScript(new RuntimeDictionary());
        Check("注入脚本：MV/MZ CDP 版同样 hook Bitmap",
            mvmz.Contains("Bitmap") && mvmz.Contains("drawText") && mvmz.Contains("__gtboxStats"), "");

        Check("注入脚本：两套脚本都带统计出口",
            withEngine.Contains("__gtboxStats") && mvmz.Contains("__gtboxStats"), "");
    }
}
