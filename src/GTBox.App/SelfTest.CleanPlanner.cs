using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// 译文清洗的"计划层"（CleanPlanner）：界面和 CLI 共用同一份实现。
/// 这里锁住三件事：①扫描只读、②只改"扫描时那一版"的条目、③放弃清洗的条目不算可执行修改。
/// </summary>
public static partial class SelfTest
{
    private static void TestCleanPlanner()
    {
        try
        {
            TranslationProject Make(params (string original, string translated)[] pairs)
            {
                var p = new TranslationProject
                {
                    GameId = "cleanplan", GameTitle = "CleanPlan", EngineId = "mv",
                    SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo"
                };
                var i = 0;
                foreach (var (o, t) in pairs)
                {
                    p.Segments.Add(new Segment
                    {
                        Id = "s" + i, File = "www/data/Map1.json", Locator = "l" + i++,
                        Original = o, Translated = t, Kind = "message"
                    });
                }
                return p;
            }

            // ── ① 扫描：只读，不改项目里的任何译文 ──
            var project = Make(
                ("Start", "[\"开始\"]"),          // 外层引号 → 可清洗
                ("Quit", "退出 /no_think"),      // 尾巴 → 可清洗
                ("Save", "保存"),                // 干净
                ("Load", "读取“存档”"),          // 正常中文引号 → 不能动
                ("Empty", ""));                  // 没译文 → 跳过
            var plan = CleanPlanner.Build(project);
            Check("译文清洗：扫描出可清洗条目（引号外壳 + no_think 尾巴）",
                plan.Count == 2, $"{plan.Count} 条 / 共 {plan.Total}");
            Check("译文清洗：扫描是只读的（译文一个都没改）",
                project.Segments[0].Translated == "[\"开始\"]" &&
                project.Segments[1].Translated == "退出 /no_think",
                project.Segments[0].Translated!);
            Check("译文清洗：正常中文引号不会被误判",
                plan.Changes.All(c => !c.Before.Contains("“存档”")),
                "ok");

            var first = plan.Changes.First(c => c.Before.Contains("[\"开始\"]"));
            Check("译文清洗：候选里有\"改前→改后\"和原因",
                first.Before == "[\"开始\"]" && first.After == "开始" && first.Why.Count > 0,
                first.ChangeText);
            Check("译文清洗：候选的展示文本会把换行压成 ⏎",
                !first.ChangeText.Contains("\n"), first.ChangeText);

            // ── ② 应用：只改"扫描时那一版"，用户刚改过的跳过 ──
            project.Segments[1].Translated = "退出（我刚手改的）";   // 模拟扫描后用户又改了这条
            var applied = CleanPlanner.ApplyTo(project, plan);
            Check("译文清洗：应用只改扫描时未变动的条目", applied == 1, $"改了 {applied} 条");
            Check("译文清洗：应用后引号被剥掉",
                project.Segments[0].Translated == "开始", project.Segments[0].Translated!);
            Check("译文清洗：扫描后被手改过的条目不会被覆盖",
                project.Segments[1].Translated == "退出（我刚手改的）", project.Segments[1].Translated!);

            // ── ③ 再扫一遍应该是 0（幂等）──
            var plan2 = CleanPlanner.Build(project);
            Check("译文清洗：应用后再扫描没有新可清洗项",
                plan2.Changes.All(c => !c.Before.Contains("[\"开始\"]")), $"剩 {plan2.Count} 条");

            // ── ④ "放弃清洗"的不算可执行修改（清成空/清成原文）──
            var weird = Make(("Start", "[\"\"]"), ("Same", "\"Same\""));
            var weirdPlan = CleanPlanner.Build(weird);
            Check("译文清洗：清成空/清成原文的条目不会出现在候选里",
                weirdPlan.Count == 0, $"{weirdPlan.Count} 条");

            // ── ⑤ 体检计数：引号不配平的单独统计（不参与清洗）──
            var unbal = Make(("A", "“总算等到你了，”他说。”"));
            var unbalPlan = CleanPlanner.Build(unbal);
            Check("译文清洗：引号不配平会被体检计数",
                unbalPlan.Unbalanced == 1, $"unbalanced={unbalPlan.Unbalanced}");

            // ── ⑥ 空项目/空计划不炸 ──
            Check("译文清洗：没有项目时返回空计划",
                CleanPlanner.Build(null).Count == 0, "ok");
            Check("译文清洗：空计划应用返回 0",
                CleanPlanner.ApplyTo(project, new CleanPlan()) == 0, "ok");
        }
        catch (Exception ex)
        {
            Check("译文清洗：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
