using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GTBox.App;

Console.OutputEncoding = new UTF8Encoding(false);
var work = Path.Combine(Path.GetTempPath(), "gtbox-selftest-lock-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
try
{
    var read = typeof(SelfTest).GetMethod("ReadAllBytesRetry", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("找不到 SelfTest.ReadAllBytesRetry");
    var write = typeof(SelfTest).GetMethod("WriteAllBytesRetry", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("找不到 SelfTest.WriteAllBytesRetry");
    var readPath = Path.Combine(work, "read.json");
    var writePath = Path.Combine(work, "write.json");
    var original = Encoding.UTF8.GetBytes("{\"term\":\"勇者\"}");
    var replacement = Encoding.UTF8.GetBytes("{\"term\":\"英雄\"}");
    File.WriteAllBytes(readPath, original);
    File.WriteAllBytes(writePath, original);

    static Exception Unwrap(Exception ex) => ex is TargetInvocationException tie && tie.InnerException is not null ? tie.InnerException : ex;
    static bool IsShareLock(Exception ex) => ex is IOException && ((ex.HResult & 0xFFFF) is 32 or 33);

    // 1) 短暂独占锁（约180ms）→ 修复前直接读抛共享冲突；retry等待释放后读取成功。
    using (var acquired = new ManualResetEventSlim(false))
    using (var release = new ManualResetEventSlim(false))
    {
        var holder = Task.Run(() =>
        {
            using var fs = new FileStream(readPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            acquired.Set();
            release.Wait(TimeSpan.FromSeconds(5));
        });
        Require(acquired.Wait(TimeSpan.FromSeconds(5)), "读锁持有线程未就绪");
        var directSw = Stopwatch.StartNew();
        Exception? directEx = null;
        try { File.ReadAllBytes(readPath); } catch (Exception ex) { directEx = ex; }
        directSw.Stop();
        Require(directEx is not null && IsShareLock(directEx), $"修复前直接读应立刻共享冲突，实际 {directEx}");
        Console.WriteLine($"BASELINE 直接 File.ReadAllBytes 持锁读取: {directEx!.GetType().Name} HResult=0x{directEx.HResult:X8} elapsed={directSw.ElapsedMilliseconds}ms msg={directEx.Message}");
        _ = Task.Run(async () => { await Task.Delay(180); release.Set(); });
        var sw = Stopwatch.StartNew();
        object? result = null;
        Exception? retryEx = null;
        try { result = read.Invoke(null, new object[] { readPath, 6, 60 }); } catch (Exception ex) { retryEx = Unwrap(ex); }
        sw.Stop();
        release.Set();
        holder.Wait(TimeSpan.FromSeconds(5));
        Require(retryEx is null && result is byte[] bytes && bytes.AsSpan().SequenceEqual(original),
            $"短暂锁释放后重试读取失败 ex={retryEx}");
        Require(sw.ElapsedMilliseconds >= 100, $"重试读取耗时过短，未实际跨越持锁窗口 elapsed={sw.ElapsedMilliseconds}ms");
        Console.WriteLine($"PASS 短暂读锁(约180ms)释放: ReadAllBytesRetry 读到 {((byte[])result!).Length}B, 等待/总耗时={sw.ElapsedMilliseconds}ms");
    }

    // 2) 短暂独占锁 → 恢复写（WriteAllBytesRetry）等待释放后成功写入。
    using (var acquired = new ManualResetEventSlim(false))
    using (var release = new ManualResetEventSlim(false))
    {
        var holder = Task.Run(() =>
        {
            using var fs = new FileStream(writePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            acquired.Set();
            release.Wait(TimeSpan.FromSeconds(5));
        });
        Require(acquired.Wait(TimeSpan.FromSeconds(5)), "写锁持有线程未就绪");
        Exception? directEx = null;
        try { File.WriteAllBytes(writePath, replacement); } catch (Exception ex) { directEx = ex; }
        Require(directEx is not null && IsShareLock(directEx), $"修复前直接写应共享冲突，实际 {directEx}");
        Console.WriteLine($"BASELINE 直接 File.WriteAllBytes 持锁写入: {directEx!.GetType().Name} HResult=0x{directEx.HResult:X8}");
        _ = Task.Run(async () => { await Task.Delay(180); release.Set(); });
        var sw = Stopwatch.StartNew();
        Exception? retryEx = null;
        try { write.Invoke(null, new object[] { writePath, replacement, 6, 60 }); } catch (Exception ex) { retryEx = Unwrap(ex); }
        sw.Stop();
        release.Set();
        holder.Wait(TimeSpan.FromSeconds(5));
        Require(retryEx is null && File.ReadAllBytes(writePath).AsSpan().SequenceEqual(replacement),
            $"短暂锁释放后重试写入失败 ex={retryEx}");
        Require(sw.ElapsedMilliseconds >= 100, $"重试写入耗时过短 elapsed={sw.ElapsedMilliseconds}ms");
        Console.WriteLine($"PASS 短暂写锁(约180ms)释放: WriteAllBytesRetry 写入成功, 等待/总耗时={sw.ElapsedMilliseconds}ms");
    }

    // 3) 持续独占锁超过预算 → 读/写助手最终都抛原始共享冲突，不吞错、不改文件。
    Exception? writePerm = null;
    var sw2 = new Stopwatch();
    using (var held = new FileStream(readPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var sw = Stopwatch.StartNew();
        Exception? readPerm = null;
        try { read.Invoke(null, new object[] { readPath, 6, 60 }); } catch (Exception ex) { readPerm = Unwrap(ex); }
        sw.Stop();
        Require(readPerm is not null && IsShareLock(readPerm), $"持续读锁应最终抛出共享冲突，实际 {readPerm}");
        Require(sw.ElapsedMilliseconds >= 240 && sw.ElapsedMilliseconds < 2000,
            $"持续读锁重试预算异常 elapsed={sw.ElapsedMilliseconds}ms");
        Console.WriteLine($"PASS 持续读锁超过预算: 最终抛出 {readPerm!.GetType().Name} HResult=0x{readPerm.HResult:X8} elapsed={sw.ElapsedMilliseconds}ms (6次×60ms)");

        sw2.Start();
        try { write.Invoke(null, new object[] { readPath, replacement, 6, 60 }); } catch (Exception ex) { writePerm = Unwrap(ex); }
        sw2.Stop();
        Require(writePerm is not null && IsShareLock(writePerm), $"持续写锁应最终抛出共享冲突，实际 {writePerm}");
        Require(sw2.ElapsedMilliseconds >= 240 && sw2.ElapsedMilliseconds < 2000,
            $"持续写锁重试预算异常 elapsed={sw2.ElapsedMilliseconds}ms");
    }
    Require(File.ReadAllBytes(readPath).AsSpan().SequenceEqual(original), "持续锁失败后原文被更改");
    Console.WriteLine($"PASS 持续写锁超过预算: 最终抛出 {writePerm!.GetType().Name} HResult=0x{writePerm.HResult:X8} elapsed={sw2.ElapsedMilliseconds}ms (6次×60ms), 原文未改");

    // 4) 非共享锁类 IO 错误（文件不存在）不重试、立即抛出。
    var missing = Path.Combine(work, "missing.json");
    var swMissing = Stopwatch.StartNew();
    Exception? missingEx = null;
    try { read.Invoke(null, new object[] { missing, 6, 60 }); } catch (Exception ex) { missingEx = Unwrap(ex); }
    swMissing.Stop();
    Require(missingEx is FileNotFoundException && !IsShareLock(missingEx) && swMissing.ElapsedMilliseconds < 200,
        $"非共享冲突不应重试 missingEx={missingEx} elapsed={swMissing.ElapsedMilliseconds}ms");
    Console.WriteLine($"PASS 非共享类 IO 错误: {missingEx!.GetType().Name} 不重试, elapsed={swMissing.ElapsedMilliseconds}ms");
    Console.WriteLine("ALL PASS: transient lock read/write retry, permanent lock rethrow, non-share error no-retry.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("FAIL: " + ex);
    return 1;
}
finally
{
    try { Directory.Delete(work, true); } catch { }
}

static void Require(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}
