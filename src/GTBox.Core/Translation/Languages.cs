namespace GTBox.Core.Translation;

public sealed record LangOption(string Code, string Name)
{
    public override string ToString() => Name;
}

public static class Languages
{
    public static readonly LangOption Auto = new("auto", "自动识别");
    public static readonly LangOption[] All =
    {
        new("ja", "日语"),
        new("en", "英语"),
        new("zh-CN", "简体中文"),
        new("zh-TW", "繁体中文"),
        new("ko", "韩语"),
        new("ru", "俄语"),
        new("fr", "法语"),
        new("de", "德语"),
        new("es", "西班牙语"),
        new("pt", "葡萄牙语"),
        new("it", "意大利语"),
        new("vi", "越南语"),
        new("th", "泰语"),
        new("id", "印尼语"),
        new("tr", "土耳其语"),
        new("ar", "阿拉伯语"),
        new("uk", "乌克兰语"),
        new("pl", "波兰语"),
    };

    public static string NameOf(string? code) => All.FirstOrDefault(x => x.Code == code)?.Name ?? code ?? "";

    public static List<LangOption> SourceOptions() => new[] { Auto }.Concat(All).ToList();
    public static List<LangOption> TargetOptions() => All.ToList();

    /// <summary>把统一语言码转成各服务需要的写法。</summary>
    public static string ForDeepL(string code) => code switch
    {
        "zh-CN" => "ZH",
        "zh-TW" => "ZH",
        "en" => "EN",
        "ja" => "JA",
        "ko" => "KO",
        "ru" => "RU",
        "fr" => "FR",
        "de" => "DE",
        "es" => "ES",
        "pt" => "PT-BR",
        "it" => "IT",
        _ => code.ToUpperInvariant()
    };

    public static string ForMyMemory(string code) => code;

    public static string NativeName(string code) => code switch
    {
        "ja" => "日语",
        "en" => "英语",
        "zh-CN" => "简体中文",
        "zh-TW" => "繁体中文",
        "ko" => "韩语",
        "ru" => "俄语",
        "fr" => "法语",
        "de" => "德语",
        "es" => "西班牙语",
        "pt" => "葡萄牙语",
        "it" => "意大利语",
        _ => code
    };
}
