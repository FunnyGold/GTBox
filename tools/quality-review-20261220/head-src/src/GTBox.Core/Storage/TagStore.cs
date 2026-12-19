using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>
/// 游戏库自定义标签库（data\tags.json）。只保存标签定义；游戏与标签的关联保存在游戏条目的 TagIds 中。
/// P0-2：读失败（锁/共享冲突）进入禁写状态，绝不以空库覆盖；只有确认 JSON 损坏且唯一留档成功后才按空库继续。
/// 损坏留档失败同样禁写。写入使用跨进程短锁 + 基线三方合并 + 同目录唯一临时文件原子替换，防止多实例丢更新。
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
    private readonly object _gate = new();
    private List<LibraryTag> _baseline = new();
    private bool _blocked;
    private bool _resetFromCorrupt;

    /// <summary>标签定义列表。写入前请使用 TryCreate / TryDelete，避免绕过名称与颜色校验。</summary>
    public List<LibraryTag> Tags { get; private set; } = new();

    /// <summary>当前使用的标签文件；自测可传入临时路径，生产默认 data\tags.json。</summary>
    public string FilePath => _filePath;

    /// <summary>最近一次 Load 因 JSON 损坏而留档的文件路径；未发生损坏时为 null。</summary>
    public string? LastCorruptArchivePath { get; private set; }

    /// <summary>最近一次 Load 失败（读失败或损坏留档失败）的原因；成功后为 null。</summary>
    public string? LastLoadError { get; private set; }

    /// <summary>最近一次 Save 失败原因；成功后为 null。</summary>
    public string? LastWriteError { get; private set; }

    /// <summary>true 表示上次 Load 未成功读取且未能安全留档，任何写入都会被拒绝；再次 Load 成功可解除。</summary>
    public bool IsWriteBlocked => _blocked;

    public LibraryTagStore(string? filePath = null)
        => _filePath = string.IsNullOrWhiteSpace(filePath) ? AppPaths.TagsFile : Path.GetFullPath(filePath);

    /// <summary>
    /// 读取标签文件。文件不存在 → 空库；共享/锁冲突等读失败 → 禁写、保留原文件，等待再次 Load 重试；
    /// JSON 真损坏 → 唯一留档成功后才按空库继续，留档失败则禁写。
    /// </summary>
    public void Load()
    {
        lock (_gate)
        {
            LastCorruptArchivePath = null;
            LastLoadError = null;
            try
            {
                using var gate = StorageFiles.AcquireLock(_filePath);
                LoadUnderLock();
            }
            catch (Exception ex)
            {
                _blocked = true;
                LastLoadError = "读取标签库失败：" + ex.Message;
                Log.Warn(LastLoadError + "（未视为损坏，已禁止写入并保留原文件；稍后重试读取）");
            }
        }
    }

    private void LoadUnderLock()
    {
        var raw = StorageFiles.ReadAllTextOrNull(_filePath);
        if (raw is null)
        {
            Tags = new List<LibraryTag>();
            _baseline = new List<LibraryTag>();
            _blocked = false;
            _resetFromCorrupt = false;
            return;
        }

        List<LibraryTag>? clean;
        try
        {
            clean = ParseAndClean(raw);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            Log.Warn("读取标签库发现 JSON 损坏：" + ex.Message);
            if (!StorageFiles.TryArchiveCorrupt(_filePath, out var archived, out var archiveError))
            {
                _blocked = true;
                LastLoadError = "标签库文件损坏，且唯一留档失败（" + archiveError + "）；已禁止写入，原文件保持不变。";
                Tags = new List<LibraryTag>();
                _baseline = new List<LibraryTag>();
                Log.Warn(LastLoadError);
                return;
            }
            LastCorruptArchivePath = archived;
            Tags = new List<LibraryTag>();
            _baseline = new List<LibraryTag>();
            _blocked = false;
            _resetFromCorrupt = true;
            Log.Warn("损坏的标签库已唯一留档到：" + archived);
            return;
        }

        Tags = clean;
        _baseline = Clone(clean);
        _blocked = false;
        _resetFromCorrupt = false;
    }

    private static List<LibraryTag> ParseAndClean(string raw)
    {
        var loaded = JsonSerializer.Deserialize<List<LibraryTag?>>(raw, Json);
        if (loaded is null) throw new JsonException("顶层不是标签数组");
        var clean = new List<LibraryTag>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawTag in loaded)
        {
            if (rawTag is null) continue;
            var id = (rawTag.Id ?? "").Trim();
            var name = (rawTag.Name ?? "").Trim();
            if (id.Length == 0 || name.Length == 0) continue;
            if (name.Length > MaxNameLength) name = name[..MaxNameLength];
            if (!ids.Add(id) || !names.Add(name)) continue;
            clean.Add(new LibraryTag { Id = id, Name = name, Color = NormalizeColor(rawTag.Color) });
        }
        return clean;
    }

    /// <summary>
    /// 原子保存标签库。被禁写（读失败/损坏留档失败）时直接返回 false，绝不写出空库。
    /// 在跨进程短锁内读取磁盘并与上次成功加载/保存的基线做三方合并，保留其它实例新增的标签；失败原因见 <see cref="LastWriteError"/>。
    /// </summary>
    public bool Save()
    {
        lock (_gate)
        {
            if (_blocked)
            {
                LastWriteError = LastLoadError ?? "标签库尚未成功读取，已禁止写入以避免覆盖原文件。";
                Log.Warn("保存标签库被拒绝：" + LastWriteError);
                return false;
            }
            try
            {
                using var gate = StorageFiles.AcquireLock(_filePath);
                var raw = StorageFiles.ReadAllTextOrNull(_filePath);
                List<LibraryTag> disk;
                var diskCorrupt = false;
                if (raw is null) disk = new List<LibraryTag>();
                else
                {
                    try { disk = ParseAndClean(raw); }
                    catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
                    {
                        Log.Warn("保存标签库时发现磁盘 JSON 损坏：" + ex.Message);
                        disk = new List<LibraryTag>();
                        diskCorrupt = true;
                    }
                }

                if (diskCorrupt)
                {
                    if (!_resetFromCorrupt)
                    {
                        LastWriteError = "当前标签库文件无法解析（可能被其它程序改坏），已取消保存且未覆盖原文件。";
                        Log.Warn(LastWriteError);
                        return false;
                    }
                    // 本次 Load 已留档成功；写入前再唯一留档一次（同一损坏内容，绝不覆盖任何已有留档）。
                    if (!StorageFiles.TryArchiveCorrupt(_filePath, out var archived, out var err))
                    {
                        _blocked = true;
                        LastWriteError = "标签库文件损坏，且写入前再次留档失败（" + err + "）；已禁止写入，原文件保持不变。";
                        Log.Warn(LastWriteError);
                        return false;
                    }
                    if (archived is not null) LastCorruptArchivePath = archived;
                }

                var merged = MergeTags(_baseline, disk, Tags);
                StorageFiles.WriteTextAtomic(_filePath, JsonSerializer.Serialize(merged, Json));
                Tags = merged;
                _baseline = Clone(merged);
                _resetFromCorrupt = false;
                _blocked = false;
                LastWriteError = null;
                return true;
            }
            catch (Exception ex)
            {
                LastWriteError = "写入标签库失败：" + ex.Message + "。原标签库未被覆盖，请检查 data 目录写入权限或磁盘空间。";
                Log.Warn(LastWriteError);
                return false;
            }
        }
    }

    private static List<LibraryTag> MergeTags(List<LibraryTag> baseline, List<LibraryTag> disk, List<LibraryTag> local)
    {
        var b = baseline.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var d = disk.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<LibraryTag>();
        foreach (var l in local)
        {
            if (!seen.Add(l.Id)) continue;
            if (!d.TryGetValue(l.Id, out var dv))
            {
                // 磁盘没有：本地新增/改过则保留；本地未改说明是别的实例删除 → 跟随删除。
                if (!(b.TryGetValue(l.Id, out var bv) && Same(bv, l))) result.Add(l);
                continue;
            }
            if (!b.TryGetValue(l.Id, out var baseTag) || Same(baseTag, l))
            {
                // 本地相对基线没改 → 用磁盘（保留别的实例的修改）。
                result.Add(dv);
            }
            else if (Same(baseTag, dv))
            {
                // 只有本地相对基线改了 → 本地改动生效。
                result.Add(l);
            }
            else
            {
                // 两端都改了同一标签：按字段合并（本地改过的字段用本地，否则接受磁盘），
                // 避免“本实例改颜色”覆盖“另一实例刚重命名”。同一字段两边同时改仍为本地最后写入。
                result.Add(new LibraryTag
                {
                    Id = l.Id,
                    Name = !string.Equals(l.Name, baseTag.Name, StringComparison.Ordinal) ? l.Name : dv.Name,
                    Color = !string.Equals(l.Color, baseTag.Color, StringComparison.OrdinalIgnoreCase) ? l.Color : dv.Color
                });
            }
        }
        foreach (var dv in disk)
        {
            if (seen.Contains(dv.Id)) continue;
            if (b.TryGetValue(dv.Id, out var bv) && Same(bv, dv)) continue; // 本地删除且磁盘未改 → 删除生效
            result.Add(dv); // 别的实例的并发新增，或删除与并发修改冲突时保留磁盘较新内容
        }
        return result;
    }

    private static bool Same(LibraryTag a, LibraryTag b) =>
        string.Equals(a.Id, b.Id, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.Name, b.Name, StringComparison.Ordinal) &&
        string.Equals(a.Color, b.Color, StringComparison.OrdinalIgnoreCase);

    private static List<LibraryTag> Clone(List<LibraryTag> source) =>
        source.Select(t => new LibraryTag { Id = t.Id, Name = t.Name, Color = t.Color }).ToList();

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
    /// 非法颜色使用默认色。读取失败/损坏留档失败后的禁写状态会拒绝新建并返回原因；保存失败会回滚新增项。
    /// </summary>
    public bool TryCreate(string? name, string? color, out LibraryTag? created, out string error)
    {
        lock (_gate)
        {
            created = null;
            error = "";
            // 读失败后的重试：重新尝试安全读取；仍失败则停留在禁写状态。
            if (_blocked) Load();
            if (_blocked)
            {
                error = LastLoadError ?? "标签库尚未成功读取，已禁止写入以避免覆盖原文件。请稍后重试。";
                return false;
            }
            var clean = (name ?? "").Trim();
            if (clean.Length == 0) { error = "标签名称不能为空。"; return false; }
            if (clean.Length > MaxNameLength) { error = $"标签名称不能超过 {MaxNameLength} 个字符。"; return false; }
            if (ContainsName(clean)) { error = $"标签「{clean}」已存在（不区分大小写）。"; return false; }

            var tag = new LibraryTag { Id = Guid.NewGuid().ToString("N"), Name = clean, Color = NormalizeColor(color) };
            Tags.Add(tag);
            if (!Save())
            {
                Tags.RemoveAll(t => string.Equals(t.Id, tag.Id, StringComparison.OrdinalIgnoreCase));
                error = LastWriteError ?? "无法写入标签库，请检查 data 目录的写入权限。";
                return false;
            }
            created = tag;
            return true;
        }
    }

    /// <summary>按 Id 删除标签并立即保存；不存在视为安全空操作，保存失败会回滚到原位置。</summary>
    public bool TryDelete(string? id, out string error)
    {
        lock (_gate)
        {
            error = "";
            if (_blocked) Load();
            if (_blocked)
            {
                error = LastLoadError ?? "标签库尚未成功读取，已禁止写入以避免覆盖原文件。请稍后重试。";
                return false;
            }
            var index = Tags.FindIndex(t => string.Equals(t.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            if (index < 0) { error = "标签不存在或已被删除。"; return false; }
            var removed = Tags[index];
            Tags.RemoveAt(index);
            if (!Save())
            {
                Tags.Insert(Math.Clamp(index, 0, Tags.Count), removed);
                error = LastWriteError ?? "无法写入标签库，请检查 data 目录的写入权限。";
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// P1-D：重命名标签（仅改 tags.json 的 Name；Id 与游戏 TagIds 引用保持不变）。
    /// 空名称、超过 20 字、忽略大小写的其它标签重名、不存在 Id 或禁写状态均明确拒绝且不改内存/磁盘。
    /// 名称（去首尾空白后）与原名称完全一致时不写盘；保存失败回滚内存名称。成功时返回 true、error 为空。
    /// </summary>
    public bool TryRename(string? id, string? name, out string error)
        => TryUpdateCore(id, updateName: true, name: name, updateColor: false, color: null, out error);

    /// <summary>
    /// P1-D：改标签颜色（必须是 #RRGGBB，规范成大写后仅写入 tags.json；不改 Id/引用）。
    /// 非法颜色（空、red、#12345、#GGGGGG 等）明确拒绝且不改内存/磁盘；规范化后颜色未变时不写盘；保存失败回滚内存颜色。
    /// </summary>
    public bool TryUpdateColor(string? id, string? color, out string error)
        => TryUpdateCore(id, updateName: false, name: null, updateColor: true, color: color, out error);

    /// <summary>
    /// P1-D：一次调用同时更新名称与颜色（先完整校验两者，全部通过后一次原子保存；任一非法则两者都不改）。
    /// 名称规则同 <see cref="TryRename"/>，颜色规则同 <see cref="TryUpdateColor"/>；两者规范化后都未变化时不写盘。
    /// </summary>
    public bool TryUpdate(string? id, string? name, string? color, out string error)
        => TryUpdateCore(id, updateName: true, name: name, updateColor: true, color: color, out error);

    private bool TryUpdateCore(string? id, bool updateName, string? name, bool updateColor, string? color, out string error)
    {
        lock (_gate)
        {
            error = "";
            // 与 TryCreate/TryDelete 一致：读失败/损坏留档失败后的禁写状态先尝试安全重读，仍失败则拒绝。
            if (_blocked) Load();
            if (_blocked)
            {
                error = LastLoadError ?? "标签库尚未成功读取，已禁止写入以避免覆盖原文件。请稍后重试。";
                return false;
            }
            var tag = FindById(id);
            if (tag is null)
            {
                error = "标签不存在或已被删除。";
                return false;
            }

            var newName = tag.Name;
            var newColor = tag.Color;
            if (updateName)
            {
                var cleanName = (name ?? "").Trim();
                if (cleanName.Length == 0) { error = "标签名称不能为空。"; return false; }
                if (cleanName.Length > MaxNameLength) { error = $"标签名称不能超过 {MaxNameLength} 个字符。"; return false; }
                if (ContainsName(cleanName, tag.Id)) { error = $"标签「{cleanName}」已存在（不区分大小写）。"; return false; }
                newName = cleanName;
            }
            if (updateColor)
            {
                var rawColor = (color ?? "").Trim();
                if (!IsValidColor(rawColor))
                {
                    error = "标签颜色必须是 #RRGGBB 格式（例如 #2563EB）。";
                    return false;
                }
                newColor = rawColor.ToUpperInvariant();
            }

            var nameChanged = updateName && !string.Equals(tag.Name, newName, StringComparison.Ordinal);
            var colorChanged = updateColor && !string.Equals(tag.Color, newColor, StringComparison.OrdinalIgnoreCase);
            if (!nameChanged && !colorChanged)
            {
                // 未改名也未改色：成功空操作，不触碰文件（不产生新的临时文件/时间戳变化）。
                return true;
            }

            var oldName = tag.Name;
            var oldColor = tag.Color;
            tag.Name = newName;
            tag.Color = newColor;
            if (!Save())
            {
                // Save 失败时 Tags 仍是本次内存对象（未进入成功替换）：恢复旧字段，磁盘保持原样。
                RestoreFields(tag.Id, oldName, oldColor);
                error = LastWriteError ?? "无法写入标签库，请检查 data 目录的写入权限。";
                return false;
            }
            return true;
        }
    }

    private void RestoreFields(string id, string oldName, string oldColor)
    {
        var current = Tags.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
        if (current is null) return;
        current.Name = oldName;
        current.Color = oldColor;
    }
}
