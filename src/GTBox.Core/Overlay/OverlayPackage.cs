using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Overlay;

/// <summary>
/// 外挂字幕包：把"原文 → 译文"单独存成 JSON，不写进游戏文件。
/// 位置：<c>data\overlay\&lt;游戏ID&gt;.json</c>。
///
/// 匹配键做了归一化（NFKC 全角转半角、合并空白、去零宽字符、去首尾空格），
/// 因为游戏渲染出来的文本经常和提取时的原文有空隙差异（换行、多空格、全角标点）。
/// </summary>
public sealed class OverlayPackage
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public int Version { get; set; } = 1;
    public string GameId { get; set; } = "";
    public string GameTitle { get; set; } = "";
    public string EngineId { get; set; } = "";
    public long CreatedAt { get; set; }
    /// <summary>归一化原文 → 译文。</summary>
    public Dictionary<string, string> Entries { get; set; } = new();

    public static string Directory => Path.Combine(AppPaths.DataDir, "overlay");
    public static string PathFor(string gameId) => Path.Combine(Directory, gameId + ".json");

    /// <summary>归一化：NFKC + 去零宽 + 空白折叠 + 去首尾空格。</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var s = text.Normalize(NormalizationForm.FormKC);
        var sb = new StringBuilder(s.Length);
        bool lastSpace = false;
        foreach (var ch in s)
        {
            if (ch is '\u200B' or '\u200C' or '\u200D' or '\uFEFF') continue;
            if (ch is '\r' or '\n' or '\t' || char.IsWhiteSpace(ch))
            {
                if (!lastSpace) { sb.Append(' '); lastSpace = true; }
                continue;
            }
            sb.Append(ch);
            lastSpace = false;
        }
        return sb.ToString().Trim();
    }

    /// <summary>从翻译项目生成外挂包（只收已翻译、未排除、且原文≠译文的条目）。</summary>
    public static OverlayPackage FromProject(TranslationProject project)
    {
        var pkg = new OverlayPackage
        {
            GameId = project.GameId,
            GameTitle = project.GameTitle,
            EngineId = project.EngineId,
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        foreach (var s in project.Segments)
        {
            if (s.Excluded || !s.HasTranslation) continue;
            if (string.IsNullOrWhiteSpace(s.Original) || string.IsNullOrWhiteSpace(s.Translated)) continue;
            var key = Normalize(s.Original);
            if (key.Length == 0) continue;
            if (Normalize(s.Translated) == key) continue;      // 原文=译文，替换没意义
            pkg.Entries[key] = s.Translated.Trim();            // 同原文多条：后写的覆盖（和回写行为一致）
        }
        return pkg;
    }

    public void Save()
    {
        System.IO.Directory.CreateDirectory(Directory);
        var tmp = PathFor(GameId) + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options), new UTF8Encoding(false));
        File.Move(tmp, PathFor(GameId), overwrite: true);
    }

    public static OverlayPackage? Load(string gameId)
    {
        var path = PathFor(gameId);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<OverlayPackage>(File.ReadAllText(path, Encoding.UTF8), Options); }
        catch { return null; }
    }

    public int Count => Entries.Count;
}
