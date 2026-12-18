using System.IO;
using System.Net.Http;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>术语表：人名/地名提取、术语走引擎、强制覆盖。</summary>
    private static void TestGlossaryTools()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            // ── 1. 提取人名/地名/专有名词 ──
            var segs = new List<Segment>();
            void Add(string id, string text) => segs.Add(new Segment
            {
                Id = id, File = "Map001.json", Locator = id, Kind = "message", Original = text
            });
            Add("s1", "アリスさんが来た");
            Add("s2", "アリスさんは強い");
            Add("s3", "魔王城へ向かう");
            Add("s4", "魔王城は北にある");
            Add("s5", "エリクサーを買った");
            Add("s6", "エリクサーは高い");

            var found = GlossarySuggester.Suggest(segs, 20, preScan: true);
            var alice = found.FirstOrDefault(s => s.Term == "アリス");
            var castle = found.FirstOrDefault(s => s.Term == "魔王城");
            Check("术语提取：人名/地名分类",
                alice is not null && alice.Kind == "人名" && castle is not null && castle.Kind == "地名",
                $"アリス={alice?.Kind}，魔王城={castle?.Kind}，共 {found.Count} 个候选");
            Check("术语提取：理由里带类型和次数",
                alice is not null && alice.Reason.Contains("人名") && alice.Reason.Contains("2 次"),
                alice?.Reason ?? "(空)");

            // ── 2. 术语走翻译引擎（echo） ──
            var entries = new List<GlossaryEntry>
            {
                new() { Source = "勇者", Target = "", Enabled = true },
                new() { Source = "魔王", Target = "", Enabled = true },
                new() { Source = "王都", Target = "王城", Enabled = true }   // 已有译文，默认跳过
            };
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var ctx = new ProviderContext { Settings = new ProviderSettings { Id = "echo" }, Http = http };
            var result = GlossaryTranslator.TranslateAsync(entries, new EchoProvider(), ctx, "ja", "zh-CN",
                overwrite: false).GetAwaiter().GetResult();
            Check("术语翻译：走引擎填译文",
                result.Translated == 2 && entries[0].Target == "【译】勇者" && entries[1].Target == "【译】魔王" &&
                entries[2].Target == "王城" && result.Skipped == 1,
                $"{result.Summary}｜勇者→{entries[0].Target}｜王都→{entries[2].Target}");

            var again = GlossaryTranslator.TranslateAsync(entries, new EchoProvider(), ctx, "ja", "zh-CN",
                overwrite: true).GetAwaiter().GetResult();
            Check("术语翻译：overwrite 会重翻已有译文",
                again.Translated == 3 && entries[2].Target == "【译】王都",
                $"{again.Summary}｜王都→{entries[2].Target}");

            // ── 3. 强制覆盖 ──
            var g = new GlossaryStore();
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });
            g.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "魔王大人", Enabled = true, Aliases = "魔王者" });
            g.Entries.Add(new GlossaryEntry { Source = "王都", Target = "王都", Enabled = true });   // 自身相等，跳过

            var enforced = g.Enforce("勇者が魔王者を倒した、王都へ", null, out var n);
            Check("术语强制覆盖：替换原文",
                enforced == "英雄が魔王大人を倒した、王都へ" && n == 2,
                $"{enforced}｜替换 {n} 处");

            var untouched = g.Enforce("这里没有术语", null, out var n0);
            Check("术语强制覆盖：没命中就不动", untouched == "这里没有术语" && n0 == 0,
                untouched);

            // ── 4. 翻译管线里生效 ──
            var project = new TranslationProject
            {
                GameId = "selftest-enforce", GameTitle = "E", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            project.Segments.Add(new Segment
            {
                Id = "e1", File = "Map001.json", Locator = "1", Kind = "message",
                Original = "勇者が来た", Translated = ""
            });
            var store = new GlossaryStore();
            store.Entries.Clear();
            store.Entries.Add(new GlossaryEntry { Source = "勇者アリス", Target = "爱丽丝" , Enabled = true });
            store.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });

            var settings = new AppSettings
            {
                ProviderId = "echo", SourceLang = "ja", TargetLang = "zh-CN",
                UseGlossary = false, GlossaryEnforce = true, CacheEnabled = false,
                ProtectControlCodes = false, ContextScope = "off", Concurrency = 1, BatchOverride = 1
            };
            var svc = new TranslationService();
            svc.RunAsync(project, settings, store, new TranslationCache(), _ => true,
                    new Progress<TranslationProgress>(), default)
                .GetAwaiter().GetResult();
            Check("术语强制覆盖：翻译管线里也生效",
                project.Segments[0].Translated.Contains("英雄") &&
                !project.Segments[0].Translated.Contains("勇者"),
                project.Segments[0].Translated);

            // ── 5. 开关文案 ──
            var vm = new MainViewModel(new YesUi());
            vm.GlossaryEnforce = false;
            var off = vm.GlossaryEnforceText;
            vm.GlossaryEnforce = true;
            var on = vm.GlossaryEnforceText;
            Check("术语强制覆盖：开关文案", off == "强制覆盖：关" && on == "强制覆盖：开", $"{off} / {on}");
        }
        catch (Exception ex)
        {
            Check("术语工具：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                if (backup is not null) File.WriteAllBytes(path, backup);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
            catch { }
        }
    }
}
