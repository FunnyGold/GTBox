using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

public enum RuntimeHostMode
{
    /// <summary>直接加载单文件（Twine）：file:// URL。</summary>
    WebFile,
    /// <summary>起本地静态服务后加载（MV/MZ）：http://127.0.0.1:port/。</summary>
    StaticHttp,
    /// <summary>Electron：由 GTBox 带调试端口启动，CDP 附加注入。</summary>
    CdPAttach,
    /// <summary>原生引擎：SetParent 把游戏窗口嵌进宿主；翻译仍用"启动前写回"。</summary>
    Embed,
    /// <summary>引擎不支持运行时宿主，只能走提取→翻译→回写。</summary>
    Unsupported
}

public sealed record RuntimeHostPlan(RuntimeHostMode Mode, string? Url, string? ServeRoot, string Reason)
{
    public bool Supported => Mode != RuntimeHostMode.Unsupported;
}

/// <summary>决定一个游戏能不能用运行时宿主、用哪种方式加载。</summary>
public static class RuntimeHostPlanner
{
    public static RuntimeHostPlan Plan(GameEntry game)
    {
        var engine = (game.EngineId ?? "").ToLowerInvariant();
        switch (engine)
        {
            case "twine":
            {
                var html = TwineAdapter.FindHtml(game);
                if (html is null)
                    return new(RuntimeHostMode.Unsupported, null, null, "这个 Twine 游戏里没找到 HTML 文件（可能需要先解包）");
                return new(RuntimeHostMode.WebFile, new Uri(html).AbsoluteUri, null, "Twine 单 HTML，直接加载");
            }
            case "mv":
            case "mz":
            {
                var root = FindWebRoot(game);
                if (root is null)
                    return new(RuntimeHostMode.Unsupported, null, null, "没找到 index.html（MV 一般在 www\\，MZ 在根目录）");
                return new(RuntimeHostMode.StaticHttp, null, root, "MV/MZ 用本地静态服务加载");
            }
            case "electron":
            {
                if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
                    return new(RuntimeHostMode.Unsupported, null, null, "找不到游戏 exe（Electron 需要可执行文件）");
                return new(RuntimeHostMode.CdPAttach, null, null,
                    "Electron：由 GTBox 启动后 CDP 附加注入（游戏窗口独立）");
            }
            case "renpy":
            case "kirikiri":
            case "tyrano":
            case "xp":
            case "vx":
            case "vxace":
            case "wolf":
            case "bishop":
            {
                if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
                    return new(RuntimeHostMode.Unsupported, null, null, "找不到游戏 exe，无法启动与嵌入");
                return new(RuntimeHostMode.Embed, null, null,
                    "原生引擎：窗口嵌进 GTBox（Ren'Py 走官方覆盖层，其它走启动前写回）");
            }
            case "unity":
            case "godot":
            {
                if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
                    return new(RuntimeHostMode.Unsupported, null, null, "找不到游戏 exe，无法启动与嵌入");
                return new(RuntimeHostMode.Embed, null, null,
                    engine == "unity"
                        ? "Unity：窗口嵌进 GTBox，翻译由 XUnity 在运行时生效（需先 xunity --install）"
                        : "Godot：窗口嵌进 GTBox，翻译走覆盖包（构建受限时退回写回）");
            }
            default:
            {
                // 关键认知：**"不能注入翻译" ≠ "不能嵌入运行"**。
                // 窗口嵌入是通用的（SetParent），只要有 exe 就能嵌进来跑，只是翻译要靠写回/覆盖层。
                if (!string.IsNullOrWhiteSpace(game.ExePath) && File.Exists(game.ExePath))
                    return new(RuntimeHostMode.Embed, null, null,
                        $"{game.EngineName}：窗口嵌入（兼容模式，翻译走写回）");
                return new(RuntimeHostMode.Unsupported, null, null,
                    $"{game.EngineName} 找不到可执行文件，无法启动；请用「提取 → 翻译 → 回写」");
            }
        }
    }

    /// <summary>MV 通常是 &lt;游戏&gt;\www\index.html，MZ 是 &lt;游戏&gt;\index.html。</summary>
    public static string? FindWebRoot(GameEntry game)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(game.RootDir))
        {
            candidates.Add(Path.Combine(game.RootDir, "www"));
            candidates.Add(game.RootDir);
        }
        if (!string.IsNullOrWhiteSpace(game.ExePath))
        {
            var dir = Path.GetDirectoryName(game.ExePath);
            if (!string.IsNullOrEmpty(dir))
            {
                candidates.Add(Path.Combine(dir, "www"));
                candidates.Add(dir);
            }
        }
        foreach (var c in candidates)
        {
            try
            {
                if (Directory.Exists(c) && File.Exists(Path.Combine(c, "index.html")))
                    return Path.GetFullPath(c);
            }
            catch { }
        }
        return null;
    }
}
