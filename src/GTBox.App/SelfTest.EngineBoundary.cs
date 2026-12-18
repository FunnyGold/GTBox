using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>P1-5 引擎边界前置提示的静态测试（不启动游戏、不改文件）。</summary>
public static partial class SelfTest
{
    private static void TestEngineBoundaryPreflight()
    {
        var mv = new GameEntry { Id = "t-mv", EngineId = "mv", EngineName = "RPG Maker MV", RootDir = "C:\\none" };
        var mvHints = string.Join("\n", EngineBoundaryPreflight.Build(mv, null));
        Check("P1-5 边界：MV/MZ 明确提示插件/画布自绘 UI 不走 DOM 注入、可用 OCR 兜底",
            mvHints.Contains("自绘 UI") && mvHints.Contains("DOM") && mvHints.Contains("OCR"), mvHints);
        var unity = new GameEntry { Id = "t-unity", EngineId = "unity", EngineName = "Unity", RootDir = "C:\\none" };
        var unityHints = string.Join("\n", EngineBoundaryPreflight.Build(unity, null));
        Check("P1-5 边界：Unity 状态页给出 TMP CJK 字体提示（未配置时说明中文方块与处理路径）",
            unityHints.Contains("Unity TMP 字体") && unityHints.Contains("TextMeshPro"), unityHints);
        var godot = new GameEntry { Id = "t-godot", EngineId = "godot", EngineName = "Godot", RootDir = "C:\\none" };
        var godotHints = string.Join("\n", EngineBoundaryPreflight.Build(godot, null));
        Check("P1-5 边界：Godot 前置预检提示无译文只启动、等待反馈 40–80 秒/每 10 秒日志",
            godotHints.Contains("还没有译文") && godotHints.Contains("40–80") && godotHints.Contains("每 10 秒"), godotHints);
        var xp = new GameEntry { Id = "t-xp", EngineId = "xp", EngineName = "RPG Maker XP", RootDir = "C:\\none" };
        var xpHints = string.Join("\n", EngineBoundaryPreflight.Build(xp, null));
        Check("P1-5 边界：RGSS XP/VX 明确提示实验性支持与替代路线",
            xpHints.Contains("实验性支持") && xpHints.Contains("部分游戏可能不生效") &&
            xpHints.Contains("提取 → 翻译 → 回写") &&
            !xpHints.Contains("legacy") && !xpHints.Contains("静态自测") && !xpHints.Contains("真机"),
            xpHints);
        var ace = new GameEntry { Id = "t-ace", EngineId = "vxace", EngineName = "RPG Maker VX Ace", RootDir = "C:\\none" };
        var aceHints = string.Join("\n", EngineBoundaryPreflight.Build(ace, null));
        Check("P1-5 边界：VX Ace 提示实时地图需安装/更新作弊脚本",
            aceHints.Contains("实时地图需先安装/更新作弊脚本") && aceHints.Contains("真机验证"), aceHints);
    }
}
