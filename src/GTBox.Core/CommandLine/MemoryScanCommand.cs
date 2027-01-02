using System.Globalization;
using System.IO;
using System.Text.Json;
using GTBox.Core.Memory;

namespace GTBox.Core.CommandLine;

/// <summary>
/// G3.6-A 产品首切片（1.89.21）：实验性内存扫描 CLI（gtbox-cli memscan）。
/// 默认只读扫描；写/恢复必须 --confirm-own-offline，且写前记录原始字节日志、恢复前校验 PID+启动时间+映像路径。
/// 必须先设置 GTBOX_MEMSCAN_EXPERIMENTAL=1；仅单机离线自有进程，禁止联机/竞技/反作弊/DRM。
/// </summary>
public static class MemoryScanCommand
{
    private const string Usage = """
用法：gtbox-cli memscan --pid <pid> --scan-int <值> | --scan-min <min> --scan-max <max> [--max-hits N] [--max-mb N] [--json]
       gtbox-cli memscan --pid <pid> --read-int <地址>
       gtbox-cli memscan --pid <pid> --write-int <地址> <值> --confirm-own-offline
       gtbox-cli memscan --pid <pid> --restore --confirm-own-offline
说明：G3.6-A 实验性内存扫描（仅单机离线自有进程；禁止联机/竞技/反作弊/DRM）。必须先设置环境变量 GTBOX_MEMSCAN_EXPERIMENTAL=1；扫描仅 MEM_PRIVATE+MEM_IMAGE 可读非 GUARD 区域的 4 字节对齐 int32（候选/字节有上限并置 truncated）；写值前记录原始字节日志，--restore 校验 PID+启动时间+映像路径后逆序恢复；审计 memory-audit.jsonl 只记地址与 old/new 摘要（SHA-256 前 16 hex），不记原始数值/内存内容。
退出码：0 成功；2 用法；3 门禁/拒绝（缺环境变量或 --confirm-own-offline）；4 目标/扫描失败；5 写入/恢复失败。地址可写 0x 十六进制或十进制。
""";

    public static bool TryParseAddress(string? s, out long address)
    {
        address = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var t = s.Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (!long.TryParse(t[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var h)) return false;
            address = h; return address > 0;
        }
        if (!long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d)) return false;
        address = d; return address > 0;
    }

    private static int UsageError(string msg)
    {
        Console.WriteLine(msg);
        Console.WriteLine(Usage);
        return 2;
    }

    private static bool TryInt(string? s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    public static int Run(string[] args)
    {
        int? pid = null; int? scanInt = null, scanMin = null, scanMax = null; long? readAddr = null, writeAddr = null; int? writeValue = null;
        var maxHits = 20000; var maxMb = 512; var json = false; var confirm = false; var restore = false; var help = false;
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            switch (a)
            {
                case "--help": case "-h": help = true; break;
                case "--json": json = true; break;
                case "--confirm-own-offline": confirm = true; break;
                case "--restore": restore = true; break;
                case "--pid":
                    if (i + 1 >= args.Length || !TryInt(args[++i], out var p) || p <= 0) return UsageError("--pid 需要正整数 PID。");
                    pid = p; break;
                case "--scan-int":
                    if (i + 1 >= args.Length || !TryInt(args[++i], out var si)) return UsageError("--scan-int 需要 int32 值。");
                    scanInt = si; break;
                case "--scan-min":
                    if (i + 1 >= args.Length || !TryInt(args[++i], out var smin)) return UsageError("--scan-min 需要 int32 下限。");
                    scanMin = smin; break;
                case "--scan-max":
                    if (i + 1 >= args.Length || !TryInt(args[++i], out var smax)) return UsageError("--scan-max 需要 int32 上限。");
                    scanMax = smax; break;
                case "--max-hits":
                    if (i + 1 >= args.Length || !TryInt(args[++i], out var mh) || mh <= 0 || mh > 1_000_000) return UsageError("--max-hits 需为 1..1000000。");
                    maxHits = mh; break;
                case "--max-mb":
                    if (i + 1 >= args.Length || !TryInt(args[++i], out var mm) || mm < 1 || mm > 2048) return UsageError("--max-mb 需为 1..2048。");
                    maxMb = mm; break;
                case "--read-int":
                    if (i + 1 >= args.Length || !TryParseAddress(args[++i], out var ra)) return UsageError("--read-int 需要合法地址（0x十六进制或十进制）。");
                    readAddr = ra; break;
                case "--write-int":
                    if (i + 2 >= args.Length || !TryParseAddress(args[i + 1], out var wa) || !TryInt(args[i + 2], out var wv)) return UsageError("--write-int 需要 <地址> <int32 值>。");
                    writeAddr = wa; writeValue = wv; i += 2; break;
                default: return UsageError("未知参数：" + a);
            }
        }
        if (help || args.Length == 0) { Console.WriteLine(Usage); return 0; }
        if (pid is null) return UsageError("缺少 --pid <pid>。");
        var pidv = pid.Value;

        if (!MemoryScanGate.IsEnabled)
        {
            Console.WriteLine("内存扫描为实验性单机功能：请先设置环境变量 GTBOX_MEMSCAN_EXPERIMENTAL=1 后重试（仅单机离线自有进程；禁止联机/竞技/反作弊/DRM）。");
            MemoryAudit.Write(AppPaths.LogsDir, "refuse", pidv, "gate_disabled", note: "GTBOX_MEMSCAN_EXPERIMENTAL!=1");
            return 3;
        }

        var needWrite = writeAddr.HasValue || restore;
        var modes = new[] { scanInt.HasValue || scanMin.HasValue || scanMax.HasValue, readAddr.HasValue, writeAddr.HasValue, restore }.Count(x => x);
        if (modes != 1) return UsageError("必须且只能选择一种操作：--scan-int/--scan-min+--scan-max、--read-int、--write-int、--restore。");
        if (scanInt is null && (scanMin.HasValue != scanMax.HasValue)) return UsageError("--scan-min 与 --scan-max 必须同时提供。");

        using var session = Win32MemorySession.Open(pidv, needWrite, out var openErr);
        if (session is null)
        {
            Console.WriteLine("无法打开目标：" + openErr);
            MemoryAudit.Write(AppPaths.LogsDir, "open", pidv, "failed", note: openErr);
            return 4;
        }
        Console.WriteLine($"目标 PID={session.Pid} 起始UTC={new DateTime(session.StartTimeUtcTicks, DateTimeKind.Utc):o} 映像={(session.ImagePath.Length > 0 ? session.ImagePath : "<不可读>")} 模式={(session.CanWrite ? "读写" : "只读")}");

        if (scanInt.HasValue || scanMin.HasValue)
        {
            var lo = scanInt ?? scanMin!.Value; var hi = scanInt ?? scanMax!.Value;
            if (hi < lo) return UsageError("--scan-max 不得小于 --scan-min。");
            var stats = new MemoryScanStats();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var c = session.ScanIntRange(lo, hi, maxHits, (long)maxMb * 1024 * 1024, stats);
            sw.Stop();
            var result = stats.TruncatedByCandidates || stats.TruncatedByBytes ? "ok_truncated" : "ok";
            MemoryAudit.Write(AppPaths.LogsDir, "scan", pidv, result, note: $"count={c.Count};regions={stats.Regions};scanned={stats.ScannedBytes};truncC={stats.TruncatedByCandidates};truncB={stats.TruncatedByBytes};maxHits={maxHits};maxMb={maxMb}");
            if (json)
            {
                var payload = new Dictionary<string, object?>
                {
                    ["mode"] = "scan", ["pid"] = pidv, ["min"] = lo, ["max"] = hi, ["count"] = c.Count,
                    ["truncatedByCandidates"] = stats.TruncatedByCandidates, ["truncatedByBytes"] = stats.TruncatedByBytes,
                    ["regions"] = stats.Regions, ["scannedBytes"] = stats.ScannedBytes, ["maxHits"] = maxHits, ["maxMb"] = maxMb,
                    ["elapsedMs"] = sw.ElapsedMilliseconds,
                    ["candidates"] = c.Take(2000).Select(x => new Dictionary<string, object?> { ["address"] = "0x" + x.Address.ToString("X"), ["value"] = x.Value }).ToArray(),
                    ["candidatesListed"] = Math.Min(c.Count, 2000),
                };
                Console.WriteLine(JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                Console.WriteLine($"扫描完成：命中 {c.Count} 个 int32（范围 {lo}..{hi}，regions={stats.Regions}，scanned={stats.ScannedBytes}B，truncatedByCandidates={stats.TruncatedByCandidates}，truncatedByBytes={stats.TruncatedByBytes}，{sw.ElapsedMilliseconds}ms）");
                foreach (var x in c.Take(200)) Console.WriteLine($"  0x{x.Address:X} = {x.Value}");
                if (c.Count > 200) Console.WriteLine($"  … 其余 {c.Count - 200} 个（--json 可列出前 2000 个）");
            }
            return 0;
        }

        if (readAddr.HasValue)
        {
            var ok = session.ReadInt32(readAddr.Value, out var val);
            MemoryAudit.Write(AppPaths.LogsDir, "read", pidv, ok ? "ok" : "failed", address: readAddr.Value, note: ok ? "int32" : "read_failed");
            if (!ok) { Console.WriteLine($"读取失败：0x{readAddr.Value:X}"); return 4; }
            if (json) Console.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?> { ["mode"] = "read", ["pid"] = pidv, ["address"] = "0x" + readAddr.Value.ToString("X"), ["value"] = val, ["valueHex"] = "0x" + val.ToString("X") }));
            else Console.WriteLine($"0x{readAddr.Value:X} = {val} (0x{val:X})");
            return 0;
        }

        if (writeAddr.HasValue)
        {
            if (!confirm)
            {
                Console.WriteLine("拒绝写入：必须显式加 --confirm-own-offline 确认目标为自有离线单机进程（禁止联机/竞技/反作弊/DRM）。未执行任何写入。");
                MemoryAudit.Write(AppPaths.LogsDir, "write", pidv, "refused_no_confirm", address: writeAddr.Value, note: "missing --confirm-own-offline");
                return 3;
            }
            if (!session.ReadBytes(writeAddr.Value, 4, out var original)) { Console.WriteLine($"写入前读取原始字节失败：0x{writeAddr.Value:X}"); MemoryAudit.Write(AppPaths.LogsDir, "write", pidv, "failed", address: writeAddr.Value, note: "read_original_failed"); return 5; }
            var oldVal = BitConverter.ToInt32(original, 0);
            var jpath = MemoryScanJournal.PathFor(session.Pid, session.StartTimeUtcTicks);
            MemoryScanJournal journal;
            if (File.Exists(jpath))
            {
                var loaded = MemoryScanJournal.Load(jpath, out var jerr);
                if (loaded is null || !loaded.MatchesIdentity(session.Pid, session.StartTimeUtcTicks, session.ImagePath))
                { Console.WriteLine("拒绝写入：已有写日志身份不匹配或损坏（" + jerr + "）。"); MemoryAudit.Write(AppPaths.LogsDir, "write", pidv, "refused_identity", address: writeAddr.Value, note: jerr); return 3; }
                journal = loaded;
            }
            else journal = new MemoryScanJournal { Pid = session.Pid, StartTimeUtcTicks = session.StartTimeUtcTicks, ImagePath = session.ImagePath };
            journal.Add(writeAddr.Value, original);
            if (!journal.Save(jpath, out var serr)) { Console.WriteLine("写日志保存失败，拒绝写入：" + serr); MemoryAudit.Write(AppPaths.LogsDir, "write", pidv, "failed", address: writeAddr.Value, note: "journal_save_failed"); return 5; }
            var wrote = session.WriteInt32(writeAddr.Value, writeValue!.Value);
            var verified = session.ReadInt32(writeAddr.Value, out var back) && back == writeValue.Value;
            var ok = wrote && verified;
            MemoryAudit.Write(AppPaths.LogsDir, "write", pidv, ok ? "ok" : "failed", address: writeAddr.Value,
                oldDigest: MemoryAudit.DigestValue(writeAddr.Value, "int32", oldVal, oldVal), newDigest: MemoryAudit.DigestValue(writeAddr.Value, "int32", oldVal, writeValue.Value), note: ok ? "int32" : (wrote ? "verify_failed" : "write_failed"));
            if (!ok) { Console.WriteLine($"写入失败（0x{writeAddr.Value:X}）：wrote={wrote} verified={verified}；原始字节已记录于 {jpath}，可 --restore"); return 5; }
            Console.WriteLine($"已写入 0x{writeAddr.Value:X}: {oldVal} → {writeValue.Value}（已回读验证；原始字节已记录，--restore 可恢复）");
            return 0;
        }

        // restore
        if (!confirm)
        {
            Console.WriteLine("拒绝恢复：必须显式加 --confirm-own-offline 确认目标为自有离线单机进程。未执行任何写入。");
            MemoryAudit.Write(AppPaths.LogsDir, "restore", pidv, "refused_no_confirm");
            return 3;
        }
        var rpath = MemoryScanJournal.PathFor(session.Pid, session.StartTimeUtcTicks);
        if (!File.Exists(rpath)) return RestoreFail(pidv, 4, "未找到该进程（PID+启动时间）的写日志，无法恢复。");
        var rj = MemoryScanJournal.Load(rpath, out var rerr);
        if (rj is null) return RestoreFail(pidv, 4, "写日志损坏：" + rerr);
        if (!rj.MatchesIdentity(session.Pid, session.StartTimeUtcTicks, session.ImagePath))
        {
            Console.WriteLine("拒绝恢复：写日志身份（PID/启动时间/映像路径）与目标不匹配，未执行任何写入。");
            MemoryAudit.Write(AppPaths.LogsDir, "restore", pidv, "refused_identity", note: "journal identity mismatch");
            return 3;
        }
        var restored = 0; var failed = 0;
        for (var i = rj.Entries.Count - 1; i >= 0; i--)
        {
            var e = rj.Entries[i];
            byte[] orig;
            try { orig = Convert.FromBase64String(e.OriginalBase64); } catch { failed++; continue; }
            if (orig.Length != e.Size || !session.WriteBytes(e.Address, orig)) { failed++; continue; }
            if (session.ReadBytes(e.Address, orig.Length, out var rb) && rb.AsSpan().SequenceEqual(orig)) restored++; else failed++;
        }
        MemoryAudit.Write(AppPaths.LogsDir, "restore", pidv, failed == 0 ? "ok" : "failed", note: $"entries={rj.Entries.Count};restored={restored};failed={failed}");
        Console.WriteLine($"恢复完成：entries={rj.Entries.Count} restored={restored} failed={failed}");
        if (failed == 0) { try { File.Delete(rpath); } catch { } }
        return failed == 0 ? 0 : 5;
    }

    private static int RestoreFail(int pid, int code, string msg)
    {
        Console.WriteLine(msg);
        MemoryAudit.Write(AppPaths.LogsDir, "restore", pid, "failed", note: msg);
        return code;
    }
}
