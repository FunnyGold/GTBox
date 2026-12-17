using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestProjectSaveQueue()
    {
        var gameId = "selftest-queue-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            TranslationProject Make(string translated) => new()
            {
                GameId = gameId, GameTitle = "QueueGame", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo",
                WriteOwnerId = "selftest-owner-" + gameId,
                AllowLegacyOverwrite = true,
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "x", Locator = "1", Original = "A", Translated = translated, Kind = "message" }
                }
            };

            // 1) 语义不变（只有 UpdatedAt 变化）连续 Save 不产生新备份、不更新时间戳
            var p = Make("V1");
            ProjectStore.Save(p);
            var stamp1 = p.UpdatedAt;
            var backup1 = ProjectStore.ListBackups(gameId).Count;
            System.Threading.Thread.Sleep(5);
            ProjectStore.Save(p);
            Check("保存去重：内容未变重复 Save 不更新 UpdatedAt/不写无意义备份",
                p.UpdatedAt == stamp1 && ProjectStore.ListBackups(gameId).Count == backup1, $"stamp={stamp1}/{p.UpdatedAt}");

            // 2) 连续快照入队只保留最新，最终磁盘为最新译文
            var gate = ProjectSaveQueue.Enqueue(Make("V2"), "test").GetAwaiter().GetResult();
            var t2 = ProjectSaveQueue.Enqueue(Make("V3"), "test");
            var t3 = ProjectSaveQueue.Enqueue(Make("V4"), "test");
            var flush = ProjectSaveQueue.FlushAsync(gameId).GetAwaiter().GetResult();
            var loaded = ProjectStore.Load(gameId);
            Check("后台保存队列：快照入队/合并/Flush 后磁盘为最新内容",
                gate && flush && t2.GetAwaiter().GetResult() && t3.GetAwaiter().GetResult()
                && loaded?.Segments[0].Translated == "V4", loaded?.Segments[0].Translated ?? "null");

            // 3) 队列再次收到语义相同的快照：跳过备份与写入
            var backupsAfterV4 = ProjectStore.ListBackups(gameId).Count;
            var fileTicks = File.GetLastWriteTimeUtc(ProjectStore.PathFor(gameId)).Ticks;
            var noop = ProjectSaveQueue.Enqueue(Make("V4"), "test-noop").GetAwaiter().GetResult();
            ProjectSaveQueue.FlushAsync(gameId).GetAwaiter().GetResult();
            Check("后台保存队列：语义未变快照跳过备份/写盘",
                noop && ProjectStore.ListBackups(gameId).Count == backupsAfterV4
                && File.GetLastWriteTimeUtc(ProjectStore.PathFor(gameId)).Ticks == fileTicks, "skip");

            // 4) 非法 GameId（external: 等）不落盘、立即失败，不抛异常
            var bad = Make("X"); bad.GameId = "external:临时项目";
            var badOk = ProjectSaveQueue.Enqueue(bad, "test-bad").GetAwaiter().GetResult();
            Check("后台保存队列：非法 GameId 不入队不落盘且返回失败", !badOk, "reject");

            // 5) 慢写卡住首份快照时连续入队：中间 pending 合并，最终磁盘为最新；等待者到期才完成
            using (var entered = new ManualResetEventSlim(false))
            using (var release = new ManualResetEventSlim(false))
            {
                int calls = 0;
                ProjectSaveQueue.TestBeforeWrite = id =>
                {
                    if (id == gameId && Interlocked.Increment(ref calls) == 1)
                    {
                        entered.Set();
                        release.Wait(5000);
                    }
                };
                var slow1 = ProjectSaveQueue.Enqueue(Make("S1"), "slow1");
                var enteredOk = entered.Wait(3000);
                var slow2 = ProjectSaveQueue.Enqueue(Make("S2"), "slow2");
                var slow3 = ProjectSaveQueue.Enqueue(Make("S3"), "slow3");
                var slowFlush = ProjectSaveQueue.FlushAsync(gameId);
                var flushAll = ProjectSaveQueue.FlushAllAsync();
                var notDoneEarly = !slow3.IsCompleted && !slowFlush.IsCompleted;
                release.Set();
                var allDone = Task.WhenAll(slow1, slow2, slow3, slowFlush, flushAll).Wait(8000);
                var afterSlow = ProjectStore.Load(gameId)?.Segments[0].Translated;
                Check("队列压力：慢写卡住首份时连续入队合并，最终磁盘为最新且等待到真正写盘完成",
                    enteredOk && notDoneEarly && allDone && slow1.Result && slow2.Result && slow3.Result && slowFlush.Result && afterSlow == "S3",
                    $"entered={enteredOk} early={notDoneEarly} done={allDone} slow={slow1.IsCompleted}/{slow2.IsCompleted}/{slow3.IsCompleted} flush={slowFlush.IsCompleted}/{slowFlush.Result} all={flushAll.IsCompleted}/{flushAll.Result} final={afterSlow}");
            }

            // 6) 写盘失败/抛异常：Enqueue 与 Flush 都必须拿到 false，旧磁盘内容不变，后续 worker 仍可用
            ProjectSaveQueue.TestWriteOverride = (id, json) => false;
            var failWrite = ProjectSaveQueue.Enqueue(Make("FAIL1"), "fail-write");
            var failFlush = ProjectSaveQueue.FlushAsync(gameId);
            var failDone = Task.WhenAll(failWrite, failFlush).Wait(5000);
            var afterFail = ProjectStore.Load(gameId)?.Segments[0].Translated;
            Check("队列失败：写盘返回 false 时 Enqueue/Flush 均回报失败，旧内容保留",
                failDone && !failWrite.Result && !failFlush.Result && afterFail == "S3",
                $"done={failDone} write={failWrite.Status} flush={(failFlush.IsCompleted ? failFlush.Result.ToString() : "pending")} disk={afterFail}");

            ProjectSaveQueue.TestWriteOverride = (id, json) => throw new IOException("注入写盘异常");
            var exWrite = ProjectSaveQueue.Enqueue(Make("FAIL2"), "fail-ex");
            var exDone = exWrite.Wait(5000);
            Check("队列失败：写入抛异常被捕获且等待者收到 false，worker 不死",
                exDone && !exWrite.Result && ProjectStore.Load(gameId)?.Segments[0].Translated == "S3",
                $"done={exDone} result={(exDone ? exWrite.Result.ToString() : "pending")}");
            var lateFlush = ProjectSaveQueue.FlushAsync(gameId);
            Check("队列失败：空闲后再次 Flush 不被历史失败永久污染（当次失败已由当次 Enqueue/Flush 返回）",
                lateFlush.Wait(3000) && lateFlush.Result && ProjectSaveQueue.FlushAllAsync().GetAwaiter().GetResult(), "flush-idle-true");

            // 7) 故障恢复后同一 worker 可继续成功保存最新内容
            ProjectSaveQueue.TestWriteOverride = null;
            var recover = ProjectSaveQueue.Enqueue(Make("RECOVER"), "recover").GetAwaiter().GetResult();
            var afterRecover = ProjectStore.Load(gameId)?.Segments[0].Translated;
            Check("队列恢复：故障后 worker 仍能保存成功，该游戏 FlushAsync 返回 true",
                recover && afterRecover == "RECOVER" && ProjectSaveQueue.FlushAsync(gameId).GetAwaiter().GetResult(),
                $"recover={recover} disk={afterRecover} perGameFlush={ProjectSaveQueue.FlushAsync(gameId).GetAwaiter().GetResult()}");

            // 8) 跨进程旧内容覆盖检测：GUI 持有基线 RECOVER，外部直接写入 EXTERNAL，队列保存必须拒绝并保留外部版本副本
            var stale = ProjectStore.Load(gameId)!;
            var external = Make("EXTERNAL"); // BaselineHash=null 模拟另一进程新建/已加载后保存
            ProjectStore.Save(external);
            stale.Segments[0].Translated = "GUI-STALE";
            ProjectSaveConflict? seen = null;
            Action<ProjectSaveConflict> handler = c => seen = c;
            ProjectSaveQueue.ConflictDetected += handler;
            try
            {
                var conflictTask = ProjectSaveQueue.Enqueue(stale, "conflict-test");
                var conflictDone = conflictTask.Wait(5000);
                var diskAfterConflict = ProjectStore.Load(gameId)?.Segments[0].Translated;
                var copyText = seen?.ConflictCopyPath is { } cp && File.Exists(cp) ? File.ReadAllText(cp) : "";
                var localText = seen?.LocalCopyPath is { } lp && File.Exists(lp) ? File.ReadAllText(lp) : "";
                Check("跨进程冲突：队列检测到外部修改，拒绝覆盖并保留外部版本副本/事件",
                    conflictDone && !conflictTask.Result && diskAfterConflict == "EXTERNAL" && seen is not null
                    && seen.GameId == gameId && copyText.Contains("EXTERNAL") && !copyText.Contains("GUI-STALE")
                    && localText.Contains("GUI-STALE") && !localText.Contains("EXTERNAL"),
                    $"done={conflictDone} disk={diskAfterConflict} diskCopy={seen?.ConflictCopyPath} localCopy={seen?.LocalCopyPath}");
            }
            finally { ProjectSaveQueue.ConflictDetected -= handler; }

            // 9) 用户重新加载磁盘外部版本后再保存：基线等于 EXTERNAL，应当允许并成功
            var reloaded = ProjectStore.Load(gameId)!;
            reloaded.Segments[0].Translated = "GUI-AFTER-RELOAD";
            var afterReloadOk = ProjectSaveQueue.Enqueue(reloaded, "after-reload").GetAwaiter().GetResult();
            Check("跨进程冲突：重新加载外部版本后保存可成功，不被误判冲突",
                afterReloadOk && ProjectStore.Load(gameId)?.Segments[0].Translated == "GUI-AFTER-RELOAD",
                $"ok={afterReloadOk} disk={ProjectStore.Load(gameId)?.Segments[0].Translated}");

            // 10) 同步 ProjectStore.Save（CLI/ResidueWindow路径）同样拒绝覆盖外部修改
            var staleSync = ProjectStore.Load(gameId)!;
            var ext2 = Make("EXTERNAL-2");
            ProjectStore.Save(ext2);
            staleSync.Segments[0].Translated = "GUI-SYNC-STALE";
            var syncOk = ProjectStore.Save(staleSync);
            Check("跨进程冲突：同步 ProjectStore.Save 也拒绝覆盖外部修改",
                !syncOk && ProjectStore.Load(gameId)?.Segments[0].Translated == "EXTERNAL-2",
                $"syncOk={syncOk} disk={ProjectStore.Load(gameId)?.Segments[0].Translated}");

            var diskBeforeNoBase = ProjectStore.Load(gameId)?.Segments[0].Translated;
            var noBase = Make("NO-BASELINE-OVERWRITE"); noBase.AllowLegacyOverwrite = false;
            // 模拟真正的“无基线新对象/新租约”：不复用 Make 的旧 owner，避免把同租约已认可的版本误当成自己的上次写入。
            noBase.WriteOwnerId = "selftest-owner-nobase-" + gameId;
            var noBaseOk = ProjectSaveQueue.Enqueue(noBase, "no-base").GetAwaiter().GetResult();
            Check("跨进程冲突：无基线新对象遇磁盘已有项目默认冲突不覆盖",
                !noBaseOk && ProjectStore.Load(gameId)?.Segments[0].Translated == diskBeforeNoBase,
                $"ok={noBaseOk} disk={ProjectStore.Load(gameId)?.Segments[0].Translated}");

            // 11) Revision 单调递增 + 恢复备份产生新修订：旧基线同内容的 ABA 也必须冲突
            var revBefore = ProjectStore.Load(gameId)!.Revision;
            var baseProj = Make("ABA-BASE");
            ProjectStore.Save(baseProj);
            var revBase = ProjectStore.Load(gameId)!.Revision;
            var staleAba = ProjectStore.Load(gameId)!; // 持有旧基线：内容 ABA-BASE、修订 revBase
            ProjectStore.Save(Make("ABA-OTHER"));       // 外部版本：revBase+1，并备份 ABA-BASE
            var (restoredOk, _, _) = ProjectStore.RestoreBackup(gameId); // 显式恢复成 ABA-BASE 内容，但新 Revision
            var afterRestore = ProjectStore.Load(gameId)!;
            staleAba.Segments[0].Translated = "ABA-STALE";
            var abaOk = ProjectSaveQueue.Enqueue(staleAba, "aba-stale").GetAwaiter().GetResult();
            var diskAfterAba = ProjectStore.Load(gameId)?.Segments[0].Translated;
            Check("Revision/ABA：恢复备份递增修订；旧基线遇到同内容但新修订的恢复版本仍判冲突不覆盖",
                restoredOk && revBase > revBefore && afterRestore.Revision > revBase && afterRestore.Segments[0].Translated == "ABA-BASE"
                && !abaOk && diskAfterAba == "ABA-BASE",
                $"restored={restoredOk} revBefore={revBefore} revBase={revBase} afterRestore={afterRestore.Revision} abaOk={abaOk} disk={diskAfterAba}");

            // 12) 小写 revision / 属性重排仍必须被结构化解析；损坏 JSON/负 revision 必须拒绝读取并不覆盖
            var lowerPath = ProjectStore.PathFor(gameId);
            var lowerNode = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(lowerPath))!.AsObject();
            var lowerRevValue = lowerNode["Revision"];
            lowerNode.Remove("Revision");
            lowerNode["revision"] = lowerRevValue;
            File.WriteAllText(lowerPath, lowerNode.ToJsonString());
            var lowerLoaded = ProjectStore.Load(gameId);
            var lowerOk = lowerLoaded is not null && lowerLoaded.Revision == afterRestore.Revision
                && ProjectSaveQueue.Enqueue(lowerLoaded!, "lower-revision-unchanged").GetAwaiter().GetResult();
            Check("结构化JSON：小写 revision 仍正确读取，内容不变保存为跳过而不误判冲突",
                lowerOk && ProjectStore.Load(gameId)?.Revision == afterRestore.Revision,
                $"lowerOk={lowerOk} rev={(lowerLoaded?.Revision)} expected={afterRestore.Revision}");

            // 未知扩展字段：加载后编辑保存必须原样保留根与 Segment 的未知字段
            var extNode = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(lowerPath))!;
            extNode["FutureField"] = "keep-root";
            extNode["Segments"]![0]!["futureSeg"] = 123;
            File.WriteAllText(lowerPath, extNode.ToJsonString());
            var extLoaded = ProjectStore.Load(gameId)!;
            extLoaded.Segments[0].Translated = "UNKNOWN-EDIT";
            var extOk = ProjectSaveQueue.Enqueue(extLoaded, "unknown-fields").GetAwaiter().GetResult();
            var extSaved = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(lowerPath))!;
            Check("结构化JSON：根与 Segment 未知扩展字段在编辑保存后原样保留",
                extOk && (string?)extSaved["FutureField"] == "keep-root"
                && (int?)extSaved["Segments"]![0]!["futureSeg"] == 123
                && (string?)extSaved["Segments"]![0]!["Translated"] == "UNKNOWN-EDIT",
                $"ok={extOk} root={(string?)extSaved["FutureField"]} seg={(int?)extSaved["Segments"]![0]!["futureSeg"]}");

            // 13) 同一对象确定性竞态：入队快照 S1 卡住 -> 同步 Save 写入 C2 -> 放行后旧 S1 不得回退覆盖；
            //     反过来队列成功后同对象紧接着同步 Save（修改内容）也必须成功。
            var raceP = ProjectStore.Load(gameId)!;
            using (var raceEntered = new ManualResetEventSlim(false))
            using (var raceRelease = new ManualResetEventSlim(false))
            {
                int raceCalls = 0;
                ProjectSaveQueue.TestBeforeWrite = id =>
                {
                    if (id == gameId && System.Threading.Interlocked.Increment(ref raceCalls) == 1)
                    {
                        raceEntered.Set();
                        raceRelease.Wait(5000);
                    }
                };
                raceP.Segments[0].Translated = "RACE-S1";
                var staleRace = ProjectSaveQueue.Enqueue(raceP, "race-stale");
                var raceEnteredOk = raceEntered.Wait(3000);
                raceP.Segments[0].Translated = "RACE-C2";
                var syncRaceOk = ProjectStore.Save(raceP);
                raceRelease.Set();
                var staleRaceDone = staleRace.Wait(5000);
                var raceDisk = ProjectStore.Load(gameId)?.Segments[0].Translated;
                Check("同对象竞态：旧入队快照卡住时同步 Save 新内容成功，放行后旧快照判冲突且不回退覆盖",
                    raceEnteredOk && syncRaceOk && staleRaceDone && !staleRace.Result && raceDisk == "RACE-C2",
                    $"entered={raceEnteredOk} sync={syncRaceOk} staleDone={staleRaceDone} staleOk={(staleRace.IsCompleted ? staleRace.Result.ToString() : "pending")} disk={raceDisk}");
            }
            ProjectSaveQueue.TestBeforeWrite = null;

            var queueThenSyncP = ProjectStore.Load(gameId)!;
            queueThenSyncP.Segments[0].Translated = "QUEUE-THEN-SYNC-1";
            var queueFirstOk = ProjectSaveQueue.Enqueue(queueThenSyncP, "queue-first").GetAwaiter().GetResult();
            queueThenSyncP.Segments[0].Translated = "QUEUE-THEN-SYNC-2";
            var syncAfterQueueOk = ProjectStore.Save(queueThenSyncP);
            Check("同对象顺序：队列成功写盘后，同一对象随后同步 Save 新内容必须成功",
                queueFirstOk && syncAfterQueueOk && ProjectStore.Load(gameId)?.Segments[0].Translated == "QUEUE-THEN-SYNC-2",
                $"queueOk={queueFirstOk} syncOk={syncAfterQueueOk} disk={ProjectStore.Load(gameId)?.Segments[0].Translated}");

            var corruptRaw = "{\"GameId\":\"" + gameId + "\",\"Revision\":-1}";
            File.WriteAllText(lowerPath, corruptRaw);
            var corruptLoaded = ProjectStore.Load(gameId);
            var corruptNoBase = Make("NO-BASELINE-CORRUPT"); corruptNoBase.AllowLegacyOverwrite = false;
            var corruptOk = ProjectSaveQueue.Enqueue(corruptNoBase, "corrupt").GetAwaiter().GetResult();
            Check("结构化JSON：负 Revision/损坏内容拒绝读取；无基线新对象不覆盖且原文件字节保留",
                corruptLoaded is null && !corruptOk && File.ReadAllText(lowerPath) == corruptRaw,
                $"loaded={(corruptLoaded is null ? "null" : "obj")} ok={corruptOk} preserved={File.ReadAllText(lowerPath) == corruptRaw}");

            // Revision 溢出：long.MaxValue 不得回绕；Guard 必须返回失败且原文件字节保留
            var overflowPath = ProjectStore.PathFor(gameId);
            File.WriteAllText(overflowPath, System.Text.Json.JsonSerializer.Serialize(Make("OVERFLOW-BASE")));
            var overflowNode = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(overflowPath))!;
            overflowNode["Revision"] = long.MaxValue;
            var overflowRaw = overflowNode.ToJsonString();
            File.WriteAllText(overflowPath, overflowRaw);
            var overflowLoaded = ProjectStore.Load(gameId);
            var overflowLoadedOk = overflowLoaded is not null && overflowLoaded.Revision == long.MaxValue;
            bool overflowGuardFailed = false, overflowSaveFalse = false;
            if (overflowLoaded is not null)
            {
                overflowLoaded.Segments[0].Translated = "OVERFLOW-EDIT";
                var overflowSnap = ProjectSnapshot.Capture(overflowLoaded);
                var overflowOutcome = ProjectStore.WriteSnapshotJsonGuarded(gameId, overflowSnap);
                overflowGuardFailed = overflowOutcome.Result == ProjectStore.ProjectWriteResult.Failed;
                overflowSaveFalse = !ProjectStore.Save(overflowLoaded);
            }
            Check("Revision 溢出：long.MaxValue 不回绕，Guard 返回失败且原文件原样保留",
                overflowLoadedOk && overflowGuardFailed && overflowSaveFalse && File.ReadAllText(overflowPath) == overflowRaw,
                $"loaded={overflowLoadedOk} guardFailed={overflowGuardFailed} saveFalse={overflowSaveFalse} preserved={File.ReadAllText(overflowPath) == overflowRaw}");

            // 损坏 JSON（语法错误）：拒绝读取，无基线写意图不能覆盖且原文件保留
            var brokenRaw = "{\"GameId\":\"" + gameId + "\",\"Revision\":1,\"Segments\":[ BROKEN";
            File.WriteAllText(overflowPath, brokenRaw);
            var brokenLoaded = ProjectStore.Load(gameId);
            var brokenNoBase = Make("NO-BASELINE-BROKEN-JSON"); brokenNoBase.AllowLegacyOverwrite = false;
            brokenNoBase.WriteOwnerId = "selftest-owner-broken-" + gameId;
            var brokenOk = ProjectSaveQueue.Enqueue(brokenNoBase, "broken-json").GetAwaiter().GetResult();
            Check("损坏JSON：语法损坏拒绝读取，无基线写入失败且原文件字节保留",
                brokenLoaded is null && !brokenOk && File.ReadAllText(overflowPath) == brokenRaw,
                $"loaded={(brokenLoaded is null ? "null" : "obj")} ok={brokenOk} preserved={File.ReadAllText(overflowPath) == brokenRaw}");

            // 14) --overwrite-external 一次性期望版本令牌：严格解析 + LoadExactVersion 精确匹配 + 不匹配/损坏不动磁盘 + 普通保存仍冲突
            var exactPath = ProjectStore.PathFor(gameId);
            var tokenBase = Make("TOKEN-BASE");
            ProjectStore.Save(tokenBase); // 覆盖上一步的损坏文件，得到可解析的已知版本（AllowLegacyOverwrite 仅测试用）
            var tokenDisk = ProjectStore.Load(gameId)!;
            var tokenRev = tokenDisk.Revision;
            var tokenHash = tokenDisk.BaselineHash!;
            var tokenBytes = File.ReadAllBytes(exactPath);

            var parseValid = OverwriteExternalOption.TryParseValue("  " + tokenRev + ":" + tokenHash.ToLowerInvariant() + "  ",
                out var parsedRev, out var parsedHash, out _);
            var invalidTokens = new List<string?>
            {
                "true", "", "   ", "-1:" + tokenHash, tokenRev + ":" + tokenHash[..63], tokenRev + ":" + tokenHash + ":extra",
                ":" + tokenHash, tokenRev + ":", "abc:" + tokenHash, "9223372036854775808:" + tokenHash, tokenRev + ":zz" + tokenHash[2..]
            };
            var acceptedInvalid = invalidTokens.Where(v => OverwriteExternalOption.TryParseValue(v, out _, out _, out _)).ToList();
            var dictValid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["overwrite-external"] = tokenRev + ":" + tokenHash };
            var stateValid = OverwriteExternalOption.Parse(dictValid, out var parsedToken, out _);
            var stateBare = OverwriteExternalOption.Parse(new Dictionary<string, string> { ["overwrite-external"] = "true" }, out _, out _);
            var stateAbsent = OverwriteExternalOption.Parse(new Dictionary<string, string>(), out _, out _);
            var stateEquals = OverwriteExternalOption.Parse(
                new Dictionary<string, string> { ["overwrite-external=" + tokenRev + ":" + tokenHash] = "true" }, out _, out _);
            Check("期望版本令牌解析：大小写/trim 合法，裸 true/空/负修订/短hash/多冒号/非十六进制/溢出/等号写法全部拒绝",
                parseValid && parsedRev == tokenRev && parsedHash == tokenHash.ToUpperInvariant()
                && acceptedInvalid.Count == 0 && stateValid == OverwriteExternalParse.Valid
                && parsedToken.Revision == tokenRev && parsedToken.Hash == tokenHash
                && stateBare == OverwriteExternalParse.Invalid && stateAbsent == OverwriteExternalParse.Absent
                && stateEquals == OverwriteExternalParse.Invalid,
                $"valid={parseValid} rev={parsedRev} invalidAccepted={acceptedInvalid.Count} states={stateValid}/{stateBare}/{stateAbsent}/{stateEquals}");

            var exactOk = ProjectStore.LoadExactVersion(gameId, tokenRev, tokenHash.ToLowerInvariant());
            var exactProject = exactOk.Project;
            Check("期望版本加载：正确令牌（hash 小写）LoadExactVersion 成功并绑定新基线/新租约，磁盘字节不变",
                exactOk.Ok && exactOk.Status == ProjectExactLoadStatus.Ok
                && exactProject is not null && exactProject.Revision == tokenRev
                && exactProject.BaselineRevision == tokenRev
                && string.Equals(exactProject.BaselineHash, tokenHash, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(exactProject.WriteOwnerId)
                && exactProject.WriteOwnerId != tokenDisk.WriteOwnerId
                && File.ReadAllBytes(exactPath).SequenceEqual(tokenBytes),
                $"ok={exactOk.Ok} status={exactOk.Status} rev={(exactProject?.Revision)} baseline={(exactProject?.BaselineRevision)}");

            var wrongHash = (tokenHash[0] == '0' ? "1" : "0") + tokenHash[1..];
            var wrongHashResult = ProjectStore.LoadExactVersion(gameId, tokenRev, wrongHash);
            var wrongRevResult = ProjectStore.LoadExactVersion(gameId, tokenRev + 1, tokenHash);
            Check("期望版本加载：hash 错/revision 错均失败并回报当前磁盘 r{rev}:{hash}，Project 为空且磁盘字节不变",
                wrongHashResult.Status == ProjectExactLoadStatus.HashMismatch && wrongHashResult.Project is null
                && wrongHashResult.DiskRevision == tokenRev && string.Equals(wrongHashResult.DiskHash, tokenHash, StringComparison.OrdinalIgnoreCase)
                && wrongRevResult.Status == ProjectExactLoadStatus.RevisionMismatch && wrongRevResult.Project is null
                && wrongRevResult.DiskRevision == tokenRev && string.Equals(wrongRevResult.DiskHash, tokenHash, StringComparison.OrdinalIgnoreCase)
                && File.ReadAllBytes(exactPath).SequenceEqual(tokenBytes),
                $"hash={wrongHashResult.Status}/r{wrongHashResult.DiskRevision} rev={wrongRevResult.Status}/r{wrongRevResult.DiskRevision}");

            var brokenTokenRaw = "{\"GameId\":\"" + gameId + "\",\"Revision\":" + tokenRev + ",\"Segments\":[ BROKEN";
            File.WriteAllText(exactPath, brokenTokenRaw);
            var corruptTokenResult = ProjectStore.LoadExactVersion(gameId, tokenRev, tokenHash);
            Check("期望版本加载：令牌匹配但文件损坏时仍失败、Project 为空且磁盘原字节保留",
                corruptTokenResult.Status == ProjectExactLoadStatus.Corrupt && corruptTokenResult.Project is null
                && corruptTokenResult.DiskHash is null && File.ReadAllText(exactPath) == brokenTokenRaw,
                $"status={corruptTokenResult.Status} project={(corruptTokenResult.Project is null ? "null" : "obj")} preserved={File.ReadAllText(exactPath) == brokenTokenRaw}");
            File.WriteAllBytes(exactPath, tokenBytes); // 恢复成可解析的令牌基准版本

            var viaToken = ProjectStore.LoadExactVersion(gameId, tokenRev, tokenHash);
            // 第三方（另一个副本/进程）在令牌加载成功后写入新版本
            var thirdParty = Make("THIRD-PARTY");
            var thirdPartyOk = ProjectStore.Save(thirdParty);
            var afterThirdParty = ProjectStore.ReadDiskVersion(gameId);
            var tokenLocal = viaToken.Project!;
            tokenLocal.Segments[0].Translated = "TOKEN-LOCAL-STALE";
            var staleTokenSave = ProjectStore.Save(tokenLocal);
            var diskAfterTokenConflict = ProjectStore.Load(gameId)?.Segments[0].Translated;
            Check("期望版本加载后第三方修改：普通 Save 仍冲突不覆盖（令牌不残留为永久强制标志）",
                viaToken.Ok && thirdPartyOk && afterThirdParty.Readable && afterThirdParty.Revision > tokenRev
                && !string.Equals(afterThirdParty.Hash, tokenHash, StringComparison.OrdinalIgnoreCase)
                && !staleTokenSave && diskAfterTokenConflict == "THIRD-PARTY"
                && ProjectStore.ReadDiskVersion(gameId).Revision == afterThirdParty.Revision,
                $"viaToken={viaToken.Ok} third={thirdPartyOk} disk=r{afterThirdParty.Revision} save={staleTokenSave} content={diskAfterTokenConflict}");

            var retryDisk = ProjectStore.ReadDiskVersion(gameId);
            var retryLoad = ProjectStore.LoadExactVersion(gameId, retryDisk.Revision, retryDisk.Hash!);
            retryLoad.Project!.Segments[0].Translated = "TOKEN-RETRY-OK";
            var retrySave = ProjectStore.Save(retryLoad.Project);
            Check("期望版本重试：用冲突提示给出的当前 r{rev}:{hash} 重新加载后可正常保存，且旧令牌此时已失效",
                retryDisk.Readable && retryLoad.Ok && retrySave
                && ProjectStore.Load(gameId)?.Segments[0].Translated == "TOKEN-RETRY-OK"
                && ProjectStore.LoadExactVersion(gameId, tokenRev, tokenHash).Status == ProjectExactLoadStatus.RevisionMismatch,
                $"ok={retryLoad.Ok} save={retrySave} content={ProjectStore.Load(gameId)?.Segments[0].Translated} oldToken={ProjectStore.LoadExactVersion(gameId, tokenRev, tokenHash).Status}");

            // 15) H1 回归：队列保存成功后，同进程只读 Load（统计 worker/LaunchLastHost/NativeHostWindow 等）反复加载同 gameId，
            //     不得清掉正在编辑对象的 owner 租约/同步后的基线；之后再修改并 Save/Enqueue 必须成功且磁盘到达新内容。
            var liveP = ProjectStore.Load(gameId)!;
            var h1BaseRev = liveP.Revision;
            liveP.Segments[0].Translated = "H1-QUEUE-1";
            var h1FirstOk = ProjectSaveQueue.Enqueue(liveP, "h1-queue-1").GetAwaiter().GetResult();
            var h1DiskAfter1 = ProjectStore.ReadDiskVersion(gameId);
            var h1Synced = h1FirstOk && h1DiskAfter1.Readable && h1BaseRev < h1DiskAfter1.Revision
                && liveP.BaselineRevision == h1DiskAfter1.Revision && liveP.Revision == h1DiskAfter1.Revision
                && string.Equals(liveP.BaselineHash, h1DiskAfter1.Hash, StringComparison.OrdinalIgnoreCase);
            Check("H1 修复：队列成功写出后把 owner 最新基线/修订同步回 live 项目",
                h1Synced,
                $"queueOk={h1FirstOk} baseRev={h1BaseRev} disk=r{h1DiskAfter1.Revision} liveRev={liveP.Revision} liveBaseRev={liveP.BaselineRevision} hashSame={string.Equals(liveP.BaselineHash, h1DiskAfter1.Hash, StringComparison.OrdinalIgnoreCase)}");

            // 多次只读加载（并保留这些只读对象，模拟统计/宿主各自持有的副本），包含 LoadExactVersion 路径
            var readonlyLoads = new List<TranslationProject?>();
            for (var i = 0; i < 3; i++) readonlyLoads.Add(ProjectStore.Load(gameId));
            var roExact = ProjectStore.LoadExactVersion(gameId, h1DiskAfter1.Revision, h1DiskAfter1.Hash!);
            var roAllOk = roExact.Ok && readonlyLoads.Count == 3 && readonlyLoads.All(x => x is not null && x.WriteOwnerId != liveP.WriteOwnerId);

            liveP.Segments[0].Translated = "H1-SYNC-SAVE-2";
            var h1SyncOk = ProjectStore.Save(liveP);
            var h1DiskAfter2 = ProjectStore.ReadDiskVersion(gameId);
            var h1SyncDisk = ProjectStore.Load(gameId)?.Segments[0].Translated;
            Check("H1 回归：队列保存成功后同进程只读 Load/LoadExactVersion 多次，再修改并同步 ProjectStore.Save 必须成功且磁盘为新内容",
                roAllOk && h1SyncOk && h1SyncDisk == "H1-SYNC-SAVE-2"
                && h1DiskAfter2.Readable && h1DiskAfter2.Revision > h1DiskAfter1.Revision
                && string.Equals(h1DiskAfter2.Hash, liveP.BaselineHash, StringComparison.OrdinalIgnoreCase),
                $"roOk={roAllOk} saveOk={h1SyncOk} disk={h1SyncDisk} diskRev=r{h1DiskAfter2.Revision} liveRev={liveP.Revision}");

            // 再只读加载一次，然后修改 live 项目走队列：同样必须成功并同步 live 基线
            var roAgain = ProjectStore.Load(gameId);
            liveP.Segments[0].Translated = "H1-QUEUE-3";
            var h1SecondQueueOk = ProjectSaveQueue.Enqueue(liveP, "h1-queue-3").GetAwaiter().GetResult();
            var h1DiskAfter3 = ProjectStore.ReadDiskVersion(gameId);
            var h1QueueDisk = ProjectStore.Load(gameId)?.Segments[0].Translated;
            Check("H1 回归：只读 Load 后再次修改 live 项目并 Enqueue 必须成功，磁盘到达最新内容且 live 基线同步",
                roAgain is not null && h1SecondQueueOk && h1QueueDisk == "H1-QUEUE-3"
                && h1DiskAfter3.Revision > h1DiskAfter2.Revision
                && liveP.BaselineRevision == h1DiskAfter3.Revision && liveP.Revision == h1DiskAfter3.Revision
                && string.Equals(liveP.BaselineHash, h1DiskAfter3.Hash, StringComparison.OrdinalIgnoreCase),
                $"queueOk={h1SecondQueueOk} disk={h1QueueDisk} diskRev=r{h1DiskAfter3.Revision} liveRev={liveP.Revision} liveBaseRev={liveP.BaselineRevision}");

            // 独立验证“租约保留”：人为让 live 基线失效（模拟队列不回写基线的旧场景），只读 Load 后同 owner 仍应凭 sameAsOwn 保存成功
            var leaseOnly = ProjectStore.Load(gameId)!;
            leaseOnly.Segments[0].Translated = "H1-LEASE-PRIME";
            var leasePrimeOk = ProjectSaveQueue.Enqueue(leaseOnly, "h1-lease-prime").GetAwaiter().GetResult();
            leaseOnly.BaselineHash = new string('0', 64);
            leaseOnly.BaselineRevision = 0;
            var roLease = ProjectStore.Load(gameId);
            leaseOnly.Segments[0].Translated = "H1-LEASE-ONLY-SAVE";
            var leaseOnlySaveOk = ProjectStore.Save(leaseOnly);
            var leaseOnlyDisk = ProjectStore.Load(gameId)?.Segments[0].Translated;
            Check("H1 回归：只读 Load 后同一 owner 租约仍保留（即使基线滞后也能凭 sameAsOwn 保存成功且落盘新内容）",
                leasePrimeOk && roLease is not null && leaseOnlySaveOk && leaseOnlyDisk == "H1-LEASE-ONLY-SAVE",
                $"prime={leasePrimeOk} save={leaseOnlySaveOk} disk={leaseOnlyDisk}");

            // 16) F2 回归：另一句柄以 FileShare.ReadWrite|FileShare.Delete 宽松共享读打开项目文件期间，
            //     同步 Save 优先走 File.Replace 原子替换，必须成功落盘新内容、可解析、修订递增且不残留 .tmp。
            var sharedPath = ProjectStore.PathFor(gameId);
            var sharedTmp = sharedPath + ".tmp";
            var sharedSave = ProjectStore.Load(gameId)!;
            var sharedRevBefore = sharedSave.Revision;
            const string sharedSaveText = "SHARED-READ-SAVE-OK";
            sharedSave.Segments[0].Translated = sharedSaveText;
            bool sharedSaveOk;
            using (var sharedReader = new FileStream(sharedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                sharedReader.ReadByte(); // 保持句柄打开并真实读取，模拟其他进程/线程的共享读
                sharedSaveOk = ProjectStore.Save(sharedSave);
            }
            var sharedDisk = ProjectStore.Load(gameId);
            var sharedDiskRaw = File.ReadAllText(sharedPath);
            Check("F2 回归：共享读句柄(FileShare.ReadWrite|FileShare.Delete)打开期间 Save 成功、磁盘内容更新可解析且无 .tmp 残留",
                sharedSaveOk && sharedDisk is not null
                && sharedDisk.Segments[0].Translated == sharedSaveText
                && sharedDisk.Revision == sharedSave.Revision && sharedSave.Revision > sharedRevBefore
                && sharedDiskRaw.Contains(sharedSaveText, StringComparison.Ordinal)
                && !File.Exists(sharedTmp),
                $"save={sharedSaveOk} rev={sharedRevBefore}->{sharedSave.Revision} diskRev={sharedDisk?.Revision} diskText={sharedDisk?.Segments[0].Translated} tmpLeft={File.Exists(sharedTmp)} rawLen={sharedDiskRaw.Length}");

            // 17) F2 回归：同样的共享读句柄期间 RestoreBackup 也走原子替换，恢复最新备份、修订递增、无 .tmp 残留。
            var backupsBeforeSharedRestore = ProjectStore.ListBackups(gameId);
            var expectedRestoreNode = backupsBeforeSharedRestore.Count > 0
                ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(backupsBeforeSharedRestore[0].path))!
                : null;
            var restoreExpectedText = (string?)expectedRestoreNode?["Segments"]![0]!["Translated"];
            var restoreExpectedRev = (long?)expectedRestoreNode?["Revision"] ?? 0;
            var restoreRevBefore = sharedSave.Revision;
            bool sharedRestoreOk;
            TranslationProject? sharedRestored;
            using (var sharedReader = new FileStream(sharedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                sharedReader.ReadByte();
                (sharedRestoreOk, _, sharedRestored) = ProjectStore.RestoreBackup(gameId);
            }
            var sharedRestoreDisk = ProjectStore.Load(gameId);
            Check("F2 回归：共享读句柄期间 RestoreBackup 成功、恢复最新备份、修订递增且无 .tmp 残留",
                backupsBeforeSharedRestore.Count > 0 && sharedRestoreOk && sharedRestored is not null && sharedRestoreDisk is not null
                && sharedRestoreDisk.Segments[0].Translated == restoreExpectedText
                && sharedRestored.Segments[0].Translated == restoreExpectedText
                && sharedRestoreDisk.Revision == sharedRestored.Revision
                && sharedRestored.Revision > Math.Max(restoreRevBefore, restoreExpectedRev)
                && !File.Exists(sharedTmp),
                $"backup={backupsBeforeSharedRestore.FirstOrDefault().path} ok={sharedRestoreOk} expected={restoreExpectedText} diskText={sharedRestoreDisk?.Segments[0].Translated} rev={restoreRevBefore}/{restoreExpectedRev}->{sharedRestoreDisk?.Revision} tmpLeft={File.Exists(sharedTmp)}");

            // 18) 失败路径：目标被 FileShare.Read（只允许其他读者，拒绝写/删除）句柄阻塞时，
            //     File.Replace 必须失败并向上返回 false，不能误报成功或损坏原文件，且本次 .tmp 必须清理；释放句柄后可恢复保存。
            var lockedBeforeBytes = File.ReadAllBytes(sharedPath);
            var lockedBeforeRev = sharedRestoreDisk!.Revision;
            var lockedP = ProjectStore.Load(gameId)!;
            lockedP.Segments[0].Translated = "LOCKED-WRITE-MUST-FAIL";
            bool lockedSaveOk;
            using (var blockingReader = new FileStream(sharedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                blockingReader.ReadByte();
                lockedSaveOk = ProjectStore.Save(lockedP);
                var lockedAfterBytes = File.ReadAllBytes(sharedPath);
                Check("写入失败：目标被 FileShare.Read 句柄阻塞时 Save 返回 false、不破坏原文件且无 .tmp 残留",
                    !lockedSaveOk && lockedAfterBytes.AsSpan().SequenceEqual(lockedBeforeBytes) && !File.Exists(sharedTmp),
                    $"save={lockedSaveOk} bytesPreserved={lockedAfterBytes.AsSpan().SequenceEqual(lockedBeforeBytes)} diskRev={lockedBeforeRev} tmpLeft={File.Exists(sharedTmp)}");
            }
            lockedP.Segments[0].Translated = "LOCKED-RELEASED-SAVE-OK";
            var lockedRetryOk = ProjectStore.Save(lockedP);
            var lockedRetryDisk = ProjectStore.Load(gameId);
            Check("写入失败后恢复：阻塞句柄释放后同一对象 Save 成功、磁盘为新内容且无 .tmp 残留",
                lockedRetryOk && lockedRetryDisk?.Segments[0].Translated == "LOCKED-RELEASED-SAVE-OK"
                && lockedRetryDisk!.Revision > lockedBeforeRev && !File.Exists(sharedTmp),
                $"save={lockedRetryOk} disk={lockedRetryDisk?.Segments[0].Translated} rev={lockedBeforeRev}->{lockedRetryDisk?.Revision} tmpLeft={File.Exists(sharedTmp)}");
        }
        catch (Exception ex)
        {
            Check("后台保存队列：自测不崩", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
        }
        finally
        {
            ProjectSaveQueue.TestWriteOverride = null;
            ProjectSaveQueue.TestBeforeWrite = null;
            try
            {
                ProjectSaveQueue.FlushAllAsync().GetAwaiter().GetResult();
                ProjectStore.Delete(gameId);
                var dir = ProjectStore.BackupDirFor(gameId);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                var conflicts = Path.Combine(GTBox.Core.AppPaths.ProjectsDir, ".conflicts", gameId);
                if (Directory.Exists(conflicts)) Directory.Delete(conflicts, true);
            }
            catch { }
        }
    }
}
