using System.IO;
using GTBox.Core.Saves;

namespace GTBox.Core.CommandLine;

/// <summary>Godot .pck 查看 / 解包 / 打包 / 替换条目。</summary>
public static class PckCommand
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

        if (o.TryGetValue("pack", out var packDir))
        {
            if (!Directory.Exists(packDir)) { Console.WriteLine("目录不存在：" + packDir); return 1; }
            var ver = o.TryGetValue("godot-format", out var v) && uint.TryParse(v, out var vv) ? vv : 3u;
            var godot = o.GetValueOrDefault("godot", ver >= 3 ? "4.6.0" : "4.0.0");
            var made = GodotPck.FromDirectory(packDir, ver, godot);
            var data = made.Build();
            var outPath = o.GetValueOrDefault("out", packDir.TrimEnd('\\', '/') + ".pck");
            File.WriteAllBytes(outPath, data);
            // 打印**实际**格式：目录里有解包清单时会沿用原包版本，别再显示"请求的"格式骗人
            Console.WriteLine($"已打包 {made.Entries.Count} 个文件 → {outPath}（{data.Length:N0} 字节，" +
                              $"格式 v{made.FormatVersion}，Godot {made.GodotVersion}）");
            return 0;
        }

        if (!o.TryGetValue("file", out var file) || !File.Exists(file))
        {
            Console.WriteLine("用法：pck --file <x.pck> [--list] [--unpack 目录] [--replace 条目 --data 文件 --out 新包]");
            Console.WriteLine("       pck --pack <目录> [--godot-format 1|2|3] [--godot 4.6.0] [--out x.pck]");
            return 1;
        }

        GodotPck pck;
        try { pck = GodotPck.Read(file); }
        catch (Exception ex) { Console.WriteLine("读取失败：" + ex.Message); return 1; }

        Console.WriteLine($"pck 格式 v{pck.FormatVersion} · Godot {pck.GodotVersion} · {pck.Entries.Count} 个文件 · {new FileInfo(file).Length:N0} 字节");
        var baseKind = (pck.PackFlags & GodotPck.PackRelFilebase) != 0 ? "相对偏移" : "绝对偏移";
        var encKind = (pck.PackFlags & GodotPck.PackDirEncrypted) != 0 ? " · 目录加密" : "";
        Console.WriteLine($"标志：{baseKind}{encKind}");

        if (o.ContainsKey("list"))
        {
            foreach (var e in pck.Entries.Take(200))
                Console.WriteLine($"  {e.Path,-64} {e.Size,10:N0} B");
            if (pck.Entries.Count > 200) Console.WriteLine($"  … 还有 {pck.Entries.Count - 200} 个");
        }

        if (o.TryGetValue("unpack", out var dir))
        {
            pck.ExtractTo(dir, new Progress<string>(m => Console.WriteLine("  " + m)));
            Console.WriteLine("已解包 → " + dir);
        }

        if (o.TryGetValue("replace", out var entryPath))
        {
            if (!o.TryGetValue("data", out var dataPath) || !File.Exists(dataPath)) { Console.WriteLine("缺少 --data"); return 1; }
            if (pck.Find(entryPath) is null) { Console.WriteLine("包里没有这个条目：" + entryPath); return 1; }
            pck.Set(entryPath, File.ReadAllBytes(dataPath));
            var built = pck.Build();
            var outPath = o.GetValueOrDefault("out", file);
            if (outPath == file)
            {
                var bak = file + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(file, bak, true);
                Console.WriteLine("原包备份：" + bak);
            }
            File.WriteAllBytes(outPath, built);
            var check = GodotPck.Read(outPath);
            var ok = check.Entries.Count == pck.Entries.Count &&
                     check.Find(entryPath) is not null;
            Console.WriteLine($"已替换 {entryPath} → {outPath}（{built.Length:N0} 字节，回读校验 {(ok ? "通过" : "失败")}）");
            return ok ? 0 : 2;
        }

        return 0;
    }
}
