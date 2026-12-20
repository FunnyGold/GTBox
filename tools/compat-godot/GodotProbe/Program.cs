using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Saves;

Console.OutputEncoding = new UTF8Encoding(false);
var cmd = args.Length > 0 ? args[0] : "";
switch (cmd)
{
    case "info":
    {
        var pck = GodotPck.Read(args[1]);
        Console.WriteLine($"v{pck.FormatVersion} Godot {pck.GodotVersion} entries={pck.Entries.Count} flags={pck.PackFlags} fileBase={pck.FileBase} dirOffset={pck.DirOffset} embedded={pck.IsEmbedded}");
        foreach (var g in pck.Entries.GroupBy(e => Path.GetExtension(e.Path).ToLowerInvariant()).OrderByDescending(g => g.Count()))
            Console.WriteLine($"  {g.Key,-14} {g.Count(),5}  {g.Sum(e => (long)e.Size),14:N0} B");
        return 0;
    }
    case "dump-gdc":
    {
        var raw = File.ReadAllBytes(args[1]);
        var ok = GodotScriptBin.TryUnwrap(raw, out var plain, out var header);
        Console.WriteLine($"raw={raw.Length} unwrap={ok} header={header.Length} plain={plain.Length}");
        Console.WriteLine("raw head: " + Convert.ToHexString(raw.AsSpan(0, Math.Min(raw.Length, 24))));
        Console.WriteLine("hdr: " + Encoding.ASCII.GetString(header).Replace("\0", "."));
        File.WriteAllBytes(args[2], plain);
        return 0;
    }
    case "wrap-gdc":
    {
        // wrap-gdc <original.gdc> <plain-modified> <out.gdc>
        var raw = File.ReadAllBytes(args[1]);
        GodotScriptBin.TryUnwrap(raw, out _, out var header);
        var plain = File.ReadAllBytes(args[2]);
        var outBytes = GodotScriptBin.Wrap(header, plain);
        File.WriteAllBytes(args[3], outBytes);
        Console.WriteLine($"header={header.Length} plain={plain.Length} wrapped={outBytes.Length}");
        return 0;
    }
    case "replace-entry":
    {
        // replace-entry <src.pck> <entryPath> <newDataFile> <out.pck>
        var pck = GodotPck.Read(args[1]);
        var data = File.ReadAllBytes(args[3]);
        pck.Set(args[2], data);
        var built = pck.Build();
        File.WriteAllBytes(args[4], built);
        var check = GodotPck.Read(args[4]);
        Console.WriteLine($"built={built.Length} entries={check.Entries.Count}");
        return 0;
    }
    case "extract-entry":
    {
        var pck = GodotPck.Read(args[1]);
        var e = pck.Find(args[2]) ?? throw new Exception("entry not found: " + args[2]);
        File.WriteAllBytes(args[3], pck.ReadData(e));
        Console.WriteLine($"entry={e.Path} size={e.Size} flags={e.Flags} -> {args[3]}");
        return 0;
    }
    case "strings":
    {
        // 列出解压后 gdc 里可读 ASCII 串（长度>=4），用于分析脚本里的 UI/逻辑线索
        var data = File.ReadAllBytes(args[1]);
        var sb = new StringBuilder();
        var cur = new StringBuilder();
        foreach (var b in data)
        {
            if (b >= 0x20 && b < 0x7f) cur.Append((char)b);
            else
            {
                if (cur.Length >= 4) { sb.AppendLine(cur.ToString()); }
                cur.Clear();
            }
        }
        Console.WriteLine(sb.ToString());
        return 0;
    }
    default:
        Console.WriteLine("commands: info <pck> | dump-gdc <gdc> <out> | wrap-gdc <orig.gdc> <plain> <out.gdc> | replace-entry <pck> <entry> <data> <out> | extract-entry <pck> <entry> <out> | strings <plain>");
        return 2;
}
