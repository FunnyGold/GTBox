using System.Reflection;
using System.Security.Cryptography;

namespace GTBox.Core.NativeMemory;

/// <summary>P2-5 产品化：GTBox 内置的 32 位 native agent 资源与释放路径（按内容哈希避免旧缓存）。</summary>
public static class NativeMemoryAssets
{
    public const string AgentResourceName = "GTBox.NativeAgent32.dll";
    public const string AgentFileName = "GTBoxAgent32.dll";

    public static string EnsureAgentDll()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(AgentResourceName)
                           ?? throw new InvalidOperationException("GTBox 内置 native agent 资源缺失");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes))[..12];
        var dir = Path.Combine(AppPaths.DataDir, "native", hash);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, AgentFileName);
        if (!File.Exists(path) || new FileInfo(path).Length != bytes.Length)
            File.WriteAllBytes(path, bytes);
        return path;
    }
}
