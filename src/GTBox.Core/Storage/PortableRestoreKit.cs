using System.IO.Compression;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>
/// 便携还原包：把"翻译回写前的原始文件"打成一个 zip，放在游戏目录旁边。
///
/// 为什么需要它：GTBox 的备份在 <c>data\backups\&lt;游戏ID&gt;\&lt;时间&gt;\files</c>，
/// 是**本机**的。把改过的游戏拷到另一台电脑，那份备份不跟着走，就没法一键还原。
/// 这个 zip 里带原文件 + 还原说明，走到哪台机都能解压覆盖回去（或在新机器上用 GTBox 导入）。
/// </summary>
public static class PortableRestoreKit
{
    public const string KitManifestName = "还原包信息.json";
    public const string ReadmeName = "还原说明.txt";
    public const string FilesDir = "files";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public sealed class KitInfo
    {
        public string KitVersion { get; set; } = "1";
        public string GameId { get; set; } = "";
        public string GameTitle { get; set; } = "";
        public string BackupId { get; set; } = "";
        public long CreatedAt { get; set; }
        public string Note { get; set; } = "";
        public string ExportedAt { get; set; } = "";
        public List<string> Files { get; set; } = new();
    }

    /// <summary>从一条备份导出 zip。返回导出的文件数。</summary>
    public static int Export(GameEntry game, BackupManifest backup, string destZip)
    {
        // Round106 must-fix：与 BackupService 同源解析（game→<root>\.gtbox\patch-backups\<gameId>；appdata→旧目录；off→明确错误）。
        var backupsRoot = GameStorage.ResolveGameBackupsDir(backup.GameId);
        if (string.IsNullOrWhiteSpace(backupsRoot))
            throw new InvalidOperationException("回写备份存储已关闭（off）或游戏根目录不可用，无法导出还原包；请在设置中切回 game/appdata 或检查游戏目录写入权限。");
        var backupDir = Path.Combine(backupsRoot, backup.Id);
        var legacyDir = Path.Combine(backupDir, "files");
        var blobsDir = Path.Combine(backupsRoot, "blobs");
        if (!Directory.Exists(backupDir))
            throw new DirectoryNotFoundException("找不到这条备份目录：" + backupDir);

        var dir = Path.GetDirectoryName(Path.GetFullPath(destZip));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(destZip)) File.Delete(destZip);

        var info = new KitInfo
        {
            GameId = backup.GameId,
            GameTitle = backup.GameTitle,
            BackupId = backup.Id,
            CreatedAt = backup.CreatedAt,
            Note = backup.Note,
            ExportedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Files = backup.Files.ToList()
        };

        // v1.70 起备份是内容寻址（blobs/<sha>）；旧备份仍是 files/<相对路径>，两种都要能导出
        var entries = backup.Entries.Count > 0
            ? backup.Entries
            : backup.Files.Select(f => new BackupFileEntry { Path = f }).ToList();

        var count = 0;
        using (var zip = ZipFile.Open(destZip, ZipArchiveMode.Create))
        {
            var infoBytes = JsonSerializer.SerializeToUtf8Bytes(info, Options);
            AddEntry(zip, KitManifestName, infoBytes);
            AddEntry(zip, ReadmeName, Encoding.UTF8.GetBytes(ReadmeText(info)));

            foreach (var e in entries)
            {
                string? src = null;
                if (!string.IsNullOrWhiteSpace(e.Sha256))
                {
                    var blob = Path.Combine(blobsDir, e.Sha256.ToLowerInvariant());
                    if (File.Exists(blob)) src = blob;
                }
                src ??= SafeCombine(legacyDir, e.Path);
                if (src is null || !File.Exists(src)) continue;
                AddEntry(zip, FilesDir + "/" + e.Path.Replace('\\', '/'), File.ReadAllBytes(src));
                count++;
            }
        }
        if (count == 0)
            throw new DirectoryNotFoundException("这条备份里没有任何可用文件（blob 可能已被清理）：" + backupDir);
        Log.Info($"已导出还原包：{destZip}（{count} 个文件）");
        return count;
    }

    /// <summary>只读还原包信息，导入前用来核对是不是当前游戏的包。</summary>
    public static KitInfo ReadInfo(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        return ReadInfo(zip);
    }

    private static KitInfo ReadInfo(ZipArchive zip)
    {
        var infoEntry = zip.GetEntry(KitManifestName)
            ?? throw new InvalidDataException("这不是 GTBox 的还原包（缺少 " + KitManifestName + "）");
        using var s = infoEntry.Open();
        return JsonSerializer.Deserialize<KitInfo>(s, Options)
               ?? throw new InvalidDataException("还原包信息读取失败");
    }

    /// <summary>
    /// 把 zip 里的原始文件覆盖回游戏目录。覆盖前先把现有文件备份一份，中途失败用这份备份回滚。
    /// 返回恢复的文件数、还原包信息、导入前建的备份 ID（没有现有文件可备份时为 null）。
    /// </summary>
    public static (int count, KitInfo info, string? backupId) Import(string zipPath, GameEntry game)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var info = ReadInfo(zip);

        var rootFull = Path.GetFullPath(game.RootDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        // 先把要覆盖的目标全部算出来，再动手：路径不合法的条目直接跳过，不参与备份
        var targets = new List<(ZipArchiveEntry entry, string rel, string dest)>();
        foreach (var entry in zip.Entries)
        {
            if (!entry.FullName.StartsWith(FilesDir + "/", StringComparison.Ordinal)) continue;
            var rel = entry.FullName[(FilesDir.Length + 1)..].Replace('/', Path.DirectorySeparatorChar);
            if (rel.Contains("..")) continue;                       // 防路径穿越
            var dest = Path.GetFullPath(Path.Combine(rootFull, rel));
            if (!dest.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;
            targets.Add((entry, rel, dest));
        }
        if (targets.Count == 0) throw new InvalidDataException("还原包里没有可恢复的文件");

        // 覆盖前备份现有文件：选错包或中途失败时还能退回去
        string? backupId = null;
        var existing = targets.Where(t => File.Exists(t.dest)).Select(t => t.rel).ToList();
        if (existing.Count > 0)
            backupId = BackupService.NormalizeBackupId(new BackupService().Create(game, existing, "restore-kit", "导入还原包前备份").Id);

        var count = 0;
        try
        {
            foreach (var (entry, _, dest) in targets)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: true);
                count++;
            }
        }
        catch
        {
            if (backupId is not null)
            {
                try { new BackupService().Restore(game, backupId); } catch { }
            }
            throw;
        }

        Log.Info($"已从还原包恢复 {count} 个文件 → {game.RootDir}");
        return (count, info, backupId);
    }

    private static string ReadmeText(KitInfo info) =>
        $"""
        GTBox 便携还原包
        ================

        游戏：{info.GameTitle}
        游戏ID：{info.GameId}
        备份时间：{DateTimeOffset.FromUnixTimeMilliseconds(info.CreatedAt):yyyy-MM-dd HH:mm:ss}
        导出时间：{info.ExportedAt}
        原始文件数：{info.Files.Count}

        怎么还原
        --------
        方法一（推荐，GTBox 里操作）
          GTBox → 该游戏 → 「从还原包复原…」→ 选这个 zip。

        方法二（换电脑、没装 GTBox 也能做）
          把这个 zip 解压，把 files 里的内容按原目录结构覆盖回游戏目录即可。
          例如 files\data\Map001.json → <游戏目录>\data\Map001.json

        说明
        ----
        - 包里的文件是 GTBox 回写**之前**的原样，覆盖回去就等于取消汉化。
        - 只包含被 GTBox 改过的文件，其它文件不受影响。
        - 存档不在这个包里（GTBox 的存档备份是另一套）。
        """;

    private static void AddEntry(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = entry.Open();
        s.Write(bytes, 0, bytes.Length);
    }

    private static string? SafeCombine(string root, string rel)
    {
        if (string.IsNullOrWhiteSpace(rel) || rel.Contains("..")) return null;
        var rootFull = Path.GetFullPath(root);
        var full = Path.GetFullPath(Path.Combine(rootFull, rel.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
