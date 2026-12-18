using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>一次控制码/术语保护的现场，用于界面预览。</summary>
public sealed class GuardPreview
{
    public string Protected { get; init; } = "";
    public string Restored { get; init; } = "";
    public List<string> Terms { get; init; } = new();
    public List<string> Codes { get; init; } = new();
}

/// <summary>
/// 送翻前的统一保护（控制码 → 术语）与翻完后的还原（术语 → 控制码）。
/// 让翻译链路、本机服务、界面预览三处行为一致。
/// </summary>
public static class TextGuard
{
    public static (string text, Dictionary<string, string> termMap, Dictionary<string, string> codeMap)
        Protect(string text, GlossaryStore? glossary, string? gameId, bool useGlossary, bool protectCodes)
    {
        var empty = new Dictionary<string, string>();
        var (step1, codeMap) = protectCodes ? ControlCodeGuard.Protect(text) : (text, empty);
        var (final, termMap) = useGlossary && glossary is not null
            ? glossary.Protect(step1, gameId)
            : (step1, new Dictionary<string, string>());
        return (final, termMap, codeMap);
    }

    public static (string text, List<string> lostTerms, List<string> lostCodes) Restore(
        string translated, Dictionary<string, string> termMap, Dictionary<string, string> codeMap,
        GlossaryStore? glossary, string? gameId, bool useGlossary, bool protectCodes)
    {
        var text = translated;
        var lostTerms = new List<string>();
        if (useGlossary && glossary is not null && termMap.Count > 0)
        {
            var r = glossary.RestoreDetailed(text, termMap, gameId);
            text = r.Text;
            lostTerms = r.LostTerms;
        }
        var lostCodes = new List<string>();
        if (protectCodes && codeMap.Count > 0)
        {
            var (fixedText, lost) = ControlCodeGuard.Restore(text, codeMap);
            text = fixedText;
            lostCodes = lost;
        }
        return (text, lostTerms, lostCodes);
    }

    /// <summary>界面预览：保护 → 命中清单 → 还原（用原文当代替译文，只看保护是否可逆）。</summary>
    public static GuardPreview Preview(string text, GlossaryStore? glossary, string? gameId,
        bool useGlossary, bool protectCodes)
    {
        if (string.IsNullOrEmpty(text)) return new GuardPreview();
        // 预览不是真翻译，不能把术语的命中次数刷上去
        var (step1, codeMap) = protectCodes
            ? ControlCodeGuard.Protect(text)
            : (text, new Dictionary<string, string>());
        var (protectedText, termMap) = useGlossary && glossary is not null
            ? glossary.Protect(step1, gameId, countHits: false)
            : (step1, new Dictionary<string, string>());
        var (restored, _, _) = Restore(protectedText, termMap, codeMap, glossary, gameId, useGlossary, protectCodes);

        var terms = new List<string>();
        if (useGlossary && glossary is not null)
        {
            foreach (var e in glossary.ActiveFor(gameId))
            {
                foreach (var src in GlossaryStore.SourcesOf(e))
                {
                    if (text.Contains(src, e.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
                    {
                        terms.Add($"{src} → {e.Target}");
                        break;
                    }
                }
            }
        }
        var codes = codeMap.Values.ToList();
        return new GuardPreview
        {
            Protected = protectedText, Restored = restored, Terms = terms, Codes = codes
        };
    }
}
