using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

public sealed class GlossarySuggestion
{
    public string Term { get; init; } = "";
    public int Count { get; init; }
    /// <summary>人名 / 地名 / 专有名词</summary>
    public string Kind { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Example { get; init; } = "";
    public bool StillInTranslation { get; init; }
}

/// <summary>
/// 从原文里挖专有名词候选，并尽量分类：
/// 人名（后面常跟 さん/様/君…）、地名（后面常跟 城/村/森…）、其余算专有名词。
/// 译文里还留着这个词（说明机翻没翻）会加权。
/// </summary>
public static class GlossarySuggester
{
    private static readonly Regex Katakana = new(@"[\u30A1-\u30FA\u30FC]{2,12}", RegexOptions.Compiled);
    private static readonly Regex Kanji = new(@"[\u4E00-\u9FFF]{2,5}", RegexOptions.Compiled);
    private static readonly Regex Latin = new(@"\b[A-Z][A-Za-z]{2,15}\b", RegexOptions.Compiled);

    // 人名后缀（越靠前越可信）
    private static readonly string[] PersonSuffix =
    {
        "さん", "さま", "様", "ちゃん", "君", "くん", "殿", "先生", "先輩", "女史", "氏", "卿",
        "王女", "王子", "女王", "王", "姫", "騎士", "大将", "伯爵", "侯爵", "公爵", "神官", "司祭"
    };

    // 地名后缀
    private static readonly string[] PlaceSuffix =
    {
        "王国", "帝国", "共和国", "公国", "大陸", "地方", "平原", "高原", "砂漠", "荒野", "雪原", "火山",
        "渓谷", "峡谷", "森林", "森", "山脈", "山", "岳", "川", "湖", "海", "湾", "港", "島", "岬",
        "村", "町", "街", "都", "城", "砦", "塔", "宮殿", "宮", "神殿", "教会", "寺院", "遺跡", "洞窟",
        "迷宮", "地下道", "坑道", "鉱山", "農場", "牧場", "邸", "館", "屋敷", "宿屋", "酒場", "店",
        "学園", "学院", "学校", "病院", "駅", "広場", "市場", "墓地", "祭壇", "門"
    };

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "これ", "それ", "あれ", "ここ", "そこ", "どこ", "わたし", "ぼく", "あなた", "きみ", "彼女", "彼",
        "みんな", "そして", "だけど", "でも", "しかし", "だから", "本当", "大丈夫", "ありがとう", "ごめん",
        "ところ", "ような", "ように", "ため", "もの", "こと", "です", "ます", "はい", "いいえ", "じゃあ",
        "今日", "明日", "昨日", "時間", "世界", "人間", "仲間", "自分", "相手", "場合", "意味", "方法",
        "状態", "攻撃", "防御", "回復", "魔法", "武器", "防具", "道具", "装備", "能力", "効果", "選択",
        "決定", "戻る", "終了", "開始", "名前", "説明", "以上", "以下", "全部", "一番", "本当に",
        "そう", "どう", "なぜ", "なに", "何", "誰", "今", "後", "前", "中", "外", "上", "下",
        "こちら", "そちら", "あちら", "みたい", "ください", "します", "した", "して", "ある", "いる",
        "なる", "できる", "だろう", "でしょう", "ね", "よ", "か", "わ", "の", "は", "が", "を", "に"
    };

    /// <param name="preScan">提取后预扫描：片假名专名出现 1 次也列（不用先翻译）。</param>
    public static List<GlossarySuggestion> Suggest(IEnumerable<Segment> segments, int max = 40, bool preScan = false,
        ISet<string>? exclude = null, int minCount = 1)
    {
        var stats = new Dictionary<string, Stat>(StringComparer.Ordinal);

        void Visit(string term, string kind, Segment seg, int afterIndex, string text)
        {
            if (term.Length < 2 || StopWords.Contains(term)) return;
            var residue = !string.IsNullOrWhiteSpace(seg.Translated) &&
                          seg.Translated.Contains(term, StringComparison.Ordinal);

            var s = stats.TryGetValue(term, out var cur) ? cur : new Stat { Kind = kind };
            s.Count++;
            s.Example = string.IsNullOrEmpty(s.Example) ? seg.Original : s.Example;
            s.Residue |= residue;

            // 看候选词后面紧跟什么，用来判断是人名还是地名
            var rest = text[Math.Min(afterIndex, text.Length)..];
            foreach (var suf in PersonSuffix)
                if (rest.StartsWith(suf, StringComparison.Ordinal)) { s.PersonSuffix++; break; }
            foreach (var suf in PlaceSuffix)
                if (rest.StartsWith(suf, StringComparison.Ordinal)) { s.PlaceSuffix++; break; }
            if (rest.Length > 0 && "はがをにの、！？".Contains(rest[0])) s.SubjectLike++;

            stats[term] = s;
        }

        foreach (var seg in segments)
        {
            if (string.IsNullOrWhiteSpace(seg.Original)) continue;
            var text = seg.Original;
            foreach (Match m in Katakana.Matches(text)) Visit(m.Value, "片假名", seg, m.Index + m.Length, text);
            foreach (Match m in Kanji.Matches(text)) Visit(m.Value, "汉字", seg, m.Index + m.Length, text);
            foreach (Match m in Latin.Matches(text)) Visit(m.Value, "拉丁词", seg, m.Index + m.Length, text);
        }

        var candidates = stats
            .Where(kv => exclude is null || !exclude.Contains(kv.Key))
            .Where(kv => kv.Value.Count >= 2 ||
                         (kv.Value.Residue && kv.Value.Count >= 1) ||
                         (preScan && kv.Key.Length >= 3 && kv.Value.Kind == "片假名"))
            .Select(kv => new GlossarySuggestion
            {
                Term = kv.Key,
                Count = kv.Value.Count,
                Kind = Classify(kv.Key, kv.Value),
                Example = kv.Value.Example.Length > 40 ? kv.Value.Example[..40] + "…" : kv.Value.Example,
                StillInTranslation = kv.Value.Residue,
                Reason = Classify(kv.Key, kv.Value) + " · 出现 " + kv.Value.Count + " 次" +
                         (kv.Value.Residue ? " · 译文中仍保留" : "") +
                         (kv.Value.PersonSuffix > 0 ? $" · {kv.Value.PersonSuffix} 次跟敬称" : "") +
                         (kv.Value.PlaceSuffix > 0 ? $" · {kv.Value.PlaceSuffix} 次跟地名后缀" : "")
            })
            .OrderByDescending(s => s.Count * Math.Min(s.Term.Length, 6) + (s.StillInTranslation ? 5 : 0))
            .ThenByDescending(s => s.Term.Length)
            .ToList();

        // 去掉被更长候选包含、且出现次数差不多的短词（避免「魔王」和「魔王城」同时出现）
        var result = new List<GlossarySuggestion>();
        // 最少出现次数：默认 1；界面在已有译文时传 2，减少噪音
        var threshold = Math.Max(1, minCount);
        foreach (var c in candidates.Where(c => c.Count >= threshold))
        {
            if (result.Any(r => r.Term.Contains(c.Term, StringComparison.Ordinal) && r.Count >= c.Count)) continue;
            result.Add(c);
            if (result.Count >= max) break;
        }
        return result;
    }

    /// <summary>判定类别：地名看词尾后缀，人名看敬称/助词，其余算专有名词。</summary>
    private static string Classify(string term, Stat s)
    {
        // 地名：词本身以「城/村/森/王国…」结尾（魔王城、王都、エルフの森）
        if (PlaceSuffix.Any(suf => term.EndsWith(suf, StringComparison.Ordinal) && term.Length > suf.Length))
            return "地名";
        // 人名：后面常跟敬称，或者出现次数多、常做主语（は/が/を/に/、）
        if (s.PersonSuffix > 0) return "人名";
        // 片假名 + 短词 + 反复做主语 → 多半是人名（「エリクサー」这种长词算专有名词）
        if (s.Kind == "片假名" && term.Length <= 4 && s.Count >= 2 && s.SubjectLike > 0) return "人名";
        if (s.PlaceSuffix > 0) return "地名";
        return "专有名词";
    }

    private sealed class Stat
    {
        public int Count;
        public string Kind = "";
        public string Example = "";
        public bool Residue;
        public int PersonSuffix;
        public int PlaceSuffix;
        public int SubjectLike;
    }
}
