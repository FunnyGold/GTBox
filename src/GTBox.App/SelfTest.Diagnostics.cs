using GTBox.Core.Diagnostics;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>本机引擎诊断：多模型同载、上下文过大、向量模型、非 LM Studio 端点。</summary>
    private static void TestEngineDiagnostics()
    {
        try
        {
            const string twoLoaded = """
            {"data":[
              {"id":"m-a","type":"llm","state":"loaded","quantization":"Q8_0","max_context_length":262144,"loaded_context_length":81920},
              {"id":"m-b","type":"llm","state":"loaded","quantization":"Q4_K_M","max_context_length":32768,"loaded_context_length":8192},
              {"id":"m-c","type":"llm","state":"not-loaded","quantization":"Q4_K_M","max_context_length":32768}
            ],"object":"list"}
            """;

            using (var srv = new MiniHttp(("GET /api/v0/models", System.Text.Encoding.UTF8.GetBytes(twoLoaded))))
            {
                var r = EngineDiagnostics.DiagnoseAsync($"http://127.0.0.1:{srv.Port}/v1", "m-b", 5)
                    .GetAwaiter().GetResult();
                Check("诊断：发现多个模型同时加载",
                    r.LoadedCount == 2 && r.Lines.Any(l => l.Level == DiagLevel.Warn && l.Text.Contains("同时加载了 2 个")),
                    r.Summary);
                Check("诊断：上下文过大会提醒",
                    r.Lines.Any(l => l.Level == DiagLevel.Warn && l.Text.Contains("81920")),
                    r.Lines.FirstOrDefault(l => l.Text.Contains("81920"))?.Text.Split('\n')[0] ?? "(无)");
                Check("诊断：配置的模型已加载就不报警",
                    !r.Lines.Any(l => l.Level == DiagLevel.Problem), r.Summary);
            }

            const string embeddings = """
            {"data":[
              {"id":"emb-1","type":"embeddings","state":"loaded","quantization":"Q4_K_M","max_context_length":2048},
              {"id":"m-ok","type":"llm","state":"loaded","quantization":"Q8_0","max_context_length":32768,"loaded_context_length":8192}
            ],"object":"list"}
            """;

            using (var srv = new MiniHttp(("GET /api/v0/models", System.Text.Encoding.UTF8.GetBytes(embeddings))))
            {
                var r = EngineDiagnostics.DiagnoseAsync($"http://127.0.0.1:{srv.Port}/v1", "emb-1", 5)
                    .GetAwaiter().GetResult();
                Check("诊断：选中向量模型要报错",
                    r.Lines.Any(l => l.Level == DiagLevel.Problem && l.Text.Contains("向量模型")),
                    r.Summary);
            }

            // 非 LM Studio：/api/v0 404，只有 /v1/models
            const string openAiOnly = """
            {"data":[{"id":"llama3:8b","object":"model"},{"id":"qwen2.5:7b","object":"model"}]}
            """;
            using (var srv = new MiniHttp(("GET /v1/models", System.Text.Encoding.UTF8.GetBytes(openAiOnly))))
            {
                var r = EngineDiagnostics.DiagnoseAsync($"http://127.0.0.1:{srv.Port}/v1", "llama3:8b", 5)
                    .GetAwaiter().GetResult();
                Check("诊断：非 LM Studio 端点能退化识别",
                    !r.IsLmStudio && r.Lines.Any(l => l.Level == DiagLevel.Ok && l.Text.Contains("引擎在线")) &&
                    r.Lines.Any(l => l.Level == DiagLevel.Note && l.Text.Contains("不是 LM Studio")),
                    r.Summary);

                var bad = EngineDiagnostics.DiagnoseAsync($"http://127.0.0.1:{srv.Port}/v1", "不存在的模型", 5)
                    .GetAwaiter().GetResult();
                Check("诊断：模型名不存在要报错",
                    bad.Lines.Any(l => l.Level == DiagLevel.Problem && l.Text.Contains("不在列表里")),
                    bad.Summary);
            }

            // 公共服务（MyMemory 之类）要明说"诊断意义有限"，而且不能把本地提示套到云端地址
            var pub = EngineDiagnostics.DiagnoseAsync("https://api.mymemory.translated.net", "", 2,
                default, "mymemory").GetAwaiter().GetResult();
            Check("诊断：公共服务会明说没有加载状态",
                pub.Lines.Any(l => l.Level == DiagLevel.Note && l.Text.Contains("公共服务")),
                pub.Lines.FirstOrDefault()?.Text.Split('\n')[0] ?? "(空)");
            Check("诊断：云端地址不用本地提示",
                pub.Lines.Any(l => l.Level == DiagLevel.Problem && l.Text.Contains("云端地址")) &&
                !pub.Lines.Any(l => l.Text.Contains("LM Studio / Ollama 是否开着")),
                pub.Summary);
            Check("诊断：本地地址判定",
                EngineDiagnostics.LooksLocal("http://127.0.0.1:1234/v1") &&
                EngineDiagnostics.LooksLocal("http://192.168.1.5:11434") &&
                !EngineDiagnostics.LooksLocal("https://api.deepseek.com/v1"),
                "127.0.0.1 / 192.168 算本地，api.deepseek.com 不算");

            // 引擎根本连不上
            var down = EngineDiagnostics.DiagnoseAsync("http://127.0.0.1:9/v1", "x", 2)
                .GetAwaiter().GetResult();
            Check("诊断：连不上要明确报错",
                down.Lines.Any(l => l.Level == DiagLevel.Problem && l.Text.Contains("连不上引擎")),
                down.Summary);
        }
        catch (Exception ex)
        {
            Check("诊断：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
