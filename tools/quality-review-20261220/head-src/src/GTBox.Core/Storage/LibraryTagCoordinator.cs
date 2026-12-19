using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>
/// P0-2 标签跨文件补偿：标签定义在 tags.json，游戏引用在 library.json。UI 不应再分散先删定义/先存引用，
/// 应调用这里的事务式方法，任一步失败都回滚内存与已落盘的另一侧，避免只存定义或只删引用。
/// </summary>
public static class LibraryTagCoordinator
{
    private static readonly object Gate = new();

    private sealed record RefChange(GameEntry Game, List<string> OriginalIds);

    /// <summary>删除标签定义并从所有游戏条目移除引用。成功保留定义与引用一致；失败给出可展示原因。</summary>
    public static bool TryDeleteTag(LibraryStore library, LibraryTagStore tags, string? tagId, out string error)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(tags);
        lock (Gate)
        {
            error = "";
            var tag = tags.FindById(tagId);
            if (tag is null) { error = "标签不存在或已被删除。"; return false; }
            if (tags.IsWriteBlocked) { error = tags.LastLoadError ?? "标签库当前禁止写入，未删除标签。"; return false; }
            if (library.IsWriteBlocked) { error = library.LastLoadError ?? "游戏库当前禁止写入，未删除标签。"; return false; }

            // 先记录引用快照；只在确实有引用时保存游戏库（先引用后定义）。
            var changes = new List<RefChange>();
            foreach (var g in library.Games)
            {
                if (g.TagIds is not { } ids) continue;
                var originalIds = ids.ToList();
                var hits = ids.RemoveAll(id => string.Equals(id, tag.Id, StringComparison.OrdinalIgnoreCase));
                if (hits > 0) changes.Add(new RefChange(g, originalIds));
            }

            if (changes.Count > 0 && !library.TrySave(out var libErr))
            {
                foreach (var c in changes) RestoreIds(c);
                error = "删除标签失败：未能保存游戏库，标签定义未删除，游戏库引用已恢复。" + libErr;
                return false;
            }

            if (!tags.TryDelete(tag.Id, out var tagErr))
            {
                foreach (var c in changes) RestoreIds(c);
                var rollbackOk = true;
                string rollbackErr = "";
                if (changes.Count > 0 && !library.TrySave(out rollbackErr)) rollbackOk = false;
                error = rollbackOk
                    ? "删除标签失败：未能保存标签库，已恢复游戏库中原有的标签引用。" + tagErr
                    : "删除标签失败：" + tagErr + "；并且恢复游戏库引用也失败：" + rollbackErr + "。请重新打开软件检查标签引用。";
                if (!rollbackOk) Log.Error(error);
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// 新建标签并分配给指定游戏：先保存新定义，再保存游戏引用；引用保存失败则补偿删除刚新建的定义并回滚内存引用。
    /// 返回 created 供 UI 显示/选择；失败时 created 为 null。
    /// </summary>
    public static bool TryCreateTagForGame(LibraryStore library, LibraryTagStore tags, string gameId, string? name, string? color,
        out LibraryTag? created, out string error)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(tags);
        lock (Gate)
        {
            created = null;
            error = "";
            var game = library.Games.FirstOrDefault(g => string.Equals(g.Id, gameId, StringComparison.OrdinalIgnoreCase));
            if (game is null) { error = "找不到要打标签的游戏，未新建标签。"; return false; }
            if (tags.IsWriteBlocked) { error = tags.LastLoadError ?? "标签库当前禁止写入，未新建标签。"; return false; }
            if (library.IsWriteBlocked) { error = library.LastLoadError ?? "游戏库当前禁止写入，未新建标签。"; return false; }

            if (!tags.TryCreate(name, color, out var tag, out var createErr) || tag is null)
            {
                error = createErr;
                return false;
            }

            var hadList = game.TagIds is not null;
            var ids = game.TagIds ??= new List<string>();
            var original = ids.ToList();
            if (!ids.Any(id => string.Equals(id, tag.Id, StringComparison.OrdinalIgnoreCase))) ids.Add(tag.Id);
            if (!library.TrySave(out var libErr))
            {
                // TrySave 在写入失败前可能已把合并后的游戏对象回填（包括替换 TagIds 列表引用），
                // 因此回滚必须作用于 game 当前的列表，而不是最初捕获的旧列表引用。
                if (game.TagIds is { } currentIds)
                {
                    currentIds.Clear();
                    currentIds.AddRange(original);
                }
                else if (original.Count > 0) game.TagIds = original.ToList();
                if (!hadList) game.TagIds = null!;
                var compensated = tags.TryDelete(tag.Id, out var compensateErr);
                error = compensated
                    ? "未能保存游戏库中的标签引用，已撤销刚新建的标签。" + libErr
                    : "未能保存游戏库中的标签引用，且撤销新标签失败：" + compensateErr + "。" + libErr;
                if (!compensated) Log.Error(error);
                return false;
            }
            created = tag;
            return true;
        }
    }

    private static void RestoreIds(RefChange change)
    {
        if (change.Game.TagIds is { } ids)
        {
            ids.Clear();
            ids.AddRange(change.OriginalIds);
        }
        else change.Game.TagIds = new List<string>(change.OriginalIds);
    }
}
