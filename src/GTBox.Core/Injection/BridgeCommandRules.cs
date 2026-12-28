using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Injection;

public sealed record BridgeCommandRule
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("enabled")] public bool Enabled { get; init; } = true;
    [JsonPropertyName("max_args_chars")] public int MaxArgsChars { get; init; } = BridgeTextAbi.MaxCommandArgsChars;
    [JsonPropertyName("description")] public string Description { get; init; } = "";
}

public sealed record BridgeCommandRulesFile
{
    [JsonPropertyName("commands")] public BridgeCommandRule[] Commands { get; init; } = Array.Empty<BridgeCommandRule>();
}

/// <summary>
/// G1 CommandBridge 规则文件（严格 JSON：{"commands":[{"name","enabled","max_args_chars","description"}]}）。
/// 最多 64 条；名称须符合 BridgeTextProtocol 命令名规则；duplicate/未知字段/超限拒绝；仅 enabled 的命令可执行。
/// </summary>
public sealed class BridgeCommandRules
{
    public const int MaxCommands = 64;
    private const int MaxRulesJsonChars = 64 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly Dictionary<string, BridgeCommandRule> _rules;

    public IReadOnlyList<BridgeCommandRule> Rules { get; }
    public static BridgeCommandRules Empty { get; } = new(Array.Empty<BridgeCommandRule>());
    public IEnumerable<string> EnabledNames => _rules.Values.Where(r => r.Enabled).Select(r => r.Name);

    private BridgeCommandRules(IEnumerable<BridgeCommandRule> rules)
    {
        var list = rules.ToList();
        if (list.Count > MaxCommands) throw new ArgumentException("命令规则数超过协议上限。", nameof(rules));
        _rules = new Dictionary<string, BridgeCommandRule>(StringComparer.Ordinal);
        foreach (var r in list)
        {
            Validate(r);
            if (!_rules.TryAdd(r.Name, r)) throw new ArgumentException("命令规则名重复：" + r.Name, nameof(rules));
        }
        Rules = list.AsReadOnly();
    }

    public static BridgeCommandRules Create(IEnumerable<BridgeCommandRule>? rules) =>
        new(rules ?? Array.Empty<BridgeCommandRule>());

    public bool TryGetEnabled(string? name, out BridgeCommandRule rule)
    {
        rule = null!;
        if (string.IsNullOrEmpty(name) || !_rules.TryGetValue(name, out var found) || !found.Enabled) return false;
        rule = found;
        return true;
    }

    public static bool TryParse(string? json, out BridgeCommandRules? rules, out string error)
    {
        rules = null;
        error = "";
        if (string.IsNullOrWhiteSpace(json)) { error = "empty"; return false; }
        if (json.Length > MaxRulesJsonChars) { error = "too_large"; return false; }
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) { error = "root_not_object"; return false; }
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!names.Add(prop.Name)) { error = "duplicate_key"; return false; }
                if (prop.Name != "commands") { error = "unknown_field"; return false; }
            }
            var file = JsonSerializer.Deserialize<BridgeCommandRulesFile>(json, JsonOptions);
            if (file is null) { error = "invalid"; return false; }
            rules = new BridgeCommandRules(file.Commands ?? Array.Empty<BridgeCommandRule>());
            return true;
        }
        catch (JsonException) { error = "invalid_json"; return false; }
        catch (ArgumentException ex) { error = ex.Message; return false; }
        catch (NotSupportedException) { error = "invalid"; return false; }
    }

    public static string ToJson(BridgeCommandRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return JsonSerializer.Serialize(new BridgeCommandRulesFile { Commands = rules.Rules.ToArray() }, JsonOptions);
    }

    private static void Validate(BridgeCommandRule? rule)
    {
        if (rule is null) throw new ArgumentException("命令规则为空。");
        if (!BridgeTextProtocol.IsValidCommandName(rule.Name)) throw new ArgumentException("命令名不合法：" + rule.Name);
        if (rule.MaxArgsChars < 0 || rule.MaxArgsChars > BridgeTextAbi.MaxCommandArgsChars)
            throw new ArgumentException("max_args_chars 超出范围：" + rule.Name);
        if (rule.Description.Length > 200 || rule.Description.Contains('\0'))
            throw new ArgumentException("description 非法或超长：" + rule.Name);
    }
}
