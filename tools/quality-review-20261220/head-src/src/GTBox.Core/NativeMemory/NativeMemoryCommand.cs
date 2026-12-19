using System.Text.RegularExpressions;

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
    private static readonly object ConsoleLock = new();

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
            case "roundtrip-auto":
                if (rest.Length < 4 || !int.TryParse(rest[0], out _) || !int.TryParse(rest[1], out _)
                    || !int.TryParse(rest[2], out _) || !int.TryParse(rest[3], out _))
                {
                    Console.Error.WriteLine("用法: gtbox-cli native-memory roundtrip-auto <pid> <gold> <steps> <newGold>");
                    return 2;
                }
                {
                    var pid = rest[0];
                    var gold = rest[1];
                    var steps = rest[2];
                    var newGold = rest[3];
                    lock (ConsoleLock)
                    {
                        var oldOut = Console.Out;
                        var capture = new StringWriter();
                        int locateCode;
                        try
                        {
                            Console.SetOut(capture);
                            locateCode = NativeReadOnlyProbeProgram.Run(new[] { pid, "--locate-pair", gold, steps, "--no-modules" });
                        }
                        finally { Console.SetOut(oldOut); }
                        var locateText = capture.ToString();
                        Console.Write(locateText);
                        if (locateCode != 0) return locateCode;
                        var m = Regex.Match(locateText, @"LocatePair=OK\s+GoldAddress=0x([0-9A-Fa-f]+)\s+StepsAddress=0x([0-9A-Fa-f]+)");
                        if (!m.Success)
                        {
                            Console.Error.WriteLine("只读定位未返回金币地址，拒绝写入（不猜地址）");
                            return 1;
                        }
                        Console.WriteLine("已定位：GoldAddress=0x" + m.Groups[1].Value + "；开始受控写入并恢复原值...");
                        var agentDll = NativeMemoryAssets.EnsureAgentDll();
                        return NativeAgentInjectorProgram.Run(new[] { "roundtrip-smi32", pid, agentDll, "0x" + m.Groups[1].Value, gold, newGold });
                    }
                }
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
        Console.WriteLine("  native-memory roundtrip-auto <pid> <gold> <steps> <newGold>");
        Console.WriteLine("      先只读重定位金币地址→受控写入新值→读回→Undo 恢复；失败拒绝写入");
    }
}
