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
            Console.WriteLine("用法：pck --file <x.pck> [--list [--filter 子串] [--all]] [--get 条目 --out 文件] [--unpack 目录] [--replace 条目 --data 文件 --out 新包]");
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

        if (o.TryGetValue("get", out var getEntry) && !string.IsNullOrWhiteSpace(getEntry) && getEntry != "true")
        {
            if (!o.TryGetValue("out", out var getOut) || string.IsNullOrWhiteSpace(getOut) || getOut == "true")
            { Console.WriteLine("--get 需要 --out <文件>；只读取单个条目，不改源包。"); return 1; }
            var entry = pck.Find(getEntry.Trim());
            if (entry is null) { Console.WriteLine("包里没有这个条目（用 --list --filter 子串 查找完整路径）：" + getEntry); return 1; }
            try
            {
                if (string.Equals(Path.GetFullPath(getOut), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase))
                { Console.WriteLine("--out 不能是源包本身。"); return 1; }
                pck.LoadAllData();
                var data = entry.Data ?? Array.Empty<byte>();
                var parent = Path.GetDirectoryName(Path.GetFullPath(getOut));
                if (!string.IsNullOrWhiteSpace(parent)) Directory.CreateDirectory(parent);
                File.WriteAllBytes(getOut, data);
                var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
                Console.WriteLine($"已提取 {entry.Path} → {Path.GetFullPath(getOut)}（{data.Length:N0} 字节，SHA256 {sha}）");
                return 0;
            }
            catch (Exception ex) { Console.WriteLine("提取条目失败：" + ex.Message); return 1; }
        }

        if (o.ContainsKey("list"))
        {
            IEnumerable<GodotPckEntry> query = pck.Entries;
            var hasFilter = o.TryGetValue("filter", out var filter) && !string.IsNullOrEmpty(filter) && filter != "true";
            if (hasFilter) query = query.Where(e => (e.Path ?? "").Contains(filter!, StringComparison.OrdinalIgnoreCase));
            var matched = query.ToList();
            var shown = o.ContainsKey("all") ? matched : matched.Take(200).ToList();
            foreach (var e in shown)
                Console.WriteLine($"  {e.Path,-64} {e.Size,10:N0} B");
            if (hasFilter) Console.WriteLine($"  过滤「{filter}」共 {matched.Count} / {pck.Entries.Count} 条；显示 {shown.Count} 条");
            if (matched.Count > shown.Count) Console.WriteLine($"  … 还有 {matched.Count - shown.Count} 个（加 --all 显示全部，或更具体 --filter）");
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
