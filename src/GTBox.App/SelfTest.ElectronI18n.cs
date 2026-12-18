using System.Reflection;
using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>
/// Electron 的 i18n 过滤规则：只有**非源语言**的语言包才算译文表要跳过；
/// 源语言（默认 en）的包是原文，必须提取——否则英文原文放在 game/i18n/en.json 的游戏一条都提不到。
/// 方法在 Core 里是 internal，这里用反射测规则本身。
/// </summary>
public static partial class SelfTest
{
    private static void TestElectronI18nRule()
    {
        var method = typeof(ElectronAdapter).GetMethod("IsNonSourceI18n",
            BindingFlags.NonPublic | BindingFlags.Static);
        if (method is null)
        {
            Check("Electron i18n：找到过滤规则方法", false, "找不到 IsNonSourceI18n");
            return;
        }
        bool Skip(string name, string src = "en")
            => (bool)method.Invoke(null, new object?[] { name, src })!;

        Check("Electron i18n：源语言 en 的单文件语言包要提取（不是译文表）",
            !Skip("game/i18n/en.json"), "game/i18n/en.json");
        Check("Electron i18n：源语言 en 的目录语言包要提取",
            !Skip("game/i18n/en/levels/a.json"), "game/i18n/en/levels/a.json");
        Check("Electron i18n：源语言带地区 en_US 要提取",
            !Skip("game/i18n/en_US/a.json"), "game/i18n/en_US/a.json");
        Check("Electron i18n：非源语言 ja 要跳过",
            Skip("game/i18n/ja/levels/a.json"), "game/i18n/ja/levels/a.json");
        Check("Electron i18n：区域标签 zh_CN 要跳过",
            Skip("game/i18n/zh_CN/a.json"), "game/i18n/zh_CN/a.json");
        Check("Electron i18n：没有语言段的 index.json 跳过",
            Skip("game/i18n/index.json"), "game/i18n/index.json");
        Check("Electron i18n：源语言可配置（--from ja 时 en 就算译文表）",
            Skip("game/i18n/en/x.json", "ja"), "--from ja");
        Check("Electron i18n：普通游戏 JSON 不受这条规则影响",
            !Skip("game/levels/starfall.json"), "game/levels/starfall.json");
    }
}
