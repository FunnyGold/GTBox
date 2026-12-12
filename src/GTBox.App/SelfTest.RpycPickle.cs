using System.IO;
using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>Ren'Py .rpyc 正规解析（RPC2 → zlib → pickle 字符串）的自测与实样诊断。</summary>
public static partial class SelfTest
{
    private static void TestRpycPickle(string root)
    {
        // ── 1. 合成一个 pickle（协议 5）：两个字符串 + 一个字典 ──
        // 用 Python 生成比较麻烦，这里直接手写 opcode 序列：
        // PROTO 5, FRAME 0, MARK, SHORT_BINUNICODE "hello", SHORT_BINUNICODE <中文>, TUPLE, STOP
        var hello = System.Text.Encoding.UTF8.GetBytes("hello world this is a test");
        using var ms = new MemoryStream();
        ms.WriteByte(0x80); ms.WriteByte(5);                    // PROTO 5
        ms.WriteByte(0x95);                                     // FRAME
        ms.Write(new byte[8], 0, 8);                            //   (长度随便填，解析时跳过)
        ms.WriteByte(0x28);                                     // MARK
        ms.WriteByte(0x8c); ms.WriteByte((byte)hello.Length);   // SHORT_BINUNICODE
        ms.Write(hello, 0, hello.Length);
        var second = System.Text.Encoding.UTF8.GetBytes("Second line of dialogue here");
        ms.WriteByte(0x8c); ms.WriteByte((byte)second.Length);
        ms.Write(second, 0, second.Length);
        ms.WriteByte(0x74);                                     // TUPLE
        ms.WriteByte(0x2e);                                     // STOP

        var parsed = PickleStrings.Extract(ms.ToArray(), out var completed);
        Check("rpyc：pickle 操作码解析取到字符串", parsed.Count >= 2, string.Join(" | ", parsed));
        Check("rpyc：pickle 解析能走完整个流", completed, "");

        // ── 2. 未知 opcode 要如实报告"没走完"（让调用方回退）──
        var bad = new byte[] { 0x80, 5, 0xFF, 0xFF };
        PickleStrings.Extract(bad, out var badCompleted);
        Check("rpyc：未知 opcode 时不谎报完成", !badCompleted, "");

        // ── 3. 实样诊断（本机有真实 Ren'Py 游戏时才跑）──
        // 注意：对白通常不在 script.rpyc（那个文件多半只是 image/label 定义），
        // seeds-of-chaos 的对白主要在 gallery_replays.rpyc。
        var sample = @"E:\Other\Game\F95Zon\玩一半\seeds-of-chaos-0.4.16-pc\game\gallery_replays.rpyc";
        if (!File.Exists(sample))
        {
            Check("rpyc：真实样本（本机没有则跳过）", true, "无样本，跳过");
            return;
        }
        var bytes = File.ReadAllBytes(sample);
        var slots = RpycScanner.ReadSlots(bytes);
        var allStrings = PickleStrings.Extract(slots.Count > 0 ? slots[0].Data : bytes, out var ok);
        var scanned = RpycScanner.Scan(bytes);
        Check("rpyc：真实大脚本能解出上万个 pickle 字符串",
            slots.Count > 0 && allStrings.Count > 10000, $"槽 {slots.Count} 个，pickle 串 {allStrings.Count} 个，完整={ok}");
        Check("rpyc：Scanner 从真实大脚本里给出上千条对白", scanned.Count > 1000,
            $"Scanner {scanned.Count} 条，例：{(scanned.Count > 0 ? scanned[0][..System.Math.Min(48, scanned[0].Length)] : "无")}");
    }
}
