using System.IO;
using GTBox.Core.Saves;

namespace GTBox.Core.CommandLine;

/// <summary>RGSS Scripts 容器查看/追加（调试与测试用）。</summary>
public static class ScriptsCommand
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
        if (!o.TryGetValue("file", out var file) || !File.Exists(file))
        {
            Console.WriteLine("用法：scripts --file <Scripts.rvdata2> [--list] [--append 名称 --code 源码文件 --out 输出]");
            return 1;
        }

        var raw = File.ReadAllBytes(file);
        var sections = RgssScripts.Parse(raw);
        Console.WriteLine($"脚本段：{sections.Count} 个，{raw.Length:N0} 字节");
        if (o.ContainsKey("list"))
        {
            foreach (var s in sections)
                Console.WriteLine($"  #{s.Id,-5} {s.Name,-28} {s.CompressedLength,8:N0} B");
        }

        if (o.TryGetValue("append", out var name))
        {
            if (!o.TryGetValue("code", out var codeFile) || !File.Exists(codeFile)) { Console.WriteLine("缺少 --code"); return 1; }
            var code = File.ReadAllText(codeFile);
            var maxId = sections.Count == 0 ? 0 : sections.Max(s => s.Id);
            var appended = o.ContainsKey("insert-first")
                ? RgssScripts.Insert(raw, 0, maxId + 1, name, code)
                : o.ContainsKey("insert-main")
                    ? RgssScripts.InsertBeforeMain(raw, maxId + 1, name, code)
                    : RgssScripts.Append(raw, maxId + 1, name, code);
            var check = RgssScripts.Parse(appended);
            var added = check.First(s => s.Name == name);
            Console.WriteLine($"追加后：{check.Count} 段，新增 #{added.Id} {added.Name}（{appended.Length:N0} 字节）");
            if (!check.Any(s => s.Name == name)) { Console.WriteLine("校验失败"); return 2; }
            if (o.TryGetValue("out", out var outPath))
            {
                File.WriteAllBytes(outPath, appended);
                Console.WriteLine("已写入：" + outPath);
            }
        }
        return 0;
    }
}
