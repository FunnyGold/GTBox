using System.Text.Json;
using GTBox.Core;
using GTBox.Core.CommandLine;
using GTBox.Core.Memory;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>G3.6-A 产品首切片（1.89.21）：门禁、地址解析、写日志身份/原始字节、内存审计行纯逻辑自测。
    /// 真实跨进程扫描/读写/恢复由 H CLI 对自有合成子进程（audit r575 MemScanChild32.exe）验证。</summary>
    private static void TestMemoryScanProduct()
    {
        var gateOk = MemoryScanGate.EnvName == "GTBOX_MEMSCAN_EXPERIMENTAL"
                     && MemoryScanGate.IsEnabledValue("1") && !MemoryScanGate.IsEnabledValue("0")
                     && !MemoryScanGate.IsEnabledValue(null) && !MemoryScanGate.IsEnabledValue("")
                     && !MemoryScanGate.IsEnabledValue("true") && !MemoryScanGate.IsEnabledValue(" 1 ");
        Check("G3.6-A 内存扫描门禁：GTBOX_MEMSCAN_EXPERIMENTAL 仅精确 \"1\" 启用（其余拒绝）", gateOk, MemoryScanGate.EnvName);

        var addrOk = MemoryScanCommand.TryParseAddress("0x4130F0", out var a1) && a1 == 0x4130F0
                     && MemoryScanCommand.TryParseAddress("1234", out var a2) && a2 == 1234
                     && MemoryScanCommand.TryParseAddress("0X10", out var a3) && a3 == 16
                     && !MemoryScanCommand.TryParseAddress("0", out _) && !MemoryScanCommand.TryParseAddress("-1", out _)
                     && !MemoryScanCommand.TryParseAddress("xyz", out _) && !MemoryScanCommand.TryParseAddress(null, out _)
                     && !MemoryScanCommand.TryParseAddress("0x", out _);
        Check("G3.6-A 地址解析：0x十六进制/十进制；0/负数/非法/空拒绝", addrOk, "0x4130F0=0x4130F0");

        var j = new MemoryScanJournal { Pid = 4242, StartTimeUtcTicks = 638000000000000000L, ImagePath = @"C:\demo\Game.exe" };
        var add1 = j.Add(0x1000, new byte[] { 1, 2, 3, 4 });
        var add2 = j.Add(0x1000, new byte[] { 9, 9, 9, 9 });
        var add3 = j.Add(0x2000, new byte[] { 5, 6, 7, 8 });
        var json = JsonSerializer.Serialize(j);
        var j2 = JsonSerializer.Deserialize<MemoryScanJournal>(json);
        var roundtrip = j2 is not null && j2.Entries.Count == 2 && j2.Entries[0].Address == 0x1000
                        && Convert.FromBase64String(j2.Entries[0].OriginalBase64).SequenceEqual(new byte[] { 1, 2, 3, 4 })
                        && j2.Entries[1].Size == 4;
        var ident = j.MatchesIdentity(4242, 638000000000000000L, @"c:\DEMO\game.exe")
                    && !j.MatchesIdentity(4243, 638000000000000000L, @"C:\demo\Game.exe")
                    && !j.MatchesIdentity(4242, 638000000000000001L, @"C:\demo\Game.exe")
                    && !j.MatchesIdentity(4242, 638000000000000000L, @"C:\other\Game.exe")
                    && j.MatchesIdentity(4242, 638000000000000000L, null);
        Check("G3.6-A 写日志：同址仅保留首条原始字节、JSON 往返、身份校验（PID/启动时间/路径；路径不可读时不据此拒绝）", add1 && !add2 && add3 && roundtrip && ident, "entries=2 pid=4242");

        var line = MemoryAudit.BuildLine("write", 4242, "ok", address: 0x4130F0, oldDigest: "aaaa1111bbbb2222", newDigest: "cccc3333dddd4444", note: "int32");
        var ok = false;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            ok = r.GetProperty("schema").GetInt32() == 1 && r.GetProperty("family").GetString() == "memory-scan"
                 && r.GetProperty("pid").GetInt32() == 4242 && r.GetProperty("op").GetString() == "write" && r.GetProperty("result").GetString() == "ok"
                 && r.GetProperty("address").GetString() == "0x4130F0" && r.GetProperty("oldDigest").GetString() == "aaaa1111bbbb2222"
                 && r.GetProperty("newDigest").GetString() == "cccc3333dddd4444" && r.GetProperty("note").GetString() == "int32"
                 && !line.Contains("111111111", StringComparison.Ordinal) && !line.Contains("222222222", StringComparison.Ordinal);
        }
        catch { }
        var d1 = MemoryAudit.DigestValue(0x4130F0, "int32", 111111111, 222222222);
        var d2 = MemoryAudit.DigestValue(0x4130F0, "int32", 111111111, 222222222);
        var d3 = MemoryAudit.DigestValue(0x4130F0, "int32", 111111111, 222222223);
        var digestOk = d1.Length == 16 && d1 == d2 && d1 != d3;
        Check("G3.6-A 内存审计：memory-scan JSONL（pid/op/result/address/old+new 摘要/note）不含原始数值；DigestValue 16hex 且随新值变化", ok && digestOk, "len=" + line.Length);
    }
}
