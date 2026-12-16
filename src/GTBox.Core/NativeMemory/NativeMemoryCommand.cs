namespace GTBox.Core.NativeMemory;

/// <summary>
/// P2-5 产品化（首版 CLI）：把 native memory 只读侦察和受控 agent 操作纳入 GTBox 主程序。
/// 语法：
///   gtbox-cli native-memory probe &lt;pid&gt; [--no-modules | --locate-pair ... | --locate-names ...]
///   gtbox-cli native-memory agent &lt;mode&gt; &lt;pid&gt; [额外参数...]
/// agent 模式自动使用 GTBox 内置的 GTBoxAgent32.dll（按哈希释放），无需用户指定实验路径。
/// </summary>
public static class NativeMemoryCommand
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }
        var sub = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToArray();
        switch (sub)
        {
            case "probe":
                return NativeReadOnlyProbeProgram.Run(rest);
            case "agent":
                if (rest.Length < 2)
                {
                    Console.Error.WriteLine("用法: gtbox-cli native-memory agent <mode> <pid> [地址/模块/值...]");
                    return 2;
                }
                var dll = NativeMemoryAssets.EnsureAgentDll();
                var forward = new List<string> { rest[0], rest[1], dll };
                forward.AddRange(rest.Skip(2));
                return NativeAgentInjectorProgram.Run(forward.ToArray());
            case "agent-dll-path":
                Console.WriteLine(NativeMemoryAssets.EnsureAgentDll());
                return 0;
            default:
                Console.Error.WriteLine("未知 native-memory 子命令: " + args[0]);
                PrintHelp();
                return 2;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("GTBox native-memory（P2-5 运行时内存工具，产品命令）");
        Console.WriteLine("  native-memory probe <pid> [--no-modules|--locate-pair <gold> <steps>|--locate-names <goldKey> <stepsKey>]");
        Console.WriteLine("      只读侦察进程/扫描候选地址（不申请写权限）");
        Console.WriteLine("  native-memory agent <ping|read32|roundtrip-smi32|hook-qpc|hook-qpc-offset|hook-key|hook-peek|...> <pid> [额外参数...]");
        Console.WriteLine("      使用内置 GTBoxAgent32.dll：注入→调用→恢复/卸载；受控写入带旧值校验/Undo");
        Console.WriteLine("  native-memory agent-dll-path");
        Console.WriteLine("      输出内置 agent 释放路径（按哈希命名，便于诊断）");
    }
}
