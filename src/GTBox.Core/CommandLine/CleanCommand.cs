using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 清洗译文里的"模型格式垃圾"：外层引号/方括号、/no_think 尾巴、残缺控制码、
/// 被改坏的保护占位符。用于**已经翻完的项目**（新翻译在落库前会自动清洗）。
/// </summary>
public static class CleanCommand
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
            Console.WriteLine("用法：clean --game <游戏目录> [--apply] [--json] [--limit N]");
            Console.WriteLine();
            Console.WriteLine("  剥掉译文里的格式垃圾（引号包裹、no_think 尾巴、残缺控制码、改坏的占位符）。");
            Console.WriteLine("  默认只报告不改；确认无误后加 --apply 才会写回项目。");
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
        var gameId = LibraryStore.ComputeId(det.ExePath);
        var project = ProjectStore.Load(gameId);
        if (project is null || project.Segments.Count == 0)
        {
            Console.WriteLine("还没有项目：先跑一次 extract。");
            return 1;
        }

        // 默认只报告不改：批量改译文风险高，必须显式 --apply
        var apply = o.ContainsKey("apply");
        var dryRun = !apply;
        var wantJson = o.ContainsKey("json");
        var limit = int.TryParse(o.GetValueOrDefault("limit"), out var lim) && lim > 0 ? lim : int.MaxValue;

        var changed = new List<(string file, string original, string before, string after, List<string> why)>();
        var unbalanced = 0;
        foreach (var seg in project.Segments)
        {
            var cur = seg.Translated;
            if (string.IsNullOrWhiteSpace(cur)) continue;
            // 顺手体检：引号被写坏的存量译文（不影响清洗，只报告）
            if (!TranslationSanitizer.IsQuoteBalanced(cur)) unbalanced++;
            var (clean, why) = TranslationSanitizer.Sanitize(cur, seg.Original);
            if (why.Count == 0 || string.Equals(clean, cur, StringComparison.Ordinal)) continue;
            changed.Add((seg.File ?? "", seg.Original ?? "", cur!, clean, why));
            if (!dryRun && changed.Count <= limit) seg.Translated = clean;
        }

        if (!dryRun && changed.Count > 0) ProjectStore.Save(project);

        if (wantJson)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                title = det.Title, total = project.Segments.Count, changed = changed.Count, unbalanced,
                dryRun, items = changed.Take(200).Select(c => new
                {
                    file = c.file, original = c.original, before = c.before, after = c.after, why = c.why
                })
            }, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            Console.WriteLine(json);
            return 0;
        }

        Console.WriteLine($"游戏：{det.Title}（{project.Segments.Count} 条）");
        Console.WriteLine($"这次可清洗：{changed.Count} 条" + (dryRun ? "（仅报告，加 --apply 才写）" : "（已保存）"));
        if (unbalanced > 0)
            Console.WriteLine($"⚠ 另有 {unbalanced} 条译文引号不配对，建议人工看一眼");
        foreach (var c in changed.Take(20))
        {
            Console.WriteLine($"  [{string.Join("/", c.why)}] {(c.before.Length > 40 ? c.before[..40] + "…" : c.before)}  →  {(c.after.Length > 40 ? c.after[..40] + "…" : c.after)}");
        }
        if (changed.Count > 20) Console.WriteLine($"  … 还有 {changed.Count - 20} 条");
        return 0;
    }
}
