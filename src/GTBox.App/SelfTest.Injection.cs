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

        // MV WebView2 启动竞态：仅 DataManager.loadDataFile 首次启动 DB 的两参 GET 强制同步；保留地图、显式 async、插件后续同 URL 异步。
        var mvBoot = MvMzInjector.WebViewMvBootSyncShim;
        Check("MV 启动数据同步垫片：仅 DataManager.loadDataFile 首次启动 DB 的两参 GET 同步",
            mvBoot.Contains("args.length < 3") && mvBoot.Contains("args[2] = false") &&
            mvBoot.Contains("XMLHttpRequest.prototype.open") && mvBoot.Contains("System|MapInfos") &&
            mvBoot.Contains("new Error()).stack") && mvBoot.Contains("DataManager\\.loadDataFile") &&
            mvBoot.Contains("syncedOnce") && mvBoot.Contains("__gtboxMvBootSyncInstalled") && !mvBoot.Contains("\\/maps\\/"), "");

        Check("注入脚本：两套脚本都带统计出口",
            withEngine.Contains("__gtboxStats") && mvmz.Contains("__gtboxStats"), "");

        // DOM 翻译兜底：句内换行不拆句（句末空白归分隔符 + 无标点多行逐行回退）、单内联标签锚点拆译。
        Check("注入脚本：bySentences 句内换行归一/无标点多行回退存在",
            withoutEngine.Contains("while (end < s.length && /\\s/.test(s[end])) end++;") &&
            withoutEngine.Contains("parts.length <= 1 && !/[\\r\\n]/.test(t)") &&
            withoutEngine.Contains("p.split(/(\\r?\\n)/)"),
            "");
        Check("注入脚本：单内联锚点拆译只改文本节点、保留原标签与原文映射",
            withoutEngine.Contains("const walkInline = (root) =>") &&
            withoutEngine.Contains("if (root.nodeType === 1) walkInline(root);") &&
            withoutEngine.Contains("if (firstTime) orig.set(n, n.nodeValue);") &&
            withoutEngine.Contains("h.indexOf(token)") &&
            withoutEngine.Contains("INLINE_TAGS.test(only.tagName)"),
            "");
        Check("注入脚本：内联拆译归属记录写入值（外部改写释放重译，锚点词可走自身词典翻译）",
            withoutEngine.Contains("const inlineOwned = new WeakMap();") &&
            withoutEngine.Contains("if (inlineOwned.has(n)) {") &&
            withoutEngine.Contains("if (n.nodeValue === inlineOwned.get(n)) {") &&
            withoutEngine.Contains("inlineOwned.delete(n);") &&
            withoutEngine.Contains("orig.delete(n);") &&
            withoutEngine.Contains("inlineOwned.set(n, next);") &&
            withoutEngine.Contains("inlineOwned.set(n, n.nodeValue);") &&
            withoutEngine.Contains("const th = dict[norm(token)];") &&
            withoutEngine.Contains("setNodes(Array.from(inside), tokenOut);"),
            "");
        Check("注入脚本：Luminati 逐字对话只读字幕层（整句 innerText 查词典、Shadow DOM 覆盖、不改原 span/可关闭）",
            withoutEngine.Contains("const updateTypeOverlay = () =>") &&
            withoutEngine.Contains("#luminati-ui .lu-dialog.is-open .lu-dialog__text") &&
            withoutEngine.Contains("attachShadow({ mode: 'open' })") &&
            withoutEngine.Contains("el.innerText || el.textContent") &&
            withoutEngine.Contains("typewriterHits: stats.typewriterHits || 0") &&
            withoutEngine.Contains("typewriterOverlay: !!(typeBox") &&
            withoutEngine.Contains("try { updateTypeOverlay(); } catch (e) { }"),
            "");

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
