using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.Runtime;

/// <summary>
/// 「运行时宿主」给 Unity / Godot 用时的翻译准备。
///
/// 这两个引擎在 GTBox 里原本只能"启动前写回"，但 Unity 改长度会破坏序列化（写不得），
/// Godot 用覆盖包更好（不动原文件）。所以内嵌运行前先按引擎准备：
///
/// <list type="bullet">
/// <item><b>Unity</b>：确认装了 BepInEx + XUnity → 把译文导出到游戏内
///       <c>BepInEx\Translation\&lt;Language&gt;\Text\GTBox.txt</c> → 起一个本地后端（未翻的串还能现查）</item>
/// <item><b>Godot</b>：支持 <c>--main-pack</c> 的构建 → 生成覆盖包，启动时带上；不支持就退回写回</item>
/// </list>
/// </summary>
public static class RuntimeTranslationPrep
{
    public sealed class Result : IDisposable
    {
        /// <summary>启动游戏时附加的命令行参数（Godot 覆盖包用）。</summary>
        public string ExtraArgs { get; init; } = "";
        /// <summary>给界面看的准备说明。</summary>
        public string Summary { get; init; } = "";
        /// <summary>是否需要先写回游戏文件（传统路径）。</summary>
        public bool NeedsFileWriteback { get; init; }
        /// <summary>Unity 后端（有的话，关闭宿主时要 Dispose）。</summary>
        public XUnityBackendServer? Server { get; init; }

        public void Dispose() => Server?.Dispose();
    }

    public static Result Prepare(GameEntry game, TranslationProject? project)
    {
        var engine = (game.EngineId ?? "").ToLowerInvariant();
        return engine switch
        {
            "unity" => PrepareUnity(game, project),
            "godot" => PrepareGodot(game, project),
            _ => new Result { NeedsFileWriteback = true, Summary = "传统引擎：翻译靠启动前写回" }
        };
    }

    private static Result PrepareUnity(GameEntry game, TranslationProject? project)
    {
        if (project is null || project.Segments.All(s => string.IsNullOrWhiteSpace(s.Translated)))
            return new Result { Summary = "Unity：还没有译文（先提取 + 翻译），本次只启动不翻译" };

        var root = game.RootDir;
        var hasBep = Directory.Exists(Path.Combine(root, "BepInEx"));
        var hasXUnity = hasBep && Directory.Exists(Path.Combine(root, "BepInEx", "plugins")) &&
                        Directory.EnumerateFiles(Path.Combine(root, "BepInEx", "plugins"), "*XUnity*",
                            SearchOption.AllDirectories).Any();
        if (!hasXUnity)
        {
            return new Result
            {
                Summary = "Unity：没装 BepInEx/XUnity，本次只启动不翻译。装好后再来：xunity --install --game \"" +
                          root + "\""
            };
        }

        // 目录名必须跟 AutoTranslatorConfig 的 Language 对齐，否则 XUnity 读不到
        var lang = ReadLanguage(root) ?? (string.IsNullOrWhiteSpace(project.TargetLang) ? "zh" : project.TargetLang!);
        var trRoot = Path.Combine(root, "BepInEx", "Translation", lang);
        var (count, path) = UnityXUnity.Export(project, trRoot);

        var server = new XUnityBackendServer { MissStatus = 503 };
        server.Load(project);
        var started = server.Start(0);

        var summary = $"Unity：已导出 {count} 条到 {Path.GetFileName(path)}（{lang}）";
        summary += started
            ? $"；后端已起 {server.Url}（没翻的串会现查，不缓存）"
            : "；后端端口没起来（只用文件里的译文）";
        return new Result { Summary = summary, Server = started ? server : null };
    }

    private static Result PrepareGodot(GameEntry game, TranslationProject? project)
    {
        if (project is null || project.Segments.All(s => string.IsNullOrWhiteSpace(s.Translated)))
            return new Result { NeedsFileWriteback = true, Summary = "Godot：还没有译文，退回写回路径" };

        if (!GodotOverlay.SupportsPathOverrides(game))
            return new Result
            {
                NeedsFileWriteback = true,
                Summary = "Godot：这个构建禁用了路径覆盖，覆盖包用不了，退回写回路径"
            };

        var gate = GodotOverlay.CheckBuildable(game, project);
        if (!gate.ok)
            return new Result { NeedsFileWriteback = true, Summary = "Godot：" + gate.reason };

        var (ok, msg) = GodotOverlay.Build(game, project);
        if (!ok) return new Result { NeedsFileWriteback = true, Summary = "Godot 覆盖包失败：" + msg };

        var overlay = GodotOverlay.OverlayPath(game);
        if (overlay is null || !File.Exists(overlay))
            return new Result { NeedsFileWriteback = true, Summary = "Godot：覆盖包没生成出来，退回写回路径" };

        return new Result
        {
            ExtraArgs = $"--main-pack \"{overlay}\"",
            Summary = "Godot：已生成覆盖包（原文件不动），启动时带 --main-pack"
        };
    }

    private static string? ReadLanguage(string gameRoot)
    {
        try
        {
            var cfg = Path.Combine(gameRoot, "BepInEx", "config", "AutoTranslatorConfig.ini");
            if (!File.Exists(cfg)) return null;
            var section = "";
            foreach (var line in File.ReadAllLines(cfg))
            {
                var t = line.Trim();
                if (t.StartsWith('[') && t.EndsWith(']')) { section = t[1..^1].Trim(); continue; }
                if (section.Equals("General", StringComparison.OrdinalIgnoreCase) && t.StartsWith("Language="))
                {
                    var v = t["Language=".Length..].Trim();
                    return string.IsNullOrWhiteSpace(v) ? null : v;
                }
            }
        }
        catch { }
        return null;
    }
}
