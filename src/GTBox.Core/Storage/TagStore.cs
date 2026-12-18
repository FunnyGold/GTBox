using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>
/// 游戏库自定义标签库（data\tags.json）。只保存标签定义；游戏与标签的关联保存在游戏条目的 TagIds 中。
/// 读取损坏文件时先留档为 *.corrupt-*，再按空标签库继续；写入使用同目录临时文件后原子替换。
/// </summary>
public sealed class LibraryTagStore
{
    public const int MaxNameLength = 20;
    public const string DefaultColor = "#C8251C";

    private static readonly Regex HexColor = new(@"\A#[0-9A-Fa-f]{6}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly string _filePath;

    /// <summary>标签定义列表。写入前请使用 TryCreate / TryDelete，避免绕过名称与颜色校验。</summary>
    public List<LibraryTag> Tags { get; private set; } = new();

    /// <summary>当前使用的标签文件；自测可传入临时路径，生产默认 data\tags.json。</summary>
    public string FilePath => _filePath;

    /// <summary>最近一次 Load 因 JSON 损坏而留档的文件路径；未发生损坏时为 null。</summary>
    public string? LastCorruptArchivePath { get; private set; }

    public LibraryTagStore(string? filePath = null)
        => _filePath = string.IsNullOrWhiteSpace(filePath) ? AppPaths.TagsFile : Path.GetFullPath(filePath);

    /// <summary>读取标签文件。文件不存在或读取失败时得到空标签库；损坏文件不会被静默覆盖。</summary>
    public void Load()
    {
        LastCorruptArchivePath = null;
        try
        {
            if (!File.Exists(_filePath))
            {
                Tags = new List<LibraryTag>();
                return;
            }

            List<LibraryTag?>? loaded;
            try
            {
                loaded = JsonSerializer.Deserialize<List<LibraryTag?>>(File.ReadAllText(_filePath, Encoding.UTF8), Json);
            }
            catch (Exception ex)
            {
                ArchiveCorrupt(ex.Message);
                Tags = new List<LibraryTag>();
                return;
            }

            if (loaded is null)
            {
                ArchiveCorrupt("顶层不是标签数组");
                Tags = new List<LibraryTag>();
                return;
            }

            // 容忍手工编辑过的文件：丢弃不完整/重复的条目，非法颜色回退到默认色，合法 Id 保持稳定。
            var clean = new List<LibraryTag>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in loaded)
            {
                if (raw is null) continue;
                var id = (raw.Id ?? "").Trim();
                var name = (raw.Name ?? "").Trim();
                if (id.Length == 0 || name.Length == 0) continue;
                if (name.Length > MaxNameLength) name = name[..MaxNameLength];
                if (!ids.Add(id) || !names.Add(name)) continue;
                clean.Add(new LibraryTag { Id = id, Name = name, Color = NormalizeColor(raw.Color) });
            }
            Tags = clean;
        }
        catch (Exception ex)
        {
            Log.Warn("读取标签库失败：" + ex.Message);
            Tags = new List<LibraryTag>();
        }
    }

    /// <summary>
    /// 原子保存标签库：先把完整 JSON 写入同目录临时文件并刷盘，再替换正式文件。
    /// 失败时清理临时文件并返回 false，不把半份 JSON 留给下次读取。
    /// </summary>
    public bool Save()
    {
        string? tmp = null;
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            tmp = _filePath + ".tmp-" + Guid.NewGuid().ToString("N");
            var bytes = Utf8NoBom.GetBytes(JsonSerializer.Serialize(Tags, Json));
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tmp, _filePath, overwrite: true);
            tmp = null;
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("保存标签库失败：" + ex.Message);
            return false;
        }
        finally
        {
            if (tmp is not null)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }

    public LibraryTag? FindById(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? null
            : Tags.FirstOrDefault(t => string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>名称查重（忽略首尾空白与大小写）；exceptId 用于编辑自身时排除。</summary>
    public bool ContainsName(string? name, string? exceptId = null)
    {
        var clean = (name ?? "").Trim();
        if (clean.Length == 0) return false;
        return Tags.Any(t => string.Equals(t.Name, clean, StringComparison.OrdinalIgnoreCase) &&
                             (exceptId is null || !string.Equals(t.Id, exceptId, StringComparison.OrdinalIgnoreCase)));
    }

    public static bool IsValidColor(string? color) =>
        !string.IsNullOrWhiteSpace(color) && HexColor.IsMatch(color.Trim());

    /// <summary>合法 #RRGGBB 规范成大写；空值或非法值回退到默认红色。</summary>
    public static string NormalizeColor(string? color) =>
        IsValidColor(color) ? color!.Trim().ToUpperInvariant() : DefaultColor;

    /// <summary>
    /// 新建标签并立即保存。空名称、超长名称、忽略大小写的重名都会拒绝且不改变内存/磁盘；
    /// 非法颜色使用默认色。保存失败会回滚新增项。
    /// </summary>
    public bool TryCreate(string? name, string? color, out LibraryTag? created, out string error)
    {
        created = null;
        error = "";
        var clean = (name ?? "").Trim();
        if (clean.Length == 0)
        {
            error = "标签名称不能为空。";
            return false;
        }
        if (clean.Length > MaxNameLength)
        {
            error = $"标签名称不能超过 {MaxNameLength} 个字符。";
            return false;
        }
        if (ContainsName(clean))
        {
            error = $"标签「{clean}」已存在（不区分大小写）。";
            return false;
        }

        var tag = new LibraryTag
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = clean,
            Color = NormalizeColor(color)
        };
        Tags.Add(tag);
        if (!Save())
        {
            Tags.Remove(tag);
            error = "无法写入标签库，请检查 data 目录的写入权限。";
            return false;
        }
        created = tag;
        return true;
    }

    /// <summary>按 Id 删除标签并立即保存；不存在视为安全空操作，保存失败会回滚到原位置。</summary>
    public bool TryDelete(string? id, out string error)
    {
        error = "";
        var index = Tags.FindIndex(t => string.Equals(t.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            error = "标签不存在或已被删除。";
            return false;
        }
        var removed = Tags[index];
        Tags.RemoveAt(index);
        if (!Save())
        {
            Tags.Insert(Math.Clamp(index, 0, Tags.Count), removed);
            error = "无法写入标签库，请检查 data 目录的写入权限。";
            return false;
        }
        return true;
    }

    private void ArchiveCorrupt(string reason)
    {
        Log.Warn($"读取标签库失败（{reason}），将按空标签库继续。");
        try
        {
            if (!File.Exists(_filePath)) return;
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var archived = _filePath + ".corrupt-" + stamp;
            for (var n = 1; File.Exists(archived); n++)
                archived = _filePath + ".corrupt-" + stamp + "-" + n;
            File.Copy(_filePath, archived, overwrite: false);
            LastCorruptArchivePath = archived;
            Log.Warn("损坏的标签库已留档到：" + archived);
        }
        catch (Exception ex)
        {
            Log.Warn("留档损坏的标签库失败：" + ex.Message);
        }
    }
}
