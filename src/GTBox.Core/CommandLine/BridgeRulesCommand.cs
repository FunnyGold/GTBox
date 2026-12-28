using System.Text.Json;
using GTBox.Core.Injection;

namespace GTBox.Core.CommandLine;

/// <summary>G1 CLI：校验/列出 CommandBridge 规则文件（严格 JSON；文件≤64KiB、≤64条；不执行任何命令）。</summary>
public static class BridgeRulesCommand
{
    public static int Run(string[] args)
    {
        string? file = null;
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (args[i] == "--file" && i + 1 < args.Length) { file = args[++i]; continue; }
            if (args[i] == "--help" || args[i] == "-h")
            {
                Console.WriteLine("用法：bridge-rules --file <规则.json> [--json]");
                return 0;
            }
        }
        if (string.IsNullOrWhiteSpace(file))
        {
            Console.WriteLine("用法：bridge-rules --file <规则.json> [--json]");
            return 2;
        }
        var loaded = BridgeCommandRules.TryLoadFile(file, out var rules, out var error);
        if (json)
        {
            if (loaded && rules is not null)
            {
                var payload = new
                {
                    valid = true,
                    path = file,
                    count = rules.Rules.Count,
                    enabled = rules.EnabledNames.ToArray(),
                    commands = rules.Rules.Select(r => new
                    {
                        name = r.Name,
                        enabled = r.Enabled,
                        max_args_chars = r.MaxArgsChars,
                        description = r.Description,
                    }).ToArray(),
                };
                Console.WriteLine(JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            Console.WriteLine(JsonSerializer.Serialize(new { valid = false, path = file, error }, new JsonSerializerOptions { WriteIndented = true }));
            return 1;
        }
        if (!loaded || rules is null)
        {
            Console.WriteLine("规则文件无效：" + error);
            return 1;
        }
        Console.WriteLine("规则文件：" + file);
        Console.WriteLine($"  共 {rules.Rules.Count} 条命令，启用 {rules.EnabledNames.Count()} 条");
        foreach (var r in rules.Rules)
            Console.WriteLine($"  [{(r.Enabled ? "enabled" : "disabled")}] {r.Name} max_args={r.MaxArgsChars} desc={r.Description}");
        return 0;
    }
}
