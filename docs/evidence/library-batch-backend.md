# P0-3 游戏库多选批量后端：审阅、复跑与接线报告

- 日期：2026-12-21
- 工作副本：`E:\Downloads\DeepSeek\GTBox`
- 基线：`main` @ `2e69b98`（v1.87.18，仅本地工作树，不 commit / 不 push / 不 Release / 不签名）
- 接管审阅与复跑：lib-batch-scribe（原实现 lib-batch-dev 因 provider 429 在收尾前中断；代码与测试已基本完成）
- 结论：**后端与 task-69 要求匹配，未发现阻塞缺陷，未修改产品源码**；新跑 Release harness **133 PASS / 0 FAIL（退出码 0）**；既有 Release selftest 日志 **1399 PASS / 0 FAIL**。

## 1. 改动文件与范围

### 1.1 本切片新增/改动

| 文件 | 状态 | 范围 |
|---|---|---|
| `src/GTBox.App/MainViewModel.LibraryBatch.cs` | 新增（未跟踪） | 609 行，`public sealed partial class MainViewModel`；选择模型 + 批量加/删标签 + 批量隐藏/取消隐藏 + 批量从库移除 + 失败回滚 + 内部通知辅助。全部批量写盘只经既有 `TrySaveLibrary`。 |
| `src/GTBox.App/MainViewModel.cs` | 修改 +1 行（-0） | 仅在 `RebuildFilteredGames()` 末尾、原 `OnPropertyChanged(nameof(LibraryEmptyHint));` 之后新增一行：`RefreshLibrarySelectionVisibility(); // P0-3：可见集合重建后清理不可见的多选选择`。`git diff` 已确认只有这一行。 |
| `tools/quality-fixes-test/library-batch/LibraryBatchTest.csproj` | 新增 | Release 控制台 / `net10.0-windows10.0.19041.0` / `UseWPF=true` / STA harness，引用 `GTBox.Core`、`GTBox.App`。 |
| `tools/quality-fixes-test/library-batch/Program.cs` | 新增 | 949 行，隔离临时 `GTBOX_DATA_DIR` 的 133 项端到端断言（含静态源码边界检查）。 |
| `tools/quality-fixes-test/library-batch/results.txt` | 新跑覆盖 | 本次复跑原始报告（UTF-8），`PASS 133 / FAIL 0`。 |
| `tools/quality-fixes-test/library-batch/run.log` | 新跑覆盖 | 本次 `dotnet run -c Release` 完整 stdout/stderr（含两条既有 NuGet 警告和 harness 报告）。 |
| `tools/quality-fixes-test/library-batch/build.log` | 既有（02:10:53） | 上一轮 Release 构建原始输出：42 warnings / 0 errors（全为项目既有警告，无新增编译错误）。本次未重新构建写入。 |
| `tools/quality-fixes-test/library-batch/selftest.log` | 既有（02:12:13） | Release `--selftest` 原始日志：1399/1399。本次未重跑 selftest，仅核对。 |
| `docs/evidence/library-batch-backend.md` | 新增 | 本报告。 |

产物 SHA-256（审阅/复跑时）：

- `MainViewModel.LibraryBatch.cs`：`9A79EE974CBC2F6655FFD316D2E3B041885E6666968A5405EDD135486B1E5D9D`
- `tools/quality-fixes-test/library-batch/Program.cs`：`8011C47CF60DEBB916745E909C6EE56CD557E3CE6D58001735746FD955321019`
- `LibraryBatchTest.csproj`：`C6C56951961A3B5BA45A9A007596BFFA7FFCAA9D70B8511B5A0FCE3B70BCA964`

### 1.2 并行任务改动（不属于本切片，本次未触碰）

接管时 `git status --short` 还显示以下他人/并行任务改动，均未编辑、未纳入本报告结论：

- `src/GTBox.Core/Server/H2RealtimeTranslationService.cs`：`git diff` 为 2 行新增/1 行删除，仅把 `RetryAfterFor(_window.Peek().AtMs + windowMs, nowMs, windowMs)` 的窗口到期时间算对；是 lead 的 H2 改动。
- `docs/交接-2026-12-17-停止工作快照.md`、`docs/功能路线图-2026-12-19.md`（已修改）。
- 未跟踪：`docs/evidence/roadmap-rebaseline-2026-12-21.md`、`docs/当前优先级-2026-12-21.md`、`docs/evidence/p0-h2-edge3-2026-12-21.md`、`docs/evidence/release-ui-smoke-gate-2026-12-21.md`、`tools/quality-fixes-test/h2-edge3/`、`tools/release-ui-smoke/`。

不涉及 XAML / XAML.cs / `Models.cs` / `AppSettings` / 标签存储 / 版本号 / 签名；不启动 GUI、不访问外网、不读写真实 `GTBox` 数据。`git diff --stat` 中本切片产品改动只有 `src/GTBox.App/MainViewModel.cs | 1 +`。

## 2. 公开 API 完整签名、通知与语义

命名空间 `GTBox.App`，类型 `public sealed partial class MainViewModel`（`MainViewModel.cs` 中声明为 `public sealed partial class MainViewModel : INotifyPropertyChanged`）。实际标签模型是 **`GTBox.Core.Models.LibraryTag`**（`Id` / `Name` / `Color`），不是任务描述里写的 `GameTag`；`GameEntry.TagIds` 是 `List<string>`，旧库/手改库可能为 `null`，批量加标签时会按需新建列表。

### 2.1 公开成员完整签名

```csharp
// 只读状态 / 绑定属性
public bool LibraryMultiSelectMode { get; set; }                 // getter 读会话字段；setter 转发 SetLibraryMultiSelectMode(value)，可 TwoWay 绑定
public int SelectedLibraryCount { get; }                         // => SelectedLibraryGames.Count
public bool HasLibrarySelection { get; }                         // => SelectedLibraryGames.Count > 0
public ObservableCollection<GameEntry> SelectedLibraryGames { get; } // 只读集合属性（对象可观察；请只经方法修改）
public bool LastLibraryBatchFailed { get; }                      // 最近一次批量写盘是否失败（失败已回滚）

// 选择模型
public void SetLibraryMultiSelectMode(bool enabled)
public bool ToggleLibrarySelection(GameEntry? game)
public int SelectAllFilteredLibrary()
public int SelectAllVisibleLibrary(IEnumerable<GameEntry>? visibleGames)   // 额外提供：供 Shell 卡片级筛选后全选
public void ClearLibrarySelection()
public void RefreshLibrarySelectionVisibility(IEnumerable<GameEntry>? visibleGames = null) // 额外提供；MainViewModel.cs 钩子无参调用
public bool IsLibrarySelected(GameEntry? game)

// 批量操作（返回值 = 实际改动并在成功后持久化的游戏数；失败/空/无可改均返回 0）
public int BatchAddTagToSelected(LibraryTag? tag)
public int BatchRemoveTagFromSelected(LibraryTag? tag)
public int BatchSetHiddenForSelected(bool hidden)
public int BatchRemoveSelectedFromLibrary()
```

内部额外成员（不属公开契约）：常量 `LibraryBatchSaveAddTag/RemoveTag/Hide/Unhide/Remove`；字段 `_libraryMultiSelectMode`、`_librarySelectionWatcherAttached`、`_librarySelectionPruneQueued`、`_lastLibraryBatchFailed`；嵌套类 `LibraryTagIdsChange`；私有方法 `RefreshLibrarySelectionVisibilityCore`、`NotifyLibrarySelectionChanged`、`SetLastLibraryBatchFailed`、`IsSameGame`、`FindSelectedIndex`、`EnsureLibrarySelectionWatcher`、`OnFilteredGamesChangedForLibrarySelection`、`QueueLibrarySelectionPruneAfterReset`、`RollbackLibraryTagIds`、`ResolveLiveLibraryGame`、`RollbackHidden`、`RollbackLibraryMembership`。

### 2.2 `PropertyChanged` 通知（全部经既有 `OnPropertyChanged(nameof(...))`）

| 属性名 | 触发时机 |
|---|---|
| `LibraryMultiSelectMode` | 仅模式布尔值实际变化时（`SetLibraryMultiSelectMode`/setter；重复退出不重复通知）。 |
| `SelectedLibraryCount`、`HasLibrarySelection` | 每次选择集合实际增删时：`ToggleLibrarySelection` 选中/取消、`SelectAllFilteredLibrary` / `SelectAllVisibleLibrary`、`ClearLibrarySelection`、`RefreshLibrarySelectionVisibility` 有移除、退出多选清空、`BatchRemoveSelectedFromLibrary` 成功清空、选择被过滤/隐藏/刷新清理。即使两个属性值最终可能同值，也按既有简单模式同时通知。 |
| `LastLibraryBatchFailed` | 仅在布尔值变化时：每个批量方法入口置 `false`，失败置 `true`。成功一次或下一次批量调用开始后可能由 `true` 通知回 `false`。 |
| `HiddenCount` | 批量隐藏/取消隐藏失败回滚后 1 次；成功后 1 次；批量移除成功 1 次。 |
| `LibraryEmptyHint` | 批量隐藏/取消隐藏成功后；批量移除成功后经 `RebuildFilteredGames()` 末尾既有通知；`RebuildFilteredGames()` 本身每次均通知。 |
| `GameCountText`、`FavoriteCount`、`HiddenCount` | 批量移除成功后显式通知。 |
| `DesignTotalGames`、`DesignRunnableGames`、`DesignTotalGamesText`、`DesignRunnableGamesText`、`DesignLibrarySummary`、`GameCountText` | 批量移除成功后调用既有 `NotifyLibraryChanged()`（见 `MainViewModel.LibraryTags.cs`）。 |
| `SelectedGame`、`HasGame`、`GameTitle` 等 | 若被移除条目的 Id 等于当前 `SelectedGame.Id`，成功后执行 `SelectedGame = null`，走既有 setter 通知并加载空项目；未被移除则保持。 |

注意：

- 没有为 `SelectedLibraryGames` 属性本身发 `PropertyChanged`（集合实例只读常驻）；绑定请监听 `SelectedLibraryGames.CollectionChanged` 或依赖 `SelectedLibraryCount` / `HasLibrarySelection`。
- `GameEntry` 没有 `IsSelected` 属性，也没有逐项 `PropertyChanged`；卡片复选框需在重绘时调用 `IsLibrarySelected(game)` 或把选择态放进 Shell 的包装模型 `LibraryCard` 并自行通知。
- `StatusText` 走既有属性 setter（`MainViewModel.cs:630-634`，赋值即 `OnPropertyChanged()`，默认 CallerMemberName = `StatusText`）；批量方法成功、无改动、失败回滚均写入明确中文文案。

### 2.3 刷新事件（沿用既有 Shell 刷新链）

- **主刷新信号：`FilteredGames.CollectionChanged`**。`ConstructivistShellWindow.xaml.cs` 已订阅它并 `ScheduleLibraryRefresh()`（Dispatcher Background 合并一次 `RefreshLibraryCards()`）。批量加标签、批量删标签、批量隐藏/取消隐藏、批量移除在成功后都会调用 `RebuildFilteredGames()`（清空 + 重新 Add），因此会触发 Shell 重建卡片/标签徽标/空态/计数。
- 加/删标签成功不是直接改 `FilteredGames`，而是借 `RebuildFilteredGames()` 触发上述刷新；同时可见集合与顺序不变，随后末尾钩子保留仍然可见的选择（测试已验证选择 4 个不变）。
- 失败不重建 `FilteredGames`、不改 Shell 集合（除 `HiddenCount` 等回滚通知）；UI 不会误进入成功状态。
- 没有单独的 `LibraryBatchCompleted` 事件；UI 根据返回数量（>0 成功且已落盘；0 需结合 `LastLibraryBatchFailed` / `StatusText`）决定是否弹成功提示。

### 2.4 选择模式语义

- `LibraryMultiSelectMode`：**会话级**字段，默认 `false`，不写入 `settings.json`，重启/新 VM 回到 `false`；退出（`SetLibraryMultiSelectMode(false)` 或 setter=false）时清空全部选择并通知；重复退出幂等。重新进入 `true` 不自动清空仍可见的旧选择，也不会自动选中任何项。
- `SelectedLibraryGames`：持有库内 live `GameEntry` 引用；点选顺序即加入顺序；`SelectAll*` 后顺序为当前 `FilteredGames` 显示顺序。按对象引用或忽略大小写的 `Id` 判重/查询/取消；`null` 与空 Id 的游戏不进入选择。
- `ToggleLibrarySelection(GameEntry? game)`：
  - 先 `EnsureLibrarySelectionWatcher()`、`RefreshLibrarySelectionVisibility()` 清理已不可见旧选择；
  - 已选中（含按 Id 匹配的游离副本）→ 取消（同时清掉同 Id 异常重复项），返回 `false`；
  - 未选中 → 只接受当前 `FilteredGames` 中、且仍是 `Library.Games` 成员的条目（按引用优先，其次同 Id 忽略大小写）；不可见（如被隐藏且未开显示已隐藏）、不在库中的游离对象返回 `false` 且不新增选择；
  - 新增成功返回 `true`。**不做** `LibraryMultiSelectMode` 门禁（调用本身即表示选择意图；UI 应在非多选模式不显示/不触发复选框）。
- `SelectAllFilteredLibrary()`：等价 `SelectAllVisibleLibrary(null)`；先清理不可见旧选择，再把当前 `FilteredGames ∩ Library.Games` 中尚未选中的项按 `FilteredGames` 顺序追加；幂等；返回操作后选中总数。只选当前 `FilteredGames` 的可见项（默认视图不含隐藏项；仅收藏/搜索/显示已隐藏开启后的集合以 `FilteredGames` 为准）。
- `SelectAllVisibleLibrary(IEnumerable<GameEntry>? visibleGames)`：额外公开 API；仅在 `FilteredGames ∩ Library.Games ∩ visibleGames` 中全选，并把不在该交集中的旧选择清掉；`null` 时等价 `SelectAllFilteredLibrary`。用于 Shell 的卡片级状态/标签 chip 筛选，因为那层筛选只发生在 `RefreshLibraryCards()`，不改 `FilteredGames`。
- `ClearLibrarySelection()`：只清空选择，不退出多选模式；空集合不重复通知。
- `RefreshLibrarySelectionVisibility(IEnumerable<GameEntry>? visibleGames = null)`：只保留 `FilteredGames.Contains(g) && Library.Games.Contains(g) && (allowed 为空或 allowed.Contains(g))` 的 live 条目，其余移除并通知；空选择早退。`MainViewModel.cs` 在 `RebuildFilteredGames()` 末尾无参调用，覆盖搜索、仅显示收藏、收藏/取消收藏触发的重排、显示/隐藏切换、单条 `ToggleHidden`、`Refresh()` 等全部重建路径。
- 集合监听：首次使用选择 API 时把 `OnFilteredGamesChangedForLibrarySelection` 挂到 `FilteredGames.CollectionChanged`（每个 VM 一次）。`Add` 不清理（重建过程中不能误删尚未轮到的旧选择）；`Remove/Replace/Move` 立即按当前可见集合清理；`Reset`（Clear）在有 WPF `Application.Current.Dispatcher` 时 `BeginInvoke(DispatcherPriority.Background)` 收尾清理一次，`RebuildFilteredGames()` 自己的末尾钩子会同步清理并把队列标记复位。**边界**：无 `Application.Current`/Dispatcher 的测试宿主里直接外部 `FilteredGames.Clear()` 不会排队清理（测试中的重建/删除路径正常；真实 WPF Shell 走 Dispatcher）。
- 选择清理的已知接线要求：Shell `RefreshLibraryCards()` 内部还会按 `_libraryFilter`（状态桶）与 `_tagFilterId`（标签）过滤 `FilteredGames`，这些变量变化**不会**改 `FilteredGames`。Shell 必须在卡片级筛选变化后调用 `RefreshLibrarySelectionVisibility(实际展示的 LibraryCards 游戏集合)`，并让“全选”按钮调用 `SelectAllVisibleLibrary(实际展示集合)`；否则被 chip 过滤掉的条目可能仍留在选择里被批量操作。后端已提供接口，但真实 Shell 接线由后续 UI 任务完成，本次未改 Shell。

### 2.5 批量加/删标签

- 方法：`BatchAddTagToSelected(LibraryTag? tag)`、`BatchRemoveTagFromSelected(LibraryTag? tag)`；按 `tag.Id` 匹配，标签名仅用于状态文案（空名回退 Id）。`tag == null` 或 Id 为空白 → 直接返回 0，不写盘、不报错、不改 `LastLibraryBatchFailed`（入口已先复位为 false）。
- 每次调用先 `RefreshLibrarySelectionVisibility()`，只对当前仍可见的选中项生效；空选择返回 0、不写盘、不报错，不弹任何对话框。
- 解析到 `Library.Games` 中的 live 条目（引用优先，按 Id 忽略大小写回退），同一 live 对象在一次调用中只处理一次。
- **加标签**：`TagIds == null` 时新建 `List<string>`；已有同 Id（忽略大小写）则跳过；否则在**末尾追加调用方传入的 `tag.Id` 原始大小写**，保留原有 `TagIds` 顺序与重复引用，不主动重写旧重复。全部已带时返回 0、不写盘、状态提示“均已带有标签”。返回实际追加的游戏数。**不修改 `tags.json` 标签定义**，不校验 `LibraryTagStore.Tags` 中是否存在；调用方应从标签库取 `LibraryTag`。
- **删标签**：移除每个选中游戏 `TagIds` 中与 `tag.Id` 忽略大小写匹配的**全部**引用（与既有标签协调器/取消勾选语义一致）；其余 TagIds 的顺序、大小写、重复原样保留；移除后保留空列表 `[]`（不写回 `null`）；原本为 `null` 或未带该标签的跳过。全部未带时返回 0、不写盘、状态提示“均未带有标签”。返回实际改动的游戏数。**不修改 `tags.json` 定义**（被删的只是库条目引用）。
- 有实际改动才调用一次 `TrySaveLibrary("批量添加标签" | "批量移除标签")`；成功后调用 `RebuildFilteredGames()` 触发 Shell 刷新（选择/可见集合保持），状态：`已为 {n} 个游戏添加标签「{name}」` / `已从 {n} 个游戏移除标签「{name}」`。
- 失败（见 2.8）整体恢复每个被改游戏的原 `TagIds`（原来无列表恢复 `null!`；原来有列表则清空原列表对象并回填原内容/引用），返回 0。

### 2.6 批量隐藏 / 取消隐藏

- `BatchSetHiddenForSelected(bool hidden)`：先刷新选择可见性；空选择返回 0、不写盘、不报错；只把 `Hidden != hidden` 的选中 live 条目作为改动目标，已是目标状态的跳过（无改动返回 0、不写盘、不报错，状态分别提示“均已处于隐藏状态”/“均未隐藏”）。只改 `GameEntry.Hidden`，一次 `TrySaveLibrary("批量隐藏游戏" | "批量取消隐藏游戏")`；不删库条目、游戏文件、项目或备份，不改收藏/标签。
- 返回实际改动数。成功后 `RebuildFilteredGames()`（可见集合与选择由末尾钩子按规则清理），再通知 `HiddenCount`、`LibraryEmptyHint`；状态 `已隐藏选中的 {n} 个游戏`（`LibraryShowHidden == false` 时后缀 `，可在「显示已隐藏」中查看`）/ `已取消隐藏选中的 {n} 个游戏`。
- 成功后选择规则（明确）：
  - `LibraryShowHidden == false`（默认）批量隐藏：被隐藏项离开 `FilteredGames`，末尾钩子立即把它们移出选择；若全被隐藏则选择清空，`HasLibrarySelection=false`、`SelectedLibraryCount=0` 并通知；
  - `LibraryShowHidden == true` 批量隐藏：隐藏项仍按原排序位置可见，选择**保留**，便于继续批量取消隐藏或管理；
  - 取消隐藏：不会把任何可见项移出 `FilteredGames`，原选择**保留**（无论 `LibraryShowHidden` 为何；隐藏项原本在 `ShowHidden=true` 才可选；关闭 `ShowHidden=false` 时该路径由显示开关的 `RebuildFilteredGames` 清理已隐藏旧的可见性）。
  - 多选模式本身保持 true；选择只按可见性清理，不因操作类型自动退出模式。
- 失败整体回滚 `Hidden` 为各目标旧值并通知 `HiddenCount`；选择保持。

### 2.7 批量从游戏库移除（只删库条目）

- `BatchRemoveSelectedFromLibrary()`：先刷新选择可见性；空选择返回 0、不写盘、不报错、不弹确认框；只收集当前选中且仍在 `Library.Games` 的 live 条目（按引用/Id 去重）；目标已不在库时返回 0 并提示。后端**不弹任何确认框**（不调用 `Ui.Confirm` / `ThemedDialog`）。
- 变更仅限库数据：`Library.Games.RemoveAll(g => targetIds.Contains(g.Id ?? ""))` → **一次** `TrySaveLibrary("批量从游戏库移除")`。**不调用** `File.*` / `Directory.*` / 删除/清空项目/备份/游戏文件夹/标签定义/队列/封面清理；不调用 `LibraryTagCoordinator`；被移除条目的 `TagIds` 随条目一起不再属于库，`tags.json` 标签定义保留不动；封面、翻译项目、回写备份、游戏 exe/data 等文件全部原样保留（测试对 26 个夹具文件逐个字节+存在性核对）。
- 成功（返回移除数）后才同步 UI 集合：若 `SelectedGame` 的 Id 在移除目标中则置 `null`（走既有 setter 语义，相当于现有 `RemoveGameAsync`）；从 `Games` 中移除同 Id 项（从尾向前）；`ClearLibrarySelection()`；`RebuildFilteredGames()`；通知 `GameCountText`、`FavoriteCount`、`HiddenCount`、`NotifyLibraryChanged()`；状态 `已从游戏库移除选中的 {n} 个游戏（只移除库内记录；游戏文件、翻译项目与备份均保留）`。`LibraryMultiSelectMode` 保持 true（会话模式不自动退出）；选择清空；未选中的库条目保持原相对顺序与对象引用。
- 与现有 `RemoveGameAsync` 对比：现有单条路径先 `Ui.Confirm`，再 `Library.TryRemove(id)`（内部同样是 `RemoveAll` + `Save` + 失败 `RestoreSnapshot`），再 `Games.Remove`、`SelectedGame=null`、`RebuildFilteredGames`。批量路径因一次保存多条，直接改 `Library.Games` 后 `TrySaveLibrary`（即 `Library.Save()`），并在失败时自行恢复原 `Library.Games` 对象引用顺序与 `Games` 顺序，语义等价且保留批量一次写盘。确认框由 UI 负责，文案沿用现有单条确认语义：“只移除记录，不删除游戏文件，翻译记录会保留”。
- 跨进程合并提示：`Library.Save()` 用三方合并（基线/磁盘/本次内存）写回。本地删除一项时，若磁盘该项等于基线（没有其它实例并发修改）→ 删除生效；若其它实例并发修改了同一项，合并会保留磁盘较新版本（既有 `LibraryStore` 的冲突策略，`TryRemove` 同样如此）。不是本切片引入的行为，测试未覆盖并发修改/删除冲突。

### 2.8 空选择 / 无改动 / 失败回滚与报错

- 空选择：四个批量方法均直接返回 0，不写盘、不报错、不弹框；`BatchSetHiddenForSelected` 空库、`BatchRemoveSelectedFromLibrary` 空库安全；`SelectAllFilteredLibrary` 空库返回 0；`ToggleLibrarySelection` 旧对象/游离对象返回 false。
- 无改动（已带标签、未带标签、已是目标隐藏态、标签 null/空白 Id）：返回 0，不调用 `TrySaveLibrary`，不产生错误，写入说明性 `StatusText`；`LastLibraryBatchFailed` 在方法入口已复位为 false。
- 保存失败（`TrySaveLibrary` 内 `Library.Save()` 抛 `StorageWriteException` 被 `ReportStorageError(action, ex)` 捕获：`Log.Error("批量…失败：" + ex.Message)`、写 `StatusText`（随后被批量方法覆盖为回滚说明）、默认 `showDialog=true` 时 `Ui.Error("批量…失败：" + ex.Message)`、刷新 `StorageWarning`；返回 false）。此外每个批量方法外层 `try/catch (Exception ex)` 也调用 `ReportStorageError` 以防非 `StorageWriteException` 异常逃逸；均不重试、不假成功。
- 失败时的整体回滚：
  - 加标签：恢复原 `TagIds` 列表顺序/内容；原来 `null` 的恢复 `null`；原列表对象的引用保持。
  - 删标签：恢复被删前的 `TagIds` 全量内容（包括重复项）。
  - 隐藏/取消隐藏：恢复各目标 `Hidden` 旧值，并通知 `HiddenCount`。
  - 从库移除：`Library.Save()` 在写盘异常前可能已把 `Library.Games` 替换为新的合并列表；回滚作用于**当前** `Library.Games`：`Clear()` 后按原顺序 `AddRange(originalLibraryOrder)` 放回原对象引用；若 `Games` 序列（引用比较）发生变化则清空并按原顺序 `AddRange(originalGamesOrder)` 恢复。`SelectedGame` 在保存成功后才清空，因此失败时仍保留；选择保持原选中；`GameCountText`/`FavoriteCount`/`HiddenCount` 不变（测试核对）；磁盘原文件不被覆盖。
  - 所有失败：`LastLibraryBatchFailed = true`（并通知）、清空后返回 0；`StatusText` 明确含“批量…失败”“已恢复…”“原游戏库未被覆盖”，移除失败还含“游戏文件、翻译项目与备份未改动”；不会出现成功文案。
- 失败不污染后续：文件锁释放 → `vm.Refresh()` 解除 `IsWriteBlocked` 并重建 live 对象、旧选择自动清理 → 重试同一批操作成功且无多余错误（测试 6.6 覆盖加/删标签、隐藏、取消隐藏；7 覆盖再次移除）。
- 失败场景局限：harness 用“另开 `FileStream(FileAccess.Read, FileShare.None)` 独占 `library.json` + `vm.Refresh()` → `Library.IsWriteBlocked=true`”注入；错误实际来自 `Library.Save()` 获取文件锁/读取时 `读取游戏库失败：The process cannot access the file…`，`StorageWriteException` 经 `TrySaveLibrary` 报 `Ui.Error`（stub）。没有注入磁盘写满、写原子替换中途失败、跨进程并发合并或取消；但回滚路径对 `Save()` 在 `Games=result` 替换后抛异常的情形已按源码审阅并覆盖（锁定模拟属于 `TrySave` 内读失败发生在 `Games=result` 之前，`Library.Games` 此时未替换；回滚代码仍按当前列表恢复，对写盘前替换路径同样成立）。

## 3. 代码审阅记录（与 task-69 对照）

已核对：

1. `git diff -- src/GTBox.App/MainViewModel.cs` 只有 1 行 `RefreshLibrarySelectionVisibility();` 钩子，位于 `RebuildFilteredGames()` 末尾、原 `LibraryEmptyHint` 通知后；无其它产品文件改动。
2. 实际模型：`GameEntry.TagIds` 为 `List<string>`（可空旧数据）；标签是 `LibraryTag`；签名已按实际模型适配（非 `GameTag`）。
3. 所有批量写盘仅 4 处 `saved = TrySaveLibrary(...)`（加标签、删标签、隐藏/取消隐藏共用一处、移除），无 `Library.Save(` / `Library.TryRemove(` 直接调用，无 `File.*`/`Directory.*`/`Ui.Confirm`/`Ui.Error` 直接调用，无 `tags.json`/项目/备份/队列访问（由 harness 静态断言再次确认）。
4. `TrySaveLibrary` 私有方法见 `MainViewModel.cs:1473`，`ReportStorageError` 见 `MainViewModel.cs:1444`；`LibraryStore.Save()` 见 `src/GTBox.Core/Storage/Stores.cs:105`，`TrySave` 三方合并 + 原子写回见 `Stores.cs:113-204`，`TryRemove` 见 `Stores.cs:283`；`StorageJsonMerge` 见 `src/GTBox.Core/Storage/StorageSafety.cs:176`。批量移除使用 `Save()` 后写回 `Games` 与既有 `TryRemove` 内部删除+保存+失败恢复语义一致。
5. 现有 `RemoveGameAsync` 见 `MainViewModel.cs:1976-1994`（`Ui.Confirm` → `Library.TryRemove` → `Games.Remove` → `SelectedGame=null` → `RebuildFilteredGames` → 计数通知）。批量路径确认框留给 UI，其余语义一致且通过 `NotifyLibraryChanged` 刷新新前端统计。
6. 现有 Shell 刷新：`ConstructivistShellWindow.xaml.cs:179` 订阅 `_vm.FilteredGames.CollectionChanged += (_, _) => ScheduleLibraryRefresh()`；`ScheduleLibraryRefresh` 合并 Dispatcher Background 调用 `RefreshLibraryCards`；卡片级过滤 `_libraryFilter` / `_tagFilterId` 只在 `RefreshLibraryCards` 内生效（`OnLibraryFilterClick`、`OnTagFilterClick`、`OnClearLibraryFiltersClick`）。这是第 2.4 节“Shell 必须同步可见集合”的依据。
7. 审阅未发现阻塞缺陷，因此未改产品源码；harness 本身 133/133，无需修改 `tools/quality-fixes-test/library-batch/`（实际目录无 `run.ps1`，只有 csproj / Program.cs / 日志与 results；以 `dotnet run -c Release --project …` 复跑）。

## 4. 测试证据

### 4.1 本次新跑 Release harness

执行时间：2026-12-21 02:24:16–02:24:17（本机 +08:00）。命令（工作目录 `E:\Downloads\DeepSeek\GTBox`）：

```powershell
$env:GTBOX_DATA_DIR = Join-Path $env:TEMP ("gtbox-library-batch-verify-" + [guid]::NewGuid().ToString("N"))
dotnet run -c Release --project tools\quality-fixes-test\library-batch\LibraryBatchTest.csproj 2>&1 |
  Tee-Object -FilePath tools\quality-fixes-test\library-batch\run.log
```

- harness 自身 `Main` 再设置 `GTBOX_DATA_DIR` 为 `Path.GetTempPath()/gtbox-library-batch-<pid>-<rand>` 并 `AppPaths.Initialize(_root)`，测试结束删除临时目录；本次外层也显式设置了隔离临时目录。没有 GUI、没有真实数据、没有网络、没有启动游戏、没有确认框。
- **结果：`汇总：PASS 133 / FAIL 0（共 133 项）`，进程退出码 0。** 新结果已写回 `tools/quality-fixes-test/library-batch/results.txt`（02:24:17，24754 字节）；`run.log`（02:24:17，32868 字节）保留完整输出，开头仅两条既有 NuGet `NU1510` 警告。
- 原始报告首行：`P0-3 游戏库多选批量后端 Release harness  2026-12-21 02:24:16`；`隔离数据目录：C:\Users\Administrator\AppData\Local\Temp\gtbox-library-batch-20564-651b6762`（本次 harness 内部分配目录）。`results.txt` / `run.log` 为原始文件，可直接查看每个 PASS 行与细节括号。

覆盖的 8 个部分（133 项）：

| 段 | 覆盖 |
|---|---|
| 0 | 隔离目录生效；5 条库夹具（D 已隐藏、B 已收藏、E.TagIds=null）；tags.json 3 定义；26 个游戏/项目/备份/tags 追踪文件初始字节；默认非多选、0 选择、`LastLibraryBatchFailed=false`、Ui.Error=0、Confirm 从未调用。 |
| 1 | 选择模型：null 安全；进入/退出/重复退出幂等；隐藏与不存在对象拒绝；点选/取消/按 Id 忽略大小写；游离副本取消；`SelectAllFilteredLibrary` 仅 4 个可见项且幂等；`SelectAllVisibleLibrary`/`RefreshLibrarySelectionVisibility` 与 Shell 可见集合取交集；属性 setter TwoWay；通知名称断言。 |
| 2 | 搜索 `"a"`/`"bravo"`/无结果/清空、仅显示收藏开关、收藏切换重排、仅收藏视图取消收藏、显示已隐藏开关：选择按当前 `FilteredGames` 清理或保留，不自动重选。 |
| 3 | 批量加/删标签：空选择/空标签安全；已有标签跳过；null TagIds 新建；追加保持顺序与调用方大小写；大小写不敏感去重/移除全部匹配；`[]` 不为 null；无改动不写盘；一次保存落盘、新 `LibraryStore.Load`、新 VM 重启持久化与默认状态；游戏/项目/备份/tags.json 字节未变；Confirm=0。 |
| 4 | 批量隐藏/取消隐藏：改动计数、Hidden/HiddenCount/FilteredGames/空态文案；默认 ShowHidden=false 隐藏后离场并清理选择；ShowHidden=true 隐藏/取消保持可见与选择；已是目标状态无操作不写盘；落盘 + 新 Load + 新 VM；空选择安全不弹框；收藏/标签/文件均不变。 |
| 5 | 批量从库移除成功：空选择安全；移除 A,C,E 返回 3；`Library.Games`/`Games`/`FilteredGames` 只剩 B,D 保序；`SelectedGame(E)` 清空；选择清空、多选模式保持；计数通知；一次落盘 + 新 Load + 新 VM；tags.json 与 26 个游戏 exe/data、项目、备份文件存在且字节一致；Confirm=0。 |
| 6 | 三次独占 `library.json` + `Refresh()` 禁写注入：6.1 加标签、6.2 删标签、6.3 隐藏、6.4 取消隐藏、6.5 移除 —— 每个均返回 0、`LastLibraryBatchFailed=true`、内存整体回滚（标签/隐藏/库成员/顺序/引用/选择/SelectedGame/计数）、Ui.Error 恰好 +1 且含失败文案、日志含同文、StatusText 明确已恢复/未被覆盖且无成功文案、持锁只读流核对磁盘字节与失败前完全一致；6.4 另验失败后无法取消隐藏再恢复写入；6.6 释放后重试成功、无错误残留、后续批量都恢复。 |
| 7 | 释放后批量移除剩余 B,D → 空库安全；空库下批量标签/隐藏/移除/全选/Toggle 旧对象安全不写盘；最终 `library.json=[]`、新 Load/新 VM 空库且默认非多选 0 选择；最终全部 5 个游戏的 exe/data、项目、备份、tags.json 存在且字节与初始一致；全程 Ui.Error 总数=5（每次失败注入各 1）、Confirm=0、Info=0。 |
| 8 | 静态源码边界：partial 声明存在；公开 API 签名齐全；只调用 `TrySaveLibrary`（4 个动作常量 + 恰 4 处 `saved = TrySaveLibrary(`）；无 `Library.Save(`/`Library.TryRemove(`/`File.`/`Directory.`/`Ui.Confirm(`/`Ui.Error(`/`LibraryTagCoordinator`/`QueueStore`；`MainViewModel.cs` 的 P0-3 钩子恰好 1 处。 |

### 4.2 Release selftest（既有原始日志，本次核对未重跑）

- 路径：`tools/quality-fixes-test/library-batch/selftest.log`（157984 字节，2026-12-21 02:12:13）。
- 原日志首行：`GTBox 自测  2026-12-21 02:11:26`；工作目录：`E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\selftest-work`（Release 输出，非 Debug）。
- 日志统计：`[PASS]` 行 **1399** 个、`[FAIL]` 行 **0** 个；末尾：`结果：通过 1399 / 1399  ✔ 全部通过`；并有清理提示 `已清理本次自测新建的 12 个项…`。
- 该日志由上一轮 Release 构建（`build.log` 02:10:53，42 warnings / 0 errors）后运行 `GTBox.exe --selftest` 产生；本切片产品源文件修改时间（`MainViewModel.LibraryBatch.cs` 02:09:40、`Program.cs` 02:10:02）早于该构建与 selftest，且本次未改产品源码。harness 本次复跑没有重新构建 Debug，也没有重新运行 selftest。

### 4.3 构建日志（既有，供追溯）

- `tools/quality-fixes-test/library-batch/build.log`：Release 构建，`42 个警告`、`0 个错误`，耗时 00:00:22.71；警告均为项目既有（NU1510、Core 可空/不可达代码等），无新增错误。本次 `dotnet run -c Release` 复用/增量 Release 输出（日志开头仍打印 NU1510 警告）。

## 5. 接 XAML / UIA 的建议（后续主代理做 UI，本切片未改 XAML）

当前库页结构（修改前须重新读文件确认）：`ConstructivistShellWindow.xaml` 中库页为 Root 下的 `ListBox`（约 407 行，`ItemsSource="{Binding LibraryCards, ElementName=Root}"`，`WrapPanel ItemWidth=310`，`SelectionChanged="OnCardSelectionChanged"`），卡片内按钮/ContextMenu 通过 `Tag="{Binding ...}"` 或 `LibraryCard` 对象传递给 code-behind；空态 `LibraryEmptyState` 与 `TextBlock Text="{Binding LibraryEmptyHint}"`；页头右侧 StackPanel 有搜索框、“标签管理”“补全封面”“扫描文件夹”“＋添加游戏”按钮。

建议接线（保持与现有 `LibraryCard` + code-behind 模式一致）：

1. **多选模式按钮**
   - 在页头操作区（搜索框/标签管理附近）加切换按钮，如 `x:Name="LibraryMultiSelectToggle"`，`AutomationProperties.AutomationId="LibraryMultiSelectToggle"`，`AutomationProperties.Name="多选"`；可用 `ToggleButton` 绑定 `IsChecked="{Binding LibraryMultiSelectMode, Mode=TwoWay}"`（setter 自动转发并清空/通知），或 Click 调用 `SetLibraryMultiSelectMode(!vm.LibraryMultiSelectMode)` 后同步按钮文本。退出时后端已清空选择，无需 UI 再清。
   - UIA 可读名称建议随状态变化（`进入多选`/`退出多选（已选 N）`），`AutomationProperties.HelpText` 说明“退出会清空已选”。
2. **卡片复选框**
   - 卡片模板头部/角标加 `CheckBox`（仍用现有 `CCheck` 样式或新样式），仅在多选模式显示（`Visibility` 绑定 `LibraryMultiSelectMode` + BooleanToVisibility 转换/DataTrigger）。
   - `IsChecked` 不要直接绑定 `GameEntry`（无 `IsSelected`）；在 `RefreshLibraryCards` 构建/复用 `LibraryCard` 时设置新增的 `IsChecked = _vm.IsLibrarySelected(g)`，或使用多重绑定/转换器调用 `IsLibrarySelected`。CheckBox Click 处理器调用 `bool now = _vm.ToggleLibrarySelection(card.Game);` 再 `RefreshLibraryCards()`（或更新卡片属性）；在非多选模式直接不显示，避免误触。
   - 卡片点击：建议多选模式下点击卡片主体也切换选择（在 `OnCardSelectionChanged`/卡片 MouseLeftButton 处理器中判断 `_vm.LibraryMultiSelectMode` 后 `ToggleLibrarySelection(card.Game)` 并拦截，不同时切详情），非多选模式保持原行为；至少复选框点击要 `e.Handled = true`。
   - 每张卡片复选框设 `AutomationProperties.AutomationId="LibrarySelect_" + card.Game.Id`（避开动态/重复 Id；也可用 `SelectGameCheck` + 卡片顺序），`AutomationProperties.Name = "选择《{DisplayTitle}》"`，便于 UIA 逐项勾选。
3. **批量工具条 / 计数 / 空态**
   - 在卡片列表上方或替换标签筛选栏旁放工具条 `Border/BorderBrush` 等，`Visibility` 绑定 `HasLibrarySelection`（至少多选模式下常驻；无选择时展示“已选 0 个”并禁用操作按钮）。计数 `Text` 绑定 `SelectedLibraryCount`（如 `已选 {0} 个`），或 code-behind 监听 `PropertyChanged` 更新 `已选 N / 共 FilteredGames.Count`；`AutomationProperties.AutomationId="LibraryBatchToolbar"`、计数 `LibraryBatchSelectionCount`。
   - 按钮建议：“全选当前”（调用 `_vm.SelectAllVisibleLibrary(_vm.LibraryCards.Select(c => c.Game))`，不要只调 `SelectAllFilteredLibrary`，这样尊重状态/标签 chip）、“清空选择”（`ClearLibrarySelection`）、“加标签…”“移除标签…”“隐藏所选”“取消隐藏所选”“从库移除…”。所有按钮 `IsEnabled` 对应 `HasLibrarySelection`（全选按钮可按可见卡片数启用）。
   - 退出多选后工具条隐藏/禁用，卡片复选框折叠，`LibraryEmptyState` 使用现有 `LibraryEmptyHint` 绑定；空库时全选/批量按钮禁用，不出现 NaN/异常。计数文案与空态建议 `AutomationProperties.AutomationId`：`LibraryBatchSelectionCount`、`LibraryEmptyState`（现有）。
4. **卡片级筛选与选择同步（必须）**
   - `RefreshLibraryCards()` 算出最终 `wanted`（已应用 `_libraryFilter`/`_tagFilterId`）后，调用 `_vm.RefreshLibrarySelectionVisibility(wanted.Select(c => c.Game))`，保证被状态/标签 chip 过滤掉的游戏从选择中移除；`OnLibraryFilterClick` / `OnTagFilterClick` / `OnClearLibraryFiltersClick` / 删除标签后都走 `RefreshLibraryCards()`，因此一处同步即可覆盖（注意重建/筛选时不要在同一次调用里形成无限刷新：`RefreshLibrarySelectionVisibility` 只发属性通知，不重建 `FilteredGames`/`LibraryCards`）。如果不在每次卡片刷新时同步，至少每个筛选处理器末尾同步一次。
5. **标签操作**
   - 批量标签菜单/弹层的数据源用 `_tagStore.Tags`（`LibraryTagStore` 已存在）；每项调用 `_vm.BatchAddTagToSelected(tag)` 或 `_vm.BatchRemoveTagFromSelected(tag)`。建议菜单两项或分组“添加标签”“移除标签”。若返回 >0：成功已落盘，调用 `RefreshLibraryCards()`（刷新标签徽标；`_libraryCardCache` 已比较 `Tags.SequenceEqual`，会重建 changed 卡片），可保持选择继续批量操作；若返回 0 且 `_vm.LastLibraryBatchFailed` 为 true：错误已由 VM 的 `Ui.Error`/日志/状态显示，UI 不要弹成功 toast；若返回 0 且未失败：为无改动/空选择/空标签，仅靠 `StatusText` 提示或无操作。不要由 UI 再直接改 `TagIds` 或调用 `LibraryTagCoordinator` 做批量。
   - 批量加标签成功后仍选中，便于连续加多个标签；批量移除同理。
6. **隐藏 / 取消隐藏**
   - 工具条提供“隐藏所选”“取消隐藏所选”两个动作（或一个下拉）；调用 `BatchSetHiddenForSelected(true/false)`。成功返回 >0 后 `RefreshLibraryCards()`：默认视图下隐藏项离场，选择/计数/工具条由 VM 通知自动更新；`LibraryShowHidden=true` 下隐藏/取消隐藏项仍可见且选择保留，工具条计数不断言会归零。失败由 VM `Ui.Error`/日志/`StatusText` 处理并回滚，UI 不弹成功。空态引导由 `LibraryEmptyHint` 变更通知（全部隐藏时提示开启“显示已隐藏”）。
7. **批量从库移除确认框（必须由 UI 先确认）**
   - 后端不弹窗。按钮点击先：
     ```csharp
     var n = _vm.SelectedLibraryCount;
     if (n == 0) return;
     if (!ThemedDialog.Confirm(this,
             $"从游戏库移除选中的 {n} 个游戏？\n只移除库内记录，不删除游戏文件、翻译项目或备份。",
             "批量从游戏库移除"))
         return;
     var removed = _vm.BatchRemoveSelectedFromLibrary();
     ```
     （现有 Shell 用 `ThemedDialog.Confirm(this, …)`；若复用 VM 的 `Ui.Confirm` 也可以，关键是**调用后端前**等用户确认；文案须含数量与“只移除库内记录，不删除游戏/项目/备份”。）取消时不得调用后端，选择保持不变。成功返回 >0 后 `RefreshLibraryCards()`（`RebuildFilteredGames` 已触发调度刷新）；`removed==0` 时结合 `LastLibraryBatchFailed` 区分失败（VM 已 `Ui.Error`/日志/StatusText）和无目标；不要弹“已移除 0 个”。
   - UIA：确认框标题/正文/确认/取消按钮沿用现有 ThemedDialog 自动化命名规则，建议额外给触发按钮 `AutomationId="LibraryBatchRemove"`、确认文案可被 UIA 读取（测试断言正文含“只移除库内记录”“不删除游戏文件/项目/备份”）。
8. **线程与通知**
   - 以上全部 VM 方法为同步、操作 `ObservableCollection`/发属性通知，必须在 UI Dispatcher 线程调用（同现有点击处理器）；无网络/无长任务，不需要 async。批量移除/隐藏后 `FilteredGames` 同步重建，Shell 既有 `ScheduleLibraryRefresh` 会合并一次 Background 刷新；显式 `RefreshLibraryCards()` 用于立即更新卡片复选/标签徽标，注意不要让 `RefreshLibraryCards` 反过来再次触发自身（当前它不调用自身）。
9. **UIA 验收建议**
   - 进入多选 → 工具条与复选框出现；点选 N 张 → 计数=N、按钮可用；搜索/切状态或标签 chip → 选中计数自动收缩且工具条不操作不可见项；全选当前只选可见卡片；退出多选 → 选择清零、工具条收起；批量加/删标签 → 卡片徽标刷新、重启后仍在；默认视图隐藏所选 → 离场、计数/空态更新；显示已隐藏 → 取消隐藏保持选择；批量移除勾选确认框 → 取消无变化、确认后只移除库条目且不产生文件删除（真实磁盘用隔离数据验证）；失败注入可用现有独占锁 UIA/测试方式验证不假成功（真实弹窗为后续未验证项）。

## 6. 跨游戏批量入队可行性评估（只读源码评估，未实现/未测试）

任务要求本切片不硬写半成品，只做只读评估。以下基于现源码：

**现状**

- 队列项模型 `QueueItem`（`src/GTBox.App/QueueItem.cs`）已带 `GameId`/`GameName`，以及 `Label`/`Mode`/`MapIds`/`Enabled`/`Status`/`Done`/`Total`；`QueueEntry`（`src/GTBox.Core/Storage/QueueStore.cs`）持久化 `GameId`、`GameName`、`Label`、`Mode`、`MapIds`、`Enabled` 到**全局单文件** `data/queue.json`（不按游戏分文件；不持久化 Status/Done/Total）。
- 入队入口 `EnqueueMaps(IEnumerable<int> ids, string label, string mode)`（`MainViewModel.cs:2356`）与 `EnqueueRange/EnqueueToEnd`（2376/2383）全部依赖当前 `SelectedGame` 和当前项目解析出来的 `Maps`（`ObservableCollection<MapInfoItem> Maps`，`MainViewModel.cs:3809`）；没有接受任意 `gameId` 或跨项目 `MapIds` 的公开/批量入队 API。`EnqueueMaps` 只写当前 `SelectedGame.Id`，去重键为 `GameId + Mode + MapIds`。
- `SaveQueue()`（`MainViewModel.cs:2336`）在 `SelectedGame is null` 时直接 return；保存内容取当前 `TranslationQueue`，`QueueStore.Save` 无锁、失败只 `Log.Warn` 吞掉；`ClearQueue` 会删全局 `queue.json`。
- 切换游戏 `SelectedGame` setter → `LoadProjectForSelected()`（`MainViewModel.cs:807`）：会清空 `Project/Segments`、重新 `ProjectStore.Load(SelectedGame.Id)`，并在 `MainViewModel.cs:837-842` **先 `TranslationQueue.Clear()` 再从 `QueueStore.Load()` 重载**队列。因此在未切换项目时直接往 `TranslationQueue` 追加另一游戏条目而不保存/或切换当前游戏，容易被重载清掉；全局 `queue.json` 与内存列表存在不一致风险。`LoadProjectForSelected` 也会重置历史、刷新统计等。
- 执行侧 `StartQueueAsync()`（`MainViewModel.cs:2507`）**已有部分多游戏能力**：遍历 `pending` 时按 `item.GameId` 从 `Games`/`SelectedGame` 找游戏，按 `ProjectStore.Load(item.GameId)` 载入各游戏项目并 `SetTaskControlProject(project)`，找不到游戏标“游戏不在库中”，项目缺失标“还没有提取文本”；回写/自动回写按该项 `project` 与 `game.EngineId` 执行。但 `PrepareTranslation()`、暂停/取消 `TaskControl`、进度/状态 `BusyText/ProgressPercent`、历史 `RecordQueueHistory`、`RefreshStats/ApplyFilter/RefreshBackupList`、`AutoApplyAfterQueue` 等多处仍以当前 `Project`/`SelectedGame`/`Maps` 为中心；`Project` 本身并不随队列项切换（只改 `_taskControlProject`），界面/计数器可能显示当前选中游戏而非正在执行项；`QueueItem.Status/Done/Total` 不持久化；执行结束 `finally SaveQueue()` 也受 `SelectedGame is null` 限制。
- 地图来源：`Maps` 来自 `RefreshMapsAsync()` 对当前项目的解析（`MainViewModel.cs:3893`），`MapCatalog` 用当前 `Maps`/项目文件；对其它游戏要想得到“全部待翻译地图”或“某地图”的 `MapIds`，需要独立加载该游戏项目/地图目录，目前没有这条路。

**结论与建议**

- **暂不建议跨游戏硬入队，更不要“跳过加载直接写 queue.json/TranslationQueue”**：虽然 `QueueItem`/`QueueStore` 带 `GameId` 且执行器能按 `GameId` 载入项目，但入队仍绑定当前项目/`Maps`，切游戏会重载队列，保存依赖当前选中、状态不持久化、全局文件无锁；跳过加载硬入队会产生地图 Id 不可靠、切游戏丢队列、保存覆盖队列、执行 UI/统计错位或自动回写风险。本切片不实现批量入队/不加按钮是正确取舍。
- 若后续要做，建议按以下顺序单独设计/测试（不在本次范围）：
  1. **短期保守方案（需产品确认）**：串行逐游戏 `SelectedGame = game`（触发加载项目/地图），读取 `Project`/`Maps` 计算待翻译地图后调用既有入队；记录并恢复原 `SelectedGame`。缺点：切游戏会重载队列与历史、改变设置/右侧详情/备份列表，有副作用，选中/确认期间用户可能切换，且对未提取项目要提示；只适合“小批量、显式确认”，不建议作为自动跳过加载的后门。
  2. **推荐长期方案**：把批量入队建模为**跨项目任务**：按 `GameId` 独立读取 `ProjectStore.Load(gameId)`/地图目录（只读，不切当前项目），为每项生成稳定的 `GameId + MapIds + Mode + Label`；让 `QueueStore` 支持全局队列的原子保存（加锁/校验/失败可见）并把队列生命周期从 `LoadProjectForSelected` 解耦（切游戏不清空或合并持久化队列）；让执行器/暂停/恢复/取消/自动回写/历史/状态在每项开始前切换运行态项目上下文并刷新 UI，不只切 `_taskControlProject`；补齐多游戏队列的保存失败、取消、预算停止、自动回写测试与真实 UI 验收。完成前不提供“批量入队”UI 入口；如必须给用户中间态，可先提供当前游戏的现有队列能力，不改变语义。

## 7. 未验证项与已知局限

1. **真实 XAML/UI 未做**：未新增/修改任何 XAML、XAML.cs、转换器、`ThemedDialog`、UIA 自动化脚本或截图；多选按钮、复选框、工具条、确认框、卡片级筛选与选择同步的真实界面行为、焦点/键盘/可访问性、1100×900 布局均未验证。harness 只在无 GUI 的 STA 测试宿主中验证 VM API 与属性通知名；`PropertyChanged` 仅断言名称出现，未验证真实 WPF 绑定刷新与视觉状态。
2. **失败真实模态仅 stub**：`Ui.Error`/`Ui.Confirm` 为 `TestUi` 桩（记录 `Errors`/`Infos`、`Confirm` 计数并返回 false），未弹真实错误窗/确认框；真实 `ThemedDialog` 文案与按钮 UIA 需后续验。失败注入为 `library.json` 独占锁 + `Refresh()` 禁写（错误来自锁读取失败），未注入磁盘写满、原子写中途失败、写权限不足、取消或跨进程并发合并/删除冲突；真实 UI 下保存失败的错误弹窗与状态提示一致性未做 UIA 验收。
3. **跨进程合并边界未测**：批量移除依赖 `Library.Save()` 三方合并；若其它实例并发修改同一游戏，删除可能按 Store 的冲突策略保留磁盘较新版本（非本切片行为）；未构造并发进程测试。批量失败回滚恢复 batch 改动的字段与库集合，未恢复其它进程合并进来的无关字段（若 Save 在写盘前已 `CopyObjectValues`；无并发时无影响）。
4. **Dispatcher 边界**：`OnFilteredGamesChangedForLibrarySelection` 的 `Reset` 异步清理依赖 `Application.Current.Dispatcher`；纯无 WPF Application 的宿主直接调用 `FilteredGames.Clear()` 不会自动清理（产品路径的 `RebuildFilteredGames()` 末尾同步钩子正常；harness 中重建/删除路径已验证）。真实 Shell 在 Dispatcher 线程运行，但该异步清理与 `RefreshLibraryCards` 的端到端时序未做真实 UI 测试。
5. **Shell 卡片级筛选接线未做**：`_libraryFilter`/`_tagFilterId` 过滤不改变 `FilteredGames`；在 Shell 未按第 5.4 节调用 `RefreshLibrarySelectionVisibility` / `SelectAllVisibleLibrary` 前，批量操作可能包含被卡片 chip 隐藏但仍选中的条目。后端已提供 API 并测试了集合交集语义，但真实 Shell 接线与 UIA 未验证；后续 UI 必须接上。
6. **批量入队未实现/未测试**：第 6 节为只读源码可行性评估，没有写任何入队代码/测试；多游戏实际执行、保存失败、取消、恢复等未验证，结论“暂不建议跳过加载硬入队”需在产品确认后再设计。
7. **selftest 为本轮之前既有证据**：本次只新跑批量 Release harness 133/133；selftest 1399/1399 引用 02:11:26 生成的 Release `selftest.log` 并核对数量/摘要/工作目录，未在本轮重新执行 `GTBox.exe --selftest`；本轮未重建 Debug、未运行 GUI、未发版/签名/提交。
8. **标签定义与标签引用边界**：批量标签 API 只改 `library.json` 里选中游戏的 `TagIds`，不校验/修改 `tags.json` 定义、不调用 `LibraryTagCoordinator`；UI 需传入 `LibraryTagStore.Tags` 中的标签，删除标签定义仍走既有标签管理界面，不应与批量移除引用混用。`LibraryTag` 的名称仅作状态文案，匹配只看 `Id`（忽略大小写）。

## 8. 收尾状态

- 产品源码未改动；`tools/quality-fixes-test/library-batch/` 未改动（仅重新生成 `results.txt`/`run.log` 证据）；仅新增本报告 `docs/evidence/library-batch-backend.md`。
- 未改版本号、未 commit/push、未 Release/签名、未触碰 H2 文件及其它并行任务改动、未碰真实 GTBox 数据、未访问外网。
- 复跑命令退出码 0，133 PASS / 0 FAIL；selftest 既有日志 1399 PASS / 0 FAIL。本切片后端可交由主代理继续接 XAML/UIA。
