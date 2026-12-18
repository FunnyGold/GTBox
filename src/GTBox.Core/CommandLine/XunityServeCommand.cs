using System.IO;
using System.Net;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// XUnity.AutoTranslator 的后端服务：让 Unity 游戏在**运行时**显示 GTBox 的译文。
///
/// 为什么需要它：Unity（Mono/IL2CPP）不能像 MV/Godot 那样改包或注入字典——文本在托管代码里，
/// 改长度会破坏序列化。社区标准方案是 BepInEx + XUnity.AutoTranslator 在运行时替换文本，
/// 而 XUnity 支持「Custom」翻译端点：<c>GET /?from=en&amp;to=zh&amp;text=&lt;urlencoded&gt;</c>，
/// 响应体直接就是译文（实测 XUnity.AutoTranslator 5.6.1）。
///
/// 所以 GTBox 只负责「翻译」这一半：本机起一个端点，用项目里已翻译的片段应答。
/// BepInEx / XUnity 的 dll 由用户自行安装，GTBox 不打包不分发。
/// </summary>
public static class XunityServeCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (!o.TryGetValue("game", out var gamePath) || string.IsNullOrWhiteSpace(gamePath))
        {
            Console.WriteLine("用法：xunity-serve --game <游戏> [--port 8731] [--miss-status 200|503] [--once]");
            Console.WriteLine();
            Console.WriteLine("给 XUnity.AutoTranslator 当翻译后端（Unity 唯一不改包的中文化方式）：");
            Console.WriteLine("  1) 游戏里装 BepInEx + XUnity.AutoTranslator（dll 自备，GTBox 不分发）");
            Console.WriteLine("  2) BepInEx\\config\\AutoTranslatorConfig.ini 里设：");
            Console.WriteLine("       [Service]  Endpoint=Custom");
            Console.WriteLine("       [General]  Language=zh");
            Console.WriteLine("       [Custom]   Url=http://127.0.0.1:8731/");
            Console.WriteLine("  3) 先 extract + translate，再跑本命令，然后进游戏");
            return 1;
        }

        // 解析游戏 → 项目
        var probe = gamePath;
        if (Directory.Exists(probe))
        {
            var exes = EngineDetector.FindCandidateExes(probe);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + probe); return 1; }
            probe = exes[0];
        }
        if (!File.Exists(probe)) { Console.WriteLine("找不到文件：" + probe); return 1; }

        var det = EngineDetector.Detect(probe);
        var gameId = LibraryStore.ComputeId(det.ExePath);
        var project = ProjectStore.Load(gameId);
        if (project is null || project.Segments.Count == 0)
        {
            Console.WriteLine("还没有项目：先跑 extract + translate。");
            return 1;
        }

        var port = int.TryParse(o.GetValueOrDefault("port", "8731"), out var pt) && pt > 0 && pt < 65536 ? pt : 8731;
        // 未命中怎么回：默认 200 + 原文（界面不会空白，但 XUnity 会把"原文=原文"缓存下来，
        // 以后补译了也不会再生效）。要避免这个坑就 --miss-status 503：XUnity 会当成失败，
        // 不缓存、下次再问，补译后重启游戏就生效。
        var missStatus = int.TryParse(o.GetValueOrDefault("miss-status", "200"), out var ms) && ms >= 200 && ms <= 599 ? ms : 200;

        // 精确匹配表（原文 → 译文）；XUnity 传来的 text 已 URL 解码
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var seg in project.Segments)
        {
            if (string.IsNullOrWhiteSpace(seg.Translated)) continue;
            var k = (seg.Original ?? "").Trim();
            if (k.Length == 0) continue;
            map.TryAdd(k, seg.Translated);
        }

        Console.WriteLine($"项目：{project.GameTitle}（{project.Segments.Count} 条，可用译文 {map.Count} 条）");
        Console.WriteLine($"引擎：{det.EngineName}（{gameId[..8]}）");

        // 复用 GUI 同一个后端实现（TcpListener，零系统依赖）
        using var server = new GTBox.Core.Runtime.XUnityBackendServer { MissStatus = missStatus };
        server.Load(project);
        if (!server.Start(port))
        {
            Console.WriteLine($"端口 {port} 起不来，换一个：--port {port + 1}");
            return 1;
        }

        Console.WriteLine();
        Console.WriteLine("XUnity 后端已启动：" + server.Url);
        Console.WriteLine("  AutoTranslatorConfig.ini 里设：[Service] Endpoint=GoogleTranslateCompat  [Google] ServiceUrl=" + server.Url);
        Console.WriteLine(missStatus == 200
            ? "  命中返回译文；未命中返回原文（XUnity 会把「原文=原文」缓存，补译后建议 --miss-status 503）"
            : $"  命中返回译文；未命中回 HTTP {missStatus}（XUnity 不缓存，补译后重启即生效）");
        Console.WriteLine("  Ctrl+C 结束。");
        Console.WriteLine();

        var once = o.ContainsKey("once");
        var lastHits = 0L;
        var lastMisses = 0L;
        while (true)
        {
            Thread.Sleep(500);
            if (server.Hits != lastHits || server.Misses != lastMisses)
            {
                var hit = server.LastHit;
                if (server.Hits != lastHits && hit is { } h)
                    Console.WriteLine($"  命中 {Shorten(h.source, 44)}  →  {Shorten(h.translated, 28)}   [{server.Hits}/{server.Misses}]");
                else if (server.Misses != lastMisses)
                    Console.WriteLine($"  未命中累计 {server.Misses}");
                lastHits = server.Hits;
                lastMisses = server.Misses;
            }
            if (once) break;
        }
        server.Dispose();
        Console.WriteLine($"结束：命中 {lastHits} 次，未命中 {lastMisses} 次。");
        return 0;
    }

    private static string Shorten(string s, int max)
    {
        s = s.Replace("\r", " ").Replace("\n", " ");
        return s.Length <= max ? s : s[..max] + "…";
    }
}
