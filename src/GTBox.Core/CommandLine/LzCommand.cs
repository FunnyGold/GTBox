using GTBox.Core.Saves;

namespace GTBox.Core.CommandLine;

/// <summary>LZString 调试：压缩/解压一段文本，用于和 JS/Python 实现对照。</summary>
public static class LzCommand
{
    /// <summary>LZString 调试只处理小文本；超过这个大小直接拒绝（防止误喂大归档卡死）。</summary>
    private const long MaxTextFileBytes = 8 * 1024 * 1024;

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
        if (opts.TryGetValue("file", out var file))
        {
            // 实测坑：`lz --file 某个.xp3`（几百 MB 二进制）以前会把整份文件当文本读进来再做 LZ 压缩，
            // 直接卡死 + 吃内存。这里先做体积与二进制检查。
            if (!File.Exists(file)) { Console.WriteLine("找不到文件：" + file); return 1; }
            var info = new FileInfo(file);
            if (info.Length > MaxTextFileBytes)
            {
                Console.WriteLine($"文件太大（{info.Length / 1024 / 1024} MB）：lz 只用来对照 LZString 的小段文本。");
                Console.WriteLine("  要看存档/归档里的内容，请用 save / pck / rpa 等专用命令。");
                return 1;
            }
            var bytes = File.ReadAllBytes(file);
            if (Array.IndexOf(bytes, (byte)0) >= 0)
            {
                Console.WriteLine("这个文件看起来是二进制（含 NUL 字节），不是文本；lz 只处理文本。");
                return 1;
            }
            var plain = System.Text.Encoding.UTF8.GetString(bytes);
            var b64 = LzString.CompressToBase64(plain);
            Console.WriteLine(b64);
            return LzString.DecompressFromBase64(b64) == plain ? 0 : 1;
        }
        if (opts.TryGetValue("b64file", out var bf) && File.Exists(bf))
        {
            if (new FileInfo(bf).Length > MaxTextFileBytes)
            {
                Console.WriteLine("文件太大：b64file 只处理小段 base64 文本。");
                return 1;
            }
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
