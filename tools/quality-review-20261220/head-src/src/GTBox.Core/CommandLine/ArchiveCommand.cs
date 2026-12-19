using System.IO;
using System.Text;
using GTBox.Core.Saves;

namespace GTBox.Core.CommandLine;

/// <summary>RGSS3A（VX Ace 加密包）查看/打包/解包/给脚本条目追加源码。</summary>
public static class ArchiveCommand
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

        if (o.TryGetValue("pack", out var dir))
        {
            if (!Directory.Exists(dir)) { Console.WriteLine("目录不存在：" + dir); return 1; }
            var version = o.TryGetValue("version", out var vs) && byte.TryParse(vs, out var v) ? v : (byte)3;
            var archive = new RgssArchive { Version = version };
            var namePrefix = o.TryGetValue("prefix", out var pf) ? pf.TrimEnd('\\') + "\\" : "";
            foreach (var f2 in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dir, f2).Replace('/', '\\');
                archive.Entries.Add(new RgssArchiveEntry { Name = namePrefix + rel, Data = File.ReadAllBytes(f2) });
            }
            var outPath = o.GetValueOrDefault("out", Path.Combine(dir, "Game.rgss3a"));
            File.WriteAllBytes(outPath, archive.Build());
            Console.WriteLine($"已打包 {archive.Entries.Count} 个文件 → {outPath}（{new FileInfo(outPath).Length:N0} 字节）");
            return 0;
        }

        if (!o.TryGetValue("file", out var file) || !File.Exists(file))
        {
            Console.WriteLine("用法：archive --file <Game.rgss3a> [--list] [--unpack 目录] [--append-script 条目 --code 源码文件]");
            return 1;
        }

        var arc = RgssArchive.Read(file);
        Console.WriteLine($"加密包 v{arc.Version}：{arc.Entries.Count} 个文件，{new FileInfo(file).Length:N0} 字节");
        if (o.ContainsKey("list"))
            foreach (var e in arc.Entries) Console.WriteLine($"  {e.Name,-46} {e.Data.Length,10:N0} B");

        if (o.TryGetValue("unpack", out var outDir))
        {
            Directory.CreateDirectory(outDir);
            foreach (var e in arc.Entries)
            {
                var path = Path.Combine(outDir, e.Name.Replace('\\', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, e.Data);
            }
            Console.WriteLine("已解包 → " + outDir);
        }

        if (o.TryGetValue("append-script", out var entryName))
        {
            if (!o.TryGetValue("code", out var codeFile) || !File.Exists(codeFile)) { Console.WriteLine("缺少 --code"); return 1; }
            var entry = arc.Find(entryName);
            if (entry is null) { Console.WriteLine("包内找不到 " + entryName); return 1; }
            var sections = RgssScripts.Parse(entry.Data);
            var maxId = sections.Count == 0 ? 0 : sections.Max(s => s.Id);
            var updated = RgssScripts.InsertBeforeMain(entry.Data, maxId + 1, "GTBoxProbe", File.ReadAllText(codeFile));
            entry.Data = updated;
            var built = arc.Build();
            var check = RgssArchive.ReadBytes(built);
            if (check.Find(entryName) is null) { Console.WriteLine("校验失败"); return 2; }
            File.WriteAllBytes(file, built);
            Console.WriteLine($"已给 {entryName} 插入脚本段（{built.Length:N0} 字节）");
        }
        return 0;
    }
}
