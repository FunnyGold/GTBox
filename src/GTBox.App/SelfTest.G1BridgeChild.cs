using GTBox.Core.CommandLine;

namespace GTBox.App;

/// <summary>G1端到端合成夹具：App进程(selftest)启动自身 --cli bridge-child，经OwnedJob+命名管道+响应MAC往返。</summary>
public static partial class SelfTest
{
    private static void TestG1BridgeChild()
    {
        int exit = -1;
        try
        {
            var task = Task.Run(() => exit = BridgeSelfTestCommand.Run(Array.Empty<string>()).GetAwaiter().GetResult());
            if (!task.Wait(12000))
            {
                Check("G1端到端合成夹具：自有子进程+Job+身份+命名管道+响应HMAC(9/9)", false, "12s超时");
                return;
            }
            Check("G1端到端合成夹具：自有子进程+Job+身份+命名管道+响应HMAC(9/9)", exit == 0, $"exit={exit}");
        }
        catch (Exception ex)
        {
            Check("G1端到端合成夹具不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
