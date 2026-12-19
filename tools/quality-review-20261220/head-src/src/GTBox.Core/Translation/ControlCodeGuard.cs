using System.Text;
using System.Text.RegularExpressions;

namespace GTBox.Core.Translation;

/// <summary>
/// 控制码保护：把游戏文本里的格式控制码换成占位符再送翻译，翻完还原。
/// 不做保护的话，模型很容易把 \N[1] 改成 \N[1），游戏里就显示错乱甚至报错。
/// 和术语表共用同一套「挑一对没出现过的括号」的思路，互不干扰。
/// </summary>
public static class ControlCodeGuard
{
    // MV/MZ：\N[1] \V[2] \C[3] \I[4] \P[5] \FS[6]；裸控制字符 \G \{ \} \. \| \! \> \< ^ \\；
    // 通用：%1 %2；HTML：<br> <br/> &#160; &amp;
    private static readonly Regex Pattern = new(
        @"(\\[A-Za-z]+\[\d*\])" +          // \N[1]
        @"|(\\[A-Za-z\\{}|.!^<>%])" +      // \G \{ \} \. \| \! \^ \> \< \% \\
        @"|(%\d+)" +                        // %1
        @"|(<br\s*/?>)" +                   // <br> <br/>
        @"|(&#\d+;)" +                      // &#160;
        @"|(&[a-zA-Z]{2,8};)",              // &amp;
        RegexOptions.Compiled);

    private static readonly (string open, string close)[] Delimiters =
    {
        ("⟦", "⟧"), ("〖", "〗"), ("⟪", "⟫"), ("〔", "〕"), ("[[", "]]"), ("<<", ">>"), ("｛", "｝")
    };

    /// <summary>这段文本里有没有控制码。</summary>
    public static bool HasControlCode(string? text)
        => !string.IsNullOrEmpty(text) && Pattern.IsMatch(text);

    /// <summary>把控制码换成占位符（外形是 ⟦G1⟧，G 前缀避免和术语 token 混淆）。</summary>
    public static (string text, Dictionary<string, string> map) Protect(string text)
    {
        var map = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(text) || !Pattern.IsMatch(text)) return (text, map);

        // 挑一对原文里没出现过的括号
        var (open, close) = Delimiters[^1];
        foreach (var pair in Delimiters)
        {
            if (!text.Contains(pair.open, StringComparison.Ordinal) &&
                !text.Contains(pair.close, StringComparison.Ordinal))
            {
                (open, close) = pair;
                break;
            }
        }

        var sb = new StringBuilder(text.Length + 16);
        int last = 0, idx = 1;
        foreach (Match m in Pattern.Matches(text))
        {
            sb.Append(text, last, m.Index - last);
            var token = open + "G" + idx + close;
            map[token] = m.Value;
            sb.Append(token);
            last = m.Index + m.Length;
            idx++;
        }
        sb.Append(text, last, text.Length - last);
        return (sb.ToString(), map);
    }

    /// <summary>还原；顺手报告模型弄丢/改坏的控制码。</summary>
    public static (string text, List<string> lost) Restore(string translated, Dictionary<string, string> map)
    {
        var lost = new List<string>();
        if (map.Count == 0) return (translated, lost);
        var result = translated;
        foreach (var kv in map)
        {
            if (result.Contains(kv.Key, StringComparison.Ordinal))
                result = result.Replace(kv.Key, kv.Value, StringComparison.Ordinal);
            else
                lost.Add(kv.Value);
        }
        return (result, lost);
    }

    /// <summary>
    /// 还原，并在模型把控制码弄丢时**按原文里的相对位置补回去**（宁可位置略偏，也不让控制码消失）。
    /// protectedOriginal 是送翻前的文本（含 token），用来算每个 token 的相对位置。
    /// </summary>
    public static (string text, List<string> lost, List<string> refilled) RestoreWithRefill(
        string translated, Dictionary<string, string> map, string? protectedOriginal)
    {
        var (restored, lost) = Restore(translated, map);
        var refilled = new List<string>();
        if (lost.Count == 0 || string.IsNullOrEmpty(protectedOriginal)) return (restored, lost, refilled);

        // 按 token 在原文里的位置从前往后补，尽量保持顺序
        var pending = lost
            .Select(code => new
            {
                code,
                token = map.First(kv => kv.Value == code).Key,
                pos = Percent(protectedOriginal, map.First(kv => kv.Value == code).Key)
            })
            .OrderBy(x => x.pos)
            .ToList();

        var text = restored;
        foreach (var item in pending)
        {
            var at = (int)Math.Round(item.pos * text.Length);
            at = Math.Clamp(at, 0, text.Length);
            text = text.Insert(at, item.code);
            refilled.Add(item.code);
        }
        return (text, lost, refilled);
    }

    private static double Percent(string text, string token)
    {
        var idx = text.IndexOf(token, StringComparison.Ordinal);
        if (idx < 0) return 1;
        return text.Length <= 1 ? 0 : (double)idx / (text.Length - 1);
    }

    /// <summary>占位符有没有被模型改坏（丢了括号、加了空格之类）。</summary>
    public static bool LooksMangled(string translated)
        => translated.Contains("G1⟧", StringComparison.Ordinal) ||
           Regex.IsMatch(translated, @"[⟦〖⟪〔]G\d+\s*[⟧〗⟫〕]") == false &&
           Regex.IsMatch(translated, @"[⟦〖⟪〔]\s+G\d+|[⟦〖⟪〔]G\d+[^⟧〗⟫〕]");
}
