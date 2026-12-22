using System.Diagnostics;
using System.IO;
using System.Text;

namespace GTBox.App;

public static partial class SelfTest
{
    // shortcut: 只覆盖外部 AV/索引器短暂持有 glossary.json 的共享/锁冲突（最多 5 次重试×60ms）；若常见持锁超过约 300ms，应改为测试层文件所有权或更长预算。
    private static byte[] ReadAllBytesRetry(string path, int attempts = 6, int delayMs = 60)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return File.ReadAllBytes(path); }
            catch (IOException ex) when (attempt < attempts && IsTransientShareLock(ex))
            {
                Thread.Sleep(delayMs);
            }
        }
    }

    private static void WriteAllBytesRetry(string path, byte[] bytes, int attempts = 6, int delayMs = 60)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { File.WriteAllBytes(path, bytes); return; }
            catch (IOException ex) when (attempt < attempts && IsTransientShareLock(ex))
            {
                Thread.Sleep(delayMs);
            }
        }
    }

    // ERROR_SHARING_VIOLATION=32 / ERROR_LOCK_VIOLATION=33；其余 IO 错误不重试，原样抛出。
    private static bool IsTransientShareLock(IOException ex) => (ex.HResult & 0xFFFF) is 32 or 33;

    /// <summary>验证 glossary 备份读/恢复写助手：短暂 FileShare.None 释放后可读写；持续锁到预算仍抛，且不自锁死。</summary>
    private static void TestGlossaryIoRetry(string root)
    {
        var dir = Path.Combine(root, "GlossaryIoRetry");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        var readPath = Path.Combine(dir, "read.json");
        var writePath = Path.Combine(dir, "write.json");
        var utf8 = new UTF8Encoding(false);
        var original = utf8.GetBytes("{\"term\":\"勇者\"}");
        var replacement = utf8.GetBytes("{\"term\":\"英雄\"}");
        File.WriteAllBytes(readPath, original);
        File.WriteAllBytes(writePath, original);
        var directBlocked = false;
        var transientRead = false;
        var transientWrite = false;
        var readElapsed = -1L;
        var writeElapsed = -1L;
        var permanentReadThrew = false;
        var permanentWriteThrew = false;
        var intactAfterFailedWrite = false;
        try
        {
            using (var acquired = new ManualResetEventSlim(false))
            {
                var holder = Task.Run(() =>
                {
                    using var fs = new FileStream(readPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    acquired.Set();
                    Thread.Sleep(220);
                });
                acquired.Wait();
                try { File.ReadAllBytes(readPath); }
                catch (IOException ex) when (IsTransientShareLock(ex)) { directBlocked = true; }
                var sw = Stopwatch.StartNew();
                var got = ReadAllBytesRetry(readPath);
                readElapsed = sw.ElapsedMilliseconds;
                holder.Wait();
                transientRead = got.AsSpan().SequenceEqual(original);
            }
            using (var acquired = new ManualResetEventSlim(false))
            {
                var holder = Task.Run(() =>
                {
                    using var fs = new FileStream(writePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    acquired.Set();
                    Thread.Sleep(220);
                });
                acquired.Wait();
                var sw = Stopwatch.StartNew();
                WriteAllBytesRetry(writePath, replacement);
                writeElapsed = sw.ElapsedMilliseconds;
                holder.Wait();
                transientWrite = File.ReadAllBytes(writePath).AsSpan().SequenceEqual(replacement);
            }
            using (var held = new FileStream(readPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                try { ReadAllBytesRetry(readPath, attempts: 3, delayMs: 20); }
                catch (IOException ex) when (IsTransientShareLock(ex)) { permanentReadThrew = true; }
                try { WriteAllBytesRetry(readPath, replacement, attempts: 3, delayMs: 20); }
                catch (IOException ex) when (IsTransientShareLock(ex)) { permanentWriteThrew = true; }
            }
            intactAfterFailedWrite = File.ReadAllBytes(readPath).AsSpan().SequenceEqual(original);
            File.Delete(readPath);
            File.Delete(writePath);
        }
        catch (Exception ex)
        {
            Check("术语备份I/O重试：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
            return;
        }
        Check("术语备份I/O重试：共享锁短暂释放后读写成功，锁到预算仍抛且不改文件",
            directBlocked && transientRead && transientWrite && readElapsed >= 100 && writeElapsed >= 100 &&
            permanentReadThrew && permanentWriteThrew && intactAfterFailedWrite,
            $"directBlocked={directBlocked} read={transientRead}/{readElapsed}ms write={transientWrite}/{writeElapsed}ms " +
            $"permReadThrew={permanentReadThrew} permWriteThrew={permanentWriteThrew} intact={intactAfterFailedWrite}");
    }
}
