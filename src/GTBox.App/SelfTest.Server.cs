using System.Net;
using System.Net.Http;
using System.Text;
using GTBox.Core;
using GTBox.Core.Server;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestLocalServer()
    {
        LocalTranslationServer? server = null;
        try
        {
            var port = FreePort();
            var settings = new AppSettings
            {
                ProviderId = TranslationProviders.Echo,
                SourceLang = "ja",
                TargetLang = "zh-CN",
                TimeoutSeconds = 10,
                CacheEnabled = false,
                UseGlossary = false
            };
            var glossary = new GlossaryStore();
            glossary.Load();
            var cache = new TranslationCache();

            server = new LocalTranslationServer(port, settings, glossary, cache);
            var (ok, msg) = server.Start();
            Check("本机翻译服务：启动", ok, msg);
            if (!ok) return;

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var baseUrl = $"http://127.0.0.1:{port}";

            var health = http.GetStringAsync(baseUrl + "/health").GetAwaiter().GetResult();
            Check("本机翻译服务：/health", health.Contains("\"status\":\"ok\"") &&
                  health.Contains("echo"), health.Length + " 字节");

            var plain = http.GetStringAsync(baseUrl + "/translate?text=" + WebUtility.UrlEncode("こんにちは"))
                .GetAwaiter().GetResult();
            Check("本机翻译服务：GET /translate 返回纯文本", plain.Contains("こんにちは", StringComparison.Ordinal) && plain.Length > 5,
                plain);

            var chatBody = "{\"model\":\"gtbox\",\"messages\":[{\"role\":\"user\",\"content\":\"おはよう\"}]}";
            var chatResp = http.PostAsync(baseUrl + "/v1/chat/completions",
                new StringContent(chatBody, Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
            var chatText = chatResp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            Check("本机翻译服务：/v1/chat/completions", chatResp.IsSuccessStatusCode &&
                  chatText.Contains("\"choices\"") && chatText.Contains("おはよう"),
                ((int)chatResp.StatusCode) + " · " + (chatText.Length > 90 ? chatText[..90] + "…" : chatText));

            var models = http.GetStringAsync(baseUrl + "/v1/models").GetAwaiter().GetResult();
            Check("本机翻译服务：/v1/models", models.Contains("gtbox-echo"), models.Length + " 字节");

            var bad = http.GetAsync(baseUrl + "/translate").GetAwaiter().GetResult();
            Check("本机翻译服务：缺参数返回 400", (int)bad.StatusCode == 400, ((int)bad.StatusCode).ToString());

            var notFound = http.GetAsync(baseUrl + "/nope").GetAwaiter().GetResult();
            Check("本机翻译服务：未知路径 404", (int)notFound.StatusCode == 404, ((int)notFound.StatusCode).ToString());

            Check("本机翻译服务：计数", server.RequestCount >= 5, "请求数 " + server.RequestCount);
        }
        catch (Exception ex)
        {
            Check("本机翻译服务：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            server?.Stop();
            Check("本机翻译服务：停止", server is null || !server.Running);
            server?.Dispose();
        }
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
