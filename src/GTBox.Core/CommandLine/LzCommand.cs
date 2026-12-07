using GTBox.Core.Saves;

namespace GTBox.Core.CommandLine;

/// <summary>LZString 调试：压缩/解压一段文本，用于和 JS/Python 实现对照。</summary>
public static class LzCommand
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

        if (opts.TryGetValue("text", out var text))
        {
            var b64 = LzString.CompressToBase64(text);
            Console.WriteLine(b64);
            var back = LzString.DecompressFromBase64(b64);
            Console.WriteLine("roundtrip=" + (back == text ? "OK" : "FAIL"));
            return back == text ? 0 : 1;
        }
        if (opts.TryGetValue("file", out var file) && File.Exists(file))
        {
            var plain = File.ReadAllText(file);
            var b64 = LzString.CompressToBase64(plain);
            Console.WriteLine(b64);
            return LzString.DecompressFromBase64(b64) == plain ? 0 : 1;
        }
        if (opts.TryGetValue("b64file", out var bf) && File.Exists(bf))
        {
            var plain = LzString.DecompressFromBase64(File.ReadAllText(bf).Trim());
            Console.WriteLine(plain ?? "<null>");
            return plain is null ? 1 : 0;
        }
        if (opts.TryGetValue("b64", out var b))
        {
            var plain = LzString.DecompressFromBase64(b);
            Console.WriteLine(plain ?? "<null>");
            return plain is null ? 1 : 0;
        }
        Console.WriteLine("用法：lz --text \"…\" | lz --b64 \"…\"");
        return 1;
    }
}
