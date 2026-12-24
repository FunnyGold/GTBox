using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>备份占用统计。</summary>
public sealed record BackupUsage(int Count, long UniqueBytes, long TotalBytes)
{
    public string SizeText => FormatBytes(UniqueBytes);
    public string TotalSizeText => FormatBytes(TotalBytes);
    public string Summary => $"{Count} 份 · 去重后 {SizeText}" + (TotalBytes > UniqueBytes ? $"（含清单 {FormatBytes(TotalBytes - UniqueBytes)}）" : "");

    private static string FormatBytes(long b) => b switch
    {
        >= 1024L * 1024 * 1024 => $"{b / 1024.0 / 1024 / 1024:0.##} GB",
        >= 1024L * 1024 => $"{b / 1024.0 / 1024:0.#} MB",
        >= 1024 => $"{b / 1024.0:0.#} KB",
        _ => b + " B"
    };
}

public sealed class BackupService
{
    /// <summary>Round106：统一规范化回写备份 Id（复用已有 IsValidBackupId；off 模式 Create 返回空 Id，不得当有效备份/写入 LastPatchBackupId）。</summary>
    public static string? NormalizeBackupId(string? id) => IsValidBackupId(id) ? id!.Trim() : null;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>每个游戏最多保留几份（0 = 不自动清理）。回写时自动裁剪最旧的。</summary>
    public int KeepCount { get; set; } = DefaultKeepCount;

    private static int? _defaultKeepCount;

    /// <summary>
    /// 新建实例时的默认保留份数。适配器回写时直接 new BackupService()，不跟界面那个实例共享设置，
    /// 所以默认值必须自己去读设置，否则「备份保留份数」只对界面手动备份生效、回写备份仍按 5 份裁剪。
    /// </summary>
    public static int DefaultKeepCount
    {
        get => _defaultKeepCount ??= ReadSettingsKeepCount();
        set => _defaultKeepCount = value;
    }

    private static int ReadSettingsKeepCount()
    {
        try { return Math.Max(0, SettingsStore.Load().BackupKeepCount); }
        catch (Exception ex)
        {
            Log.Warn("读取备份保留份数失败，改用 5：" + ex.Message);
            return 5;
        }
    }

    // R106：回写备份根随 BackupStorageMode 解析（game→<GameRoot>\.gtbox\patch-backups\<gameId>，appdata→旧目录，off→null）。
    // 回退路径仅作 off 之外的兜底；off 的公开操作入口均先检查 IsPatchBackupDisabled，不读写磁盘。
    private sealed class NoopBackupLockScope : IDisposable { public static readonly NoopBackupLockScope Instance = new(); public void Dispose() { } }
    private static string GameDir(string gameId) => GameStorage.ResolveGameBackupsDir(gameId) ?? Path.Combine(AppPaths.BackupsDir, gameId);
    private static string BlobsDir(string gameId) => Path.Combine(GameDir(gameId), "blobs");
    private static string BlobPath(string gameId, string sha) => Path.Combine(BlobsDir(gameId), sha.ToLowerInvariant());

    // ───────────── 备份根互斥（进程内 + 跨进程） ─────────────
    // High1：Create 先写 blob、后挂清单；若 Prune/GcBlobs/DeleteBackup 在两者之间跑，就会把
    // 「尚未被任何清单引用」的新 blob 当孤儿删掉，随后清单提交成功 → 备份返回成功却无法还原。
    // 因此所有会改动备份（或读取 blob 进行还原）的操作都进入同一临界区：
    //   进程内：静态 Monitor（同进程多线程/多 BackupService 实例互斥，可重入）；
    //   跨进程：备份根下的 .backup.lock 以 FileShare.None 独占打开（不纳入任何游戏的备份列表，
    //           进程退出/崩溃时由操作系统自动释放）。重试等待有超时，避免永久卡死。
    // 锁文件不可创建/不可写时降级为仅进程内互斥并记 Warn 日志（单实例仍可用）。
    private static readonly object BackupLockGate = new();
    private const int BackupLockWaitTimeoutMs = 120_000;
    [ThreadStatic] private static int _backupLockDepth;
    [ThreadStatic] private static string? _backupLockPathHeld;
    [ThreadStatic] private static FileStream? _backupLockStream;

    private sealed class BackupLockScope : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseBackupLock();
        }
    }

    private static IDisposable AcquireBackupLock(string? gameId = null, bool saveArea = false)
    {
        // 锁文件必须与实际读写根一致：回写备份跟随 GameStorage；存档备份仍固定在 SaveBackupsDir。
        var lockRoot = saveArea ? AppPaths.SaveBackupsDir : GameStorage.ResolvePatchBackupsRoot(gameId);
        if (lockRoot is null) return NoopBackupLockScope.Instance; // off：不创建锁文件/备份目录，不进入 Monitor
        var lockPath = Path.GetFullPath(Path.Combine(lockRoot, ".backup.lock"));
        Monitor.Enter(BackupLockGate);
        // 同线程重入（Create → Prune → GcBlobs 等）：只加深度，不重复打开锁文件。
        if (_backupLockDepth > 0)
        {
            if (!string.Equals(_backupLockPathHeld, lockPath, StringComparison.OrdinalIgnoreCase))
            {
                Monitor.Exit(BackupLockGate);
                throw new InvalidOperationException("已持有另一处备份锁，拒绝嵌套获取（可能死锁）");
            }
            _backupLockDepth++;
            return new BackupLockScope();
        }

        FileStream? stream = null;
        try
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!); } catch { }
            var deadline = Environment.TickCount64 + BackupLockWaitTimeoutMs;
            while (true)
            {
                try
                {
                    stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
                    break;
                }
                catch (IOException ex) when (IsLockContention(ex))
                {
                    if (Environment.TickCount64 >= deadline)
                        throw new TimeoutException($"等待备份锁超时（{BackupLockWaitTimeoutMs / 1000} 秒），可能有其它 GTBox 实例正在备份/还原：{lockPath}", ex);
                    Thread.Sleep(25);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    // 备份根不可写/路径不可用：降级为仅进程内互斥，不阻断备份功能（多实例保护失效，明确告警）。
                    Log.Warn("无法创建跨进程备份锁文件，已降级为进程内互斥（其它 GTBox 实例同时备份将不受此锁保护）：" + ex.Message);
                    break;
                }
            }
            _backupLockStream = stream;
            _backupLockPathHeld = lockPath;
            _backupLockDepth = 1;
            return new BackupLockScope();
        }
        catch
        {
            try { stream?.Dispose(); } catch { }
            _backupLockStream = null;
            _backupLockPathHeld = null;
            _backupLockDepth = 0;
            Monitor.Exit(BackupLockGate);
            throw;
        }
    }

    /// <summary>IOException 是否只是"锁文件正被另一实例独占"（可以重试），而不是路径不可写。</summary>
    private static bool IsLockContention(IOException ex)
    {
        var code = ex.HResult & 0xFFFF;
        return code == 32 || code == 33; // ERROR_SHARING_VIOLATION / ERROR_LOCK_VIOLATION
    }

    private static void ReleaseBackupLock()
    {
        if (_backupLockDepth <= 0) return;
        _backupLockDepth--;
        if (_backupLockDepth == 0)
        {
            try { _backupLockStream?.Dispose(); } catch { }
            _backupLockStream = null;
            _backupLockPathHeld = null;
        }
        // 每次 AcquireBackupLock 都执行过一次 Monitor.Enter（含重入），所以每次释放都要配对 Exit 一次；
        // 只有最外层释放时才关闭文件流。之前只在最外层 Exit 会导致重入后 Monitor 递归计数不归零、锁永不释放。
        Monitor.Exit(BackupLockGate);
    }

    public BackupManifest Create(GameEntry game, IEnumerable<string> relativeFiles, string kind = "patch", string note = "")
    {
        if (GameStorage.IsPatchBackupDisabled)
        {
            // off：不生成历史备份、不创建目录；返回空清单（Id 为空），写回流程继续，不崩。
            Log.Warn("回写备份存储已关闭（BackupStorageMode=off），本次不创建历史备份；游戏文件写回/冲突副本保护继续执行");
            return new BackupManifest { GameId = game.Id, GameTitle = game.DisplayTitle, Kind = kind, Note = note };
        }
        // 从读源文件到 blob 落盘、清单原子提交、以及随后的裁剪，全程持有备份根互斥锁。
        using var _backupLock = AcquireBackupLock(game.Id);
        var manifest = new BackupManifest
        {
            // 与 SaveBackup 同样的坑：只用「秒 + 3 位随机数」时，同一秒内连续备份有概率撞名，
            // 撞上会互相覆盖清单（自测里偶发过一次）。改成秒 + 6 位 GUID 片段。
            Id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6],
            GameId = game.Id,
            GameTitle = game.DisplayTitle,
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            Kind = kind,
            Note = note
        };

        // 1) 先算哈希（内容寻址的基础）
        foreach (var rel in relativeFiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var src = SafeCombine(game.RootDir, rel);
            if (src is null) { Log.Warn("备份跳过（路径不合法）：" + rel); continue; }
            if (!File.Exists(src)) { Log.Warn("备份跳过（文件不存在）：" + rel); continue; }

            var info = new FileInfo(src);
            string sha;
            try
            {
                using var fs = File.OpenRead(src);
                sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"备份失败：{rel}（读取失败：{ex.Message}）", ex);
            }
            manifest.Entries.Add(new BackupFileEntry { Path = rel.Replace('\\', '/'), Sha256 = sha, Size = info.Length });
            manifest.Files.Add(rel.Replace('\\', '/'));
        }

        // 一个文件都没备份上，就不能假装备份成功——调用方看到异常会中止写回
        if (manifest.Entries.Count == 0)
            throw new InvalidOperationException("备份失败：没有任何文件被复制（路径可能不在游戏目录里）");

        // 2) 内容完全一样的备份直接复用，不重复占盘
        var signature = Signature(manifest);
        foreach (var existing in List(game.Id))
        {
            if (existing.Entries.Count > 0 && Signature(existing) == signature)
            {
                // 复用前必须确认 blob 还在、长度对得上、SHA-256 也一致（High1/M1：同长度损坏不能当有效备份）
                if (BlobsIntact(game.Id, existing))
                {
                    existing.Deduplicated = true;
                    Log.Info($"备份内容未变化，复用已有备份 {existing.Id}（{existing.Entries.Count} 个文件）");
                    return existing;
                }
                Log.Warn($"备份 {existing.Id} 清单与本次相同，但 blob 缺失/长度或哈希不符，重新写入");
            }
        }

        // 3) 写 blob（已存在且大小与 SHA-256 都正确才复用）+ 清单
        var dir = Path.Combine(GameDir(game.Id), manifest.Id);
        Directory.CreateDirectory(dir);
        var blobs = BlobsDir(game.Id);
        Directory.CreateDirectory(blobs);
        foreach (var e in manifest.Entries)
        {
            var dst = BlobPath(game.Id, e.Sha256);
            var src = SafeCombine(game.RootDir, e.Path);
            if (src is null || !File.Exists(src))
                throw new InvalidOperationException($"备份失败：{e.Path}（文件已消失）");

            if (File.Exists(dst))
            {
                // M1：只验长度不够——同长度损坏的 blob 直接沿用会让本次备份返回成功但无法还原。
                if (BlobMatches(dst, e.Sha256, e.Size)) continue;
                Log.Warn($"备份 blob 长度或哈希与清单不符，重新写入：{e.Sha256}");
            }

            // 先写临时文件再原子替换：中途被杀不会留下半截 blob；临时名唯一，避免并发写入者争抢。
            var tmp = dst + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
            try
            {
                File.Copy(src, tmp, true);
                // 复制后再验一遍：源文件可能在"先算哈希"与"复制"之间被改写，或复制本身出错。
                // 不把校验不过的 blob 换上去，直接失败——宁可不返回备份，也不返回一个还原不了的备份。
                if (!BlobMatches(tmp, e.Sha256, e.Size))
                    throw new IOException("复制后的 blob 大小或 SHA-256 与清单不符（源文件可能已变化，或磁盘写入异常）");
                File.Move(tmp, dst, true);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw new InvalidOperationException($"备份失败：{e.Path}（{ex.Message}）", ex);
            }
        }

        var manifestPath = Path.Combine(dir, "manifest.json");
        var manifestTmp = manifestPath + ".tmp";
        File.WriteAllText(manifestTmp, JsonSerializer.Serialize(manifest, Options), new UTF8Encoding(false));
        File.Move(manifestTmp, manifestPath, true);
        Log.Info($"已备份 {manifest.Entries.Count} 个文件 → {dir}（去重后 {new BackupUsage(1, manifest.UniqueBytes, manifest.UniqueBytes).SizeText}）");

        if (KeepCount > 0) Prune(game.Id, KeepCount);
        return manifest;
    }

    /// <summary>清单引用的 blob 是否都还在、长度与 SHA-256 是否与清单一致。</summary>
    private static bool BlobsIntact(string gameId, BackupManifest m)
    {
        foreach (var e in m.Entries)
        {
            if (string.IsNullOrEmpty(e.Sha256)) return false;
            if (!BlobMatches(BlobPath(gameId, e.Sha256), e.Sha256, e.Size)) return false;
        }
        return true;
    }

    /// <summary>blob 是否存在、长度等于期望值且 SHA-256 与内容寻址文件名一致；任何读失败都按不匹配处理。</summary>
    private static bool BlobMatches(string path, string expectedSha256, long expectedSize)
    {
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists || fi.Length != expectedSize) return false;
            var (sha, _) = HashFile(path);
            return string.Equals(sha, expectedSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>读文件内容并返回小写 SHA-256 与实际读取到的字节数。</summary>
    private static (string sha, long length) HashFile(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var length = fs.Length;
        var sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
        return (sha, length);
    }

    /// <summary>备份内容指纹：路径 + SHA-256 排序后拼接。</summary>
    private static string Signature(BackupManifest m)
    {
        var parts = m.Entries
            .Select(e => e.Path.ToLowerInvariant() + "|" + e.Sha256.ToLowerInvariant())
            .OrderBy(s => s, StringComparer.Ordinal);
        return string.Join("\n", parts);
    }

    public List<BackupManifest> List(string gameId) => ListCore(gameId, out _);

    /// <summary>列清单；<paramref name="parseFailed"/> 为 true 表示有清单损坏（调用方据此避免误删 blob）。</summary>
    private static List<BackupManifest> ListCore(string gameId, out bool parseFailed)
    {
        parseFailed = false;
        var result = new List<BackupManifest>();
        if (GameStorage.IsPatchBackupDisabled) return result;
        var dir = GameDir(gameId);
        if (!Directory.Exists(dir)) return result;
        foreach (var sub in Directory.GetDirectories(dir))
        {
            if (Path.GetFileName(sub).Equals("blobs", StringComparison.OrdinalIgnoreCase)) continue;
            var mf = Path.Combine(sub, "manifest.json");
            if (!File.Exists(mf)) continue;
            try
            {
                var m = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(mf), Options);
                if (m == null)
                {
                    parseFailed = true;
                    Log.Warn("备份清单为空：" + mf);
                    continue;
                }
                // L3：清单 Id 必须等于它所在目录名（单个合法路径段）。Id 为空/被篡改的清单不能进入列表，
                // 否则界面拿它去删除会 Path.Combine(GameDir, "") == GameDir（误删整个游戏备份根）。
                var dirName = Path.GetFileName(sub);
                if (string.IsNullOrEmpty(m.Id) || !string.Equals(m.Id, dirName, StringComparison.Ordinal))
                {
                    parseFailed = true;
                    Log.Warn($"备份清单 Id（{m.Id}）与所在目录（{dirName}）不一致，忽略该条目：" + mf);
                    continue;
                }
                result.Add(m);
            }
            catch
            {
                parseFailed = true;
                Log.Warn("备份清单解析失败：" + mf);
            }
        }
        return result.OrderByDescending(m => m.CreatedAt).ToList();
    }

    /// <param name="onlyPaths">只还原这些相对路径（大小写/分隔符不敏感）；null = 整份还原。</param>
    public (bool ok, string message) Restore(GameEntry game, string backupId, IReadOnlyCollection<string>? onlyPaths = null)
    {
        if (GameStorage.IsPatchBackupDisabled) return (false, "回写备份存储已关闭（off），未执行备份还原");
        using var _backupLock = AcquireBackupLock(game.Id);
        var dir = ResolveBackupDir(game.Id, backupId);
        if (dir is null) return (false, "非法的备份标识");
        var mf = Path.Combine(dir, "manifest.json");
        if (!File.Exists(mf)) return (false, "找不到备份清单");
        BackupManifest? m;
        try { m = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(mf), Options); }
        catch (Exception ex) { return (false, "备份清单损坏：" + ex.Message); }
        if (m is null) return (false, "备份清单为空");

        int restored = 0, missing = 0, failed = 0, total = 0;
        var errors = new List<string>();
        var legacyFiles = Path.Combine(dir, "files");
        var only = onlyPaths is null || onlyPaths.Count == 0 ? null
            : new HashSet<string>(onlyPaths.Select(NormalizeRel), StringComparer.OrdinalIgnoreCase);

        if (m.Entries.Count > 0)
        {
            foreach (var e in m.Entries)
            {
                // 只还原指定文件时跳过其余（total 只统计本次真正要还原的）
                if (only is not null && !only.Contains(NormalizeRel(e.Path))) continue;
                try
                {
                    var src = BlobPath(game.Id, e.Sha256);
                    if (!File.Exists(src)) src = SafeCombine(legacyFiles, e.Path) ?? "";
                    var dst = SafeCombine(game.RootDir, e.Path);
                    if (src.Length == 0 || !File.Exists(src) || dst is null) { missing++; continue; }

                    // 长度对不上清单就不能盖到游戏文件上：多半是写备份时被杀或磁盘满留下的半截文件
                    if (e.Size > 0)
                    {
                        var actual = new FileInfo(src).Length;
                        if (actual != e.Size)
                        {
                            missing++;
                            var bad = $"{e.Path}：备份文件不完整（{actual} / {e.Size} 字节），已跳过";
                            if (errors.Count < 3) errors.Add(bad);
                            Log.Warn("还原跳过：" + bad);
                            continue;
                        }
                    }

                    // 内容校验：blob 文件名就是 sha，但磁盘损坏可能造成「长度一样内容不同」，
                    // 只有哈希对得上才允许覆盖游戏文件（这一步很便宜，游戏 JSON 都不大）。
                    if (!string.IsNullOrEmpty(e.Sha256))
                    {
                        string actualHash;
                        using (var fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read))
                            actualHash = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                        if (!string.Equals(actualHash, e.Sha256.ToLowerInvariant(), StringComparison.Ordinal))
                        {
                            missing++;
                            var bad = $"{e.Path}：备份内容校验失败（SHA-256 不符），已跳过";
                            if (errors.Count < 3) errors.Add(bad);
                            Log.Warn("还原跳过：" + bad);
                            continue;
                        }
                    }

                    total++;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    if (File.Exists(dst)) File.SetAttributes(dst, FileAttributes.Normal);
                    CopyAtomically(src, dst);
                    restored++;
                }
                catch (Exception ex)
                {
                    failed++;
                    if (errors.Count < 3) errors.Add($"{e.Path}：{ex.Message}");
                    Log.Warn("还原文件失败：" + e.Path + " → " + ex.Message);
                }
            }
        }
        else
        {
            foreach (var rel in m.Files)
            {
                total++;
                try
                {
                    var src = SafeCombine(legacyFiles, rel);
                    var dst = SafeCombine(game.RootDir, rel);
                    if (src is null || dst is null || !File.Exists(src)) { missing++; continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    if (File.Exists(dst)) File.SetAttributes(dst, FileAttributes.Normal);
                    CopyAtomically(src, dst);
                    restored++;
                }
                catch (Exception ex)
                {
                    failed++;
                    if (errors.Count < 3) errors.Add($"{rel}：{ex.Message}");
                    Log.Warn("还原文件失败：" + rel + " → " + ex.Message);
                }
            }
        }

        // 缺失/失败都要带出"是哪个文件、为什么"，否则用户只看到「1 个缺失」没法处理
        var detail = errors.Count > 0 ? "（" + string.Join("；", errors.Take(3)) + "）" : "";
        var msg = $"已还原 {restored} 个文件"
                  + (missing > 0 ? $"，{missing} 个备份文件缺失{detail}" : "")
                  + (failed > 0 ? $"，{failed} 个还原失败" + (missing > 0 ? "" : detail) : "");
        Log.Info(msg);
        // 只有"一个不漏、全部成功"才算还原成功；部分还原/零还原都按失败处理
        return (total > 0 && failed == 0 && missing == 0, msg);
    }

    /// <summary>先写临时文件再原子替换，避免中途失败把目标文件截断。</summary>
    private static void CopyAtomically(string src, string dst)
    {
        var tmp = dst + ".gtbox-restore";
        try
        {
            File.Copy(src, tmp, true);
            File.Move(tmp, dst, true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    /// <summary>某游戏备份占用：份数、去重后字节、含清单总字节。</summary>
    public BackupUsage Usage(string gameId)
    {
        var list = List(gameId);
        long blobs = 0;
        if (GameStorage.IsPatchBackupDisabled) return new BackupUsage(0, 0, 0);
        var bd = BlobsDir(gameId);
        if (Directory.Exists(bd))
        {
            foreach (var f in Directory.EnumerateFiles(bd))
            {
                try { blobs += new FileInfo(f).Length; } catch { }
            }
        }
        long total = blobs;
        foreach (var m in list)
        {
            try { total += new FileInfo(Path.Combine(GameDir(gameId), m.Id, "manifest.json")).Length; } catch { }
            // 旧格式（没有 Entries）的备份把 files/ 目录也算进占用
            if (m.Entries.Count == 0)
            {
                var legacy = Path.Combine(GameDir(gameId), m.Id, "files");
                if (Directory.Exists(legacy))
                {
                    foreach (var f in Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories))
                    {
                        try { var len = new FileInfo(f).Length; blobs += len; total += len; } catch { }
                    }
                }
            }
        }
        return new BackupUsage(list.Count, blobs, total);
    }

    /// <summary>删除一份备份（引用计数：没人引用的 blob 才删）。</summary>
    public bool DeleteBackup(string gameId, string backupId)
    {
        if (GameStorage.IsPatchBackupDisabled) return false;
        // L3：backupId 必须是单个非空、无路径分隔符、无 .. 的合法目录段。
        if (!IsValidBackupId(backupId))
        {
            Log.Warn("拒绝删除备份：非法的备份标识");
            return false;
        }
        using var _backupLock = AcquireBackupLock(gameId);
        var dir = ResolveBackupDir(gameId, backupId);
        if (dir is null)
        {
            Log.Warn("拒绝删除备份：备份标识解析越界");
            return false;
        }
        if (!Directory.Exists(dir)) return false;
        try
        {
            Directory.Delete(dir, true);
            GcBlobs(gameId);
            Log.Info("已删除备份 " + backupId);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("删除备份失败 " + backupId + "：" + ex.Message);
            return false;
        }
    }

    /// <summary>清空某游戏的所有回写备份（含 blob）。</summary>
    public bool DeleteAll(string gameId)
    {
        if (GameStorage.IsPatchBackupDisabled) return false;
        using var _backupLock = AcquireBackupLock(gameId);
        var dir = GameDir(gameId);
        if (!Directory.Exists(dir)) return false;
        try
        {
            Directory.Delete(dir, true);
            Log.Info("已清空该游戏的全部备份");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("清空备份失败：" + ex.Message);
            return false;
        }
    }

    /// <summary>删除不再被任何清单引用的 blob。</summary>
    public void GcBlobs(string gameId)
    {
        if (GameStorage.IsPatchBackupDisabled) return;
        // 与 Create/DeleteBackup/Prune 同一把锁：只会在没有"blob 已写但清单尚未提交"的写入者时回收。
        using var _backupLock = AcquireBackupLock(gameId);
        var bd = BlobsDir(gameId);
        if (!Directory.Exists(bd)) return;
        var list = ListCore(gameId, out var parseFailed);
        if (parseFailed)
        {
            // 清单读不出来就不知道哪些 blob 还有用，宁可不删
            Log.Warn("有备份清单解析失败，跳过本次 blob 回收（避免误删仍被引用的文件）");
            return;
        }
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in list)
            foreach (var e in m.Entries)
                referenced.Add(e.Sha256);
        foreach (var f in Directory.EnumerateFiles(bd))
        {
            if (referenced.Contains(Path.GetFileName(f))) continue;
            try { File.Delete(f); } catch { }
        }
        try
        {
            if (!Directory.EnumerateFileSystemEntries(bd).Any()) Directory.Delete(bd);
        }
        catch { }
    }

    public void Prune(string gameId, int keep)
    {
        if (keep <= 0) return;
        if (GameStorage.IsPatchBackupDisabled) return;
        using var _backupLock = AcquireBackupLock(gameId);
        var list = ListCore(gameId, out var parseFailed);
        if (parseFailed)
        {
            Log.Warn("有备份清单解析失败，跳过本次备份裁剪");
            return;
        }
        foreach (var m in list.Skip(keep))
        {
            try { Directory.Delete(Path.Combine(GameDir(gameId), m.Id), true); }
            catch { }
        }
        GcBlobs(gameId);
    }

    /// <summary>backupId 是否为单个合法目录段（非空、非 . / ..、不含路径分隔符或 ..、不含非法文件名字符，且不是保留的 blobs 目录）。</summary>
    private static bool IsValidBackupId(string? backupId)
    {
        if (string.IsNullOrEmpty(backupId)) return false;
        if (!string.Equals(backupId, backupId.Trim(), StringComparison.Ordinal)) return false;
        if (backupId is "." or "..") return false;
        // L4：blobs 是内容寻址存储根，不是备份条目；拒绝所有大小写变体，避免被 DeleteBackup/Restore 当作普通备份目录。
        if (backupId.Equals("blobs", StringComparison.OrdinalIgnoreCase)) return false;
        if (backupId.Contains("..", StringComparison.Ordinal)) return false;
        if (backupId.EndsWith('.')) return false;
        if (backupId.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return false;
        if (backupId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
        return true;
    }

    /// <summary>把 backupId 解析为该游戏备份根的直接子目录；任何越界/非法输入返回 null。</summary>
    private static string? ResolveBackupDir(string gameId, string? backupId)
    {
        if (!IsValidBackupId(backupId)) return null;
        try
        {
            var gameDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(GameDir(gameId)));
            var dir = Path.GetFullPath(Path.Combine(gameDir, backupId!));
            if (!string.Equals(Path.GetDirectoryName(dir), gameDir, StringComparison.OrdinalIgnoreCase)) return null;
            var blobsDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(BlobsDir(gameId)));
            if (string.Equals(Path.TrimEndingDirectorySeparator(dir), blobsDir, StringComparison.OrdinalIgnoreCase)) return null;
            return dir;
        }
        catch { return null; }
    }

    /// <summary>把存档目录整体复制到数据区，返回备份信息。</summary>
    public SaveBackupInfo? CreateSaveBackup(GameEntry game, string sourceDir, string name)
    {
        using var _backupLock = AcquireBackupLock(game.Id, saveArea: true);
        if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir)) return null;
        var gameRoot = Path.Combine(AppPaths.SaveBackupsDir, game.Id);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var target = Path.Combine(gameRoot, stamp);
        // 同一秒内备份两次时目录会撞名 —— 后一次会把前一次的存档文件覆盖掉（等于丢掉一份备份）。
        // 撞名就加随机短后缀，保证每次备份都有独立目录。
        if (Directory.Exists(target) || File.Exists(target))
            target = Path.Combine(gameRoot, stamp + "-" + Guid.NewGuid().ToString("N")[..4]);
        try { Directory.CreateDirectory(gameRoot); } catch { }
        var entries = new List<SaveBackupFileEntry>();
        long size = 0;
        try
        {
            Directory.CreateDirectory(target);
            foreach (var f in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(sourceDir, f);
                var relNorm = rel.Replace('\\', '/');
                // 备份目录根的 backup.json 是清单本身；若存档根正好有同名文件，两者无法共存，
                // 宁可整体失败也不静默漏掉一个存档文件。
                if (relNorm.Equals("backup.json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("存档目录根存在 backup.json，与备份清单文件冲突");
                var dst = SafeCombine(target, relNorm);
                if (dst is null) throw new InvalidOperationException($"存档相对路径越界：{relNorm}");
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);

                // 以同一份源内容为基准：先算期望 SHA-256/长度，复制后再对副本重算并比对，
                // 任何一步失败都让整次备份失败（High3：不能吞掉单文件失败还返回成功）。
                var (sha, length) = HashFile(f);
                var tmp = dst + ".gtbox-backup-" + Guid.NewGuid().ToString("N")[..6];
                try
                {
                    File.Copy(f, tmp, true);
                    var (copiedSha, copiedLen) = HashFile(tmp);
                    if (copiedLen != length || !string.Equals(copiedSha, sha, StringComparison.Ordinal))
                        throw new IOException("复制后的存档校验不符（大小或 SHA-256 不一致；源文件可能正在被改写）");
                    File.Move(tmp, dst, true);
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }

                entries.Add(new SaveBackupFileEntry { Path = relNorm, Sha256 = sha, Size = length });
                size += length;
            }

            if (entries.Count == 0)
                throw new InvalidOperationException("存档目录里没有任何文件，未生成备份");

            entries = entries.OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
            var info = new SaveBackupInfo
            {
                GameId = game.Id, Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(target) : name,
                Path = target, CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), SizeBytes = size,
                Entries = entries
            };

            // 清单最后写、且原子提交：有 backup.json 才代表这份存档备份完整可用。
            var meta = Path.Combine(target, "backup.json");
            var metaTmp = meta + ".tmp";
            try
            {
                File.WriteAllText(metaTmp, JsonSerializer.Serialize(info, Options), new UTF8Encoding(false));
                File.Move(metaTmp, meta, true);
            }
            catch
            {
                try { if (File.Exists(metaTmp)) File.Delete(metaTmp); } catch { }
                throw;
            }
            Log.Info($"存档备份完成：{target}（{info.SizeText}）");
            return info;
        }
        catch (Exception ex)
        {
            // 失败清理：不留半成品目录，不让 ListSaveBackups 列出一个“看似存在”的失败备份。
            Log.Warn("存档备份失败，已清理未完成的备份 " + target + "：" + ex.Message);
            try { if (Directory.Exists(target)) Directory.Delete(target, true); } catch { }
            return null;
        }
    }

    public List<SaveBackupInfo> ListSaveBackups(string gameId)
    {
        var result = new List<SaveBackupInfo>();
        string dir;
        try { dir = Path.Combine(AppPaths.SaveBackupsDir, gameId); } catch { return result; }
        if (!Directory.Exists(dir)) return result;
        foreach (var sub in Directory.GetDirectories(dir))
        {
            var meta = Path.Combine(sub, "backup.json");
            var dirName = Path.GetFileName(sub);
            try
            {
                if (HasSaveManifestEntry(meta))
                {
                    // 只要 backup.json 这一项存在（普通文件、目录或重解析点），就绝不再走旧格式回退：
                    // 损坏/空的清单只能标为不完整，不能被伪装成“无清单旧备份”绕过校验。
                    if (!File.Exists(meta) || IsReparsePoint(meta))
                    {
                        AddIncompleteSaveBackup(result, gameId, dirName, sub, "清单不是普通文件");
                        continue;
                    }
                    SaveBackupInfo? i;
                    try { i = JsonSerializer.Deserialize<SaveBackupInfo>(File.ReadAllText(meta), Options); }
                    catch (Exception ex)
                    {
                        Log.Warn("读取存档备份清单失败，按不完整列出 " + meta + "：" + ex.Message);
                        AddIncompleteSaveBackup(result, gameId, dirName, sub, "清单损坏");
                        continue;
                    }
                    if (i is null)
                    {
                        AddIncompleteSaveBackup(result, gameId, dirName, sub, "清单为空");
                        continue;
                    }
                    // 以实际目录为准，防止备份目录被移动/复制后 Path 仍指向旧位置。
                    i.Path = sub;
                    if (string.IsNullOrEmpty(i.GameId)) i.GameId = gameId;
                    if (string.IsNullOrEmpty(i.Name)) i.Name = dirName;
                    // 新格式必须完整：空条目、缺文件、大小/SHA 不符都只是“不完整”，Restore 仍会严格拒绝。
                    var problem = SaveManifestProblem(sub, i);
                    if (problem is not null)
                    {
                        i.Entries ??= new List<SaveBackupFileEntry>();
                        i.Name = MarkIncomplete(i.Name, problem);
                    }
                    result.Add(i);
                    continue;
                }

                // 真正没有 backup.json：1.85.28 之前的 CreateSaveBackup 直接把存档文件/子目录复制到备份目录根。
                // 只有通过了完整路径/重解析点检查且含至少一个文件的目录才作为“旧格式备份”列出。
                if (!TryEnumerateLegacySaveBackup(sub, out var legacyFiles, out var legacyReason))
                {
                    AddIncompleteSaveBackup(result, gameId, dirName, sub, legacyReason);
                    continue;
                }
                result.Add(new SaveBackupInfo
                {
                    GameId = gameId,
                    Name = dirName + "（旧格式备份）",
                    Path = sub,
                    CreatedAt = SaveBackupCreatedAt(sub),
                    SizeBytes = legacyFiles.Sum(f => f.Size),
                    Entries = new List<SaveBackupFileEntry>()
                });
            }
            catch (Exception ex)
            {
                Log.Warn("读取存档备份信息失败，按不完整列出 " + sub + "：" + ex.Message);
                AddIncompleteSaveBackup(result, gameId, dirName, sub, "读取备份信息失败");
            }
        }
        return result.OrderByDescending(x => x.CreatedAt).ToList();
    }

    public (bool ok, string message) RestoreSaveBackup(GameEntry game, SaveBackupInfo info, string targetDir)
    {
        using var _backupLock = AcquireBackupLock(game.Id, saveArea: true);
        if (info is null) return (false, "备份信息为空，拒绝还原");
        if (string.IsNullOrWhiteSpace(targetDir)) return (false, "还原目标目录为空，拒绝还原");
        if (string.IsNullOrWhiteSpace(info.Path) || !Directory.Exists(info.Path))
            return (false, "备份目录不存在");

        // 只接受 SaveBackupsDir/<gameId> 的直接子目录，避免调用方传入任意 info.Path 读取/还原备份根以外的文件。
        string backupDir, gameRoot;
        try
        {
            var saveRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppPaths.SaveBackupsDir));
            gameRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(saveRoot, game.Id)));
            if (!string.Equals(Path.GetDirectoryName(gameRoot), saveRoot, StringComparison.OrdinalIgnoreCase))
                return (false, "游戏备份根非法（必须是存档备份目录的直接子目录），拒绝还原");
            backupDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(info.Path));
            if (!string.Equals(Path.GetDirectoryName(backupDir), gameRoot, StringComparison.OrdinalIgnoreCase))
                return (false, "备份目录不在该游戏的存档备份目录下，拒绝还原");
        }
        catch (Exception ex) { return (false, "备份目录路径非法，拒绝还原：" + ex.Message); }

        // 备份根或备份目录本身是符号链接/联接点时，目录枚举会跑到别处；无论新老格式都拒绝。
        try
        {
            if (IsReparsePoint(gameRoot) || IsReparsePoint(backupDir))
                return (false, "备份目录或其上级是符号链接或重解析点，拒绝还原");
        }
        catch (Exception ex) { return (false, "无法读取备份目录属性，拒绝还原：" + ex.Message); }

        // 清单以磁盘上的 backup.json 为准（不信任调用方传入的 Entries，避免旧列表/被篡改对象绕过校验）。
        var metaPath = Path.Combine(backupDir, "backup.json");
        if (!HasSaveManifestEntry(metaPath))
            return RestoreLegacySaveBackup(game, backupDir, targetDir);
        if (!File.Exists(metaPath) || IsReparsePoint(metaPath))
            return (false, "备份清单不是普通文件或为符号链接/重解析点，拒绝还原");
        SaveBackupInfo? manifest;
        try { manifest = JsonSerializer.Deserialize<SaveBackupInfo>(File.ReadAllText(metaPath), Options); }
        catch (Exception ex) { return (false, "备份清单损坏，拒绝还原：" + ex.Message); }
        if (manifest is null) return (false, "备份清单为空，拒绝还原");
        if (manifest.Entries is null || manifest.Entries.Count == 0)
            return (false, "备份清单没有文件条目（旧格式或不完整），拒绝还原");

        // 第一步：仅预检，不改动任何目标文件。逐项确认路径合法、文件存在、大小与 SHA-256 全部一致。
        // 任一项不通过就整体拒绝——不能把部分还原/被截断的备份盖到当前存档上。
        var plan = new List<(SaveBackupFileEntry entry, string src, string dst)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        foreach (var e in manifest.Entries)
        {
            if (e is null) { errors.Add("清单含空条目"); continue; }
            if (!IsSafeRelPath(e.Path)) { errors.Add($"{e.Path}：路径越界或非法"); continue; }
            var rel = e.Path.Replace('\\', '/');
            if (rel.Equals("backup.json", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"{rel}：清单不能引用备份清单自身");
                continue;
            }
            var src = SafeCombine(backupDir, rel);
            var dst = SafeCombine(targetDir, rel);
            if (src is null || dst is null) { errors.Add($"{rel}：路径越界"); continue; }
            if (string.IsNullOrEmpty(e.Sha256) || e.Sha256.Length != 64 || !e.Sha256.All(Uri.IsHexDigit))
            {
                errors.Add($"{rel}：清单缺少有效的 SHA-256");
                continue;
            }
            if (e.Size < 0) { errors.Add($"{rel}：清单大小非法"); continue; }
            if (!seen.Add(rel)) { errors.Add($"{rel}：清单重复路径"); continue; }
            if (!File.Exists(src)) { errors.Add($"{rel}：备份文件缺失"); continue; }
            try
            {
                var fi = new FileInfo(src);
                if (IsReparsePoint(src))
                {
                    errors.Add($"{rel}：备份文件是符号链接或重解析点");
                    continue;
                }
                if (fi.Length != e.Size)
                {
                    errors.Add($"{rel}：备份文件大小不符（{fi.Length} / {e.Size} 字节）");
                    continue;
                }
                var (actual, _) = HashFile(src);
                if (!string.Equals(actual, e.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"{rel}：备份内容校验失败（SHA-256 不符）");
                    continue;
                }
            }
            catch (Exception ex) { errors.Add($"{rel}：读取备份文件失败（{ex.Message}）"); continue; }
            plan.Add((e, src, dst));
        }
        if (errors.Count > 0)
        {
            var detail = "（" + string.Join("；", errors.Take(3)) + (errors.Count > 3 ? $" 等共 {errors.Count} 项" : "") + "）";
            var bad = "存档备份不完整或已损坏，拒绝还原（未改动任何目标文件）" + detail;
            Log.Warn(bad);
            return (false, bad);
        }

        // 第二步：P0-6 事务提交。先把全部文件复制到目标卷上的独立暂存目录并校验 SHA-256/大小，
        // 全部通过后才提交；提交时把将被覆盖的原文件移到回滚目录，任何一步失败都逆序恢复已改文件。
        string targetRoot;
        try { targetRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDir)); }
        catch (Exception ex) { return (false, "还原目标目录路径非法，拒绝还原：" + ex.Message); }
        var stageParent = Path.GetDirectoryName(targetRoot);
        if (string.IsNullOrEmpty(stageParent)) stageParent = targetRoot;
        var stageDir = Path.Combine(stageParent, ".gtbox-restore-stage-" + Guid.NewGuid().ToString("N"));
        var staged = new List<(string Rel, string Stage, string Dst)>();
        int copied, added, replaced;
        try
        {
            Directory.CreateDirectory(stageDir);
            for (var i = 0; i < plan.Count; i++)
            {
                var (entry, src, dst) = plan[i];
                if (Directory.Exists(dst)) throw new IOException($"{entry.Path}：目标位置是目录，无法写入文件");
                var tmp = Path.Combine(stageDir, "f-" + i + "-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.Copy(src, tmp, true);
                var (sha, length) = HashFile(tmp);
                if (length != entry.Size || !string.Equals(sha, entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"{entry.Path}：暂存副本校验失败（SHA-256/大小不符）");
                staged.Add((entry.Path, tmp, dst));
            }
        }
        catch (Exception ex)
        {
            try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            var fail = $"还原存档失败：{ex.Message}（未改动任何目标文件）";
            Log.Warn(fail);
            return (false, fail);
        }

        try
        {
            var commit = CommitStagedFiles(staged, targetRoot, stageParent);
            if (!commit.ok)
            {
                var fail = "还原存档失败：" + commit.message;
                Log.Warn(fail);
                return (false, fail);
            }
            copied = commit.copied;
            added = commit.added;
            replaced = commit.replaced;
        }
        finally
        {
            try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
        }

        var msg = $"已恢复 {copied} 个存档文件到 {targetDir}" +
                  (added > 0 || replaced > 0 ? $"（新增 {added}、覆盖 {replaced}）" : "") +
                  "。注意：备份里没有的旧存档不会被删除。";
        Log.Info(msg);
        return (copied == plan.Count && copied > 0, msg);
    }

    /// <summary>
    /// P0-6：把已校验的暂存文件作为一个事务提交到目标目录。提交前每个目标若存在先移到同卷回滚目录；
    /// 任一替换失败，逆序恢复已覆盖的原文件、删除本次新增文件与新建的空目录。
    /// 回滚本身失败时保留回滚目录（绝不清理原文件最后副本）并在消息中明确报告。
    /// </summary>
    private static (bool ok, string message, int copied, int added, int replaced) CommitStagedFiles(
        IReadOnlyList<(string Rel, string Stage, string Dst)> staged, string targetRoot, string rollbackParent)
    {
        var rollbackDir = Path.Combine(rollbackParent, ".gtbox-restore-orig-" + Guid.NewGuid().ToString("N"));
        var originals = new List<(string BackupPath, string Dst, bool Existed)>();
        var createdDirs = new List<string>();
        var copied = 0; var added = 0; var replaced = 0;
        var keepRollbackDir = false;
        try
        {
            foreach (var s in staged)
                if (Directory.Exists(s.Dst)) throw new IOException($"{s.Rel}：目标位置是目录，无法写入文件");
            Directory.CreateDirectory(rollbackDir);
            var index = 0;
            foreach (var s in staged)
            {
                EnsureTrackedDirectory(Path.GetDirectoryName(s.Dst)!, createdDirs);
                var existed = File.Exists(s.Dst);
                var backupPath = Path.Combine(rollbackDir, "orig-" + index++);
                if (existed)
                {
                    // 保留原文件字节与属性：同卷 Move 到回滚目录，不重新编码。
                    File.SetAttributes(s.Dst, FileAttributes.Normal);
                    File.Move(s.Dst, backupPath);
                }
                originals.Add((backupPath, s.Dst, existed));
                File.Move(s.Stage, s.Dst);
                copied++;
                if (existed) replaced++; else added++;
            }
            return (true, "", copied, added, replaced);
        }
        catch (Exception ex)
        {
            var rollbackErrors = new List<string>();
            for (var i = originals.Count - 1; i >= 0; i--)
            {
                var o = originals[i];
                try
                {
                    if (o.Existed)
                    {
                        if (File.Exists(o.Dst)) { File.SetAttributes(o.Dst, FileAttributes.Normal); File.Delete(o.Dst); }
                        File.Move(o.BackupPath, o.Dst, true);
                    }
                    else if (File.Exists(o.Dst))
                    {
                        File.Delete(o.Dst);
                    }
                }
                catch (Exception rex)
                {
                    rollbackErrors.Add(o.Dst + "：" + rex.Message);
                }
            }
            // 只删除本次新建且现在为空的目录（最深优先）；已有目录/非空目录不动。
            for (var i = createdDirs.Count - 1; i >= 0; i--)
            {
                try
                {
                    var dir = createdDirs[i];
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
                }
                catch { }
            }
            if (rollbackErrors.Count == 0)
            {
                return (false, $"{ex.Message}（已回滚，目标文件保持还原前状态）", 0, 0, 0);
            }
            keepRollbackDir = true;
            return (false, $"{ex.Message}；并且回滚未完全成功（{string.Join("；", rollbackErrors.Take(3))}）。原文件备份保留在 {rollbackDir}，请人工检查/恢复", 0, 0, 0);
        }
        finally
        {
            if (!keepRollbackDir)
            {
                try { if (Directory.Exists(rollbackDir)) Directory.Delete(rollbackDir, true); } catch { }
            }
        }
    }

    private static void EnsureTrackedDirectory(string dir, List<string> createdDirs)
    {
        if (Directory.Exists(dir)) return;
        var missing = new Stack<string>();
        var cur = Path.TrimEndingDirectorySeparator(dir);
        while (!string.IsNullOrEmpty(cur) && !Directory.Exists(cur))
        {
            missing.Push(cur);
            cur = Path.GetDirectoryName(cur);
        }
        foreach (var d in missing)
        {
            Directory.CreateDirectory(d);
            createdDirs.Add(d);
        }
    }

    /// <summary>区分“磁盘上存在 backup.json 这一项”与“完全不存在”。存在但不可读/是目录/悬空链接也必须走严格分支。</summary>
    private static bool HasSaveManifestEntry(string metaPath)
    {
        try { return File.Exists(metaPath) || Directory.Exists(metaPath) || IsReparsePoint(metaPath); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        catch { return true; }
    }

    private static bool IsReparsePoint(string path)
        => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static long SaveBackupCreatedAt(string dir)
    {
        try { return new DateTimeOffset(Directory.GetCreationTimeUtc(dir)).ToUnixTimeMilliseconds(); }
        catch { return 0; }
    }

    private static void AddIncompleteSaveBackup(List<SaveBackupInfo> result, string gameId, string dirName, string sub, string reason)
    {
        result.Add(new SaveBackupInfo
        {
            GameId = gameId,
            Name = MarkIncomplete(dirName, reason),
            Path = sub,
            CreatedAt = SaveBackupCreatedAt(sub),
            SizeBytes = 0,
            Entries = new List<SaveBackupFileEntry>()
        });
    }

    /// <summary>新格式清单的只读完整性检查：空条目/缺文件/大小或 SHA 不符只用于列表标注不完整。</summary>
    private static string? SaveManifestProblem(string backupDir, SaveBackupInfo info)
    {
        if (info.Entries is null || info.Entries.Count == 0) return "缺少文件清单";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in info.Entries)
        {
            if (e is null) return "清单含空条目";
            if (!IsSafeRelPath(e.Path)) return "清单含非法路径";
            var rel = e.Path.Replace('\\', '/');
            if (rel.Equals("backup.json", StringComparison.OrdinalIgnoreCase)) return "清单不能引用自身";
            if (string.IsNullOrEmpty(e.Sha256) || e.Sha256.Length != 64 || !e.Sha256.All(Uri.IsHexDigit))
                return "清单缺少有效的 SHA-256";
            if (e.Size < 0) return "清单大小非法";
            if (!seen.Add(rel)) return "清单含重复路径";
            var src = SafeCombine(backupDir, rel);
            if (src is null) return "清单路径越界";
            try
            {
                if (!File.Exists(src)) return $"{rel}：备份文件缺失";
                if (IsReparsePoint(src)) return $"{rel}：备份文件是符号链接或重解析点";
                if (new FileInfo(src).Length != e.Size) return $"{rel}：备份文件大小不符";
                var (sha, length) = HashFile(src);
                if (length != e.Size || !string.Equals(sha, e.Sha256, StringComparison.OrdinalIgnoreCase))
                    return $"{rel}：备份内容校验失败（SHA-256 不符）";
            }
            catch (Exception ex) { return $"{rel}：读取备份文件失败（{ex.Message}）"; }
        }
        return null;
    }

    /// <summary>
    /// 枚举 1.85.28 之前无清单的存档备份：布局就是备份目录根下直接/递归保存存档文件。
    /// 只返回普通文件；任何符号链接/重解析点、越界相对路径、重复路径、空路径或空目录都使整份旧备份不可用。
    /// </summary>
    private static bool TryEnumerateLegacySaveBackup(string backupDir, out List<(string Rel, string Src, long Size)> files, out string reason)
    {
        files = new List<(string Rel, string Src, long Size)>();
        reason = "";
        try
        {
            var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(backupDir));
            var rootAttrs = File.GetAttributes(rootFull);
            if ((rootAttrs & FileAttributes.Directory) == 0) { reason = "备份根不是目录"; return false; }
            if ((rootAttrs & FileAttributes.ReparsePoint) != 0) { reason = "备份目录是符号链接或重解析点"; return false; }
            var pending = new Stack<string>();
            pending.Push(rootFull);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var scanOptions = new EnumerationOptions
            {
                RecurseSubdirectories = false,
                IgnoreInaccessible = false,
                AttributesToSkip = 0,
                ReturnSpecialDirectories = false
            };
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                foreach (var entry in Directory.EnumerateFileSystemEntries(current, "*", scanOptions))
                {
                    var rel = Path.GetRelativePath(rootFull, entry);
                    var relNorm = rel.Replace('\\', '/');
                    if (string.IsNullOrWhiteSpace(relNorm) || relNorm == "." || !IsSafeRelPath(relNorm))
                    {
                        reason = "备份包含非法相对路径：" + relNorm;
                        files.Clear();
                        return false;
                    }
                    FileAttributes attrs;
                    try { attrs = File.GetAttributes(entry); }
                    catch (Exception ex) { reason = $"{relNorm}：无法读取属性（{ex.Message}）"; files.Clear(); return false; }
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                    {
                        reason = $"{relNorm}：旧格式备份包含符号链接或重解析点";
                        files.Clear();
                        return false;
                    }
                    if (relNorm.Equals("backup.json", StringComparison.OrdinalIgnoreCase))
                    {
                        // 正常情况下已被 HasSaveManifestEntry 分流；这里防止大小写/异常文件系统下把清单当存档复制。
                        reason = "备份根存在保留的 backup.json 项";
                        files.Clear();
                        return false;
                    }
                    if ((attrs & FileAttributes.Directory) != 0)
                    {
                        pending.Push(entry);
                        continue;
                    }
                    var src = SafeCombine(rootFull, relNorm);
                    if (src is null || !string.Equals(Path.GetFullPath(src), Path.GetFullPath(entry), StringComparison.OrdinalIgnoreCase))
                    {
                        reason = $"{relNorm}：路径越界";
                        files.Clear();
                        return false;
                    }
                    if (!seen.Add(relNorm))
                    {
                        reason = $"{relNorm}：旧格式备份包含重复路径";
                        files.Clear();
                        return false;
                    }
                    files.Add((relNorm, src, new FileInfo(entry).Length));
                }
            }
            if (files.Count == 0)
            {
                reason = "旧格式备份为空目录";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            files.Clear();
            reason = "读取旧格式备份失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 旧格式（无 backup.json、无原始 SHA）的保守还原：全部路径/重解析点/源文件预检 →
    /// 全部复制到目标卷上的唯一暂存文件并校验大小与源/副本 SHA 一致 → 才逐个原子 Move 到目标。
    /// 暂存完成前任何缺失/读取/复制/校验失败都不改目标；旧备份本身始终只读。
    /// </summary>
    private (bool ok, string message) RestoreLegacySaveBackup(GameEntry game, string backupDir, string targetDir)
    {
        Log.Info("旧格式存档备份不含 backup.json 与原始 SHA-256，按文件预检 + 全量暂存后原子替换的保守策略还原：" + backupDir);
        if (!TryEnumerateLegacySaveBackup(backupDir, out var files, out var reason))
        {
            var bad = "拒绝还原旧格式存档备份（未改动任何目标文件）：" + reason;
            Log.Warn(bad);
            return (false, bad);
        }
        string targetRoot;
        try { targetRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDir)); }
        catch (Exception ex) { return (false, "还原目标目录路径非法，拒绝还原：" + ex.Message); }

        // 第一步：只读预检。逐文件确认路径安全、源存在且不是重解析点，并记录长度与源 SHA（仅作为本次一致性基准）。
        var plan = new List<(string Rel, string Src, string Dst, long Size, string Sha256)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        foreach (var f in files)
        {
            if (!seen.Add(f.Rel)) { errors.Add($"{f.Rel}：重复路径"); continue; }
            var src = SafeCombine(backupDir, f.Rel);
            var dst = SafeCombine(targetRoot, f.Rel);
            if (src is null || dst is null) { errors.Add($"{f.Rel}：路径越界"); continue; }
            try
            {
                if (!File.Exists(src)) { errors.Add($"{f.Rel}：备份文件缺失"); continue; }
                if (IsReparsePoint(src)) { errors.Add($"{f.Rel}：备份文件是符号链接或重解析点"); continue; }
                var (sha, length) = HashFile(src);
                if (length != f.Size) { errors.Add($"{f.Rel}：备份文件大小在枚举后发生变化"); continue; }
                plan.Add((f.Rel, src, dst, length, sha));
            }
            catch (Exception ex) { errors.Add($"{f.Rel}：读取备份文件失败（{ex.Message}）"); }
        }
        if (errors.Count > 0 || plan.Count == 0)
        {
            var detail = errors.Count > 0 ? "（" + string.Join("；", errors.Take(3)) + (errors.Count > 3 ? $" 等共 {errors.Count} 项" : "") + "）" : "（没有可还原文件）";
            var bad = "旧格式存档备份不完整或不可读，拒绝还原（未改动任何目标文件）" + detail;
            Log.Warn(bad);
            return (false, bad);
        }

        var parent = Path.GetDirectoryName(targetRoot);
        if (string.IsNullOrEmpty(parent))
            return (false, "还原目标没有可用的上级目录，拒绝还原旧格式存档备份（未改动任何目标文件）");
        var stageDir = Path.Combine(parent, ".gtbox-restore-stage-" + Guid.NewGuid().ToString("N"));
        var staged = new List<(string Rel, string Stage, string Dst)>();
        int copied = 0, added = 0, replaced = 0;
        try
        {
            // 第二步：全部暂存到与目标同卷的独立临时目录（不在存档目录里留临时文件）。
            // 这里任何一个文件缺失/读取失败/复制失败/校验失败都抛异常，此时还没有触碰任何目标文件。
            Directory.CreateDirectory(stageDir);
            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!File.Exists(p.Src)) throw new IOException($"{p.Rel}：暂存时备份文件已缺失");
                if (IsReparsePoint(p.Src)) throw new IOException($"{p.Rel}：暂存时备份文件变为符号链接或重解析点");
                var tmp = Path.Combine(stageDir, "f-" + i + "-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.Copy(p.Src, tmp, true);
                var (copiedSha, copiedLen) = HashFile(tmp);
                if (copiedLen != p.Size || !string.Equals(copiedSha, p.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"{p.Rel}：暂存副本大小或 SHA-256 与预检源不一致");
                // 复算源：确认复制期间源没有被改写/截断（旧格式没有可对照的原始哈希，只做保守的一致性校验）。
                var (srcSha, srcLen) = HashFile(p.Src);
                if (srcLen != copiedLen || !string.Equals(srcSha, p.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"{p.Rel}：源文件在预检与复制期间发生变化");
                Log.Info($"旧格式备份暂存校验通过 {p.Rel}：{copiedLen} 字节，SHA-256={copiedSha}（原备份无原始 SHA，仅记录源/副本一致性）");
                staged.Add((p.Rel, tmp, p.Dst));
            }

            // 第三步：全部暂存成功后才提交。事务提交带回滚：任一替换失败都恢复已覆盖原文件、删除本次新增文件。
            var commit = CommitStagedFiles(staged, targetRoot, parent);
            if (!commit.ok)
            {
                var fail = "还原旧格式存档失败：" + commit.message;
                Log.Warn(fail);
                return (false, fail);
            }
            copied = commit.copied;
            added = commit.added;
            replaced = commit.replaced;
        }
        catch (Exception ex)
        {
            var fail = $"还原旧格式存档失败：{ex.Message}（预检/暂存阶段失败，未改动任何目标文件）";
            Log.Warn(fail);
            return (false, fail);
        }
        finally
        {
            try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
        }

        var msg = $"已恢复 {copied} 个存档文件到 {targetDir}" +
                  (added > 0 || replaced > 0 ? $"（新增 {added}、覆盖 {replaced}）" : "") +
                  "（旧格式备份：原备份没有 backup.json 与原始 SHA-256，已逐文件校验源与暂存副本大小一致并记录副本 SHA-256 后才替换）。" +
                  "注意：备份里没有的旧存档不会被删除。";
        Log.Info(msg);
        return (copied == plan.Count && copied > 0, msg);
    }

    private static string MarkIncomplete(string name, string reason)
    {
        var suffix = "（不完整：" + reason + "）";
        return name.EndsWith(suffix, StringComparison.Ordinal) ? name : name + suffix;
    }

    /// <summary>存档清单里的相对路径必须是干净的次级路径：非空、相对、无 . / .. 段、无非法字符。</summary>
    private static bool IsSafeRelPath(string? p)
    {
        if (string.IsNullOrWhiteSpace(p)) return false;
        if (!string.Equals(p, p.Trim(), StringComparison.Ordinal)) return false;
        if (p.StartsWith('/') || p.StartsWith('\\')) return false;
        if (p.Contains(':')) return false;
        var norm = p.Replace('\\', '/');
        var invalid = Path.GetInvalidFileNameChars();
        foreach (var seg in norm.Split('/'))
        {
            if (seg.Length == 0 || seg == "." || seg == "..") return false;
            if (seg.EndsWith('.') || seg.EndsWith(' ')) return false;
            if (seg.IndexOfAny(invalid) >= 0) return false;
        }
        return true;
    }

    /// <summary>把相对路径安全地拼到根目录下，阻止 ../ 越界。</summary>
    /// <summary>相对路径归一化：斜杠统一、去首尾斜杠，用于 onlyPaths 比较。</summary>
    private static string NormalizeRel(string p) => (p ?? "").Replace('\\', '/').Trim().TrimStart('/');

    public static string? SafeCombine(string root, string relative)
    {
        try
        {
            var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return null;
            return full;
        }
        catch { return null; }
    }
}
