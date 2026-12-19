using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Proofread;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// 校对安全网（P0）App 内自测片段：FindReplaceEngine + MainViewModel.FindReplace。
/// 在 SelfTest.cs 的 Run 中调用 <c>TestProofread();</c> 即可注册（本文件只新增 partial，不改 SelfTest.cs）。
/// 所有用例只操作带 selftest-proofread-* 前缀的隔离项目，并在结束时删除自己的项目文件/备份，不碰用户数据。
/// harness 也会通过反射直接调用本方法并读取 SelfTest._pass/_fail 断言。
/// </summary>
public static partial class SelfTest
{
    private static void TestProofread()
    {
        var cleanupIds = new List<string>();
        try
        {
            TranslationProject Make(string gameId, params (string original, string translated)[] pairs)
            {
                cleanupIds.Add(gameId);
                var p = new TranslationProject
                {
                    GameId = gameId, GameTitle = "Proofread SelfTest", EngineId = "mv",
                    SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
                };
                var i = 0;
                foreach (var (o, t) in pairs)
                {
                    p.Segments.Add(new Segment
                    {
                        Id = "s" + i, File = "Map001.json", Locator = "loc" + i, Original = o,
                        Translated = t, Kind = "message"
                    });
                    i++;
                }
                return p;
            }

            // ── ① 预览只读 + 控制码/占位符保护（真实 ControlCodeGuard 规则 + 模板/富文本补充） ──
            var p1 = Make("selftest-proofread-c1", ("x", "勇者\\N[1]与%2、{0}在<br>战斗中&#160;击败了[color=red]勇者[/color]！"));
            var before1 = p1.Segments[0].Translated;
            var pv1 = FindReplaceEngine.Preview(p1, null, new FindReplaceOptions { Find = "勇者", ReplaceWith = "英雄" });
            var after1 = pv1.Entries.Count == 1 ? pv1.Entries[0].After : "";
            Check("校对安全网：替换普通词后 \\N[1] %2 {0} <br> &#160; [color] 原样保留",
                pv1.AffectedSegments == 1 && pv1.ReplaceableMatches == 2 &&
                after1.Contains("\\N[1]") && after1.Contains("%2") && after1.Contains("{0}") &&
                after1.Contains("<br>") && after1.Contains("&#160;") && after1.Contains("[color=red]英雄[/color]"),
                after1);
            Check("校对安全网：预览是只读的（数据未被改动）", p1.Segments[0].Translated == before1, "ok");
            var pvIn = FindReplaceEngine.Preview(p1, null, new FindReplaceOptions { Find = "N[1]", ReplaceWith = "X" });
            Check("校对安全网：落在控制码内部的命中被跳过并报告", pvIn.AffectedSegments == 0 && pvIn.BlockedMatches == 1 && pvIn.HasProtected, pvIn.Summary);
            var pvBad = FindReplaceEngine.Preview(p1, null, new FindReplaceOptions { Find = "勇者", ReplaceWith = "英雄\\N[9]" });
            Check("校对安全网：替换文本改变控制码结构 → 整条拒绝、不改数据", pvBad.AffectedSegments == 0 && pvBad.ProtectedSegments == 1 && p1.Segments[0].Translated == before1,
                pvBad.Entries.Count > 0 ? pvBad.Entries[0].BlockReason : pvBad.Summary);
            var p2 = Make("selftest-proofread-c2", ("x", "Hello {0} world"));
            var pv2 = FindReplaceEngine.Preview(p2, null, new FindReplaceOptions { Find = "world", ReplaceWith = "world{name}" });
            Check("校对安全网：替换文本引入 {name} 占位符 → 拒绝", pv2.AffectedSegments == 0 && pv2.Entries[0].BlockReason.Contains("受保护"), pv2.Entries[0].BlockReason);
            var pvCase = FindReplaceEngine.Preview(p2, null, new FindReplaceOptions { Find = "hello", ReplaceWith = "Hi", MatchCase = true });
            Check("校对安全网：区分大小写生效", pvCase.TotalMatches == 0, pvCase.Summary);
            var p3 = Make("selftest-proofread-c3", ("x", "Item 12 costs 345"));
            var pvRe = FindReplaceEngine.Preview(p3, null, new FindReplaceOptions { Find = @"(\d+)", ReplaceWith = "[$1]", UseRegex = true });
            Check("校对安全网：正则捕获组替换 + 超时保护选项存在",
                pvRe.Entries.Count == 1 && pvRe.Entries[0].After == "Item [12] costs [345]" &&
                FindReplaceEngine.Preview(p3, null, new FindReplaceOptions { Find = "([a-", ReplaceWith = "x", UseRegex = true }).HasError, "ok");

            // ── ② VM：预览 → 应用 → 保存落盘重新读取 → 撤销 → 落盘恢复 ──
            var id = "selftest-proofread-" + Guid.NewGuid().ToString("N")[..10];
            var project = Make(id,
                ("1", "猫和猫"), ("2", "猫"), ("3", ""), ("4", "猫粮"));
            cleanupIds.Add(id);
            Check("校对安全网：隔离项目初始保存", ProjectStore.Save(project), ProjectStore.PathFor(id));
            var loaded = ProjectStore.Load(id)!;
            var ui = new NullUi();
            var vm = new MainViewModel(ui);
            vm.Project = loaded;
            try
            {
                vm.FilterIndex = 2; // 当前可见/筛选范围 = 已翻译（s0/s1/s3）
                vm.FindReplaceFind = "猫";
                vm.FindReplaceWith = "咪";
                var pv = vm.FindReplacePreview();
                Check("校对安全网：默认范围是 VM 当前筛选后的 Segments，且预览不改磁盘/内存",
                    pv.ScannedSegments == vm.Segments.Count && pv.AffectedSegments == 3 && pv.TotalMatches == 4 &&
                    loaded.Segments.Select(s => s.Translated).SequenceEqual(new[] { "猫和猫", "猫", "", "猫粮" }) &&
                    ProjectStore.Load(id)!.Segments[0].Translated == "猫和猫",
                    $"{pv.Summary} / visible={vm.Segments.Count}");
                Check("校对安全网：预览后出现待应用状态，应用命令可用", vm.HasPendingFindReplacePreview && vm.FindReplaceApplyCommand.CanExecute(null), vm.FindReplaceSummary);
                vm.FindReplaceWith = "汪";
                Check("校对安全网：预览后改选项会使待应用预览失效", !vm.HasPendingFindReplacePreview && !vm.FindReplaceApplyCommand.CanExecute(null), vm.FindReplaceSummary);
                var staleApply = vm.ApplyFindReplaceAsync(pv).GetAwaiter().GetResult();
                Check("校对安全网：选项改动后使用旧预览被拒绝且不改数据",
                    !staleApply.Success && loaded.Segments[0].Translated == "猫和猫" && ProjectStore.Load(id)!.Segments[0].Translated == "猫和猫", staleApply.Error);
                vm.FindReplaceWith = "咪";
                var pvB = vm.FindReplacePreview();
                var applied = vm.ApplyFindReplaceAsync(pvB).GetAwaiter().GetResult();
                Check("校对安全网：应用成功并已等待保存", applied.Success && applied.AppliedSegments == 3 && applied.AppliedMatches == 4 && vm.FindReplaceUndoCount == 1, applied.Summary);
                var disk = ProjectStore.Load(id)!;
                Check("校对安全网：保存后重新读取项目文件生效（未翻译条目仍为空）",
                    disk.Segments.Select(s => s.Translated).SequenceEqual(new[] { "咪和咪", "咪", "", "咪粮" }),
                    string.Join(" | ", disk.Segments.Select(s => s.Translated)));
                var replay = vm.ApplyFindReplaceAsync(pvB).GetAwaiter().GetResult();
                Check("校对安全网：同一预览不能应用两次", !replay.Success && loaded.Segments[0].Translated == "咪和咪", replay.Error);
                var undo1 = vm.UndoFindReplaceAsync().GetAwaiter().GetResult();
                Check("校对安全网：撤销该批并恢复保存（重新读取生效）", undo1.Success && undo1.RestoredSegments == 3 && vm.FindReplaceUndoCount == 0 &&
                    ProjectStore.Load(id)!.Segments.Select(s => s.Translated).SequenceEqual(new[] { "猫和猫", "猫", "", "猫粮" }), undo1.Summary);
                var undoEmpty = vm.UndoFindReplaceAsync().GetAwaiter().GetResult();
                Check("校对安全网：栈空后再次撤销安全失败且不改数据", !undoEmpty.Success && loaded.Segments[0].Translated == "猫和猫", undoEmpty.Error);

                // 仅选中/传入范围（Shell 当前行集合）＋ 谓词
                vm.FilterIndex = 0;
                vm.FindReplaceFind = "猫"; vm.FindReplaceWith = "狗";
                var scopeRows = new[] { loaded.Segments[1], loaded.Segments[3] };
                var pvScope = vm.FindReplacePreview(scopeRows);
                var scopeRes = vm.ApplyFindReplaceAsync().GetAwaiter().GetResult();
                Check("校对安全网：只作用于传入的行集合（范围外条目不动）",
                    pvScope.ScannedSegments == 2 && scopeRes.Success && loaded.Segments[0].Translated == "猫和猫" &&
                    loaded.Segments[1].Translated == "狗" && loaded.Segments[3].Translated == "狗粮" &&
                    ProjectStore.Load(id)!.Segments[0].Translated == "猫和猫" && ProjectStore.Load(id)!.Segments[1].Translated == "狗",
                    scopeRes.Summary);
                vm.UndoFindReplaceAsync().GetAwaiter().GetResult();
                var pvWhere = vm.FindReplacePreviewWhere(s => s.Id == "s0");
                var whereRes = vm.ApplyFindReplaceAsync().GetAwaiter().GetResult();
                Check("校对安全网：谓词重载只取项目内满足条件的条目", pvWhere.ScannedSegments == 1 && whereRes.Success && loaded.Segments[0].Translated == "狗和狗" && loaded.Segments[1].Translated == "猫",
                    whereRes.Summary);
                vm.UndoFindReplaceAsync().GetAwaiter().GetResult();

                // ── ③ 单条编辑历史 + 撤销 + 上限 ──
                // 前面的范围替换测试也留下了“撤销查找替换”的编辑历史；这里清空本模块内存历史后再从零验证单条历史。
                vm.ResetProofreadState();
                var seg = loaded.Segments[1]; // 当前为 "猫"
                vm.ProofreadSelectedSegment = seg;
                Check("校对安全网：空历史时单条撤销不可用且安全失败",
                    !vm.CanUndoLastTranslationEdit && !vm.UndoLastTranslationEditCommand.CanExecute(null) &&
                    !vm.UndoLastTranslationEditAsync(seg).GetAwaiter().GetResult().Success, "ok");
                var committed = vm.CommitTranslationEdit(seg, "猫猫");
                Check("校对安全网：单条编辑入口写回并记录历史", committed && seg.Translated == "猫猫" && vm.GetTranslationEditHistoryCount(seg) == 1 &&
                    vm.CanUndoLastTranslationEdit && vm.LastTranslationEditUndo.Contains("猫猫"), vm.LastTranslationEditUndo);
                var savedEdit = vm.SaveProofreadChangesAsync().GetAwaiter().GetResult();
                Check("校对安全网：单条编辑保存后重新读取生效", savedEdit && ProjectStore.Load(id)!.Segments[1].Translated == "猫猫", "ok");
                var undoEdit = vm.UndoLastTranslationEditAsync(seg).GetAwaiter().GetResult();
                Check("校对安全网：撤销单条编辑恢复旧值并保存（重新读取生效）",
                    undoEdit.Success && seg.Translated == "猫" && ProjectStore.Load(id)!.Segments[1].Translated == "猫" &&
                    vm.GetTranslationEditHistoryCount(seg) == 0, undoEdit.Summary);
                seg.Translated = "绑定写入值";
                Check("校对安全网：RecordTranslationEdit 事后记录 TwoWay 绑定的失焦写入，并可撤销",
                    vm.RecordTranslationEdit(seg, "猫", "绑定写入值", "inline") &&
                    vm.UndoLastTranslationEditAsync(seg).GetAwaiter().GetResult().Success && seg.Translated == "猫", "ok");
                for (var i = 1; i <= 55; i++) vm.CommitTranslationEdit(seg, "第" + i + "版");
                Check("校对安全网：单条历史最多保留最近 50 次", vm.GetTranslationEditHistoryCount(seg) == 50 &&
                    vm.GetTranslationEditHistory(seg)[0].OldValue == "第5版" && vm.GetTranslationEditHistory(seg)[^1].NewValue == "第55版",
                    $"count={vm.GetTranslationEditHistoryCount(seg)}");
                var undoOk = 0;
                for (var i = 0; i < 50; i++)
                {
                    var r = vm.UndoLastTranslationEditAsync(seg).GetAwaiter().GetResult();
                    if (!r.Success) break;
                    undoOk++;
                }
                Check("校对安全网：连续撤销 50 次按逆序回到第 5 版，再撤销失败",
                    undoOk == 50 && seg.Translated == "第5版" && !vm.UndoLastTranslationEditAsync(seg).GetAwaiter().GetResult().Success && seg.Translated == "第5版",
                    $"undoOk={undoOk} text={seg.Translated}");

                // ── ④ 与查找替换叠加：单条编辑后查找替换，再逐条撤销 ──
                vm.CommitTranslationEdit(seg, "苹果派", "manual");
                vm.FindReplaceFind = "苹果"; vm.FindReplaceWith = "梨";
                var overlayPv = vm.FindReplacePreview(loaded.Segments);
                var overlayApply = vm.ApplyFindReplaceAsync().GetAwaiter().GetResult();
                Check("校对安全网：手工编辑后的译文可被查找替换，历史形成连续链",
                    overlayApply.Success && seg.Translated == "梨派" && vm.GetTranslationEditHistoryCount(seg) == 2 &&
                    vm.GetTranslationEditHistory(seg)[1].Source == "find-replace", $"count={vm.GetTranslationEditHistoryCount(seg)}");
                var overlayUndo1 = vm.UndoLastTranslationEditAsync(seg).GetAwaiter().GetResult();
                var overlayUndo2 = vm.UndoLastTranslationEditAsync(seg).GetAwaiter().GetResult();
                Check("校对安全网：单条撤销依次撤掉查找替换与手工编辑（梨派→苹果派→第5版）",
                    overlayUndo1.Success && overlayUndo2.Success && seg.Translated == "第5版" &&
                    ProjectStore.Load(id)!.Segments[1].Translated == "第5版" && vm.GetTranslationEditHistoryCount(seg) == 0,
                    overlayUndo1.Summary + " / " + overlayUndo2.Summary);
            }
            finally { vm.OnClosing(); }
        }
        catch (Exception ex)
        {
            Check("校对安全网：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (var id in cleanupIds.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try { if (File.Exists(ProjectStore.PathFor(id))) File.Delete(ProjectStore.PathFor(id)); } catch { }
                try { var dir = ProjectStore.BackupDirFor(id); if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
