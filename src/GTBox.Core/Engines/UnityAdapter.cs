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
            result.Summary = "没有可读的 Unity 资源";
            return result;
        }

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
}
