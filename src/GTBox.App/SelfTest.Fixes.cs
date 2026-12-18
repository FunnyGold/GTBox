using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>2026-12-06 代码审查发现并修复的问题的回归用例。</summary>
    private static void TestAuditFixes(string root)
    {
        try
        {
            // ① PO 多行 msgid 必须整条跳过，且回写只改对应行
            var po = "msgid \"\"\nmsgstr \"\"\n\nmsgid \"multi one \"\n\"multi two\"\nmsgstr \"\"\n\nmsgid \"single\"\nmsgstr \"\"\n";
            var doc = ExternalDocument.LoadText(po, ExternalFormat.Po);
            Check("审查修复：PO 多行条目跳过", doc.Count == 1 && doc.Entries[0].Source == "single",
                doc.Count + " 条（只应剩 single）");

            doc.Entries[0].Target = "单行";
            var built = doc.BuildText();
            Check("审查修复：PO 只改目标行",
                built.Contains("msgid \"multi one \"") && built.Contains("\"multi two\"") &&
                built.Contains("msgstr \"单行\""),
                "多行条目原样保留");

            // ② 翻译缓存并发安全（并发 Set/TryGet 不应抛异常或丢数据）
            var cache = new TranslationCache();
            var errors = 0;
            var threads = Enumerable.Range(0, 8).Select(t => Task.Run(() =>
            {
                try
                {
                    for (int i = 0; i < 500; i++)
                    {
                        cache.Set($"k{t}-{i}", "v");
                        cache.TryGet($"k{t}-{i}", out _);
                    }
                }
                catch { Interlocked.Increment(ref errors); }
            })).ToArray();
            Task.WaitAll(threads);
            Check("审查修复：缓存并发安全", errors == 0 && cache.Count == 4000,
                $"{cache.Count} 条，异常 {errors} 次");

            // ②b 翻译缓存：跨实例合并 / 同 key 冲突 / 损坏留档（用真实缓存文件，结束恢复现场）
            var cachePath = AppPaths.CacheFile;
            var cacheBackup = File.Exists(cachePath) ? File.ReadAllBytes(cachePath) : null;
            var cacheCorruptBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(AppPaths.DataDir))
                foreach (var f in Directory.GetFiles(AppPaths.DataDir, "translation-cache.corrupt-*.json")) cacheCorruptBefore.Add(f);
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                if (File.Exists(cachePath)) File.Delete(cachePath);
                var ca = new TranslationCache();
                var cb = new TranslationCache();
                ca.Set("a-1", "A");
                ca.Save(true);
                cb.Set("b-1", "B");
                cb.Save(true);
                var both = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cachePath, Encoding.UTF8))!;
                Check("缓存合并：两实例交错保存保留双方新增",
                    both.GetValueOrDefault("a-1") == "A" && both.GetValueOrDefault("b-1") == "B",
                    string.Join(",", both.Keys.OrderBy(k => k)));
                Check("缓存合并：后保存实例回填磁盘新增", cb.TryGet("a-1", out var backA) && backA == "A", backA ?? "(missing)");
                ca.Set("a-2", "A2");
                ca.Save(true);
                both = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cachePath, Encoding.UTF8))!;
                Check("缓存合并：旧实例再次保存仍保留对方条目",
                    both.ContainsKey("b-1") && both.ContainsKey("a-2") && both.GetValueOrDefault("a-1") == "A",
                    string.Join(",", both.Keys.OrderBy(k => k)));
                // 同 key：A 写 first；B Load 后 A 更新为 second（B 没改这个 key）→ B 再保存不能用旧内存盖掉 A 的新值。
                ca.Set("shared", "first"); ca.Save(true);
                cb.Load();
                ca.Set("shared", "second-by-A"); ca.Save(true);
                cb.Set("b-2", "B2"); cb.Save(true);
                both = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cachePath, Encoding.UTF8))!;
                Check("缓存合并：同 key 未改动内存不覆盖磁盘新值",
                    both.GetValueOrDefault("shared") == "second-by-A" && both.ContainsKey("b-2") && both.ContainsKey("a-2"),
                    $"shared={both.GetValueOrDefault("shared")} keys={both.Count}");
                // B 主动 Set shared → 本次改动保留 B 的值（后写者胜）；A 未改 shared 再次保存不能回退 B 的值。
                cb.Set("shared", "third-by-B"); cb.Save(true);
                ca.Set("a-3", "A3"); ca.Save(true);
                both = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cachePath, Encoding.UTF8))!;
                Check("缓存合并：同 key 本次改动方胜出且不被旧实例回退",
                    both.GetValueOrDefault("shared") == "third-by-B" && both.ContainsKey("a-3") &&
                    both.GetValueOrDefault("b-2") == "B2",
                    $"shared={both.GetValueOrDefault("shared")} keys={both.Count}");

                // 损坏 JSON：Load 不崩、有唯一 .corrupt 留档、后续 Save 生成新有效缓存且不改留档内容。
                const string badCache = "{ 这不是 JSON";
                File.WriteAllText(cachePath, badCache, new UTF8Encoding(false));
                var brokenCache = new TranslationCache();
                brokenCache.Load();
                var copies = Directory.GetFiles(AppPaths.DataDir, "translation-cache.corrupt-*.json")
                    .Where(f => !cacheCorruptBefore.Contains(f)).ToList();
                Check("缓存损坏：Load 不崩且原样留档",
                    brokenCache.Count == 0 && copies.Count == 1 && File.ReadAllText(copies[0], Encoding.UTF8) == badCache,
                    $"副本 {copies.Count} 个");
                brokenCache.Set("after-corrupt", "有效");
                brokenCache.Save(true);
                var recovered = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cachePath, Encoding.UTF8));
                var afterSaveCopies = Directory.GetFiles(AppPaths.DataDir, "translation-cache.corrupt-*.json")
                    .Where(f => !cacheCorruptBefore.Contains(f)).ToList();
                Check("缓存损坏：后续保存产生新有效缓存且保留留档",
                    recovered is not null && recovered.GetValueOrDefault("after-corrupt") == "有效" && afterSaveCopies.Count >= 1 &&
                    afterSaveCopies.All(f => File.Exists(f) && File.ReadAllText(f, Encoding.UTF8) == badCache),
                    $"恢复 {recovered?.Count ?? -1} 条，坏档副本 {afterSaveCopies.Count} 份");

                // 结构异常：JSON 可解析但值不是字符串 → Load 不崩、同样留档。
                File.WriteAllText(cachePath, "{\"k\":123}", new UTF8Encoding(false));
                var brokenShape = new TranslationCache();
                brokenShape.Load();
                var copies2 = Directory.GetFiles(AppPaths.DataDir, "translation-cache.corrupt-*.json")
                    .Where(f => !cacheCorruptBefore.Contains(f)).ToList();
                Check("缓存损坏：结构异常（值类型不对）不崩且留档",
                    brokenShape.Count == 0 &&
                    copies2.Any(f => File.ReadAllText(f, Encoding.UTF8) == "{\"k\":123}"),
                    $"累计副本 {copies2.Count} 份，内存 {brokenShape.Count} 条");
            }
            catch (Exception ex)
            {
                Check("缓存合并/损坏：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                try
                {
                    foreach (var f in Directory.GetFiles(AppPaths.DataDir, "translation-cache.corrupt-*.json"))
                        if (!cacheCorruptBefore.Contains(f)) File.Delete(f);
                    foreach (var f in Directory.GetFiles(AppPaths.DataDir, "translation-cache.json.*.tmp"))
                        File.Delete(f);
                    if (cacheBackup is not null) File.WriteAllBytes(cachePath, cacheBackup);
                    else if (File.Exists(cachePath)) File.Delete(cachePath);
                }
                catch { }
            }

            // ③ MV 的 plugins.js 带 BOM 时，装/卸要保持 BOM 且只留一行注册
            var game = Path.Combine(root, "bomgame");
            Directory.CreateDirectory(Path.Combine(game, "www", "js", "plugins"));
            Directory.CreateDirectory(Path.Combine(game, "www", "data"));
            var index = Path.Combine(game, "www", "js", "plugins.js");
            var bomHead = new UTF8Encoding(true).GetPreamble();
            var bodyBytes = Encoding.UTF8.GetBytes("// Generated by RPG Maker.\r\nvar $plugins =\r\n[\r\n\r\n];\r\n");
            File.WriteAllBytes(index, bomHead.Concat(bodyBytes).ToArray());
            File.WriteAllText(Path.Combine(game, "www", "data", "System.json"), "{\"gameTitle\":\"T\"}");
            File.WriteAllText(Path.Combine(game, "Game.exe"), "x");

            var entry = new GameEntry
            {
                Id = "test-bom", ExePath = Path.Combine(game, "Game.exe"), RootDir = game,
                EngineId = "mv", EngineName = "RPG Maker MV", Title = "BomGame"
            };
            MvMzCheats.Install(entry, new CheatOptions { GodMode = true });
            MvMzCheats.Install(entry, new CheatOptions { GodMode = true, Noclip = true });
            var bytes = File.ReadAllBytes(index);
            var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var text = Encoding.UTF8.GetString(bytes);
            var regs = text.Split("GTBoxCheats").Length - 1;
            Check("审查修复：MV plugins.js 保留 BOM 且只注册一次", hasBom && regs == 1,
                $"BOM={hasBom} 注册={regs}");

            MvMzCheats.Uninstall(entry);
            var after = File.ReadAllBytes(index);
            var bomAfter = after.Length >= 3 && after[0] == 0xEF && after[1] == 0xBB && after[2] == 0xBF;
            Check("审查修复：MV 卸载后仍保留 BOM",
                bomAfter && !Encoding.UTF8.GetString(after).Contains("GTBox"), "BOM=" + bomAfter);

            // ④ 还原时目标文件被占用：应给出提示而不是抛异常（否则 async void 会把进程带崩）
            var rgame = Path.Combine(root, "lockgame");
            Directory.CreateDirectory(Path.Combine(rgame, "www", "data"));
            File.WriteAllText(Path.Combine(rgame, "Game.exe"), "x");
            var dataFile2 = Path.Combine(rgame, "www", "data", "Map001.json");
            File.WriteAllText(dataFile2, "{\"a\":1}");
            var rEntry = new GameEntry
            {
                Id = "test-lock", ExePath = Path.Combine(rgame, "Game.exe"), RootDir = rgame,
                EngineId = "mv", EngineName = "RPG Maker MV", Title = "LockGame"
            };
            var backups = new GTBox.Core.Storage.BackupService();
            var made = backups.Create(rEntry, new[] { "www/data/Map001.json" }, "patch", "锁定测试");
            var lockOk = false;
            string lockMsg = "";
            File.WriteAllText(dataFile2, "{\"a\":2}");
            using (var hold = new FileStream(dataFile2, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var (rOk, rMsg) = backups.Restore(rEntry, made.Id);
                lockOk = !rOk;
                lockMsg = rMsg;
            }
            Check("审查修复：还原被占用文件不崩", lockOk && lockMsg.Contains("还原失败"),
                lockMsg.Length > 70 ? lockMsg[..70] + "…" : lockMsg);
            try { Directory.Delete(rgame, true); } catch { }
            try { Directory.Delete(game, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("审查修复：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
