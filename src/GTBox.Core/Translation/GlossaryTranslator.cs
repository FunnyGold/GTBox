using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>
/// 让术语表自己走翻译引擎：把 Source 批量发给引擎，填 Target。
/// 和正文翻译共用同一个 provider（并发/超时/重试都一样），不消耗正文缓存。
/// </summary>
public static class GlossaryTranslator
{
    public sealed class Result
    {
        public int Translated { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public List<string> Errors { get; } = new();
        public string Summary =>
            $"翻译术语 {Translated} 条" +
            (Skipped > 0 ? $"，跳过 {Skipped} 条（已有译文）" : "") +
            (Failed > 0 ? $"，失败 {Failed} 条" : "");
    }

    /// <summary>
    /// 批量翻译术语。overwrite=false 时只补 Target 为空或等于 Source 的条目。
    /// </summary>
    public static async Task<Result> TranslateAsync(
        IReadOnlyList<GlossaryEntry> entries,
        ITranslationProvider provider,
        ProviderContext ctx,
        string sourceLang,
        string targetLang,
        bool overwrite,
        Action<int, int>? progress = null,
        CancellationToken ct = default)
    {
        var result = new Result();
        var todo = entries
            .Where(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Source))
            .Where(e => overwrite || string.IsNullOrWhiteSpace(e.Target) || e.Target == e.Source)
            .ToList();
        result.Skipped = entries.Count(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Source)) - todo.Count;
        if (todo.Count == 0) return result;

        var batch = Math.Max(1, Math.Min(provider.MaxBatchSize, 50));
        for (int i = 0; i < todo.Count; i += batch)
        {
            ct.ThrowIfCancellationRequested();
            var slice = todo.Skip(i).Take(batch).ToList();
            try
            {
                var texts = slice.Select(e => e.Source).ToList();
                var translated = await provider.TranslateBatchAsync(texts, sourceLang, targetLang, ctx, ct);
                for (int k = 0; k < slice.Count && k < translated.Count; k++)
                {
                    var text = (translated[k] ?? "").Trim();
                    if (string.IsNullOrWhiteSpace(text) || text == slice[k].Source) { result.Failed++; continue; }
                    slice[k].Target = text;
                    result.Translated++;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                result.Failed += slice.Count;
                result.Errors.Add(ex.Message);
            }
            progress?.Invoke(Math.Min(i + batch, todo.Count), todo.Count);
        }
        return result;
    }
}
