using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Runtime;

/// <summary>
/// P1-5 引擎边界前置提示：启动前/状态页可读的硬边界与预检结果。
/// 只读检测设置/项目/Godot 安全闸，不修改游戏文件。
/// </summary>
public static class EngineBoundaryPreflight
{
    public static List<string> Build(GameEntry game, TranslationProject? project)
    {
        var list = new List<string>();
        var id = (game.EngineId ?? "").ToLowerInvariant();
        if (id is "mv" or "mz")
        {
            list.Add("MV/MZ 自绘 UI 边界：插件/画布自绘文字不经过 DOM 注入层；如界面仍为原文，可用屏幕文字识别（OCR）尝试识别。");
        }
        else if (id == "unity")
        {
            try
            {
                var settings = SettingsStore.Load();
                var tmpFont = settings.UnityTmpFontPath;
                if (string.IsNullOrWhiteSpace(tmpFont))
                    list.Add("Unity TMP 字体：未配置 TMP bundle；TextMeshPro 中文可能显示方块 → 设置页选 TMP 字体 bundle，再重新安装 XUnity。");
                else if (!File.Exists(tmpFont))
                    list.Add("Unity TMP 字体：配置的 TMP 字体 bundle 不存在（" + tmpFont + "），TextMeshPro 中文可能显示方块 → 请重新选择有效的 .bundle 文件。");
                else
                    list.Add("Unity TMP 字体：已配置 " + Path.GetFileName(tmpFont) + "（重新安装 XUnity 后生效）。");
            }
            catch { list.Add("Unity TMP 字体：无法读取设置（可能需要自备 TMP bundle）。"); }
        }
        else if (id == "godot")
        {
            var hasTrans = project is not null && project.Segments.Any(s => !string.IsNullOrWhiteSpace(s.Translated));
            if (!hasTrans)
                list.Add("Godot 覆盖包预检：还没有译文，本次只启动（先 extract → translate 才会生成覆盖包）。");
            else
            {
                var gate = GodotOverlay.CheckBuildable(game, project!);
                list.Add(gate.ok
                    ? "Godot 覆盖包预检：✓ 允许路径覆盖，可在启动前生成覆盖包（原文件不动）。"
                    : "Godot 覆盖包预检：✗ 被兼容性保护拦下（避免生成会崩溃的覆盖包）— " + gate.reason + "（建议走写回路径）。");
            }
            list.Add("Godot 等待反馈：大包首次启动可能 40–80 秒，状态日志每 10 秒显示等待进度。");
        }
        else if (id is "xp" or "vx")
        {
            list.Add($"RGSS {game.EngineName}：作弊与实时地图为实验性支持，部分游戏可能不生效；如遇异常，请改用「提取 → 翻译 → 回写」。");
        }
        else if (id == "vxace")
        {
            list.Add("RGSS VX Ace：作弊/地图已真机验证；实时地图需先安装/更新作弊脚本（写 Scripts.gtbox.rvdata2）。");
        }
        return list;
    }
}
