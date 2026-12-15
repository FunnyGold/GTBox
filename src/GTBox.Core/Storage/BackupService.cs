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

    private static string GameDir(string gameId) => Path.Combine(AppPaths.BackupsDir, gameId);
    private static string BlobsDir(string gameId) => Path.Combine(GameDir(gameId), "blobs");
    private static string BlobPath(string gameId, string sha) => Path.Combine(BlobsDir(gameId), sha.ToLowerInvariant());

    public BackupManifest Create(GameEntry game, IEnumerable<string> relativeFiles, string kind = "patch", string note = "")
    {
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
                // 复用前必须确认 blob 还在且长度对得上，否则等于"备份成功但还原不了"
                if (BlobsIntact(game.Id, existing))
                {
                    existing.Deduplicated = true;
                    Log.Info($"备份内容未变化，复用已有备份 {existing.Id}（{existing.Entries.Count} 个文件）");
                    return existing;
                }
                Log.Warn($"备份 {existing.Id} 清单与本次相同，但 blob 缺失或长度不符，重新写入");
            }
        }

        // 3) 写 blob（已存在且长度正确就不复制）+ 清单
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
                try
                {
                    if (new FileInfo(dst).Length == e.Size) continue;
                    Log.Warn($"备份 blob 长度与清单不符，重新写入：{e.Sha256}");
                }
                catch { }
            }

            // 先写临时文件再原子替换：中途被杀不会留下半截 blob
            var tmp = dst + ".tmp";
            try
            {
                File.Copy(src, tmp, true);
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

    /// <summary>清单引用的 blob 是否都还在、长度是否与清单一致。</summary>
    private static bool BlobsIntact(string gameId, BackupManifest m)
    {
        foreach (var e in m.Entries)
        {
            try
            {
                var fi = new FileInfo(BlobPath(gameId, e.Sha256));
                if (!fi.Exists || fi.Length != e.Size) return false;
            }
            catch { return false; }
        }
        return true;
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
                if (m != null) result.Add(m);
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
        var dir = Path.Combine(GameDir(game.Id), backupId);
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
        var dir = Path.Combine(GameDir(gameId), backupId);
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

    /// <summary>把存档目录整体复制到数据区，返回备份信息。</summary>
    public SaveBackupInfo? CreateSaveBackup(GameEntry game, string sourceDir, string name)
    {
        if (!Directory.Exists(sourceDir)) return null;
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var target = Path.Combine(AppPaths.SaveBackupsDir, game.Id, stamp);
        // 同一秒内备份两次时目录会撞名 —— 后一次会把前一次的存档文件覆盖掉（等于丢掉一份备份）。
        // 撞名就加一个短后缀，保证每次备份都有独立目录。
        if (Directory.Exists(target))
            target = Path.Combine(AppPaths.SaveBackupsDir, game.Id, stamp + "-" + Guid.NewGuid().ToString("N")[..4]);
        Directory.CreateDirectory(target);
          long size = 0;
          var entries = new List<SaveBackupFileEntry>();
          foreach (var f in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
          {
              var rel = Path.GetRelativePath(sourceDir, f);
              var dst = Path.Combine(target, rel);
              Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
              try
              {
                  File.Copy(f, dst, true);
                  var fi = new FileInfo(f);
                  size += fi.Length;
                  // 记下每个文件的哈希，还原时才能发现"备份本身坏了"
                  string sha;
                  using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                      sha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                  entries.Add(new SaveBackupFileEntry { Path = rel.Replace('\\', '/'), Sha256 = sha, Size = fi.Length });
              }
              catch (Exception ex) { Log.Warn("复制存档失败 " + f + "：" + ex.Message); }
          }
          var info = new SaveBackupInfo
          {
              GameId = game.Id, Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(target) : name,
              Path = target, CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), SizeBytes = size,
              Entries = entries
          };
        Log.Info($"存档备份完成：{target}（{info.SizeText}）");
        return info;
    }

    public List<SaveBackupInfo> ListSaveBackups(string gameId)
    {
        var result = new List<SaveBackupInfo>();
        var dir = Path.Combine(AppPaths.SaveBackupsDir, gameId);
        if (!Directory.Exists(dir)) return result;
        foreach (var sub in Directory.GetDirectories(dir))
        {
            var meta = Path.Combine(sub, "backup.json");
            try
            {
                if (File.Exists(meta))
                {
                    var i = JsonSerializer.Deserialize<SaveBackupInfo>(File.ReadAllText(meta), Options);
                    if (i != null) { result.Add(i); continue; }
                }
                result.Add(new SaveBackupInfo
                {
                    GameId = gameId, Name = Path.GetFileName(sub), Path = sub,
                    CreatedAt = new DateTimeOffset(Directory.GetCreationTime(sub)).ToUnixTimeMilliseconds()
                });
            }
            catch { }
        }
        return result.OrderByDescending(x => x.CreatedAt).ToList();
    }

      public (bool ok, string message) RestoreSaveBackup(GameEntry game, SaveBackupInfo info, string targetDir)
      {
          if (!Directory.Exists(info.Path)) return (false, "备份目录不存在");
          var byPath = info.Entries.ToDictionary(e => NormalizeRel(e.Path), e => e, StringComparer.OrdinalIgnoreCase);
          int copied = 0, added = 0, replaced = 0, missing = 0;
          var errors = new List<string>();
          try
          {
              foreach (var f in Directory.EnumerateFiles(info.Path, "*", SearchOption.AllDirectories))
              {
                  var rel = Path.GetRelativePath(info.Path, f).Replace('\\', '/');
                  if (rel.Equals("backup.json", StringComparison.OrdinalIgnoreCase)) continue;

                  // 路径必须落在存档目录内（备份里的异常相对路径不能写到别处）
                  var dst = SafeCombine(targetDir, rel);
                  if (dst is null) { missing++; if (errors.Count < 3) errors.Add($"{rel}：路径越界，已跳过"); continue; }

                  // 有清单就校验哈希：存档丢了就没了，宁可拒绝还原也不写坏数据
                  if (byPath.TryGetValue(NormalizeRel(rel), out var meta) && !string.IsNullOrEmpty(meta.Sha256))
                  {
                      string actual;
                      using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                          actual = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                      if (!string.Equals(actual, meta.Sha256.ToLowerInvariant(), StringComparison.Ordinal))
                      {
                          missing++;
                          if (errors.Count < 3) errors.Add($"{rel}：备份内容校验失败（SHA-256 不符），已跳过");
                          continue;
                      }
                  }

                  var existed = File.Exists(dst);
                  Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                  if (existed) File.SetAttributes(dst, FileAttributes.Normal);
                  // 原子替换：中途失败不会留下半截存档
                  var tmp = dst + ".gtbox-restore";
                  try
                  {
                      File.Copy(f, tmp, true);
                      File.Move(tmp, dst, true);
                  }
                  finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
                  copied++;
                  if (existed) replaced++; else added++;
              }
          }
          catch (Exception ex)
          {
              return (false, $"还原存档失败：{ex.Message}（已还原 {copied} 个，其余未动）");
          }

          var detail = errors.Count > 0 ? "（" + string.Join("；", errors.Take(3)) + "）" : "";
          var msg = $"已恢复 {copied} 个存档文件到 {targetDir}" +
                    (added > 0 || replaced > 0 ? $"（新增 {added}、覆盖 {replaced}）" : "") +
                    (missing > 0 ? $"，{missing} 个备份文件不可用{detail}" : "") +
                    "。注意：备份里没有的旧存档不会被删除。";
          Log.Info(msg);
          return (missing == 0, msg);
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
