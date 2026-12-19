using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core.Storage;

/// <summary>本地数据文件写入失败。调用方（UI/CLI）必须把消息展示给用户，不能当作保存成功。</summary>
public sealed class StorageWriteException : IOException
{
    public StorageWriteException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// P0-2 本地数据落盘公共设施：跨进程短锁、共享读、刷盘原子替换、唯一损坏留档。
/// 只供 Core 内部存储实现复用；不改变任何现有公开 API 的语义。
/// </summary>
internal static class StorageFiles
{
    public const int DefaultLockTimeoutMs = 8_000;
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private sealed class LockHandle : IDisposable
    {
        private FileStream? _stream;
        public LockHandle(FileStream stream) => _stream = stream;
        public void Dispose()
        {
            try { _stream?.Dispose(); } finally { _stream = null; }
        }
    }

    private static bool IsSharingOrLockViolation(IOException ex)
    {
        var code = ex.HResult & 0xFFFF;
        return code == 32 || code == 33;
    }

    /// <summary>
    /// 数据文件旁的 .lock 文件以 FileShare.None 独占打开，进程退出/崩溃时由系统释放。
    /// 仅共享冲突重试；目录不可写等真实错误立即抛出，不降级成“无锁也写”。
    /// </summary>
    public static IDisposable AcquireLock(string dataFilePath, int timeoutMs = DefaultLockTimeoutMs)
    {
        var lockPath = dataFilePath + ".lock";
        var dir = Path.GetDirectoryName(lockPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var deadline = Environment.TickCount64 + Math.Max(1, timeoutMs);
        while (true)
        {
            try
            {
                // 只读打开锁文件同样能以 FileShare.None 独占；只要求目录允许创建（首次），不要求已有锁文件可写。
                var fs = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.Read, FileShare.None, 1, FileOptions.None);
                return new LockHandle(fs);
            }
            catch (IOException ex) when (IsSharingOrLockViolation(ex))
            {
                if (Environment.TickCount64 >= deadline)
                    throw new TimeoutException($"等待数据文件锁超时（{timeoutMs / 1000} 秒），可能有其它 GTBox 实例正在写入：{lockPath}", ex);
                Thread.Sleep(20);
            }
        }
    }

    /// <summary>共享读：允许其它实例同时读或原子替换，但遇到真正的独占/共享冲突会抛出（由调用方当作“读失败”，不是损坏）。</summary>
    public static string? ReadAllTextOrNull(string path)
    {
        if (Directory.Exists(path)) throw new IOException("数据文件路径被目录占用：" + path);
        if (!File.Exists(path)) return null;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return sr.ReadToEnd();
    }

    /// <summary>同目录唯一临时文件 → 刷盘 → 原子替换；任何失败都抛出，原文件保持原样。</summary>
    public static void WriteTextAtomic(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        var bytes = Utf8NoBom.GetBytes(content);
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(flushToDisk: true);
            }
            if (File.Exists(path))
            {
                try
                {
                    File.Replace(tmp, path, null, ignoreMetadataErrors: true);
                    tmp = "";
                    return;
                }
                catch (FileNotFoundException) { }
                catch (PlatformNotSupportedException) { }
                catch (IOException ex) when (IsReplaceUnsupported(ex)) { }
            }
            File.Move(tmp, path, overwrite: true);
            tmp = "";
        }
        finally
        {
            if (tmp.Length > 0)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }

    private static bool IsReplaceUnsupported(IOException ex)
    {
        var code = ex.HResult & 0xFFFF;
        return code == 1 || code == 50; // ERROR_INVALID_FUNCTION / ERROR_NOT_SUPPORTED
    }

    /// <summary>
    /// 把损坏原文件复制为同目录唯一留档（毫秒时间戳 + 随机后缀，CreateNew 不覆盖）；失败时返回 false，调用方必须拒绝覆盖原文件。
    /// </summary>
    public static bool TryArchiveCorrupt(string path, out string? archivePath, out string error)
    {
        archivePath = null;
        error = "";
        try
        {
            if (!File.Exists(path)) { error = "原文件不存在"; return false; }
            var dir = Path.GetDirectoryName(path) ?? "";
            for (var attempt = 0; attempt < 64; attempt++)
            {
                var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                var dest = Path.Combine(dir, Path.GetFileName(path) + ".corrupt-" + stamp + "-" + Guid.NewGuid().ToString("N")[..8]);
                var created = false;
                try
                {
                    using (var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var dst = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        src.CopyTo(dst);
                        dst.Flush(flushToDisk: true);
                        if (src.Length != dst.Length) throw new IOException("损坏文件留档字节数不一致");
                    }
                    archivePath = dest;
                    return true;
                }
                catch (IOException) when (!created && File.Exists(dest))
                {
                    // 极小概率撞名：换随机后缀重试，绝不覆盖已有留档。
                }
                catch
                {
                    if (created) { try { File.Delete(dest); } catch { } }
                    throw;
                }
            }
            error = "无法生成唯一的损坏留档路径";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            archivePath = null;
            return false;
        }
    }
}

/// <summary>
/// 三方合并（基线 / 当前磁盘 / 本次内存）JSON：对象逐键递归、带 Id 的对象数组逐项合并，其余按“本地改过则本地、否则磁盘”。
/// 用于 SettingsStore 与 LibraryStore 的跨进程防丢更新；不修改入参。
/// </summary>
internal static class StorageJsonMerge
{
    private static readonly JsonSerializerOptions Output = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Merge(string? baselineJson, string diskJson, string localJson)
    {
        var b = Parse(baselineJson);
        var d = Parse(diskJson);
        var l = Parse(localJson);
        return MergeNode(b, d, l)?.ToJsonString(Output) ?? "null";
    }

    private static JsonNode? Parse(string? json)
        => string.IsNullOrWhiteSpace(json)
            ? null
            : JsonNode.Parse(json, nodeOptions: null, documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });

    private static bool TryGet(JsonObject obj, string key, out JsonNode? value)
    {
        if (obj.TryGetPropertyValue(key, out value)) return true;
        foreach (var kv in obj)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { value = kv.Value; return true; }
        }
        value = null;
        return false;
    }

    private static JsonNode? MergeNode(JsonNode? baseline, JsonNode? disk, JsonNode? local)
    {
        if (JsonNode.DeepEquals(local, baseline)) return disk?.DeepClone();
        if (JsonNode.DeepEquals(local, disk)) return local?.DeepClone();

        if (local is JsonObject lo && disk is JsonObject dobj && baseline is JsonObject bo)
        {
            var keys = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in lo) if (seen.Add(kv.Key)) keys.Add(kv.Key);
            foreach (var kv in dobj) if (seen.Add(kv.Key)) keys.Add(kv.Key);
            foreach (var kv in bo) if (seen.Add(kv.Key)) keys.Add(kv.Key);
            var result = new JsonObject();
            foreach (var key in keys)
            {
                TryGet(lo, key, out var lv);
                TryGet(dobj, key, out var dv);
                TryGet(bo, key, out var bv);
                var merged = MergeNode(bv, dv, lv);
                if (merged is not null) result[key] = merged;
            }
            return result;
        }

        if (local is JsonArray la && disk is JsonArray da && baseline is JsonArray ba &&
            TryMergeArraysById(ba, da, la, out var mergedArray))
        {
            return mergedArray;
        }
        return local?.DeepClone();
    }

    private static bool TryMergeArraysById(JsonArray baseline, JsonArray disk, JsonArray local, out JsonArray result)
    {
        result = new JsonArray();
        var b = MapById(baseline);
        var d = MapById(disk);
        var l = MapById(local);
        if (b is null || d is null || l is null) return false;

        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in l) if (seen.Add(kv.Key)) keys.Add(kv.Key);
        foreach (var kv in d) if (seen.Add(kv.Key)) keys.Add(kv.Key);

        foreach (var key in keys)
        {
            var hasL = l.TryGetValue(key, out var lv);
            var hasD = d.TryGetValue(key, out var dv);
            var hasB = b.TryGetValue(key, out var bv);
            if (hasL && hasD)
            {
                // 两边都有：同一 Id 的对象递归合并字段（保留各自改动）；非对象/特殊数组由 MergeNode 按本地最后写入。
                var mergedItem = hasB ? MergeNode(bv, dv, lv) : lv?.DeepClone();
                if (mergedItem is not null) result.Add(mergedItem);
            }
            else if (hasL)
            {
                // 磁盘已无此项：本地未改说明是别的实例删除，跟随删除；本地新增/改过的保留。
                if (!(hasB && JsonNode.DeepEquals(lv, bv))) result.Add(lv!.DeepClone());
            }
            else if (hasD)
            {
                if (hasB && JsonNode.DeepEquals(dv, bv)) continue; // 本地删除且磁盘未改 → 删除生效
                result.Add(dv!.DeepClone()); // 别的实例新增，或删除与并发修改冲突时保留磁盘较新内容
            }
        }
        return true;
    }

    private static Dictionary<string, JsonNode?>? MapById(JsonArray arr)
    {
        var map = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in arr)
        {
            if (item is not JsonObject obj || !TryGet(obj, "Id", out var idNode) || idNode is null) return null;
            string? id;
            try { id = idNode.GetValue<string>(); } catch { return null; }
            if (string.IsNullOrEmpty(id) || !map.TryAdd(id, obj)) return null;
        }
        return map;
    }

    /// <summary>把合并结果复制回原实例，保持 UI/调用方持有的对象引用有效。</summary>
    public static void CopyObjectValues<T>(T target, T source) where T : class
    {
        foreach (var p in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
            p.SetValue(target, p.GetValue(source));
        }
    }
}
