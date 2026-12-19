using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Rgss;

namespace GTBox.Core.CommandLine;

/// <summary>Marshal 调试命令：看一个 .rvdata/.rvdata2 里到底有哪些字符串、按什么路径。</summary>
public static class MarshalCommand
{
    public static int Run(string[] args)
    {
        var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            opts[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (!opts.TryGetValue("file", out var file)) { Console.WriteLine("用法：marshal --file <x.rvdata2> [--limit 40] [--all]"); return 1; }
        if (!File.Exists(file)) { Console.WriteLine("文件不存在：" + file); return 1; }

        var raw = File.ReadAllBytes(file);
        Console.WriteLine($"文件：{file}（{raw.Length:N0} 字节）");
        MarshalDocument doc;
        try { doc = MarshalDocument.Parse(raw); }
        catch (Exception ex) { Console.WriteLine("解析失败：" + ex.Message); return 2; }

        Console.WriteLine($"字符串：{doc.Strings.Count} 条，符号：{doc.SymbolNames.Count} 个，完整解析：{doc.Complete}");
        if (opts.ContainsKey("symbols"))
        {
            for (int i = 0; i < doc.SymbolNames.Count; i++) Console.WriteLine($"  sym#{i} = {doc.SymbolNames[i]}");
            return 0;
        }
        var byClass = doc.Strings.Where(s => !string.IsNullOrEmpty(s.ClassName))
            .GroupBy(s => s.ClassName).OrderByDescending(g => g.Count()).Take(12);
        foreach (var g in byClass) Console.WriteLine($"  {g.Key}: {g.Count()}");

        if (opts.ContainsKey("ints"))
        {
            foreach (var s in doc.Scalars.Where(x => x.Kind == "int").Take(60))
                Console.WriteLine($"  #{s.Ordinal,-4} {s.ClassName,-22} {s.Ivar,-16} {s.Path,-34} = {s.IntValue}");
            return 0;
        }

        int limit = opts.TryGetValue("limit", out var l) && int.TryParse(l, out var n) ? n : 40;
        var utf8 = new UTF8Encoding(false, false);
        foreach (var s in doc.Strings.Take(limit))
        {
            var text = s.Decode(utf8).Replace("\n", "\\n");
            if (text.Length > 60) text = text[..60] + "…";
            Console.WriteLine($"  #{s.Ordinal,-4} {s.ClassName,-26} {s.Path,-32} {text}");
        }
        return 0;
    }
}
