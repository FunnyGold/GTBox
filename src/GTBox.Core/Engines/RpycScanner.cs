using System.IO.Compression;
using System.Text;

namespace GTBox.Core.Engines;

/// <summary>
/// Ren'Py 编译脚本 <c>.rpyc</c> 的只读文本扫描。
///
/// 容器：<c>"RENPY RPC2"</c> + 槽表（u32 槽号 / u32 起点 / u32 长度，槽号 0 结束），
/// 每个槽是 zlib 压缩的 pickle（内含 AST + marshal 字节码）。
/// 不反序列化（没有 renpy 模块），而是在**解压后的字节**里找文本：
/// <list type="bullet">
/// <item>连续的 CJK 段（4 字以上，含假名/全角标点）→ 中日文对白</item>
/// <item>连续的拉丁句子（3 词以上、字母占比高）→ 英文对白</item>
/// </list>
/// 只读：Ren'Py 的 <c>.rpyc</c> 是编译产物，改它得重新编译，GTBox 不做。
/// </summary>
public static class RpycScanner
{
    public static readonly byte[] Magic = Encoding.ASCII.GetBytes("RENPY RPC2");

    public sealed class Slot
    {
        public uint Number { get; init; }
        public uint Start { get; init; }
        public uint Length { get; init; }
        public byte[] Data { get; set; } = Array.Empty<byte>();
    }

    /// <summary>解析容器并解压每个槽（失败的槽跳过）。</summary>
    public static List<Slot> ReadSlots(byte[] file)
    {
        var slots = new List<Slot>();
        if (file.Length < 10 + 12 || !file.AsSpan(0, 10).SequenceEqual(Magic))
            throw new InvalidDataException("不是 Ren'Py 的 .rpyc（magic 应为 RENPY RPC2）");

        int off = 10;
        var table = new List<Slot>();
        while (off + 12 <= file.Length)
        {
            var number = BitConverter.ToUInt32(file, off);
            var start = BitConverter.ToUInt32(file, off + 4);
            var length = BitConverter.ToUInt32(file, off + 8);
            off += 12;
            if (number == 0) break;
            if (length == 0 || start == 0) continue;
            if ((long)start + length > file.Length) continue;
            table.Add(new Slot { Number = number, Start = start, Length = length });
        }

        foreach (var slot in table)
        {
            var raw = file.AsSpan((int)slot.Start, (int)slot.Length);
            try
            {
                // zlib 头（78 01/9C/DA）才解压，否则原样当数据
                if (raw.Length > 2 && raw[0] == 0x78)
                {
                    using var input = new MemoryStream(raw.ToArray());
                    using var z = new ZLibStream(input, CompressionMode.Decompress);
                    using var output = new MemoryStream();
                    z.CopyTo(output);
                    slot.Data = output.ToArray();
                }
                else
                {
                    slot.Data = raw.ToArray();
                }
                slots.Add(slot);
            }
            catch
            {
                // 单个槽坏了不影响其它槽
            }
        }
        return slots;
    }

    /// <summary>从 .rpyc 字节里扫文本。</summary>
    public static List<string> Scan(byte[] file, int minCjk = 4, int minWords = 3)
    {
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var slot in ReadSlots(file))
        {
            var text = Encoding.UTF8.GetString(slot.Data);
            ExtractCjk(text, minCjk, found, seen);
            ExtractLatin(text, minWords, found, seen);
        }
        return found;
    }

    private static void ExtractCjk(string text, int minCjk, List<string> found, HashSet<string> seen)
    {
        int start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            var inside = i < text.Length && IsCjkChar(text[i]);
            if (inside && start < 0) start = i;
            if (!inside && start >= 0)
            {
                var run = text[start..i].Trim();
                if (CjkCount(run) >= minCjk && !LooksLikeCode(run) && seen.Add(run)) found.Add(run);
                start = -1;
            }
        }
    }

    private static void ExtractLatin(string text, int minWords, List<string> found, HashSet<string> seen)
    {
        int start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            var inside = i < text.Length && IsLatinSentenceChar(text[i]);
            if (inside && start < 0) start = i;
            if (!inside && start >= 0)
            {
                var run = CleanLatin(text[start..i].Trim());
                if (run.Length >= 12 && run.Count(char.IsWhiteSpace) >= minWords - 1 && !LooksLikeCode(run) &&
                    !run.Contains('"') && !run.Contains("', '") && seen.Add(run))
                    found.Add(run);
                start = -1;
            }
        }
    }

    private static bool IsCjkChar(char c) =>
        c >= '\u4e00' && c <= '\u9fff' ||
        c >= '\u3040' && c <= '\u30ff' ||
        c >= '\u3001' && c <= '\u3002' ||
        c >= '\uff01' && c <= '\uff5e' ||
        c == '\u2018' || c == '\u2019' || c == '\u201c' || c == '\u201d' || c == '\u2026' ||
        c == '\u300c' || c == '\u300d';

    private static bool IsLatinSentenceChar(char c) =>
        char.IsLetter(c) || char.IsDigit(c) || c is ' ' or '\'' or ',' or '.' or '!' or '?' or '-' or ':' or '"';

    private static int CjkCount(string s) => s.Count(IsCjkChar);

    /// <summary>
    /// marshal/ pickle 的边界字节会粘在句子尾部（如 "survivors.u"），
    /// 这里把尾部"标点 + 单个小写字母"这种尾巴削掉。
    /// </summary>
    private static string CleanLatin(string s)
    {
        while (s.Length > 3)
        {
            int n = s.Length;
            if (char.IsLetter(s[n - 1]) && n >= 2 && (s[n - 2] == '.' || s[n - 2] == '?' || s[n - 2] == '!' || s[n - 2] == ','))
            {
                s = s[..(n - 1)].TrimEnd();
                continue;
            }
            break;
        }
        return s;
    }

    /// <summary>代码/表达式/路径，不是对白。</summary>
    private static bool LooksLikeCode(string s)
    {
        if (s.Contains('=') || s.Contains('(') || s.Contains(')') || s.Contains('[') || s.Contains(']') ||
            s.Contains('{') || s.Contains('}') || s.Contains(';') || s.Contains("://") || s.Contains('\\'))
            return true;
        var bad = new[] { "def ", "class ", "return ", "import ", "if ", "elif ", "else:", "while ", "for ",
                          "print(", "renpy.", "py ", "init ", "label ", "jump ", "call ", "show ", "scene ",
                          "with ", "play ", "stop ", "menu:", "translate " };
        foreach (var b in bad)
            if (s.StartsWith(b, StringComparison.Ordinal)) return true;
        // 变量名/标签：全 ASCII 且含下划线
        if (s.All(c => c < 128) && s.Contains('_')) return true;
        // JSON/CSV 片段（"x": "y" 或 path": "images）
        if (s.Contains(": ") || s.Contains(", ") || s.Contains('"')) return true;
        return false;
    }
}
