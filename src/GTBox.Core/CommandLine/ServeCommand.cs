using GTBox.Core.Server;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.CommandLine;

/// <summary>命令行跑本机翻译服务（给 XUnity 等工具当后端用）。</summary>
public static class ServeCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var argKey = args[i].TrimStart('-');
            o[argKey] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (args.Length == 0 || o.ContainsKey("help"))
        {
            Console.WriteLine("用法：serve [--port 8971] [--provider openai] [--from ja] [--to zh-CN] [--game 游戏目录]");
            Console.WriteLine("       [--base-url http://127.0.0.1:1234/v1] [--model 模型] [--api-key 密钥]");
            Console.WriteLine();
            Console.WriteLine("端点：GET /health · GET /translate?text=… · POST /v1/chat/completions · GET /v1/models");
            Console.WriteLine("XUnity.AutoTranslator 用 CustomTranslate，Url 填 http://127.0.0.1:8971/translate?text={0}");
            return 0;
        }

        var settings = SettingsStore.Load();
        if (o.TryGetValue("provider", out var provider)) settings.ProviderId = provider;
        if (o.TryGetValue("from", out var from)) settings.SourceLang = from;
        if (o.TryGetValue("to", out var to)) settings.TargetLang = to;
        if (o.TryGetValue("base-url", out var bu)) settings.GetProvider(settings.ProviderId).BaseUrl = bu;
        if (o.TryGetValue("model", out var model)) settings.GetProvider(settings.ProviderId).Model = model;
        if (o.TryGetValue("api-key", out var key)) settings.GetProvider(settings.ProviderId).ApiKey = key;
        if (o.TryGetValue("max-tokens", out var mt) && int.TryParse(mt, out var mtv))
            settings.GetProvider(settings.ProviderId).MaxTokens = mtv;
        if (o.TryGetValue("timeout", out var to2) && int.TryParse(to2, out var tov)) settings.TimeoutSeconds = tov;
        if (o.ContainsKey("no-cache")) settings.CacheEnabled = false;

        var port = o.TryGetValue("port", out var p) && int.TryParse(p, out var pv) ? pv : 8971;

        var glossary = new GlossaryStore();
        glossary.Load();
        var cache = new TranslationCache();
        cache.Load();

        using var server = new LocalTranslationServer(port, settings, glossary, cache);
        // --game：让该游戏的专属术语生效
        if (o.TryGetValue("game", out var gamePath) && Directory.Exists(gamePath))
        {
            server.GameId = GTBox.Core.Storage.LibraryStore.ComputeId(gamePath);
            Console.WriteLine("本游戏术语：" + Path.GetFileName(gamePath.TrimEnd('\\', '/')) + "（" + server.GameId + "）");
        }
        var (ok, message) = server.Start();
        Console.WriteLine(message);
        if (!ok) return 1;

        Console.WriteLine($"引擎：{TranslationProviders.NameOf(settings.ProviderId)}  {settings.SourceLang} → {settings.TargetLang}");
        Console.WriteLine("按 Ctrl+C 停止。");
        var quit = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; quit.Set(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => quit.Set();
        quit.Wait();
        server.Stop();
        Console.WriteLine("已停止。");
        return 0;
    }
}
