using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace GTBox.Experimental.MemScan;

/// <summary>
/// G3.6-A M0 实验 PoC（2027-01-02，Round419；实验工程，不嵌入产品/不改 H）：
/// Win32 跨进程内存扫描（MEM_PRIVATE 可读区域，按 4/8 字节对齐精确匹配 int32/float32/float64）→ 已知地址核对
/// → 写值（WriteProcessMemory）→ 子进程读回 → 恢复原始字节 → 子进程读回原值 → 二次扫描过滤。
/// 仅在自有合成子进程（本 exe child 模式）上验证机制；只使用本机离线自有进程，不触碰游戏/APPDATA/H。
/// M0 不含：冻结/未知初值/指针链/时间加速/产品化 CLI/审计（留待后续轮）。
/// </summary>
internal static class Program
{
    internal const int MagicInt = 123456789;
    internal const int NextInt = 424242424;
    internal const float MagicFloat = 1234.5f;
    internal const double MagicDouble = 9876.25;
    internal const int MaxHits = 20000;
    private static readonly int MagicFloatBits = BitConverter.SingleToInt32Bits(MagicFloat);
    private static readonly long MagicDoubleBits = BitConverter.DoubleToInt64Bits(MagicDouble);

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "child") return ChildMain();
        return ParentMain(args);
    }

    // ── 合成子进程：持有已知 int/float/double 固定数组并响应 stdin 命令 ──
    private static int ChildMain()
    {
        var ints = new[] { MagicInt, 987654321, 111111111, 222222222 };
        var floats = new[] { MagicFloat, 6789.25f };
        var doubles = new[] { MagicDouble, MagicDouble * 2 };
        // M1：64 个 int32 的“未知初值”区域（1000,1002,...,1126），用于未知值/变化/不变/增加/减少过滤与冻结测试
        var region = Enumerable.Range(0, 64).Select(i => 1000 + i * 2).ToArray();
        var hi = GCHandle.Alloc(ints, GCHandleType.Pinned);
        var hf = GCHandle.Alloc(floats, GCHandleType.Pinned);
        var hd = GCHandle.Alloc(doubles, GCHandleType.Pinned);
        var hr = GCHandle.Alloc(region, GCHandleType.Pinned);
        try
        {
            Console.WriteLine("READY pid=" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture)
                + " ints=0x" + hi.AddrOfPinnedObject().ToInt64().ToString("X", CultureInfo.InvariantCulture)
                + " floats=0x" + hf.AddrOfPinnedObject().ToInt64().ToString("X", CultureInfo.InvariantCulture)
                + " doubles=0x" + hd.AddrOfPinnedObject().ToInt64().ToString("X", CultureInfo.InvariantCulture)
                + " region=0x" + hr.AddrOfPinnedObject().ToInt64().ToString("X", CultureInfo.InvariantCulture)
                + " regionBytes=" + (region.Length * 4).ToString(CultureInfo.InvariantCulture));
            Console.Out.Flush();
            string? line;
            while ((line = Console.ReadLine()) != null)
            {
                var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                switch (p[0])
                {
                    case "GETI": Console.WriteLine(ints[int.Parse(p[1], CultureInfo.InvariantCulture)].ToString(CultureInfo.InvariantCulture)); break;
                    case "SETI": ints[int.Parse(p[1], CultureInfo.InvariantCulture)] = int.Parse(p[2], CultureInfo.InvariantCulture); Console.WriteLine("OK"); break;
                    case "GETF": Console.WriteLine(floats[int.Parse(p[1], CultureInfo.InvariantCulture)].ToString("R", CultureInfo.InvariantCulture)); break;
                    case "GETD": Console.WriteLine(doubles[int.Parse(p[1], CultureInfo.InvariantCulture)].ToString("R", CultureInfo.InvariantCulture)); break;
                    case "GETR": Console.WriteLine(region[int.Parse(p[1], CultureInfo.InvariantCulture)].ToString(CultureInfo.InvariantCulture)); break;
                    case "SETR": region[int.Parse(p[1], CultureInfo.InvariantCulture)] = int.Parse(p[2], CultureInfo.InvariantCulture); Console.WriteLine("OK"); break;
                    case "MUTATE":
                        region[0] += 5; region[1] -= 3; region[3] += 7; // 3 changed: [0]增 [1]减 [3]增，其余不变
                        Console.WriteLine("OK"); break;
                    case "QUIT": return 0;
                    default: Console.WriteLine("ERR"); break;
                }
                Console.Out.Flush();
            }
            return 0;
        }
        finally { hi.Free(); hf.Free(); hd.Free(); hr.Free(); }
    }

    private static int ParentMain(string[] args)
    {
        var sw = Stopwatch.StartNew();
        string? outPath = null;
        string? childExe = null;
        long maxBytes = 1024L * 1024 * 1024;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length) outPath = args[i + 1];
            if (args[i] == "--child" && i + 1 < args.Length) childExe = args[i + 1];
            if (args[i] == "--max-mb" && i + 1 < args.Length) maxBytes = long.Parse(args[i + 1], CultureInfo.InvariantCulture) * 1024L * 1024;
        }
        var report = new Dictionary<string, object?>();
        var checks = new List<Dictionary<string, object?>>();
        void Check(string name, bool ok, string detail) => checks.Add(new() { ["name"] = name, ["ok"] = ok, ["detail"] = detail });
        Process? child = null;
        IntPtr h = IntPtr.Zero;
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Environment.ProcessPath unavailable");
            var launchExe = string.IsNullOrEmpty(childExe) ? exe : Path.GetFullPath(childExe);
            var launchArgs = string.IsNullOrEmpty(childExe) ? "child" : "";
            var psi = new ProcessStartInfo
            {
                FileName = launchExe, Arguments = launchArgs, UseShellExecute = false, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            };
            child = Process.Start(psi) ?? throw new InvalidOperationException("child start failed");
            report["childExe"] = launchExe; report["selfExe"] = exe;
            var ready = child.StandardOutput.ReadLine() ?? "";
            report["childReadyLine"] = ready;
            var pid = 0; long intsAddr = 0, floatsAddr = 0, doublesAddr = 0, regionAddr = 0; var regionBytes = 0;
            foreach (var kv in ready.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (kv.StartsWith("pid=", StringComparison.Ordinal)) pid = int.Parse(kv[4..], CultureInfo.InvariantCulture);
                else if (kv.StartsWith("ints=0x", StringComparison.Ordinal)) intsAddr = (long)Convert.ToUInt64(kv[7..], 16);
                else if (kv.StartsWith("floats=0x", StringComparison.Ordinal)) floatsAddr = (long)Convert.ToUInt64(kv[9..], 16);
                else if (kv.StartsWith("doubles=0x", StringComparison.Ordinal)) doublesAddr = (long)Convert.ToUInt64(kv[10..], 16);
                else if (kv.StartsWith("region=0x", StringComparison.Ordinal)) regionAddr = (long)Convert.ToUInt64(kv[9..], 16);
                else if (kv.StartsWith("regionBytes=", StringComparison.Ordinal)) regionBytes = int.Parse(kv[12..], CultureInfo.InvariantCulture);
            }
            report["childPid"] = pid; report["knownIntsAddr"] = "0x" + intsAddr.ToString("X"); report["knownFloatsAddr"] = "0x" + floatsAddr.ToString("X"); report["knownDoublesAddr"] = "0x" + doublesAddr.ToString("X");
            Check("child_ready", ready.StartsWith("READY ", StringComparison.Ordinal) && pid > 0 && intsAddr != 0 && floatsAddr != 0 && doublesAddr != 0, ready);

            h = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, pid);
            Check("open_process", h != IntPtr.Zero, "handle=0x" + h.ToInt64().ToString("X") + " err=" + Marshal.GetLastWin32Error());
            if (h == IntPtr.Zero) return Finish(report, checks, outPath, sw, 1);

            var scan = Scan(h, maxBytes);
            report["regions"] = scan.Regions; report["scannedBytes"] = scan.ScannedBytes; report["truncatedByCap"] = scan.TruncatedByCap;
            report["intHits"] = scan.IntHits.Count; report["floatHits"] = scan.FloatHits.Count; report["doubleHits"] = scan.DoubleHits.Count;
            report["intHitSample"] = scan.IntHits.Take(8).Select(a => "0x" + a.ToString("X")).ToArray();
            report["floatHitSample"] = scan.FloatHits.Take(8).Select(a => "0x" + a.ToString("X")).ToArray();
            report["doubleHitSample"] = scan.DoubleHits.Take(8).Select(a => "0x" + a.ToString("X")).ToArray();
            Check("scan_int_known_addr", scan.IntHits.Contains(intsAddr), "hits=" + scan.IntHits.Count + " known=0x" + intsAddr.ToString("X"));
            Check("scan_float_known_addr", scan.FloatHits.Contains(floatsAddr), "hits=" + scan.FloatHits.Count + " known=0x" + floatsAddr.ToString("X"));
            Check("scan_double_known_addr", scan.DoubleHits.Contains(doublesAddr), "hits=" + scan.DoubleHits.Count + " known=0x" + doublesAddr.ToString("X"));

            Check("read_int_magic", ReadInt32(h, intsAddr, out var iv) && iv == MagicInt, "value=" + iv);
            // 写 int → 子进程读回 → 恢复原字节 → 子进程读回原值
            var okWrite = WriteBytes(h, intsAddr, BitConverter.GetBytes(222222222));
            var childAfterWrite = SendChild(child, "GETI 0");
            Check("write_int_and_child_read", okWrite && ReadInt32(h, intsAddr, out var wv) && wv == 222222222 && childAfterWrite == "222222222", "write=" + okWrite + " child=" + childAfterWrite);
            var okRestore = WriteBytes(h, intsAddr, BitConverter.GetBytes(MagicInt));
            var childAfterRestore = SendChild(child, "GETI 0");
            Check("restore_int_and_child_read", okRestore && ReadInt32(h, intsAddr, out var rv) && rv == MagicInt && childAfterRestore == MagicInt.ToString(CultureInfo.InvariantCulture), "restore=" + okRestore + " child=" + childAfterRestore);
            // 写 float → 子进程读回 → 恢复
            var okF = WriteBytes(h, floatsAddr, BitConverter.GetBytes(4321.5f));
            var childF = SendChild(child, "GETF 0");
            var okFR = WriteBytes(h, floatsAddr, BitConverter.GetBytes(MagicFloat));
            var childFR = SendChild(child, "GETF 0");
            Check("float_write_restore", okF && childF == "4321.5" && okFR && childFR == "1234.5", "write=" + childF + " restore=" + childFR);
            // double 读取核对
            var okD = ReadBytes(h, doublesAddr, 8, out var db) && BitConverter.ToDouble(db, 0) == MagicDouble && SendChild(child, "GETD 0") == "9876.25";
            Check("double_read", okD, "child=" + SendChild(child, "GETD 0"));
            // 二次扫描过滤：把上次命中的 ints[0] 改为新值，对上次 int 候选重读并按新值过滤（真实“下一次扫描”语义：候选集来自上次命中）
            _ = SendChild(child, "SETI 0 " + NextInt.ToString(CultureInfo.InvariantCulture));
            var filtered = new List<long>();
            foreach (var a in scan.IntHits) if (ReadInt32(h, a, out var v) && v == NextInt) filtered.Add(a);
            report["nextScanFilteredCount"] = filtered.Count; report["nextScanFiltered"] = filtered.Take(8).Select(a => "0x" + a.ToString("X")).ToArray();
            Check("next_scan_filter", filtered.Count == 1 && filtered[0] == intsAddr, "filtered=" + filtered.Count + " expected=0x" + intsAddr.ToString("X"));
            // 旧值候选不应再匹配新值；且改回后原值恢复（子进程读回）
            Check("next_scan_excludes_old", !filtered.Contains(intsAddr + 4) && ReadInt32(h, intsAddr, out var nv) && nv == NextInt, "filtered=" + filtered.Count + " candidates=" + scan.IntHits.Count);
            _ = SendChild(child, "SETI 0 " + MagicInt.ToString(CultureInfo.InvariantCulture));
            Check("next_scan_restore_child", SendChild(child, "GETI 0") == MagicInt.ToString(CultureInfo.InvariantCulture), "child=" + MagicInt.ToString(CultureInfo.InvariantCulture));

            // ── M1：未知初值快照/过滤、写日志与全部恢复、冻结/解冻、子进程退出后的安全失败 ──
            var regionOk = regionAddr != 0 && regionBytes == 256;
            Check("m1_region_ready", regionOk, "region=0x" + regionAddr.ToString("X") + " bytes=" + regionBytes);
            // 1) 初始快照（未知初值）：范围内 64 个 int32 全部作为候选
            var snap = new List<(long addr, int value)>();
            if (regionOk && ReadBytes(h, regionAddr, regionBytes, out var rbytes))
                for (var i = 0; i + 4 <= rbytes.Length; i += 4) snap.Add((regionAddr + i, BitConverter.ToInt32(rbytes, i)));
            report["m1InitialCandidates"] = snap.Count;
            Check("m1_unknown_initial_snapshot", snap.Count == 64 && snap[0].value == 1000 && snap[63].value == 1126, "candidates=" + snap.Count);
            // 2) 子进程改 3 个值（[0]+5、[1]-3、[3]+7）→ changed / unchanged / increased / decreased
            Check("m1_child_mutate", SendChild(child, "MUTATE") == "OK", "MUTATE");
            var changed = new List<long>(); var unchanged = new List<long>(); var increased = new List<long>(); var decreased = new List<long>();
            foreach (var (addr, oldVal) in snap)
            {
                if (!ReadInt32(h, addr, out var now)) continue;
                if (now != oldVal) changed.Add(addr);
                else unchanged.Add(addr);
                if (now > oldVal) increased.Add(addr);
                if (now < oldVal) decreased.Add(addr);
            }
            report["m1Changed"] = changed.Count; report["m1Unchanged"] = unchanged.Count; report["m1Increased"] = increased.Count; report["m1Decreased"] = decreased.Count;
            Check("m1_filter_changed", changed.Count == 3 && changed.Contains(regionAddr) && changed.Contains(regionAddr + 4) && changed.Contains(regionAddr + 12), "changed=" + changed.Count);
            Check("m1_filter_unchanged", unchanged.Count == 61 && !unchanged.Contains(regionAddr), "unchanged=" + unchanged.Count);
            Check("m1_filter_increased", increased.Count == 2 && increased.Contains(regionAddr) && increased.Contains(regionAddr + 12), "increased=" + increased.Count);
            Check("m1_filter_decreased", decreased.Count == 1 && decreased[0] == regionAddr + 4, "decreased=" + decreased.Count);
            // 3) 写日志 + 全部恢复（原始字节）
            var journal = new List<(long addr, byte[] original)>();
            bool TrackedWrite(long addr, byte[] data)
            {
                if (!ReadBytes(h, addr, data.Length, out var orig)) return false;
                journal.Add((addr, orig));
                return WriteBytes(h, addr, data);
            }
            var w1 = TrackedWrite(regionAddr + 8, BitConverter.GetBytes(555555));
            var w2 = TrackedWrite(regionAddr + 16, BitConverter.GetBytes(444444));
            var c1 = SendChild(child, "GETR 2"); var c2 = SendChild(child, "GETR 4");
            Check("m1_journal_write_visible", w1 && w2 && c1 == "555555" && c2 == "444444", "child[2]=" + c1 + " child[4]=" + c2);
            var restored = 0;
            for (var i = journal.Count - 1; i >= 0; i--) if (WriteBytes(h, journal[i].addr, journal[i].original)) restored++;
            var c1r = SendChild(child, "GETR 2"); var c2r = SendChild(child, "GETR 4");
            report["m1JournalEntries"] = journal.Count; report["m1Restored"] = restored;
            Check("m1_journal_restore_all", journal.Count == 2 && restored == 2 && c1r == "1004" && c2r == "1008", "entries=" + journal.Count + " restored=" + restored + " child[2]=" + c1r + " child[4]=" + c2r);
            // 4) 冻结/解冻：冻结线程每 50ms 写 777777；子进程改写 123456 被覆盖；停止后子进程 765432 保持
            var freezeAddr = regionAddr + 10 * 4; // region[10] 初始 1020
            using (var cts = new CancellationTokenSource())
            {
                var freezeBytes = BitConverter.GetBytes(777777);
                var task = Task.Run(() => { while (!cts.IsCancellationRequested) { WriteProcessMemory(h, (IntPtr)freezeAddr, freezeBytes, 4, out _); Thread.Sleep(50); } });
                Thread.Sleep(150);
                _ = SendChild(child, "SETR 10 123456");
                Thread.Sleep(350);
                var frozen = SendChild(child, "GETR 10");
                cts.Cancel();
                try { task.Wait(2000); } catch { }
                _ = SendChild(child, "SETR 10 765432");
                Thread.Sleep(300);
                var afterStop = SendChild(child, "GETR 10");
                _ = SendChild(child, "SETR 10 1020");
                report["m1FreezeValue"] = frozen; report["m1FreezeAfterStop"] = afterStop;
                Check("m1_freeze_covers_child_write", frozen == "777777", "child read during freeze=" + frozen);
                Check("m1_freeze_stops", afterStop == "765432", "child read after freeze stop=" + afterStop);
            }
            // ── M2 余项：全进程范围化未知初值（带候选/字节上限）、只读句柄写拒绝、退出后恢复失败安全 ──
            // 1) 全进程范围化未知初值：范围 [123456000,123457000]（含 MagicInt 123456789），候选上限 5000
            var fr = ScanRangeInts(h, 123456000, 123457000, 5000, 256L * 1024 * 1024);
            var frKnown = fr.Candidates.Any(c => c.addr == intsAddr && c.value == MagicInt);
            report["m2FullRangeCandidates"] = fr.Candidates.Count; report["m2FullRangeRegions"] = fr.Regions; report["m2FullRangeScannedBytes"] = fr.ScannedBytes; report["m2FullRangeTruncated"] = fr.Truncated;
            Check("m2_full_process_unknown_range", frKnown && fr.Candidates.Count >= 1, "candidates=" + fr.Candidates.Count + " known=0x" + intsAddr.ToString("X") + " regions=" + fr.Regions + " scanned=" + fr.ScannedBytes);
            // 2) 子进程改 ints[0] 123456789→123456790（仍在范围内），对上次候选做 changed 过滤
            _ = SendChild(child, "SETI 0 123456790");
            var frChanged = new List<long>();
            foreach (var (addr, oldVal) in fr.Candidates) if (ReadInt32(h, addr, out var now2) && now2 != oldVal) frChanged.Add(addr);
            var frChangedHas = frChanged.Contains(intsAddr);
            _ = SendChild(child, "SETI 0 " + MagicInt.ToString(CultureInfo.InvariantCulture));
            report["m2FullRangeChanged"] = frChanged.Count;
            Check("m2_full_process_unknown_filter_changed", frChangedHas, "changed=" + frChanged.Count + " knownIncluded=" + frChangedHas);
            // 3) 候选上限：宽范围 [1,2000000000] cap=1000 → 恰 1000 个且 truncated=true
            var capped = ScanRangeInts(h, 1, 2000000000, 1000, 256L * 1024 * 1024);
            report["m2CappedCount"] = capped.Candidates.Count; report["m2CappedTruncated"] = capped.Truncated;
            Check("m2_full_process_candidate_cap", capped.Candidates.Count == 1000 && capped.Truncated, "candidates=" + capped.Candidates.Count + " truncated=" + capped.Truncated);
            // 4) 字节预算：1MB 上限扫描 → scannedBytes<=1MB 且 truncated=true
            var capScan = Scan(h, 1L * 1024 * 1024);
            report["m2CappedScanBytes"] = capScan.ScannedBytes; report["m2CappedScanTruncated"] = capScan.TruncatedByCap;
            Check("m2_scan_byte_budget", capScan.ScannedBytes <= 1L * 1024 * 1024 && capScan.TruncatedByCap, "scanned=" + capScan.ScannedBytes + " truncated=" + capScan.TruncatedByCap);
            // 5) 只读句柄：读成功、写被拒（返回 false，不抛异常）
            var hRo = OpenProcess(0x0400 | 0x0010, false, pid);
            var roRead = hRo != IntPtr.Zero && ReadInt32(hRo, intsAddr, out var roVal) && roVal == MagicInt;
            var roWrite = hRo != IntPtr.Zero && WriteBytes(hRo, intsAddr, BitConverter.GetBytes(1));
            if (hRo != IntPtr.Zero) CloseHandle(hRo);
            report["m2ReadOnlyHandle"] = "0x" + hRo.ToInt64().ToString("X"); report["m2ReadOnlyReadOk"] = roRead; report["m2ReadOnlyWriteOk"] = roWrite;
            Check("m2_readonly_handle_write_denied", hRo != IntPtr.Zero && roRead && !roWrite, "handle=0x" + hRo.ToInt64().ToString("X") + " read=" + roRead + " write=" + roWrite);
            report["scanElapsedMs"] = sw.ElapsedMilliseconds;
            // 6) 子进程退出后的安全失败（不崩溃/不抛异常）：强制结束子进程后读/写应返回 false
            try { child.Kill(true); child.WaitForExit(3000); } catch { }
            var readAfterExit = ReadBytes(h, intsAddr, 4, out _);
            var writeAfterExit = WriteBytes(h, intsAddr, BitConverter.GetBytes(1));
            report["m1ReadAfterChildExit"] = readAfterExit; report["m1WriteAfterChildExit"] = writeAfterExit;
            Check("m1_safe_fail_after_child_exit", !readAfterExit && !writeAfterExit, "read=" + readAfterExit + " write=" + writeAfterExit);
            // 7) 子进程退出后尝试用写日志恢复原始字节：全部失败、无异常
            var restoredAfterExit = 0;
            for (var i = journal.Count - 1; i >= 0; i--) if (WriteBytes(h, journal[i].addr, journal[i].original)) restoredAfterExit++;
            report["m2RestoreAfterChildExit"] = restoredAfterExit;
            Check("m2_restore_after_child_exit_fails_safely", restoredAfterExit == 0, "restored=" + restoredAfterExit + " entries=" + journal.Count);
            return Finish(report, checks, outPath, sw, 0);
        }
        catch (Exception ex)
        {
            report["error"] = ex.GetType().Name + ": " + ex.Message;
            Check("no_exception", false, report["error"]!.ToString()!);
            return Finish(report, checks, outPath, sw, 1);
        }
        finally
        {
            try { if (child is not null && !child.HasExited) { child.StandardInput.WriteLine("QUIT"); child.StandardInput.Flush(); if (!child.WaitForExit(3000)) child.Kill(true); } } catch { }
            try { if (h != IntPtr.Zero) CloseHandle(h); } catch { }
            try { child?.Dispose(); } catch { }
        }
    }

    private static string SendChild(Process child, string cmd)
    {
        child.StandardInput.WriteLine(cmd);
        child.StandardInput.Flush();
        return (child.StandardOutput.ReadLine() ?? "").Trim();
    }

    private static int Finish(Dictionary<string, object?> report, List<Dictionary<string, object?>> checks, string? outPath, Stopwatch sw, int exitCode)
    {
        var ok = checks.All(c => (bool)c["ok"]!);
        report["checks"] = checks; report["ok"] = ok; report["passCount"] = checks.Count(c => (bool)c["ok"]!); report["checkCount"] = checks.Count; report["elapsedMs"] = sw.ElapsedMilliseconds; report["exitCode"] = ok ? 0 : 1;
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, json + "\n", new UTF8Encoding(false));
        Console.WriteLine("=== G3.6-A MemScan M0+M1+M2 ===");
        foreach (var c in checks) Console.WriteLine((c["ok"] is true ? "PASS " : "FAIL ") + c["name"] + " :: " + c["detail"]);
        Console.WriteLine($"RESULT ok={ok} passed={report["passCount"]}/{report["checkCount"]} regions={report.GetValueOrDefault("regions")} scannedBytes={report.GetValueOrDefault("scannedBytes")} intHits={report.GetValueOrDefault("intHits")} floatHits={report.GetValueOrDefault("floatHits")} doubleHits={report.GetValueOrDefault("doubleHits")} elapsedMs={sw.ElapsedMilliseconds}");
        return ok ? 0 : 1;
    }

    internal sealed class ScanResult
    {
        public int Regions; public long ScannedBytes; public bool TruncatedByCap;
        public List<long> IntHits = new(); public List<long> FloatHits = new(); public List<long> DoubleHits = new();
    }

    internal sealed class RangeScan
    {
        public int Regions; public long ScannedBytes; public bool Truncated; public List<(long addr, int value)> Candidates = new();
    }

    /// <summary>M2：全进程范围化未知初值候选（int32 in [minV,maxV]，MEM_PRIVATE+MEM_IMAGE 可读非 GUARD；候选/字节上限；Truncated=达到任一上限）。</summary>
    private static RangeScan ScanRangeInts(IntPtr h, int minV, int maxV, int maxCandidates, long maxBytes)
    {
        var r = new RangeScan();
        ulong addr = 0; const ulong maxUser = 0x7FFFFFFFFFFFUL;
        var buf = new byte[4 * 1024 * 1024];
        var stop = false;
        while (addr < maxUser && !stop)
        {
            if (VirtualQueryEx(h, (IntPtr)(long)addr, out var mbi, (nuint)Marshal.SizeOf<MemBasicInfo64>()) == 0) break;
            var baseAddr = mbi.BaseAddress; var size = mbi.RegionSize;
            if (size == 0) break;
            var next = baseAddr + size;
            if (next <= baseAddr) break;
            var prot = mbi.Protect & 0xFF;
            var readable = (mbi.Protect & 0x100) == 0 && (prot == 0x02 || prot == 0x04 || prot == 0x08 || prot == 0x20 || prot == 0x40 || prot == 0x80);
            if (mbi.State == 0x1000 && (mbi.Type == 0x20000 || mbi.Type == 0x1000000) && readable)
            {
                if (r.ScannedBytes >= maxBytes) { r.Truncated = true; stop = true; break; }
                r.Regions++;
                ulong off = 0;
                while (off < size && r.ScannedBytes < maxBytes && !stop)
                {
                    var chunk = (int)Math.Min((ulong)buf.Length, Math.Min(size - off, (ulong)(maxBytes - r.ScannedBytes)));
                    chunk &= ~7;
                    if (chunk < 8) break;
                    if (!ReadProcessMemory(h, (IntPtr)(long)(baseAddr + off), buf, (nuint)chunk, out var read) || read == 0)
                    {
                        off += 4096; continue;
                    }
                    var n = (int)read;
                    r.ScannedBytes += n;
                    for (var i = 0; i + 4 <= n; i += 4)
                    {
                        var v = BitConverter.ToInt32(buf, i);
                        if (v >= minV && v <= maxV)
                        {
                            r.Candidates.Add(((long)(baseAddr + off + (ulong)i), v));
                            if (r.Candidates.Count >= maxCandidates) { r.Truncated = true; stop = true; break; }
                        }
                    }
                    off += (ulong)chunk;
                }
            }
            addr = next;
        }
        return r;
    }

    private static ScanResult Scan(IntPtr h, long maxBytes)
    {
        var r = new ScanResult();
        ulong addr = 0; const ulong maxUser = 0x7FFFFFFFFFFFUL;
        var buf = new byte[4 * 1024 * 1024];
        while (addr < maxUser)
        {
            if (VirtualQueryEx(h, (IntPtr)(long)addr, out var mbi, (nuint)Marshal.SizeOf<MemBasicInfo64>()) == 0) break;
            var baseAddr = mbi.BaseAddress; var size = mbi.RegionSize;
            if (size == 0) break;
            var next = baseAddr + size;
            if (next <= baseAddr) break;
            var prot = mbi.Protect & 0xFF;
            var readable = (mbi.Protect & 0x100) == 0 && (prot == 0x02 || prot == 0x04 || prot == 0x08 || prot == 0x20 || prot == 0x40 || prot == 0x80);
            // M2：同时扫描 MEM_PRIVATE(0x20000) 与 MEM_IMAGE(0x1000000) 的可读非 GUARD 区域（x86 静态数据位于模块数据段；x64 .NET 数组在 MEM_PRIVATE）
            if (mbi.State == 0x1000 && (mbi.Type == 0x20000 || mbi.Type == 0x1000000) && readable)
            {
                if (r.ScannedBytes >= maxBytes) { r.TruncatedByCap = true; }
                else
                {
                    r.Regions++;
                    ulong off = 0;
                    while (off < size && r.ScannedBytes < maxBytes)
                    {
                        var chunk = (int)Math.Min((ulong)buf.Length, Math.Min(size - off, (ulong)(maxBytes - r.ScannedBytes)));
                        chunk &= ~7;
                        if (chunk < 8) break;
                        if (!ReadProcessMemory(h, (IntPtr)(long)(baseAddr + off), buf, (nuint)chunk, out var read) || read == 0)
                        {
                            off += 4096; continue;
                        }
                        var n = (int)read;
                        r.ScannedBytes += n;
                        for (var i = 0; i + 4 <= n; i += 4)
                        {
                            var v = BitConverter.ToInt32(buf, i);
                            if (v == MagicInt && r.IntHits.Count < MaxHits) r.IntHits.Add((long)(baseAddr + off + (ulong)i));
                            if (v == MagicFloatBits && r.FloatHits.Count < MaxHits) r.FloatHits.Add((long)(baseAddr + off + (ulong)i));
                        }
                        for (var i = 0; i + 8 <= n; i += 8)
                        {
                            if (BitConverter.ToInt64(buf, i) == MagicDoubleBits && r.DoubleHits.Count < MaxHits) r.DoubleHits.Add((long)(baseAddr + off + (ulong)i));
                        }
                        off += (ulong)chunk;
                    }
                }
            }
            addr = next;
        }
        return r;
    }

    private static bool ReadInt32(IntPtr h, long addr, out int value)
    {
        value = 0;
        if (!ReadBytes(h, addr, 4, out var b)) return false;
        value = BitConverter.ToInt32(b, 0);
        return true;
    }

    private static bool ReadBytes(IntPtr h, long addr, int len, out byte[] bytes)
    {
        bytes = new byte[len];
        return ReadProcessMemory(h, (IntPtr)addr, bytes, (nuint)len, out var read) && read == (nuint)len;
    }

    private static bool WriteBytes(IntPtr h, long addr, byte[] bytes)
    {
        return WriteProcessMemory(h, (IntPtr)addr, bytes, (nuint)bytes.Length, out var written) && written == (nuint)bytes.Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemBasicInfo64
    {
        public ulong BaseAddress; public ulong AllocationBase; public uint AllocationProtect; public uint Alignment1;
        public ulong RegionSize; public uint State; public uint Protect; public uint Type; public uint Alignment2;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nuint VirtualQueryEx(IntPtr hProcess, IntPtr lpAddress, out MemBasicInfo64 lpBuffer, nuint dwLength);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesRead);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);
}
