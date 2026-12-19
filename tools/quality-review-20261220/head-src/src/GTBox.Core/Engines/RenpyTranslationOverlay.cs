using System.IO;
using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// Ren'Py 发布版（只有 <c>.rpyc</c>）的"回写"：不改编译产物，而是按官方机制生成一个
/// <c>game\gtbox_translations.rpy</c> 覆盖层：
/// <code>
/// translate None strings:
///     old "原文"
///     new "译文"
/// </code>
/// Ren'Py 启动时会加载 game\ 下所有 .rpy（这一点已在作弊面板上实测验证过），
/// 所以不需要重新编译原脚本，也不碰游戏原有文件；卸载 = 删掉这个文件（连同它编译出的 .rpyc）。
///
/// <para>"None" 语言就是默认语言：大多数游戏没开多语言切换，走这一条即可覆盖原文。</para>
/// </summary>
public static class RenpyTranslationOverlay
{
    public const string FileName = "gtbox_translations.rpy";
    public const string Header = "# GTBox 译文覆盖层（自动生成，删除本文件即可卸载；不要手改）";

    public static string? GameDir(GameEntry game)
    {
        foreach (var root in new[] { game.RootDir, Path.GetDirectoryName(game.ExePath) ?? "" })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var dir = Path.Combine(root, "game");
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    public static string? OverlayPath(GameEntry game)
    {
        var dir = GameDir(game);
        return dir is null ? null : Path.Combine(dir, FileName);
    }

    public static bool IsInstalled(GameEntry game)
    {
        var p = OverlayPath(game);
        return p is not null && File.Exists(p);
    }

    /// <summary>
    /// 生成覆盖层内容。<paramref name="pairs"/> 里的原文会去重（同一句只出一条），
    /// 原文 == 译文的跳过。
    /// </summary>
    public static string Build(IEnumerable<(string Original, string Translated)> pairs, int maxEntries = 200000)
        => Build(pairs, null, maxEntries);

    /// <summary>
    /// 生成覆盖层。<paramref name="language"/> 为空或 "None" 时写 <c>translate None strings</c>
    /// （= 默认语言）；给具体语言名时写 <c>translate &lt;language&gt; strings</c>，
    /// 并加一段 <c>init -999 python: config.language = ...</c> 把游戏切到该语言
    /// （自建语言块不切语言的话，Ren'Py 不会用它）。
    /// </summary>
    public static string Build(IEnumerable<(string Original, string Translated)> pairs,
        string? language, int maxEntries = 200000)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var sb = new StringBuilder();
        sb.Append(Header).Append('\n');
        var lang = string.IsNullOrWhiteSpace(language) ? "None" : language.Trim();
        if (!lang.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            // 自建语言块必须同时把游戏切过去，否则 Ren'Py 不会选它
            sb.Append("init -999 python:\n");
            sb.Append("    config.language = \"").Append(lang.Replace("\"", "")).Append("\"\n\n");
        }
        sb.Append("translate ").Append(lang).Append(" strings:\n");
        int n = 0;
        foreach (var (original, translated) in pairs)
        {
            if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(translated)) continue;
            if (string.Equals(original, translated, StringComparison.Ordinal)) continue;
            if (!seen.Add(original)) continue;
            sb.Append("    old \"").Append(Escape(original)).Append("\"\n");
            sb.Append("    new \"").Append(Escape(translated)).Append("\"\n");
            if (++n >= maxEntries) break;
        }
        if (n == 0) return "";
        return sb.ToString();
    }

    /// <summary>
    /// 猜这个游戏有哪些语言块：看 <c>game\tl\</c> 下的子目录。
    /// 返回目录名列表（Ren'Py 的语言块名就是目录名）。没有 tl 目录时返回空。
    /// </summary>
    public static List<string> DetectLanguages(GameEntry game)
    {
        var list = new List<string>();
        var dir = GameDir(game);
        if (dir is null) return list;
        try
        {
            var tl = Path.Combine(dir, "tl");
            if (!Directory.Exists(tl)) return list;
            foreach (var d in Directory.GetDirectories(tl))
            {
                var name = Path.GetFileName(d);
                if (!string.IsNullOrWhiteSpace(name)) list.Add(name);
            }
        }
        catch { }
        return list;
    }

    /// <summary>目标语言（zh/zh-CN 之类）→ 游戏里可能叫的语言块名。</summary>
    public static string? MatchLanguage(IEnumerable<string> gameLanguages, string? targetLang)
    {
        if (string.IsNullOrWhiteSpace(targetLang)) return null;
        var t = targetLang.Trim().ToLowerInvariant();
        var zh = t.StartsWith("zh");
        foreach (var name in gameLanguages)
        {
            var n = name.ToLowerInvariant();
            if (zh && (n.Contains("schinese") || n.Contains("simp") || n == "zh" || n.StartsWith("zh_") ||
                       n == "chinese" || n.Contains("cn")))
                return name;
            if (!zh && (n == t || n.StartsWith(t + "_") || n.StartsWith(t + "-"))) return name;
        }
        return null;
    }

    /// <summary>写入覆盖层（先删旧的编译产物，让 Ren'Py 重新编译新内容）。</summary>
    public static (bool ok, string message, int entries) Write(GameEntry game,
        IReadOnlyList<(string Original, string Translated)> pairs)
        => Write(game, pairs, null);

    /// <summary>带语言块写入（language 为空 = 默认语言 None）。</summary>
    public static (bool ok, string message, int entries) Write(GameEntry game,
        IReadOnlyList<(string Original, string Translated)> pairs, string? language)
    {
        var dir = GameDir(game);
        if (dir is null) return (false, "没找到 Ren'Py 的 game 文件夹", 0);
        var content = Build(pairs, language);
        if (content.Length == 0) return (false, "没有可写入的译文对", 0);
        var path = Path.Combine(dir, FileName);
        try
        {
            File.WriteAllText(path, content, new UTF8Encoding(false));
            // 旧 .rpyc 若比新 .rpy 新，Ren'Py 可能仍用旧编译结果 → 直接删掉让它重编
            DeleteCompiled(path);
            int entries = content.Split('\n').Count(l => l.TrimStart().StartsWith("old \"", StringComparison.Ordinal));
            return (true, $"已生成 {FileName}（{entries} 条译文，重启游戏生效）", entries);
        }
        catch (Exception ex) { return (false, "写入失败：" + ex.Message, 0); }
    }

    /// <summary>卸载：删覆盖层 + 它编译出的 .rpyc。</summary>
    public static (bool ok, string message) Remove(GameEntry game)
    {
        var path = OverlayPath(game);
        if (path is null) return (false, "没找到 game 文件夹");
        try
        {
            var removed = new List<string>();
            foreach (var p in new[] { path, Path.ChangeExtension(path, ".rpyc") })
            {
                if (!File.Exists(p)) continue;
                File.Delete(p);
                removed.Add(Path.GetFileName(p));
            }
            return (true, removed.Count == 0 ? "本来就没装" : "已删除 " + string.Join("、", removed));
        }
        catch (Exception ex) { return (false, "删除失败：" + ex.Message); }
    }

    private static void DeleteCompiled(string rpyPath)
    {
        try
        {
            var rpyc = Path.ChangeExtension(rpyPath, ".rpyc");
            if (File.Exists(rpyc)) File.Delete(rpyc);
        }
        catch { }
    }

    /// <summary>Ren'Py 的字符串字面量：转义反斜杠、双引号，换行写成 \n。</summary>
    internal static string Escape(string s) => s
        .Replace("\\", "\\\\")
        .Replace("\"", "\\\"")
        .Replace("\r\n", "\\n")
        .Replace("\n", "\\n")
        .Replace("\r", "\\n");
}
