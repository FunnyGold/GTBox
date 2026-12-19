using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>
/// XUnity.AutoTranslator 译文表的导出 / 导入。
///
/// Unity 游戏没法像 MV/MZ 那样直接改数据（IL2CPP 的类型信息在 GameAssembly.dll 里，
/// 改序列化字符串长度会破坏偏移），社区通用做法是装 BepInEx + XUnity.AutoTranslator：
/// 它在运行时 hook TextMeshPro / UGUI / IMGUI，把屏幕上的原文替换成译文。
///
/// GTBox 只做"文件交换"，不注入进程：
/// <list type="bullet">
/// <item>导出：把项目里已翻译的条目写成 XUnity 认的 <c>Translation/&lt;语言&gt;/Text/*.txt</c>（<c>原文=译文</c> 一行一条）</item>
/// <item>导入：把 XUnity 生成的译文缓存读回来，填进项目（复用别人/自己已有的译文）</item>
/// </list>
/// </summary>
public static class UnityXUnity
{
    /// <summary>导出译文表。返回写入的条目数与文件路径。</summary>
    public static (int count, string path) Export(TranslationProject project, string translationRoot)
    {
        var lang = string.IsNullOrWhiteSpace(project.TargetLang) ? "zh-CN" : project.TargetLang!;
        var textDir = Path.Combine(translationRoot, "Text");
        Directory.CreateDirectory(textDir);
        var path = Path.Combine(textDir, "GTBox.txt");

        var sb = new StringBuilder();
        sb.AppendLine("// GTBox 导出的 XUnity.AutoTranslator 译文表");
        sb.AppendLine($"// 游戏：{project.GameTitle}    目标语言：{lang}    导出：{DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine("// 用法：把这一整个 Translation 目录放到  BepInEx\\Translation\\  下（或游戏根目录\\Translation\\），");
        sb.AppendLine("//       游戏里 XUnity 的语言设置选对应的 " + lang + "，重启游戏即生效。");
        sb.AppendLine("// 注意：游戏里第一次运行需要 XUnity 已完成初始化；同一条原文只写一次。");

        int count = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var seg in project.Segments
                     .Where(s => !s.Excluded && s.HasTranslation &&
                                 !string.Equals(s.Original, s.Translated, StringComparison.Ordinal))
                     .OrderBy(s => s.Original, StringComparer.Ordinal))
        {
            if (!seen.Add(seg.Original)) continue;
            sb.Append(Escape(seg.Original)).Append('=').AppendLine(Escape(seg.Translated!));
            count++;
        }

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return (count, path);
    }

    /// <summary>导入译文表。返回（匹配到的片段数，读到的条目数，读过的文件）。</summary>
    public static (int matched, int entries, List<string> files) Import(TranslationProject project, string translationRoot)
    {
        var files = new List<string>();
        if (Directory.Exists(translationRoot))
        {
            try
            {
                files.AddRange(Directory.EnumerateFiles(translationRoot, "*.txt", SearchOption.AllDirectories)
                    .Where(f => !f.Contains(Path.DirectorySeparatorChar + "Dump" + Path.DirectorySeparatorChar,
                                            StringComparison.OrdinalIgnoreCase)));
            }
            catch { }
        }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            string[] lines;
            try { lines = File.ReadAllLines(file, Encoding.UTF8); }
            catch { continue; }
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                if (line.StartsWith("//")) continue;
                // 正则/分割正则条目不是精确匹配，跳过（含 r: 与 sr: 前缀）
                if (line.StartsWith("r:") || line.StartsWith("sr:")) continue;
                var idx = line.IndexOf('=');
                if (idx <= 0) continue;
                var key = Unescape(line[..idx]);
                var val = Unescape(line[(idx + 1)..]);
                if (key.Length == 0 || val.Length == 0) continue;
                map[key] = val;
            }
        }

        int matched = 0;
        if (map.Count > 0)
        {
            foreach (var seg in project.Segments)
            {
                if (seg.Excluded) continue;
                if (!map.TryGetValue(seg.Original, out var t)) continue;
                if (string.IsNullOrWhiteSpace(t)) continue;
                seg.Translated = t;
                matched++;
            }
        }
        return (matched, map.Count, files);
    }

    /// <summary>换行写成 <c>\n</c> 转义，XUnity 能还原；其余原样。</summary>
    private static string Escape(string s) => s.Replace("\r\n", "\n").Replace("\n", "\\n");

    private static string Unescape(string s) => s.Replace("\\n", "\n");
}
