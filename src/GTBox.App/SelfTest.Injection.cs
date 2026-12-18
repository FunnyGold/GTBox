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

        // —— 作弊模块（同一条注入通道）——
        var cheat = GTBox.Core.Engines.MvMzCheats.BuildInlineScript();
        Check("作弊注入：幂等守卫（重复注入不会二次包裹原型）",
            cheat.Contains("__gtboxCheatInstalled") && cheat.Contains("if (window.__gtboxCheatInstalled) return;"),
            $"{cheat.Length} 字符");
        Check("作弊注入：带游戏内面板与热键",
            cheat.Contains("gtb-panel") && cheat.Contains("hotkey"), "");
        Check("作弊注入：核心功能都在（无敌/穿墙/不遇敌/移速/金钱/传送/开关/变量）",
            new[] { "gtb-god", "gtb-noclip", "gtb-noEncounter", "gtb-speed", "gtb-setgold", "gtb-tp", "gtb-swset", "gtb-varset" }
                .All(k => cheat.Contains(k)),
            "");
        Check("作弊注入：默认所有作弊项关闭、只带面板（不擅改游戏行为）",
            cheat.Contains("god: false") && cheat.Contains("noclip: false") &&
            cheat.Contains("noEncounter: false") && cheat.Contains("alwaysDash: false") &&
            cheat.Contains("speed: 1") && cheat.Contains("panel: true"),
            "");
        Check("作弊注入：面板默认收起，按热键呼出",
            cheat.Contains("panel.style.display = 'none'") && cheat.Contains("__gtboxCheatPanelOpen"), "");
    }
}
