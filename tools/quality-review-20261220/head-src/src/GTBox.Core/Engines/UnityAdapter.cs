using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// Unity 游戏（只读）：读 <c>*.unity3d</c> / <c>*.bundle</c> 资源包和 <c>*_Data/*.assets</c>，
/// 从解压后的序列化数据里扫出"长度前缀 + UTF-8"的字符串（Unity 的 string 就是这么存的）。
///
/// 不做的事：不解析 MonoBehaviour 的 typetree（IL2CPP 游戏没有，字段名/类型全在 GameAssembly.dll 里），
/// 所以只能做**启发式文本提取**；写回同样不做（改长度会破坏序列化偏移）。
/// </summary>
public sealed class UnityAdapter : IEngineAdapter
{
    private const int MinStringLength = 4;
    private const int MaxStringLength = 2000;
    /// <summary>最多扫多少解压后的字节，避免个别巨型包跑太久。</summary>
    private const long MaxScanBytes = 512L * 1024 * 1024;

    public string Id => "unity";
    public string DisplayName => "Unity";
    public bool CanExtract => true;
    public bool CanPatch => false;      // 只读

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var sources = FindSources(game);
        if (sources.Count == 0)
        {
            result.Warnings.Add("没找到 Unity 的资源包（*.unity3d / *.bundle / *_Data/*.assets）。");
            // 仍然允许扫 IL2CPP 字面量：有些游戏资源全在 exe/Data 里，只有元数据可读
            if (options.IncludeUnityLiterals)
                ScanIl2CppLiterals(game, options, result, progress, ct);
            if (result.Segments.Count == 0) result.Summary = "没有可读的 Unity 资源";
            return result;
        }

        // Mono 构建：剧情在 Assembly-CSharp.dll 的字符串字面量里，先扫它
        // （resources.assets 里多是 shader 属性名，如 Font Material / Main Color）
        ScanMonoAssemblies(game, options, result, progress, ct);

        long scanned = 0;
        foreach (var (path, isBundle) in sources)
        {
            ct.ThrowIfCancellationRequested();
            if (scanned >= MaxScanBytes)
            {
                result.Warnings.Add($"已扫够 {MaxScanBytes / 1024 / 1024} MB，剩下的资源包跳过（可在设置里再跑一次同一游戏只翻新增）。");
                break;
            }

            var name = Path.GetFileName(path);
            try
            {
                if (isBundle)
                {
                    UnityBundle bundle;
                    try { bundle = UnityBundle.Open(path); }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"{name}：{ex.Message}");
                        continue;
                    }

                    result.Warnings.Add($"{name}：Unity {bundle.UnityRevision}，UnityFS v{bundle.Version}，" +
                                        $"压缩={CompressionName(bundle.CompressionType)}，{bundle.Blocks.Count} 块，" +
                                        $"解压后约 {bundle.TotalUncompressed / 1024 / 1024} MB");
                    if (bundle.CompressionType == UnityBundle.CompressionLzma)
                    {
                        result.Warnings.Add($"{name}：LZMA 压缩暂不支持，已跳过。");
                        continue;
                    }

                    int index = 0;
                    foreach (var chunk in bundle.ReadChunks(ct))
                    {
                        if (scanned >= MaxScanBytes) break;
                        scanned += chunk.Length;
                        var rel = $"unity|{name}#块{index++}";
                        int before = result.Segments.Count;
                        ScanBytes(chunk, rel, options, result);
                        result.FilesScanned++;
                        var added = result.Segments.Count - before;
                        if (added > 0) progress?.Report($"{rel}：{added} 条");
                    }
                }
                else
                {
                    var bytes = File.ReadAllBytes(path);
                    if (scanned + bytes.Length > MaxScanBytes) bytes = bytes[..(int)Math.Max(0, MaxScanBytes - scanned)];
                    scanned += bytes.Length;
                    int before = result.Segments.Count;
                    ScanBytes(bytes, "unity|" + name, options, result);
                    result.FilesScanned++;
                    var added = result.Segments.Count - before;
                    if (added > 0) progress?.Report($"{name}：{added} 条");
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{name}：{ex.GetType().Name} {ex.Message}");
            }
        }

        // IL2CPP：字符串字面量都在 *_Data/il2cpp_data/Metadata/global-metadata.dat 里。
        // 默认不开：字面量混着大量引擎/.NET 内部报错串，真正的剧情在 assets 的 MonoBehaviour 字段里。
        if (options.IncludeUnityLiterals)
            ScanIl2CppLiterals(game, options, result, progress, ct);
        else
            result.Warnings.Add("提示：Unity 的字符串字面量（IL2CPP 元数据）默认不扫——里面混着大量引擎内部报错串。" +
                                "需要时用命令行 extract --literals 打开。");

        if (result.Segments.Count == 0)
            result.Warnings.Add("资源包里没扫到像剧情的文本：可能是 IL2CPP 把文案编进代码、或文本用了自定义序列化。");

        result.Warnings.Add("Unity 目前只读：能提取、能翻译、能导出；写回不做（改长度会破坏序列化偏移）。");
        result.Summary = $"扫描 {result.FilesScanned} 个资源/块，提取 {result.Segments.Count} 条";
        Log.Info(result.Summary);
        return result;
    }

    private static string CompressionName(int type) => type switch
    {
        UnityBundle.CompressionNone => "无",
        UnityBundle.CompressionLzma => "LZMA",
        UnityBundle.CompressionLz4 => "LZ4",
        UnityBundle.CompressionLz4Hc => "LZ4HC",
        _ => "未知(" + type + ")"
    };

    /// <summary>找资源：优先 *.unity3d/*.bundle，其次 *_Data 下的 *.assets。</summary>
    private static List<(string path, bool isBundle)> FindSources(GameEntry game)
    {
        var list = new List<(string, bool)>();
        var dirs = new List<string> { game.RootDir };
        try
        {
            dirs.AddRange(Directory.EnumerateDirectories(game.RootDir, "*_Data", SearchOption.TopDirectoryOnly));
        }
        catch { }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in dirs.Distinct())
        {
            foreach (var pattern in new[] { "*.unity3d", "*.bundle" })
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories))
                        if (seen.Add(Path.GetFullPath(f))) list.Add((f, true));
                }
                catch { }
            }
        }

        // 没有 bundle 才退回扫 *.assets（有些游戏把资源散着放）
        if (list.Count == 0)
        {
            foreach (var dir in dirs.Distinct())
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*.assets", SearchOption.AllDirectories))
                        if (seen.Add(Path.GetFullPath(f))) list.Add((f, false));
                }
                catch { }
            }
        }
        return list;
    }

    /// <summary>扫"u32 长度 + UTF-8"字符串（Unity 的 string 序列化格式）。</summary>
    private static void ScanBytes(byte[] data, string rel, ExtractionOptions options, ExtractionResult result)
    {
        var span = data.AsSpan();
        var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
        for (int i = 0; i + 4 <= span.Length; i++)
        {
            var len = BitConverter.ToUInt32(span[i..(i + 4)]);
            if (len < MinStringLength || len > MaxStringLength) continue;
            if (i + 4 + (int)len > span.Length) continue;

            string text;
            try { text = strict.GetString(span.Slice(i + 4, (int)len)); }
            catch (DecoderFallbackException) { continue; }
            if (text.IndexOf('\0') >= 0) continue;

            if (!LooksLikeProse(text) || !TextFilter.ShouldTranslate(text, options)) continue;
            if (LooksLikeUnityNoise(text)) continue;

            result.Segments.Add(new Segment
            {
                Id = $"{rel}#{result.Segments.Count}",
                File = rel,
                Locator = result.Segments.Count.ToString(),
                Original = text,
                Kind = "message"
            });
            i += 3 + (int)len;
        }
    }

    /// <summary>Unity 引擎内部/资源路径/类型名，不是剧情。</summary>
    private static bool LooksLikeUnityNoise(string s)
    {
        if (s.StartsWith("UnityEngine.") || s.StartsWith("UnityEditor.") || s.StartsWith("Assets/") ||
            s.StartsWith("Packages/") || s.StartsWith("Library/") || s.StartsWith("resources/") ||
            s.StartsWith("m_") || s.Contains(".cs") && s.Length < 40)
            return true;
        if (s.Contains("://") || s.Contains("\\")) return true;
        // GUID / 16 进制串
        if (s.Length >= 32 && s.All(c => Uri.IsHexDigit(c))) return true;
        // 全大写常量 / 类型名（PureCamelCase 且无空格）
        if (!s.Any(char.IsWhiteSpace))
        {
            if (s.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_')) return true;
            var letters = s.Count(char.IsLetter);
            var upper = s.Count(char.IsUpper);
            if (letters >= 4 && upper >= 2 && s.Length <= 24 && letters == s.Length) return true;  // e.g. "MonoBehaviour"
            if (s.Contains('_')) return true;
        }
        return false;
    }

    /// <summary>
    /// 像自然语言。Unity 的二进制数据里"随便 4 个字节当长度"也能解出可打印串，
    /// 所以这里比 Godot 那边严得多：要么有 CJK，要么是"多个词 + 高字母占比 + 有元音"。
    /// </summary>
    private static bool LooksLikeProse(string s)
    {
        if (s.Length < MinStringLength) return false;
        if (s.Contains('\uFFFD') || s.Contains('\u0000')) return false;
        if (!char.IsLetter(s[0]) && s[0] != '"' && s[0] != '\'' && s[0] != '[') return false;

        // 太长的字符重复（"NNNNNNN"）基本是压缩数据
        char prev = '\0';
        int run = 0;
        foreach (var c in s)
        {
            if (c == prev) { if (++run >= 4) return false; }
            else { run = 1; prev = c; }
        }

        var letters = s.Count(char.IsLetter);
        if (letters < 3) return false;
        if (letters < s.Length * 0.6) return false;

        // CJK：直接算文案
        if (s.Count(c => c >= '\u3040' && c <= '\u30ff' || c >= '\u4e00' && c <= '\u9fff') >= 2)
            return true;

        // 拉丁：至少两个词，且含元音（排除 "4HYbovxyyy" 这种）
        var words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                     .Count(w => w.Count(char.IsLetter) >= 1);
        if (words < 2) return false;
        var hasVowel = s.Any(c => "aeiouAEIOU".Contains(c));
        if (!hasVowel) return false;
        // 大写占比过高（如 "BHYBOVXY"）不像句子
        var upper = s.Count(char.IsUpper);
        return upper <= letters * 0.6;
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        result.Warnings.Add("Unity 的写回还没实现：这次没有改动任何游戏文件。" +
                            "（改序列化资源要重算对象偏移，风险很高）");
        return result;
    }

    public string? FindSaveDirectory(GameEntry game) => null;

    // ───────────────────── IL2CPP 字符串字面量 ─────────────────────

    private const uint Il2CppMagic = 0xFAB11BAF;

    /// <summary>代码模板/调试串的特征，用来把 IL2CPP 字面量里的噪音挡掉。</summary>
    private static readonly string[] CodeMarkers =
    {
        "ToString(", "override ", "string[]", "data[\"", "public ", "private ", "protected ",
        "override", "#define", "UnityEngine.", "System.", "get_", "set_", "=>", "::",
        "static ", "virtual ", "class ", "struct ", "var ", "\t\t",
        // Unity 引擎/框架自己的报错和内部提示（实测占 IL2CPP 字面量的大头，不是游戏文案）
        "was not found", "cannot be", "not valid", "is not valid", "Corrupt ", "Invalid ",
        "invalid ", "Failed to", "failed to", "Unsupported ", "must be", "Unable to",
        "doesn't match", "does not match", "TryAdd", "not supported", "not registered",
        "is already", "was called", "IndexOutOfRange", "NullReference", "OutOfMemory"
    };

    /// <summary>
    /// 扫 IL2CPP 的 <c>global-metadata.dat</c>：所有字符串字面量都在这里
    /// （头 24 字节给出 stringLiteral 表偏移/条数与字面量数据区的偏移/大小，
    /// 每条是 <c>uint32 长度 + int32 数据索引</c>，长度包含结尾 NUL）。
    /// </summary>
    private static void ScanIl2CppLiterals(GameEntry game, ExtractionOptions options,
        ExtractionResult result, IProgress<string>? progress, CancellationToken ct)
    {
        foreach (var meta in FindMetadataFiles(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, meta).Replace('\\', '/');
            byte[] data;
            try { data = File.ReadAllBytes(meta); }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); continue; }

            if (data.Length < 32 || BitConverter.ToUInt32(data, 0) != Il2CppMagic)
            {
                result.Warnings.Add($"{rel}：不是 IL2CPP 元数据（magic 不匹配），跳过。");
                continue;
            }

            int version = BitConverter.ToInt32(data, 4);
            int litOffset = BitConverter.ToInt32(data, 8);
            int litCount = BitConverter.ToInt32(data, 12);
            int dataOffset = BitConverter.ToInt32(data, 16);
            int dataSize = BitConverter.ToInt32(data, 20);
            if (litOffset <= 0 || litCount <= 0 || dataOffset <= 0 ||
                litOffset + (long)litCount * 8 > data.Length || dataOffset + (long)dataSize > data.Length)
            {
                result.Warnings.Add($"{rel}：元数据版本 v{version} 的字符串表越界，跳过。");
                continue;
            }

            int added = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < litCount; i++)
            {
                if ((i & 0xFFF) == 0) ct.ThrowIfCancellationRequested();
                int baseIdx = litOffset + i * 8;
                int length = BitConverter.ToInt32(data, baseIdx);
                int dataIndex = BitConverter.ToInt32(data, baseIdx + 4);
                if (length <= 2 || length > MaxStringLength) continue;

                long start = (long)dataOffset + dataIndex;
                if (start < 0 || start + length - 1 > data.Length) continue;

                string text;
                try { text = Encoding.UTF8.GetString(data, (int)start, length - 1); }
                catch { continue; }

                if (!LooksLikeLiteral(text, options)) continue;
                if (!seen.Add(text)) continue;

                result.Segments.Add(new Segment
                {
                    Id = $"{rel}|lit{i}",
                    File = rel,
                    Locator = i.ToString(),
                    Original = text,
                    Kind = "runtime"      // 运行时字面量：只读，配合 XUnity 外挂生效
                });
                added++;
            }
            result.FilesScanned++;
            var msg = $"{rel}：IL2CPP 元数据 v{version}，{litCount:N0} 条字面量，收下 {added:N0} 条";
            result.Warnings.Add(msg);
            if (added > 0) progress?.Report(msg);
        }
    }

    /// <summary>
    /// 扫 Mono 构建的托管程序集（<c>*_Data/Managed/*.dll</c>）：C# 字符串字面量在 CLR 的 #US 堆里，
    /// 是 UTF-16LE。Unity Mono 的剧情/UI 文案基本都在这里；只读，不改 dll。
    /// </summary>
    private void ScanMonoAssemblies(GameEntry game, ExtractionOptions options,
        ExtractionResult result, IProgress<string>? progress, CancellationToken ct)
    {
        var dataDirs = new List<string>();
        try
        {
            dataDirs.AddRange(Directory.EnumerateDirectories(game.RootDir, "*_Data", SearchOption.TopDirectoryOnly));
        }
        catch { }
        foreach (var dataDir in dataDirs)
        {
            var managed = Path.Combine(dataDir, "Managed");
            if (!Directory.Exists(managed)) continue;
            // 只扫游戏自己的程序集。框架程序集（System.* / UnityEngine.* / Mono.* / mscorlib /
            // netstandard）里的字符串是 .NET 与引擎内部报错，扫进来全是噪音（实测 System.Data.dll 就有 794 条）。
            var dlls = new List<string>();
            try
            {
                foreach (var f in Directory.EnumerateFiles(managed, "*.dll", SearchOption.TopDirectoryOnly)
                             .OrderByDescending(x => new FileInfo(x).Length))
                {
                    var fn = Path.GetFileName(f);
                    if (!fn.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase) &&
                        !fn.StartsWith("Assembly-CSharp-firstpass", StringComparison.OrdinalIgnoreCase))
                        continue;
                    dlls.Add(f);
                }
            }
            catch { continue; }
            if (dlls.Count == 0) continue;

            foreach (var dll in dlls.Take(8))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var size = new FileInfo(dll).Length;
                    if (size <= 0 || size > 64L * 1024 * 1024) continue;
                    var bytes = File.ReadAllBytes(dll);
                    var already = new HashSet<string>(StringComparer.Ordinal);
                    int before = result.Segments.Count;
                    ScanUtf16Strings(bytes, "mono|" + Path.GetFileName(dll), options, result, already);
                    result.FilesScanned++;
                    var added = result.Segments.Count - before;
                    if (added > 0) progress?.Report($"{Path.GetFileName(dll)}：{added} 条");
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"{Path.GetFileName(dll)}：{ex.Message}");
                }
            }
        }
    }

    /// <summary>在字节流里找 UTF-16LE 可读字符串（可打印 ASCII + \0 交替）——即 C# 字符串字面量。</summary>
    private void ScanUtf16Strings(byte[] data, string rel, ExtractionOptions options,
        ExtractionResult result, HashSet<string> seen)
    {
        var sb = new System.Text.StringBuilder(256);
        var start = -1;
        for (var i = 0; i + 1 < data.Length; i += 2)
        {
            var lo = data[i];
            var hi = data[i + 1];
            var ok = hi == 0 && (lo == '\t' || lo == '\r' || lo == '\n' || (lo >= 0x20 && lo != 0x7F));
            if (ok)
            {
                if (start < 0) start = i;
                sb.Append((char)lo);
                continue;
            }
            if (start >= 0)
            {
                FlushMonoString(sb.ToString(), rel, start, options, result, seen);
                sb.Clear();
                start = -1;
            }
        }
        if (start >= 0) FlushMonoString(sb.ToString(), rel, start, options, result, seen);
    }

    private void FlushMonoString(string raw, string rel, int offset, ExtractionOptions options,
        ExtractionResult result, HashSet<string> seen)
    {
        var text = raw.Trim('\r', '\n', '\t', ' ');
        if (text.Length < 8 || text.Length > 400) return;
        if (!LooksLikeMonoDialogue(text, options)) return;
        if (!seen.Add(text)) return;
        result.Segments.Add(new Segment
        {
            Id = $"{rel}#{result.Segments.Count}",
            File = rel,
            Locator = "us" + offset.ToString("x") + ":" + text.Length,
            Original = text,
            Kind = "message"
        });
    }

    /// <summary>是否为"给人看"的文案：过滤类型名/路径/键名/代码/技术名。</summary>
    private static bool LooksLikeMonoDialogue(string text, ExtractionOptions options)
    {
        if (text.Contains('/') && !text.Contains(' ')) return false;
        if (text.Contains('\\') || text.Contains("::") || text.Contains("=>")) return false;
        // 日志/异常模板："{0} is not registered"、"ObjectPool: {0} object pooled" 这类不是剧情
        if (text.Contains('{') || text.Contains('`')) return false;
        if (text.Contains("Failed to") || text.Contains("is not ") || text.Contains("could not") ||
            text.Contains("cannot be") || text.Contains("Exception") || text.Contains("null")) return false;
        if (text.StartsWith("UnityEngine") || text.StartsWith("System.") || text.StartsWith("Unity.")) return false;
        if (text.Contains('_') && !text.Contains(' ')) return false;
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"^[A-Za-z0-9_.\-]+$")) return false;
        if (!TextFilter.ShouldTranslate(text, options)) return false;
        var t = text.Trim();
        if (TextFilter.ContainsCjk(t)) return t.Length >= 2;
        if (t.Length < 12) return false;
        // 语言名清单（"Afrikaans (South Africa)" / "Serbian (Cyrillic) (Serbia and Montenegro)"）
        // ——这是 I18N 表，不是剧情
        if (t.EndsWith(')') && t.Contains(" (")) return false;
        // 框架/资源层报错
        foreach (var noise in new[] { "shader", "Shader", "Naninovel/", "resource not found", "script name",
                                      "already exists", "not initialized", "never pooled" })
            if (t.Contains(noise, StringComparison.Ordinal)) return false;
        // 要求"多词短语"或"像一句话"，挡掉 Mouse ScrollWheel / Converter for resource of type 这类技术串
        var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var sentence = t[^1] is '.' or '!' or '?' or '…';
        return words >= 3 || (sentence && t.Length >= 30);
    }


    /// <summary>要不要收这条字面量：过滤代码模板、符号、路径、以及不是"给人看"的串。</summary>
    private static bool LooksLikeLiteral(string text, ExtractionOptions options)
    {
        if (text.Length < 3) return false;
        if (text[0] == '\t') return false;                       // 缩进 = 代码片段
        if (text.StartsWith("//") || text.StartsWith("/*")) return false;
        if (text.Contains("{0}") && text.Contains(" = ")) return false;
        foreach (var marker in CodeMarkers)
            if (text.Contains(marker, StringComparison.Ordinal)) return false;

        foreach (var ch in text)
            if (ch < 0x20 && ch != '\n' && ch != '\r') return false;

        if (!TextFilter.ShouldTranslate(text, options)) return false;

        // 「一个词」的碎片（Famil / AnyUr / BufferLis）几乎都是被截断的类型名，不是文案：
        // 要么是带空格的短语，要么像完整句子（以标点结尾），要么含 CJK。
        var trimmed = text.Trim();
        if (TextFilter.ContainsCjk(trimmed)) return trimmed.Length >= 2;
        if (trimmed.Length < 8) return false;
        var hasSpace = trimmed.Contains(' ');
        var endsLikeSentence = trimmed[^1] is '.' or '!' or '?' or ':' or '…' or '。' or '！' or '？';
        return hasSpace || endsLikeSentence;
    }

    private static IEnumerable<string> FindMetadataFiles(GameEntry game)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> found = Array.Empty<string>();
        try
        {
            found = Directory.EnumerateFiles(game.RootDir, "global-metadata.dat", SearchOption.AllDirectories);
        }
        catch { }
        foreach (var f in found)
            if (seen.Add(f)) yield return f;
    }
}
