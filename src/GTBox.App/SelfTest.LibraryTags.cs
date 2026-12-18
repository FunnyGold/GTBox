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
