using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// Ren'Py 译文覆盖层：往 <c>game\gtbox_translations.rpy</c> 写官方
/// <c>translate None strings</c> 块。
///
/// 为什么这样做：Ren'Py 发布版只有 <c>.rpyc</c>，改脚本要重新编译；而 Ren'Py 启动时
/// 会加载 <c>game\</c> 下所有 <c>.rpy</c>，所以塞一个覆盖层即可，**不动游戏原有文件**，
/// 卸载 = 删掉这个文件（连同它编译出的 .rpyc）。
/// </summary>
public static class RenpyOverlayCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：renpyoverlay --game <游戏目录> [--build] [--remove] [--check] [--lang <语言块|auto>]");
            Console.WriteLine();
            Console.WriteLine("  往 game\\" + RenpyTranslationOverlay.FileName + " 写官方 translate None strings 覆盖层：");
            Console.WriteLine("  不改游戏原有脚本，重启游戏生效；--remove 卸载（连它编译出的 .rpyc 一起删）。");
            return 1;
        }

        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 1; }
            path = EngineDetector.Detect(exes[0]).RootDir;
        }
        if (!Directory.Exists(path)) { Console.WriteLine("找不到游戏目录：" + path); return 1; }

        var det = EngineDetector.Detect(Path.Combine(path, EngineDetector.FindCandidateExes(path).First()));
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(det.ExePath), Title = det.Title,
            RootDir = det.RootDir, ExePath = det.ExePath,
            EngineId = det.EngineId, EngineName = det.EngineName
        };

        if (!game.EngineId.Equals("renpy", StringComparison.OrdinalIgnoreCase))
            Console.WriteLine($"提示：这个游戏识别为 {game.EngineName}，覆盖层只对 Ren'Py 有意义；仍按你的要求继续。");

        var overlayPath = RenpyTranslationOverlay.OverlayPath(game);
        if (overlayPath is null) { Console.WriteLine("没找到 Ren'Py 的 game 文件夹（目录结构不像 Ren'Py 游戏）。"); return 1; }

        if (o.ContainsKey("check"))
        {
            Console.WriteLine($"引擎：{det.EngineName}");
            Console.WriteLine($"覆盖层：{overlayPath}");
            Console.WriteLine($"状态：{(RenpyTranslationOverlay.IsInstalled(game) ? "已安装" : "未安装")}");
            var project0 = ProjectStore.Load(game.Id);
            var done0 = project0?.Segments.Count(s => !string.IsNullOrWhiteSpace(s.Translated)) ?? 0;
            Console.WriteLine($"项目：{(project0 is null ? "还没提取" : $"{done0}/{project0.Segments.Count} 条已译")}");
            var langs0 = RenpyTranslationOverlay.DetectLanguages(game);
            Console.WriteLine("语言块：" + (langs0.Count == 0 ? "（game\\tl 下没有子目录，用默认 None）" : string.Join("、", langs0)));
            return 0;
        }

        if (o.ContainsKey("remove"))
        {
            var (okR, msgR) = RenpyTranslationOverlay.Remove(game);
            Console.WriteLine((okR ? "✓ " : "✗ ") + msgR);
            return okR ? 0 : 2;
        }

        if (!o.ContainsKey("build"))
        {
            Console.WriteLine("需要 --build / --remove / --check 之一");
            return 1;
        }

        var project = ProjectStore.Load(game.Id);
        if (project is null || project.Segments.Count == 0)
        {
            Console.WriteLine("还没有项目：先跑一次 extract。");
            return 1;
        }
        var pairs = project.Segments
            .Where(s => !s.Excluded && !string.IsNullOrWhiteSpace(s.Translated))
            .Select(s => (Original: s.Original ?? "", Translated: s.Translated!))
            .ToList();
        if (pairs.Count == 0) { Console.WriteLine("项目里还没有已翻译的条目。"); return 1; }

        // --lang：None（默认语言）/ auto（按目标语言猜）/ 具体语言块名
        var langArg = o.GetValueOrDefault("lang");
        string? lang = null;
        if (!string.IsNullOrWhiteSpace(langArg) && !langArg.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            if (langArg.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                lang = RenpyTranslationOverlay.MatchLanguage(
                    RenpyTranslationOverlay.DetectLanguages(game), project.TargetLang ?? "zh");
                Console.WriteLine(lang is null
                    ? "  auto：没在 game\\tl 里找到中文语言块，用默认 None"
                    : "  auto：匹配到语言块 " + lang);
            }
            else lang = langArg;
        }

        var (ok, message, entries) = RenpyTranslationOverlay.Write(game, pairs, lang);
        Console.WriteLine((ok ? "✓ " : "✗ ") + message);
        if (ok)
            Console.WriteLine("  卸载：renpyoverlay --game \"" + game.RootDir + "\" --remove");
        return ok ? 0 : 2;
    }
}
