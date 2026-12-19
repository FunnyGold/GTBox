using System.IO;
using GTBox.Core.Saves;

namespace GTBox.Core.CommandLine;

/// <summary>存档查看/修改：MV/MZ 的 .rpgsave/.rmmzsave，以及 RGSS 的 .rvdata2/.rvdata/.rxdata。</summary>
public static class SaveCommand
{
    public static int Run(string[] args)
    {
        var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sets = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--set", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                sets.Add(args[++i]);
                continue;
            }
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            opts[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (!opts.TryGetValue("file", out var file) || !File.Exists(file))
        {
            Console.WriteLine("用法：save --file <存档> [--engine mv|mz] [--all] [--set \"路径=值\"] [--write] [--backup-only]");
            Console.WriteLine("  支持：.rpgsave（MV）/ .rmmzsave（MZ）/ .rvdata2 .rvdata .rxdata（RGSS）");
            return 1;
        }

        return RgssSaveDocument.IsRgssSave(file)
            ? RunRgss(file, opts, sets)
            : RunJson(file, opts, sets);
    }

    // ───────────────────────── MV / MZ ─────────────────────────

    private static int RunJson(string file, Dictionary<string, string> opts, List<string> sets)
    {
        var engine = opts.TryGetValue("engine", out var e) ? e : RpgMakerSave.DetectEngine(file);
        RpgMakerSave save;
        try { save = RpgMakerSave.Load(file, engine); }
        catch (Exception ex) { Console.WriteLine("读取失败：" + ex.Message); return 2; }

        var gameRoot = RpgMakerSaveScanner.GuessGameRoot(file);
        var names = gameRoot is null ? new GameDataNames() : GameDataNames.Load(gameRoot, engine);
        var fields = RpgMakerSaveScanner.Scan(save, names, opts.ContainsKey("all"));

        Console.WriteLine($"存档：{file}");
        Console.WriteLine($"格式：{engine.ToUpperInvariant()}（{(save.Compressed ? "LZString 压缩" : "明文 JSON")}），{save.JsonText.Length:N0} 字符，{fields.Count} 个可编辑字段");

        if (opts.ContainsKey("backup-only"))
        {
            var b = SaveBackup.Create(file, gameRoot is null ? null : Path.GetFileName(gameRoot));
            Console.WriteLine("已备份：" + b.BackupPath);
            return 0;
        }

        if (sets.Count == 0) { PrintFields(fields); return 0; }

        int changed = 0;
        foreach (var pair in sets)
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) { Console.WriteLine("格式错误（应为 路径=值）：" + pair); continue; }
            if (!save.TrySet(pair[..idx], pair[(idx + 1)..], out var err)) { Console.WriteLine($"✗ {pair[..idx]}：{err}"); continue; }
            changed++;
            Console.WriteLine($"✓ {pair[..idx]} → {pair[(idx + 1)..]}");
        }
        if (changed == 0) return 1;

        if (!opts.ContainsKey("write"))
        {
            Console.WriteLine("（未加 --write，仅预览，不写文件）");
            return 0;
        }
        var backup = SaveBackup.Create(file, gameRoot is null ? null : Path.GetFileName(gameRoot), "命令行修改前");
        save.SaveTo(file);
        var again = RpgMakerSave.Load(file, engine);
        Console.WriteLine($"已写入（备份：{backup.Id}），回读校验：{(again.JsonText == save.JsonText ? "通过" : "失败")}");
        return again.JsonText == save.JsonText ? 0 : 3;
    }

    // ───────────────────────── RGSS ─────────────────────────

    private static int RunRgss(string file, Dictionary<string, string> opts, List<string> sets)
    {
        RgssSaveDocument doc;
        try { doc = RgssSaveDocument.Load(file); }
        catch (Exception ex) { Console.WriteLine("读取失败：" + ex.Message); return 2; }

        var gameRoot = RpgMakerSaveScanner.GuessGameRoot(file);
        var names = gameRoot is null ? new RgssDataNames() : RgssDataNames.Load(gameRoot);
        var fields = doc.Scan(names);

        Console.WriteLine($"存档：{file}");
        Console.WriteLine($"格式：RGSS（Ruby Marshal，{doc.Encoding.WebName}），{doc.Raw.Length:N0} 字节，" +
                          $"{doc.Doc.Scalars.Count} 个标量，{(doc.Complete ? "完整解析" : "尾部未完整解析")}，{fields.Count} 个可编辑字段");

        if (opts.ContainsKey("backup-only"))
        {
            var b = SaveBackup.Create(file, gameRoot is null ? null : Path.GetFileName(gameRoot));
            Console.WriteLine("已备份：" + b.BackupPath);
            return 0;
        }

        if (sets.Count == 0) { PrintFields(fields); return 0; }

        int changed = 0;
        foreach (var pair in sets)
        {
            var idx = pair.IndexOf('=');
            if (idx <= 0) { Console.WriteLine("格式错误：" + pair); continue; }
            if (!doc.TrySet(pair[..idx], pair[(idx + 1)..], out var err)) { Console.WriteLine($"✗ {pair[..idx]}：{err}"); continue; }
            changed++;
            Console.WriteLine($"✓ {pair[..idx]} → {pair[(idx + 1)..]}");
        }
        if (changed == 0) return 1;

        if (!opts.ContainsKey("write"))
        {
            Console.WriteLine("（未加 --write，仅预览，不写文件）");
            return 0;
        }
        var backup = SaveBackup.Create(file, gameRoot is null ? null : Path.GetFileName(gameRoot), "命令行修改前");
        doc.SaveTo(file);
        var again = RgssSaveDocument.Load(file);
        Console.WriteLine($"已写入（备份：{backup.Id}），回读：{again.Raw.Length} 字节，{(again.Complete ? "协议完整" : "不完整")}");
        return again.Complete ? 0 : 3;
    }

    private static void PrintFields(List<SaveField> fields)
    {
        foreach (var g in fields.GroupBy(f => f.Group))
        {
            Console.WriteLine($"── {g.Key}");
            foreach (var f in g.Take(30))
                Console.WriteLine($"   {f.Label,-26} {f.Path,-36} = {f.Value}");
            if (g.Count() > 30) Console.WriteLine($"   … 还有 {g.Count() - 30} 项");
        }
    }
}
