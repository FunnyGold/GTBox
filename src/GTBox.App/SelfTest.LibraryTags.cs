using System.Text;
using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 自定义标签库自测：只使用 data\selftest-tags 下的临时 tags.json，不碰正式标签或游戏库。
/// 主代理在 SelfTest.Run 中调用 TestLibraryTags() 即可。
/// </summary>
public static partial class SelfTest
{
    private static void TestLibraryTags()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-tags");
        var path = Path.Combine(root, "tags.json");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            var store = new LibraryTagStore(path);

            // 缺文件：空库，不报错。
            store.Load();
            Check("标签库：缺文件时安全默认空", store.Tags.Count == 0 && store.LastCorruptArchivePath is null, $"count={store.Tags.Count}");

            // 空名/空白名拒绝，且不写文件。
            var emptyRejected = !store.TryCreate("   ", "#C8251C", out var emptyTag, out _) && emptyTag is null && store.Tags.Count == 0;
            Check("标签库：拒绝空名称且不新增", emptyRejected, $"count={store.Tags.Count}");

            // 合法新建：规范颜色、稳定 Guid、持久化且无临时文件残留。
            var created = store.TryCreate("RPG", "#12abef", out var rpg, out var createError);
            Check("标签库：创建合法标签并规范十六进制颜色",
                created && rpg is not null && rpg.Name == "RPG" && rpg.Color == "#12ABEF" && Guid.TryParse(rpg.Id, out _),
                rpg is null ? createError : $"{rpg.Id} / {rpg.Color}");
            Check("标签库：保存后无 .tmp 残留",
                File.Exists(path) && Directory.GetFiles(root, "*.tmp*").Length == 0,
                string.Join(", ", Directory.GetFiles(root).Select(Path.GetFileName)));

            // 重名（忽略大小写）拒绝；空名称/超长名称也拒绝。
            var dupRejected = !store.TryCreate("rpg", "#2563EB", out _, out _) && store.Tags.Count == 1;
            Check("标签库：忽略大小写拒绝重名", dupRejected && store.ContainsName("  rPg  "), $"count={store.Tags.Count}");
            var tooLong = !store.TryCreate(new string('长', LibraryTagStore.MaxNameLength + 1), "#2563EB", out _, out _);
            Check("标签库：拒绝超过长度上限的名称", tooLong && store.Tags.Count == 1, $"count={store.Tags.Count}");

            // 颜色验证与默认回退。
            Check("标签库：颜色校验只接受 #RRGGBB",
                LibraryTagStore.IsValidColor("#A1b2C3") && !LibraryTagStore.IsValidColor("red") && !LibraryTagStore.IsValidColor("#12345"),
                LibraryTagStore.NormalizeColor("#A1b2C3"));
            Check("标签库：非法颜色回退默认色",
                LibraryTagStore.NormalizeColor("不是颜色") == LibraryTagStore.DefaultColor && LibraryTagStore.NormalizeColor(null) == LibraryTagStore.DefaultColor,
                LibraryTagStore.NormalizeColor("不是颜色"));
            var fallbackOk = store.TryCreate("默认色", "oops", out var fallback, out _);
            Check("标签库：新建时非法颜色用默认色且名称去空白",
                fallbackOk && fallback is not null && fallback.Color == LibraryTagStore.DefaultColor && fallback.Name == "默认色",
                fallback?.Color ?? "未创建");

            // 保存/读取往返（新实例，强制从磁盘读）。
            var reloaded = new LibraryTagStore(path);
            reloaded.Load();
            var first = reloaded.FindById(rpg?.Id);
            Check("标签库：保存/读取往返保留 Id、名称、颜色",
                reloaded.Tags.Count == 2 && first is not null && first.Name == "RPG" && first.Color == "#12ABEF" && reloaded.Tags[1].Name == "默认色",
                $"count={reloaded.Tags.Count}");

            // 删除：从磁盘移除；再次删除/删除不存在是安全空操作。
            var deleted = reloaded.TryDelete(rpg?.Id, out var deleteError);
            var afterDelete = new LibraryTagStore(path);
            afterDelete.Load();
            Check("标签库：删除后持久化且不误删其他标签",
                deleted && afterDelete.Tags.Count == 1 && afterDelete.FindById(rpg?.Id) is null && afterDelete.Tags[0].Name == "默认色",
                $"count={afterDelete.Tags.Count} / {deleteError}");
            var missingDelete = !afterDelete.TryDelete("不存在的-id", out _) && !afterDelete.TryDelete(null, out _) && afterDelete.Tags.Count == 1;
            Check("标签库：删除不存在标签安全空操作", missingDelete, $"count={afterDelete.Tags.Count}");

            // 容错：允许注释与尾逗号。
            File.WriteAllText(path, "[/* 手写 */ {\"Id\":\"hand-1\",\"Name\":\" 手写 \",\"Color\":\"oops\",},]", new UTF8Encoding(false));
            var tolerant = new LibraryTagStore(path);
            tolerant.Load();
            Check("标签库：容忍注释/尾逗号并补默认颜色",
                tolerant.Tags.Count == 1 && tolerant.Tags[0].Id == "hand-1" && tolerant.Tags[0].Name == "手写" && tolerant.Tags[0].Color == LibraryTagStore.DefaultColor,
                $"count={tolerant.Tags.Count}");

            // 损坏文件：留档原字节，当前为空库；后续新建仍保留 .corrupt-* 档。
            const string broken = "{ 这不是合法 JSON";
            File.WriteAllText(path, broken, new UTF8Encoding(false));
            var damaged = new LibraryTagStore(path);
            damaged.Load();
            var archives = Directory.GetFiles(root, "tags.json.corrupt-*");
            var archivedIntact = archives.Length == 1 && File.ReadAllText(archives[0], Encoding.UTF8) == broken;
            Check("标签库：损坏文件留档 .corrupt-* 并安全默认空",
                damaged.Tags.Count == 0 && damaged.LastCorruptArchivePath is not null && archivedIntact,
                $"count={damaged.Tags.Count} / archives={archives.Length}");
            var rebuild = damaged.TryCreate("重建", "#2F6B45", out _, out _);
            archives = Directory.GetFiles(root, "tags.json.corrupt-*");
            var recheck = new LibraryTagStore(path);
            recheck.Load();
            // P0-2：Load 损坏时留档一次，真正覆盖损坏文件前再唯一留档一次（防止读取后文件又被改坏/替换）。
            // 两次留档必须互不覆盖，且每一份都仍是完整原损坏内容；重建后的 tags.json 只含新标签。
            var allArchivesIntact = archives.Length >= 2
                && archives.Distinct(StringComparer.OrdinalIgnoreCase).Count() == archives.Length
                && archives.All(a => File.ReadAllText(a, Encoding.UTF8) == broken)
                && damaged.LastCorruptArchivePath is not null && File.Exists(damaged.LastCorruptArchivePath);
            Check("标签库：损坏后仍可重建，不覆盖留档",
                rebuild && allArchivesIntact && recheck.Tags.Count == 1 && recheck.Tags[0].Name == "重建",
                $"archives={archives.Length} / intact={allArchivesIntact} / count={recheck.Tags.Count}");
            Check("标签库：所有写入后均无 .tmp 残留", Directory.GetFiles(root, "*.tmp*").Length == 0,
                string.Join(", ", Directory.GetFiles(root).Select(Path.GetFileName)));

            // ───────── P1-D：重命名 / 改色（只改 tags.json，Id 稳定） ─────────
            var edits = new LibraryTagStore(path);
            edits.Load();
            var targetId = edits.Tags[0].Id;
            var beforeInvalid = File.ReadAllText(path, Encoding.UTF8);
            var emptyNameRejected = !edits.TryRename(targetId, "   ", out var emptyNameError) && emptyNameError.Contains("不能为空");
            var longNameRejected = !edits.TryRename(targetId, new string('长', LibraryTagStore.MaxNameLength + 1), out var longNameError)
                                   && longNameError.Contains("不能超过");
            var missingRejected = !edits.TryRename("不存在的-id", "新名", out var missingError) && missingError.Contains("不存在")
                                  && !edits.TryUpdateColor(null, "#112233", out _)
                                  && !edits.TryUpdate("不存在的-id", "新名", "#112233", out _);
            Check("标签库编辑：空名/超20字/不存在 Id 明确拒绝且不改内存/磁盘",
                emptyNameRejected && longNameRejected && missingRejected && edits.Tags.Count == 1
                && edits.Tags[0].Name == "重建" && edits.Tags[0].Color == "#2F6B45"
                && File.ReadAllText(path, Encoding.UTF8) == beforeInvalid,
                $"empty={emptyNameError} / long={longNameError} / missing={missingError}");

            var invalidColorRejected = true;
            foreach (var badColor in new[] { "", "red", "#12345", "#GGGGGG", "#1234567" })
                invalidColorRejected &= !edits.TryUpdateColor(targetId, badColor, out var badColorError)
                                        && badColorError.Contains("#RRGGBB");
            var invalidComboRejected = !edits.TryUpdate(targetId, "合法新名", "red", out var comboError)
                                       && comboError.Contains("#RRGGBB");
            Check("标签库编辑：非法颜色明确拒绝（不回退默认色），联合修改任一非法则两者都不改",
                invalidColorRejected && invalidComboRejected && edits.Tags[0].Name == "重建"
                && edits.Tags[0].Color == "#2F6B45" && File.ReadAllText(path, Encoding.UTF8) == beforeInvalid,
                comboError);

            var secondCreated = edits.TryCreate("ColorTag", "#223344", out var secondTag, out var secondErr);
            var beforeDup = File.ReadAllText(path, Encoding.UTF8);
            var dupRenameRejected = !edits.TryRename(targetId, "colortag", out var dupNameError)
                                    && dupNameError.Contains("已存在");
            var dupComboRejected = !edits.TryUpdate(targetId, "COLORTAG", "#ABCDEF", out var dupComboError)
                                   && dupComboError.Contains("已存在");
            Check("标签库编辑：忽略大小写的重名明确拒绝，联合修改被拒时不偷偷改颜色",
                secondCreated && secondTag is not null && dupRenameRejected && dupComboRejected
                && edits.FindById(targetId)!.Name == "重建" && edits.Tags[0].Color == "#2F6B45"
                && File.ReadAllText(path, Encoding.UTF8) == beforeDup,
                $"second={secondErr} / dup={dupNameError} / combo={dupComboError}");

            // 未改名/未改色：返回成功空操作，不写盘（raw 与最后写入时间都不变）。
            System.Threading.Thread.Sleep(80);
            var noopSnapshot = File.ReadAllText(path, Encoding.UTF8);
            var noopTime = File.GetLastWriteTimeUtc(path);
            var noNameWrite = edits.TryRename(targetId, "  重建  ", out var noNameError);
            var noColorWrite = edits.TryUpdateColor(targetId, "#2f6b45", out var noColorError);
            var noComboWrite = edits.TryUpdate(targetId, "重建", "#2F6B45", out var noComboError);
            Check("标签库编辑：名称/颜色规范化后未变化时不写盘",
                noNameWrite && noColorWrite && noComboWrite
                && File.GetLastWriteTimeUtc(path) == noopTime && File.ReadAllText(path, Encoding.UTF8) == noopSnapshot,
                $"name={noNameError} / color={noColorError} / combo={noComboError}");

            var renamed = edits.TryRename(targetId, "  新名字  ", out var renameErr2);
            var afterRename = new LibraryTagStore(path);
            afterRename.Load();
            Check("标签库编辑：重命名去首尾空白并持久化，Id 与颜色不变、其它标签保留",
                renamed && afterRename.FindById(targetId) is { Name: "新名字", Color: "#2F6B45" }
                && afterRename.Tags.Count == 2 && afterRename.FindById(secondTag?.Id) is not null,
                renameErr2);

            var recolored = edits.TryUpdateColor(targetId, "#a1b2c3", out var colorErr2);
            var afterColor = new LibraryTagStore(path);
            afterColor.Load();
            Check("标签库编辑：改色规范为大写并持久化，Id 与名称不变",
                recolored && afterColor.FindById(targetId) is { Name: "新名字", Color: "#A1B2C3" }
                && afterColor.Tags.Count == 2,
                colorErr2);

            var updated = edits.TryUpdate(targetId, " 统改 ", "#00aaFF", out var updateErr2);
            var afterUpdate = new LibraryTagStore(path);
            afterUpdate.Load();
            Check("标签库编辑：统一 API 同时更新名称与颜色，Id 稳定",
                updated && afterUpdate.FindById(targetId) is { Name: "统改", Color: "#00AAFF" }
                && afterUpdate.Tags.Count == 2 && afterUpdate.FindById(secondTag?.Id) is not null,
                updateErr2);

            // 多实例：B 读取后 A 新增了一个标签，B 再重命名不能把 A 的新标签覆盖掉。
            var storeA = new LibraryTagStore(path);
            var storeB = new LibraryTagStore(path);
            storeA.Load();
            storeB.Load();
            var aAdded = storeA.TryCreate("甲实例新增", "#112233", out var aAddedTag, out var aAddedErr);
            var bRenamed = storeB.TryRename(targetId, "乙实例改名", out var bRenamedErr);
            var mergedAfterAdd = new LibraryTagStore(path);
            mergedAfterAdd.Load();
            Check("标签库编辑：多实例合并保留另一实例并发新增的标签与本次重命名",
                aAdded && aAddedTag is not null && bRenamed
                && mergedAfterAdd.FindById(aAddedTag?.Id) is { Name: "甲实例新增" }
                && mergedAfterAdd.FindById(targetId) is { Name: "乙实例改名" }
                && mergedAfterAdd.Tags.Count == 3,
                $"add={aAddedErr} / rename={bRenamedErr} / count={mergedAfterAdd.Tags.Count}");

            // 同一标签两端同时编辑：C 改名、D 改色，字段级合并应两者都保留。
            var storeC = new LibraryTagStore(path);
            var storeD = new LibraryTagStore(path);
            storeC.Load();
            storeD.Load();
            var cRenamed = storeC.TryRename(targetId, "丙实例改名", out var cErr);
            var dRecolored = storeD.TryUpdateColor(targetId, "#ff0000", out var dErr);
            var mergedFields = new LibraryTagStore(path);
            mergedFields.Load();
            Check("标签库编辑：两实例同改一标签的不同字段（名称 vs 颜色）都保留",
                cRenamed && dRecolored && mergedFields.FindById(targetId) is { Name: "丙实例改名", Color: "#FF0000" }
                && mergedFields.Tags.Count == 3,
                $"name={cErr} / color={dErr}");

            // 真实写失败：允许共享读但禁止替换 tags.json → 保存失败，内存字段与磁盘都回滚原值。
            var failStore = new LibraryTagStore(path);
            failStore.Load();
            var failBeforeRaw = File.ReadAllText(path, Encoding.UTF8);
            var failOldName = failStore.FindById(targetId)!.Name;
            var failOldColor = failStore.FindById(targetId)!.Color;
            bool failedRename, failedColor;
            string failedRenameError, failedColorError;
            using (var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                failedRename = !failStore.TryRename(targetId, "不应落盘的名字", out failedRenameError);
                failedColor = !failStore.TryUpdateColor(targetId, "#ABCDEF", out failedColorError);
            }
            var afterFailReread = new LibraryTagStore(path);
            afterFailReread.Load();
            Check("标签库编辑：保存失败返回 false/明确错误，内存与磁盘字段均回滚（不显示假成功）",
                failedRename && failedColor && failStore.FindById(targetId) is { } failedTag
                && failedTag.Name == failOldName && failedTag.Color == failOldColor
                && File.ReadAllText(path, Encoding.UTF8) == failBeforeRaw
                && afterFailReread.FindById(targetId) is { } diskTag
                && diskTag.Name == failOldName && diskTag.Color == failOldColor,
                $"rename={failedRenameError} / color={failedColorError}");
            Check("标签库编辑：以上操作后无 .tmp 残留", Directory.GetFiles(root, "*.tmp*").Length == 0,
                string.Join(", ", Directory.GetFiles(root).Select(Path.GetFileName)));

            // 保护：标签定义本身不携带游戏关联，删除标签不会操作任何游戏目录。
            var game = new GameEntry { Title = "磁盘保护示例", RootDir = root };
            Check("标签库：GameEntry.TagIds 与标签库解耦（初始为空，不触碰磁盘）",
                game.TagIds.Count == 0 && Directory.Exists(root),
                $"TagIds={game.TagIds.Count}");
        }
        catch (Exception ex)
        {
            Check("标签库：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
