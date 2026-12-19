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

        // 先校验一次性令牌格式：裸参数/缺值/错格式一律 exit 2，绝不当作 true 或静默忽略。
        var tokenState = OverwriteExternalOption.Parse(o, out _, out var tokenError);
        if (tokenState == OverwriteExternalParse.Invalid) { ProjectCliAccess.PrintTokenError(tokenError); return 2; }

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：clean --game <游戏目录> [--apply] [--json] [--limit N] [--overwrite-external <revision>:<64位hex>]");
            Console.WriteLine();
            Console.WriteLine("  剥掉译文里的格式垃圾（引号包裹、no_think 尾巴、残缺控制码、改坏的占位符）。");
            Console.WriteLine("  默认只报告不改；确认无误后加 --apply 才会写回项目。");
            Console.WriteLine("  --overwrite-external  一次性期望版本令牌：仅当磁盘当前版本精确匹配时才加载，--apply 保存仍受冲突保护。");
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
        if (!ProjectCliAccess.TryLoad(o, gameId, out var project, out var loadExit)) return loadExit;
        if (project is null || project.Segments.Count == 0)
        {
            Console.WriteLine("还没有项目：先跑一次 extract。");
            return 1;
        }

        // 默认只报告不改：批量改译文风险高，必须显式 --apply
        var apply = o.ContainsKey("apply");
        var wantJson = o.ContainsKey("json");

        // 扫描/落地的唯一实现放在 Core（界面也调它），这里只负责输出与落盘
        var plan = CleanPlanner.Build(project);
        var applied = 0;
        if (apply && plan.Any)
        {
            applied = CleanPlanner.ApplyTo(project, plan);
            // ProjectStore.Save 会先把旧版本备份进 data\projects\.backups（可用 project --restore 回滚）
            if (!ProjectStore.Save(project))
            {
                ProjectCliAccess.PrintSaveFailureHint(gameId, "保存失败或被外部版本冲突拒绝；本次清洗未覆盖磁盘，冲突双副本见 data\\projects\\.conflicts\\。");
                return 2;
            }
        }
        // 再看一眼剩余（apply 之后应该是 0；dry-run 时等于 plan.Count）
        var remaining = apply ? CleanPlanner.Build(project) : plan;

        if (wantJson)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                title = det.Title,
                total = remaining.Total,
                changed = plan.Count,
                applied,
                remaining = remaining.Count,
                unbalanced = remaining.Unbalanced,
                dryRun = !apply,
                items = plan.Changes.Take(200).Select(c => new
                {
                    file = c.File, original = c.Original, before = c.Before, after = c.After, why = c.Why
                })
            }, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            Console.WriteLine(json);
            return 0;
        }

        Console.WriteLine($"游戏：{det.Title}（{remaining.Total} 条）");
        if (apply)
            Console.WriteLine($"已清洗并保存 {applied} 条；剩余可清洗 {remaining.Count} 条。");
        else
            Console.WriteLine($"这次可清洗：{plan.Count} 条（仅报告，加 --apply 才写）");
        if (remaining.Unbalanced > 0)
            Console.WriteLine($"⚠ 另有 {remaining.Unbalanced} 条译文引号不配对，建议人工看一眼");
        foreach (var c in plan.Changes.Take(20))
            Console.WriteLine($"  [{c.WhyText}] {(c.Before.Length > 40 ? c.Before[..40] + "…" : c.Before)}  →  {(c.After.Length > 40 ? c.After[..40] + "…" : c.After)}");
        if (plan.Count > 20) Console.WriteLine($"  … 还有 {plan.Count - 20} 条");
        return 0;
    }
}
