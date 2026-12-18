using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 外部文件翻译：吃 UABEA / godotpcktool / SRPG-ToolBox / lcf2xml 等导出的 CSV/TSV/JSON/JSONL/PO/TXT，
/// 翻译后按原结构写回。不依赖游戏，也不碰二进制格式。
/// </summary>
public static class ExternalCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var argKey = args[i].TrimStart('-');
            o[argKey] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (!o.TryGetValue("in", out var inPath) || !File.Exists(inPath))
        {
            Console.WriteLine("用法：external --in <文件.csv|tsv|json|jsonl|po|txt> [--out <输出>] [--dump]");
            Console.WriteLine("       [--field text] [--source-col 0] [--target-col 1] [--min 1] [--limit N]");
            Console.WriteLine("       [--provider openai] [--from ja] [--to zh-CN] [--base-url ...] [--model ...] [--api-key ...]");
            Console.WriteLine("说明：不给 --out 时原地写回（自动备份 .bak-时间戳）。先 --dump 看识别结果再翻。");
            return 1;
        }

        var opt = new ExternalOptions
        {
            TextField = o.TryGetValue("field", out var f) ? f : null,
            SourceColumn = o.TryGetValue("source-col", out var sc) && int.TryParse(sc, out var scv) ? scv : null,
            TargetColumn = o.TryGetValue("target-col", out var tc) && int.TryParse(tc, out var tcv) ? tcv : null,
            MinLength = o.TryGetValue("min", out var mn) && int.TryParse(mn, out var mnv) ? mnv : 1
        };

        ExternalDocument doc;
        try { doc = ExternalDocument.Load(inPath, opt); }
        catch (Exception ex) { Console.WriteLine("读取失败：" + ex.Message); return 1; }

        Console.WriteLine($"文件：{inPath}");
        Console.WriteLine($"格式：{doc.Format}  条目：{doc.Count}  原文列：{doc.SourceHeader}  译文列：{doc.TargetHeader}");
        if (!string.IsNullOrEmpty(doc.Notes)) Console.WriteLine("说明：" + doc.Notes);

        if (doc.Count == 0) { Console.WriteLine("没有找到可翻译的条目。"); return 1; }

        int preview = o.TryGetValue("preview", out var pv) && int.TryParse(pv, out var pvn) ? pvn : 5;
        foreach (var e in doc.Entries.Take(preview))
            Console.WriteLine($"  [{e.Key}] {e.Locator}  {Trim(e.Source)}");

        if (o.ContainsKey("dump")) return 0;

        var settings = SettingsStore.Load();
        if (o.TryGetValue("provider", out var provider)) settings.ProviderId = provider;
        if (o.TryGetValue("from", out var from)) settings.SourceLang = from;
        if (o.TryGetValue("to", out var to)) settings.TargetLang = to;
        if (o.TryGetValue("base-url", out var bu)) settings.GetProvider(settings.ProviderId).BaseUrl = bu;
        if (o.TryGetValue("model", out var model)) settings.GetProvider(settings.ProviderId).Model = model;
        if (o.TryGetValue("api-key", out var key)) settings.GetProvider(settings.ProviderId).ApiKey = key;
        if (o.TryGetValue("max-tokens", out var mt) && int.TryParse(mt, out var mtv))
            settings.GetProvider(settings.ProviderId).MaxTokens = mtv;
        if (o.ContainsKey("timeout") && int.TryParse(o["timeout"], out var tov)) settings.TimeoutSeconds = tov;

        int limit = o.TryGetValue("limit", out var l) && int.TryParse(l, out var ln) ? ln : int.MaxValue;

        var glossary = new GlossaryStore();
        glossary.Load();
        var cache = new TranslationCache();
        cache.Load();

        // 造一个虚拟项目，复用现有管线（批次、并发、缓存、术语表）
        var project = new TranslationProject
        {
            // --game 指到游戏目录时，该游戏的专属术语才会生效
            GameId = o.TryGetValue("game", out var gdir) && Directory.Exists(gdir)
                ? GTBox.Core.Storage.LibraryStore.ComputeId(gdir)
                : "external:" + Path.GetFileNameWithoutExtension(inPath),
            GameTitle = Path.GetFileName(inPath),
            EngineId = "external",
            SourceLang = settings.SourceLang,
            TargetLang = settings.TargetLang,
            ProviderId = settings.ProviderId
        };

        var pending = doc.Entries
            .Where(e => string.IsNullOrWhiteSpace(e.Target) && !string.IsNullOrWhiteSpace(e.Source))
            .Take(limit)
            .ToList();

        Console.WriteLine($"使用 {TranslationProviders.NameOf(settings.ProviderId)}，源 {settings.SourceLang} → {settings.TargetLang}，待翻译 {pending.Count} / {doc.Count}");

        if (pending.Count == 0)
        {
            Console.WriteLine("所有条目都已有译文，直接回写。");
        }
        else
        {
            foreach (var e in pending)
            {
                project.Segments.Add(new Segment
                {
                    Id = e.Index.ToString(),
                    File = Path.GetFileName(inPath),
                    Locator = e.Locator,
                    Original = e.Source,
                    Translated = "",
                    Kind = "external"
                });
            }

            var service = new TranslationService();
            var last = DateTime.Now;
            var progress = new Progress<TranslationProgress>(p =>
            {
                if ((DateTime.Now - last).TotalMilliseconds < 800 && p.Done < p.Total) return;
                last = DateTime.Now;
                Console.WriteLine($"  {p.Done}/{p.Total} 失败 {p.Failed}  {p.Message}");
            });

            service.RunAsync(project, settings, glossary, cache,
                    s => !s.Excluded && !s.HasTranslation, progress, CancellationToken.None,
                    checkpoint: (_, _, _) => { })
                .GetAwaiter().GetResult();

            var byId = pending.ToDictionary(e => e.Index.ToString(), e => e);
            foreach (var seg in project.Segments)
                if (seg.HasTranslation && byId.TryGetValue(seg.Id, out var entry))
                    entry.Target = seg.Translated;

            Console.WriteLine($"完成：已翻译 {project.DoneCount}/{project.Total}，失败 {project.FailedCount}");
        }

        var outPath = o.TryGetValue("out", out var op) ? op : inPath;
        try
        {
            doc.Save(outPath, backup: true);
            Console.WriteLine("已写入：" + outPath);
            if (!string.IsNullOrEmpty(doc.EncodingNote)) Console.WriteLine("注意：" + doc.EncodingNote);
        }
        catch (Exception ex)
        {
            Console.WriteLine("写入失败：" + ex.Message);
            return 1;
        }

        if (o.ContainsKey("no-backup")) { }
        var missing = doc.Entries.Count(e => string.IsNullOrWhiteSpace(e.Target));
        if (missing > 0) Console.WriteLine($"注意：还有 {missing} 条没有译文（保持原样）。");
        return 0;
    }

    private static string Trim(string s)
    {
        var t = s.Replace("\r", " ").Replace("\n", " ");
        return t.Length > 60 ? t[..60] + "…" : t;
    }
}
