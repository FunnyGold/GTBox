// 仅监听 127.0.0.1 的确定性假 OpenAI-compatible 服务；只用于「重新翻译」隔离 UI 验收。
// 每条返回译文带请求序号前缀「【新译#seq】」，因此每轮重译的译文都会与旧译以及上一轮不同，便于核对替换是否真的发生。
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class Program
{
    private static readonly object Gate = new();
    private static StreamWriter _log = null!;
    private static string _readyFile = "";
    private static int _seq;
    private static int _active;

    private static async Task<int> Main(string[] args)
    {
        int port = 0, delayMs = 120;
        string logFile = "";
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--port") int.TryParse(args[i + 1], out port);
            else if (args[i] == "--delay") int.TryParse(args[i + 1], out delayMs);
            else if (args[i] == "--log") logFile = args[i + 1];
            else if (args[i] == "--ready") _readyFile = args[i + 1];
        }
        if (port <= 0 || string.IsNullOrWhiteSpace(logFile))
        {
            Console.Error.WriteLine("usage: FakeRetranslateProvider --port N --delay MS --log PATH [--ready PATH]");
            return 2;
        }
        _log = new StreamWriter(new FileStream(logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false)) { AutoFlush = true };
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        if (!string.IsNullOrWhiteSpace(_readyFile)) File.WriteAllText(_readyFile, port.ToString());
        Event("ready", new JsonObject { ["port"] = port, ["delayMs"] = delayMs });
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); try { listener.Stop(); } catch { } };
        while (!cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); } catch { break; }
            _ = Task.Run(() => Handle(ctx, delayMs));
        }
        try { listener.Close(); } catch { }
        Event("stopped", new JsonObject());
        try { _log.Flush(); _log.Dispose(); } catch { }
        return 0;
    }

    private static void Event(string type, JsonObject fields)
    {
        lock (Gate)
        {
            fields["type"] = type;
            fields["at"] = DateTimeOffset.UtcNow.ToString("o");
            fields["monoMs"] = Environment.TickCount64;
            _log.WriteLine(fields.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
    }

    private static async Task Handle(HttpListenerContext ctx, int delayMs)
    {
        var req = ctx.Request;
        var resp = ctx.Response;
        var seq = Interlocked.Increment(ref _seq);
        var active = Interlocked.Increment(ref _active);
        try
        {
            string body;
            using (var sr = new StreamReader(req.InputStream, Encoding.UTF8)) body = await sr.ReadToEndAsync();
            var texts = new List<string>();
            var langLine = "";
            try
            {
                var root = JsonNode.Parse(body);
                var messages = root?["messages"] as JsonArray;
                var userText = messages?.LastOrDefault()?["content"]?.GetValue<string>() ?? "";
                foreach (var line in userText.Split('\n'))
                {
                    var trimmed = line.Trim();
                    if (trimmed.StartsWith("源语言：", StringComparison.Ordinal)) { langLine = trimmed; break; }
                }
                const string marker = "待翻译文本（JSON 数组）：\n";
                var i = userText.IndexOf(marker, StringComparison.Ordinal);
                if (i >= 0)
                {
                    var start = i + marker.Length;
                    var end = userText.LastIndexOf(']');
                    if (end >= start)
                    {
                        var arr = JsonNode.Parse(userText[start..(end + 1)]) as JsonArray;
                        if (arr is not null) foreach (var n in arr) texts.Add(n?.GetValue<string>() ?? "");
                    }
                }
            }
            catch { }
            var arrival = DateTimeOffset.UtcNow;
            Event("request", new JsonObject
            {
                ["seq"] = seq, ["path"] = req.Url?.AbsolutePath ?? "", ["method"] = req.HttpMethod,
                ["active"] = active, ["texts"] = new JsonArray(texts.Select(t => (JsonNode?)JsonValue.Create(t)).ToArray()),
                ["langLine"] = langLine
            });
            await Task.Delay(delayMs);
            var translated = texts.Select(t => $"【新译#{seq}】" + t).ToList();
            var content = JsonSerializer.Serialize(translated, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            int prompt = 100 + texts.Count * 10, completion = 50 + texts.Count * 5;
            var payload = new JsonObject
            {
                ["id"] = "fake-" + seq, ["object"] = "chat.completion", ["model"] = "fake-retranslate-model",
                ["choices"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["index"] = 0,
                        ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content },
                        ["finish_reason"] = "stop"
                    }
                },
                ["usage"] = new JsonObject
                {
                    ["prompt_tokens"] = prompt, ["completion_tokens"] = completion, ["total_tokens"] = prompt + completion
                }
            };
            var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            resp.StatusCode = 200;
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes);
            resp.Close();
            Event("response", new JsonObject
            {
                ["seq"] = seq, ["count"] = texts.Count, ["completedAt"] = DateTimeOffset.UtcNow.ToString("o"),
                ["elapsedMs"] = (int)(DateTimeOffset.UtcNow - arrival).TotalMilliseconds,
                ["promptTokens"] = prompt, ["completionTokens"] = completion, ["totalTokens"] = prompt + completion
            });
        }
        catch (Exception ex)
        {
            Event("error", new JsonObject { ["seq"] = seq, ["message"] = ex.GetType().Name + ": " + ex.Message });
            try { resp.Abort(); } catch { }
        }
        finally { Interlocked.Decrement(ref _active); }
    }
}
