// H2 PoC 脚本生成器：把真实 H2RealtimeBridge.BuildScript 的输出写到文件，供 harness 的
// “C# 产物直跑”验证以及与 h2_bridge.js 的逐字一致性比对。不引用 GTBox.App、不触碰真实数据。
using System.Text;
using GTBox.Core.Runtime;

static string Arg(string[] a, string name, string fallback = "")
{
    var i = Array.IndexOf(a, name);
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
}

var mode = Arg(args, "--mode", "lib"); // lib | default | enabled
string script;
if (mode == "lib")
{
    script = H2RealtimeBridge.BuildScript(new H2RealtimeOptions { AutoInstall = false });
}
else if (mode == "default")
{
    script = H2RealtimeBridge.BuildScript(new H2RealtimeOptions());
}
else
{
    script = H2RealtimeBridge.BuildScript(new H2RealtimeOptions
    {
        Enabled = true,
        Endpoint = Arg(args, "--endpoint"),
        Token = Arg(args, "--token"),
        TimeoutMs = int.TryParse(Arg(args, "--timeout", "1500"), out var t) ? t : 1500,
        MinIntervalMs = 20,
        MaxRequestsPerSession = 30,
        MaxCharsPerSession = 10000
    });
}
var outPath = Arg(args, "--out");
if (string.IsNullOrEmpty(outPath))
{
    Console.OutputEncoding = Encoding.UTF8;
    Console.Write(script);
}
else
{
    File.WriteAllText(outPath, script, new UTF8Encoding(false));
    Console.WriteLine($"wrote {outPath} ({script.Length} chars) version={H2RealtimeBridge.Version}");
}
