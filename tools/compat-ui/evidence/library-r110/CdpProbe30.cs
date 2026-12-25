using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;

namespace ElectronProbe
{
    /// <summary>只读 CDP 探针：批量发送 Runtime/Log/Page enable 与 Runtime.evaluate，收集响应和事件。</summary>
    public static class Cdp2
    {
        public static string Exchange(string wsUrl, string[] messages, int listenMs)
        {
            using (var ws = new ClientWebSocket())
            {
                ws.Options.KeepAliveInterval = TimeSpan.Zero;
                using (var cts = new CancellationTokenSource(30000))
                {
                    ws.ConnectAsync(new Uri(wsUrl), cts.Token).GetAwaiter().GetResult();
                    foreach (var m in messages)
                    {
                        byte[] b = Encoding.UTF8.GetBytes(m);
                        ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();
                    }
                    var sb = new StringBuilder();
                    var buf = new byte[262144];
                    var deadline = DateTime.UtcNow.AddMilliseconds(listenMs);
                    using (var ms = new MemoryStream())
                    {
                        while (DateTime.UtcNow < deadline)
                        {
                            int remain = (int)Math.Max(1, (deadline - DateTime.UtcNow).TotalMilliseconds);
                            if (remain > 2500) remain = 2500;
                            using (var rcts = new CancellationTokenSource(remain))
                            {
                                try
                                {
                                    WebSocketReceiveResult r = ws.ReceiveAsync(new ArraySegment<byte>(buf), rcts.Token).GetAwaiter().GetResult();
                                    ms.Write(buf, 0, r.Count);
                                    if (r.EndOfMessage)
                                    {
                                        sb.Append(Encoding.UTF8.GetString(ms.ToArray())).Append('\n');
                                        ms.SetLength(0);
                                    }
                                }
                                catch (OperationCanceledException)
                                {
                                    // 总截止时间未到时继续听；分片先留在 ms
                                }
                            }
                        }
                    }
                    try { ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", new CancellationTokenSource(500).Token).GetAwaiter().GetResult(); } catch { }
                    return sb.ToString();
                }
            }
        }
    }
}
