using System.IO;
using GTBox.Core.NativeMemory;

namespace GTBox.App;

/// <summary>P2-5 产品化首版：内置 native agent 资源释放与命令入口回归。</summary>
public static partial class SelfTest
{
    private static void TestNativeMemoryProduct()
    {
        try
        {
            var dll = NativeMemoryAssets.EnsureAgentDll();
            var bytes = File.ReadAllBytes(dll);
            Check("P2-5 产品化：内置 native agent 资源可释放且为 PE32 DLL",
                bytes.Length > 4096 && bytes[0] == (byte)'M' && bytes[1] == (byte)'Z' && File.Exists(dll),
                $"path={dll}, bytes={bytes.Length}");
            Check("P2-5 产品化：native-memory 命令未知子命令安全返回码2",
                NativeMemoryCommand.Run(new[] { "gtbox-invalid-subcommand" }) == 2, "ok");
            Check("P2-5 产品化：roundtrip-auto 缺少参数拒绝写入并返回2",
                NativeMemoryCommand.Run(new[] { "roundtrip-auto" }) == 2, "ok");
        }
        catch (Exception ex)
        {
            Check("P2-5 产品化：内置 native agent 资源可释放且为 PE32 DLL", false, ex.Message);
        }
    }
}
