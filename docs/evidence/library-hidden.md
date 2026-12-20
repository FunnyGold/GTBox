# 游戏库隐藏功能（Hidden 持久化 + 隐藏/取消隐藏 + 显示已隐藏筛选与空态）实现与验证报告

- 任务：`task-64`「游戏库隐藏功能：GameEntry.Hidden 持久化 + 卡片隐藏/取消隐藏 + “显示已隐藏”筛选/计数 + 空态与测试」
- 执行：子智能体 `lib-favorite-dev`
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，main HEAD `6363bb8`（v1.87.14，已包含收藏/仅收藏/排序方式），本轮开始时工作树干净
- 日期：2026-12-20
- 状态：**实现完成；Release harness 176/176 PASS；Release selftest 1399/1399 PASS；真实 UI 点击/UIA/截图未做（按分工留主代理统一构建 Debug 后验收）**。未 commit/push/Release/签名/改版本号；本轮未执行任何 Debug 构建

## 1. 改动文件（严格限于授权作用域）

| 文件 | 改动 |
|---|---|
| `src/GTBox.Core/Models.cs` | `GameEntry` 新增 `public bool Hidden { get; set; }`（默认 false，无 `[JsonIgnore]`，随 library.json 自然持久化；仅加此属性） |
| `src/GTBox.Core/AppEnvironment.cs` | `AppSettings` 新增 `public bool LibraryShowHidden { get; set; }`（默认 false；旧 settings 缺字段按默认值 false） |
| `src/GTBox.App/MainViewModel.cs` | 新增 `ToggleHidden(GameEntry?)`、`ToggleHiddenCommand`、`HiddenCount`、`LibraryShowHidden`；`RebuildFilteredGames` 默认排除隐藏项（与仅收藏/搜索取交集，沿用统一排序器）；`LibraryEmptyHint` 增加全隐藏文案；`Refresh`/`RemoveGameAsync` 补发 `HiddenCount` 通知 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml` | 筛选行新增 CCheck「显示已隐藏」；卡片封面加红色「已隐藏」标记条、标题在隐藏时灰化；右上竖排新增同宽小按钮「隐藏/取消隐藏」；既有控件与列宽不变 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs` | `LibraryCard` 新增 `IsHidden/HideLabel/HideToolTip/HideAutomationName/HiddenBadgeVisibility` 与 `NotifyHiddenChanged()`；卡片缓存条件加入 `Hidden`；新增 `OnCardHideClick` |
| `tools/quality-fixes-test/library-favorite/Program.cs` | 扩展 Release harness：原 110 项保留（第 0 节 seed/默认断言与第 8 节旧 settings 断言纳入 `Hidden`/`LibraryShowHidden`）+ 第 10 节隐藏动态测试 56 项 + 第 11 节静态检查 10 项 = **176 项** |
| `tools/quality-fixes-test/library-favorite/results.txt`、`run.log`、`selftest.log` | 本轮重新运行生成的证据（`*.log` 为本地证据，被仓库忽略规则忽略） |
| `docs/evidence/library-hidden.md` | 本报告 |

未改动：版本号/工程文件、其它模块/页面；`docs/evidence/library-favorite.md`、`docs/evidence/library-favorite-filter-sort.md` 保持原样。`git status` 中 `tools/quality-fixes-test/h2-real-host/…` 等为其它子智能体的并发产物，本任务未触碰。

## 2. 行为说明

### 2.1 Core 数据与持久化：`GameEntry.Hidden`（默认 false）

- `GameEntry.Hidden` 为普通可读写 bool 属性，紧邻 `Favorite`。`LibraryStore` 序列化/反序列化与三方合并自动包含该字段；旧 `library.json` 缺少 `Hidden` 时反序列化为 false（harness 预置旧库 JSON 故意移除 `Favorite` 与 `Hidden` 字段，加载后 5 项断言全部通过）。
- 隐藏只改变 `Hidden` 标记与列表可见性：`LibraryStore` 的条目、`GameEntry` 对象引用、翻译项目/备份/封面记录/标签均不动，不调用任何删除接口。既有「更多 → 删除」菜单仍是原来的 `TryRemove` 移除逻辑，与隐藏是两套独立功能。

### 2.2 VM：`ToggleHidden(GameEntry?)` / `ToggleHiddenCommand` / `HiddenCount`

- `public bool ToggleHidden(GameEntry? game)`：
  - `game is null` 或按 `Id` 在 `Library.Games` 找不到 live 对象 → 返回 false，不改任何状态。
  - 记录 `oldValue = live.Hidden`，翻转 `live.Hidden = !oldValue`，通过既有 `TrySaveLibrary("保存隐藏状态")` → `Library.Save()`（跨进程锁 + 基线/磁盘/内存三方合并 + 原子替换）持久化。
  - **失败（`StorageWriteException`）**：`TrySaveLibrary` 内 `ReportStorageError("保存隐藏状态", ex)` 已写 `Log.Error("保存隐藏状态失败：…")`、调用 `Ui.Error`（Shell 中为 `ThemedDialog.Error` 模态提示）、状态栏置失败；随后 `live.Hidden = oldValue` 回滚，`OnPropertyChanged(nameof(HiddenCount))`，`StatusText` 明确改为「隐藏未保存，隐藏状态未改变（原游戏库未被覆盖）」/「取消隐藏未保存，已恢复为已隐藏状态（原游戏库未被覆盖）」，**不调用 `RebuildFilteredGames`、不改变顺序、不返回成功**，返回 false。
  - **成功**：`StatusText = "已隐藏《…》，可在「显示已隐藏」中查看"` / `"已取消隐藏《…》"`；调用 `RebuildFilteredGames()`；`OnPropertyChanged(nameof(HiddenCount))`；返回 true。
  - 隐藏后 `Games`（完整库集合）与 `Library.Games` 仍包含该对象，只从 `FilteredGames` 中排除（当 `LibraryShowHidden=false`），不会出现对象丢失或条目被移除。重启/`Refresh()` 时 `Games` 仍从完整 `Library.Games` 按排序器重建。
- `ToggleHiddenCommand = new RelayCommand(p => ToggleHidden(p as GameEntry))` 已在构造函数初始化并公开；支持直接以 `GameEntry` 参数执行（harness 实测执行后 `Hidden=true`、`HiddenCount` 增加）。
- `public int HiddenCount => Games.Count(g => g.Hidden)`：统计当前库内已隐藏数量（`Games` 是完整库集合，不受当前筛选影响）。通知点：`Refresh()`、`ToggleHidden` 成功/失败路径、`RemoveGameAsync` 移除后。初始 `HiddenCount=0`；`FavoriteCount` 不受隐藏影响（harness：隐藏一个收藏项后 `FavoriteCount` 仍为 2）。
- Shell/卡片刷新：`ToggleHidden` 成功后 `RebuildFilteredGames()` 清空并重建 `FilteredGames`，Shell 已订阅 `FilteredGames.CollectionChanged → ScheduleLibraryRefresh()`，卡片列表按新结果重建；`OnCardHideClick` 另外同步调用 `card.NotifyHiddenChanged()` 与 `RefreshLibraryCards()` 立即刷新（见 §2.5）。

### 2.3 设置：`AppSettings.LibraryShowHidden` 与 VM `LibraryShowHidden`

- `public bool LibraryShowHidden`：读取/写入 `Settings.LibraryShowHidden`（默认 false；旧 `settings.json` 缺字段反序列化为 false）。**开启=显示已隐藏（包含隐藏项）；关闭=默认排除隐藏项**。
- setter 与收藏筛选/排序设置同一模式：值未变直接返回；变更时先写 `Settings.LibraryShowHidden`，同步 `TrySaveSettings("保存显示已隐藏", showDialog: false)`：
  - 成功：`OnPropertyChanged()`（`LibraryShowHidden`）→ `RebuildFilteredGames()` → `StatusText = "已开启「显示已隐藏」，已隐藏的游戏按原排序位置显示"` / `"已关闭「显示已隐藏」，隐藏的游戏不再显示"`。
  - 失败（`StorageWriteException`）：回滚 `Settings.LibraryShowHidden = !value`，`OnPropertyChanged()` 让 CheckBox 回到旧值，`StatusText = "「显示已隐藏」未保存，已恢复为原来的显示范围（原设置未被覆盖）"`；由 `TrySaveSettings` 内 `ReportStorageError(..., showDialog: false)` 写 `Log.Error("保存显示已隐藏失败：…")` 与失败状态栏，**不弹模态框/不调用 `Ui.Error`**（与其它设置保存一致），不重建 `FilteredGames`、不假成功。
- 持久化：`settings.json` 写入 `LibraryShowHidden`，与既有 `LibraryFavoriteOnly`/`LibrarySortMode` 及旧字段（如 `AutoCoverOnLaunch`）一起由 `SettingsStore.Save` 三方合并。harness 实测重启（新 VM）恢复 `true`/`false` 两种值。

### 2.4 过滤、排序与空态：`RebuildFilteredGames` / `LibraryEmptyHint`

- 过滤流水线（均取交集）：
  1. `if (!LibraryShowHidden) q = q.Where(g => !g.Hidden);`（默认排除隐藏；开启后不过滤隐藏）
  2. `if (LibraryFavoriteOnly) q = q.Where(g => g.Favorite);`
  3. `SearchText` 既有匹配（`DisplayTitle`/`Title`/`EngineName`，忽略大小写，空搜索不过滤）
  4. `foreach (var g in OrderLibraryGames(q, LibrarySortMode)) FilteredGames.Add(g);`
- 排序不变：0 收藏优先→最近启动↓→标题↑；1 最近启动↓→标题↑；2 名称 A→Z；3 名称 Z→A。`OrderLibraryGames` 不把 `Hidden` 作为排序键，因此 `LibraryShowHidden=true` 时隐藏项**保持其原排序位置**（与被隐藏前顺序一致；harness 用含隐藏 Omega/Kilo 的 4 档排序逐项验证）。
- Shell 既有状态 chip 与标签筛选仍在其上遍历 `FilteredGames` 继续过滤，未改条件。
- 空态说明 `LibraryEmptyHint`（绑定于 `LibraryEmptyState` 的说明文本）：
  - **最高优先**：`!LibraryShowHidden && Games.Count > 0 && Games.All(g => g.Hidden)` → `当前有 {HiddenCount} 个已隐藏的游戏，开启「显示已隐藏」可查看。`（即全部游戏都被隐藏时；即使 `LibraryFavoriteOnly=true` 也优先显示这句，已实测）。
  - 否则沿用上一轮：`LibraryFavoriteOnly=true` 时有收藏→「当前搜索或筛选条件下没有收藏的游戏，可清除条件后查看全部。」；无收藏→「还没有收藏的游戏：点击卡片上的「☆ 收藏」加入收藏，之后可在这里只看收藏。」。
  - 否则沿用通用句：「当前搜索或筛选条件下没有游戏，可清除条件后查看全部。」。
  - 每次 `RebuildFilteredGames()` 末尾 `OnPropertyChanged(nameof(LibraryEmptyHint))`；`LibraryShowHidden`、`ToggleHidden`、`ToggleFavorite`、`LibraryFavoriteOnly`、`Refresh`、`RemoveGameAsync` 均经此重建/通知。
  - 部分游戏隐藏导致筛选（如仅收藏）无命中时沿用对应既有提示；不新增其它文案。

### 2.5 UI（`ConstructivistShellWindow.xaml`，库页 `LibraryPage`）

- **筛选行**（第 3 行 `WrapPanel` 内；原 5 个状态 chips 的 Tag/Click/x:Name 不变）新增：
  - `CheckBox`「显示已隐藏」：`Style="{StaticResource CCheck}"`、`Content="显示已隐藏"`、`Foreground="#17140F"`、`IsChecked="{Binding LibraryShowHidden, Mode=TwoWay}"`、`Margin="12,0,0,0"`、`VerticalAlignment="Center"`；中文 ToolTip：「显示已隐藏的游戏（卡片带红色「已隐藏」标记，可点「取消隐藏」恢复）；关闭时隐藏项不出现在游戏库列表」；`AutomationProperties.AutomationId="LibraryShowHiddenCheck"`、`AutomationProperties.Name="显示已隐藏"`。
  - 微调同行间距（仅收藏 16→14、ComboBox 14→12、排序说明 12→10）以尽量在 1280 默认宽单行显示；`WrapPanel` 在窄窗口自动换行，Grid 第 3 行 Auto 高度会推开下方标签筛选行与卡片列表。
- **卡片右上竖排第三个按钮「隐藏/取消隐藏」**（在现有「更多」「收藏」之后）：
  - `Width="52" Height="24" MinHeight="0" Padding="0" Margin="0,4,0,0"`、`FontSize="9.5"`、`FontWeight="Bold"`；三按钮总高 32+4+32+4+24 = **96 ≤ 封面 100**，不增加卡片高度、不改变列宽/标题截断；宽度 52 与其它两按钮一致（「取消隐藏」4 字 @9.5 约 38px + 边框 4 < 52 可容纳）。
  - `Tag="{Binding}"`、`Click="OnCardHideClick"`、`ToolTip="{Binding HideToolTip}"`、`AutomationProperties.AutomationId="CardHideButton"`、`AutomationProperties.Name="{Binding HideAutomationName}"`；内容 `TextBlock Text="{Binding HideLabel}"`。
  - 样式 `BasedOn="{StaticResource CButtonPaper}"`：未隐藏=纸底 `#EFE6D4` + 墨边 `#17140F` + 墨字「隐藏」，悬停红边红字；已隐藏=**墨底 `#17140F` + 纸白字 `#F5EEE0`** + 墨边，文字「取消隐藏」；`IsMouseOver` Trigger 先声明、`DataTrigger Binding="{Binding IsHidden}" Value="True"` 在后，同时命中保持墨底纸白字可读（并沿用 `CButtonBase` 模板 0.90 透明度反馈）；`HideAutomationName` 为「隐藏」/「取消隐藏」。
  - ToolTip 中文：未隐藏「隐藏此游戏：只隐藏卡片，不删除库记录、游戏文件或翻译项目；可开启「显示已隐藏」找回」；已隐藏「取消隐藏，让此游戏重新显示在游戏库中」。
- **已隐藏卡片标记**：
  - 封面（100×100 的 Grid）底部叠加红色条 `Border Background="#C8251C" Padding="0,1"`，白字「已隐藏」（FontSize 9.5 Bold），`Visibility="{Binding HiddenBadgeVisibility}"`（IsHidden ? Visible : Collapsed），`AutomationProperties.AutomationId="CardHiddenBadge"`、`AutomationProperties.Name="已隐藏"`。仅 `Hidden=true` 且卡片可见（即开启「显示已隐藏」）时显示，明确醒目且不占布局高度。
  - 标题 `TextBlock` 的 Foreground 由本地值改为 Style：默认 `#17140F`，`DataTrigger Binding="{Binding IsHidden}" Value="True"` → `#8A8170` 灰化；其余字体/截断/ToolTip 不变。
- **LibraryCard 与 Shell code-behind**：
  - `IsHidden => Game.Hidden`；`HideLabel => IsHidden ? "取消隐藏" : "隐藏"`；`HideAutomationName => IsHidden ? "取消隐藏" : "隐藏"`；`HideToolTip` 中文随状态；`HiddenBadgeVisibility => IsHidden ? Visibility.Visible : Visibility.Collapsed`；`NotifyHiddenChanged()` 触发这 5 个属性的 `PropertyChanged`。
  - `RefreshLibraryCards()` 缓存命中条件追加 `&& old.Game.Hidden == g.Hidden`。
  - `OnCardHideClick`：`_vm.ToggleHidden(card.Game); card.NotifyHiddenChanged(); RefreshLibraryCards(); e.Handled = true;`。VM 负责保存、失败回滚与 `Ui.Error` 弹窗；点击处理只同步显示与顺序。
  - 行为：`LibraryShowHidden=false` 时隐藏一张可见卡片 → `FilteredGames` 重建后不含它，`RefreshLibraryCards` 从 `LibraryCards` 移除该卡片（`Games`/`Library.Games` 仍保留条目与对象）；开启「显示已隐藏」→ `FilteredGames` 重新包含它，卡片以缓存对象重新出现，带红色「已隐藏」条、灰标题、墨底「取消隐藏」按钮。`LibraryShowHidden=true` 时点击隐藏 → 卡片保留在原排序位置，立即变为已隐藏视觉（`NotifyHiddenChanged`），再点「取消隐藏」恢复。保存失败 → 对象 `Hidden` 已回滚、`NotifyHiddenChanged` 保持旧视觉、顺序不变，并弹 `Ui.Error`。
- **空态**：`LibraryEmptyState` 的说明文本上一轮已绑定 `LibraryEmptyHint`，本轮自动显示全隐藏引导。空态「清除搜索与筛选」行为未变（清除 `_libraryFilter` / `_tagFilterId` / `SearchText` / `LibraryFavoriteOnly`，不改变 `LibraryShowHidden` 与 `LibrarySortMode`）；全部隐藏时该按钮不会开启显示已隐藏，提示语已明确引导用户勾选「显示已隐藏」CheckBox。
- **既有计数口径未改**：页头统计、`ChipAllText` 的「全部 N」等仍按 `Games`/`Library.Games` 完整库计数（包含隐藏项）；新增 `HiddenCount` 供 VM/测试与后续 UI 使用，本轮未在页头新增统计块，以免改变既有版式/UIA 计数预期。

## 3. 验证记录

### 3.1 Release 构建

工作目录 `E:\Downloads\DeepSeek\GTBox`：

```
dotnet run -c Release --project tools\quality-fixes-test\library-favorite\LibraryFavoriteTest.csproj
```

- 编译成功（`GTBox.Core` + `GTBox.App` + harness；XAML 编入 `src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe`，时间戳 2026-12-20 17:22:19）；仅有仓库既有警告，无新增编译错误。
- **未重建 Debug**：本轮未执行任何 Debug 构建；`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe` 时间戳为 2026-12-20 16:49:13（早于本轮开始的 17:10，系主代理上一轮统一构建），本轮未改变。

### 3.2 收藏/隐藏 Release harness：**PASS 176 / FAIL 0**

- 隔离方式不变：临时 `GTBOX_DATA_DIR`、预写旧式 `settings.json`、关闭 `AutoCoverOnLaunch`/`UpdateAutoCheck`；不启动窗口/游戏、不访问网络；结束后删除临时目录。逐项输出见 `tools/quality-fixes-test/library-favorite/results.txt`。
- 分节项数：第 0 节 4、第 1 节 7、第 2 节 5、第 3 节 12、第 4 节 4、第 5 节 11、第 6 节 10、第 7 节 10、第 8 节 37、第 9 节 10、**第 10 节 56、第 11 节 10 = 176**。
- 原第 0–9 节（110 项）全部继续通过；其中两处随本轮扩展：
  - 第 0 节：预置旧库 JSON 同时移除 `Favorite` 与 `Hidden` 字段 → 加载后 3 个游戏 `Favorite=false`、`Hidden=false`；`FavoriteCount=0`、`HiddenCount=0`、`LibraryShowHidden=false`、初始排序不变。
  - 第 8 节：旧 settings 文本同时断言不含 `LibraryShowHidden`；旧 settings 加载默认 `LibraryShowHidden=false`。
- **第 10 节（56 项，本轮新增动态测试）**（基于全新 `vm5`，数据为 5 个游戏：Omega 未收藏/3000、Delta 收藏/2000、Kilo 收藏/1000、Alpha 未收藏/1500、Bravo 未收藏/1500；默认排序 0、仅收藏关闭、旧 settings 缺 `LibraryShowHidden` 默认 false、顺序 `Delta,Kilo,Omega,Alpha,Bravo`）：
  1. **初始状态（2 项）**：全库 5 个 `Hidden=false`、`HiddenCount=0`、`LibraryShowHidden=false`；初始顺序/排序 0/仅收藏 false/旧 settings 不含 `LibraryShowHidden`。
  2. **隐藏与持久化（10.1，7 项）**：`ToggleHidden(Omega)` 返回 true；`Omega.Hidden=true`、`HiddenCount=1`，`Games`/`Library.Games` 仍 5 条且是同一对象引用（未删除）；默认 `ShowHidden=false` 时 `FilteredGames` = `Delta,Kilo,Alpha,Bravo`（Omega 被排除，其余顺序不变）；通知含 `HiddenCount`、`LibraryEmptyHint`；`library.json` 持久化 Omega 为 true 其余 false；新 `LibraryStore.Load()` 仍为 true 且 5 条都在；重启新 VM 默认排除隐藏（`HiddenCount=1`、4 条、无 Omega、全库仍 5 条）。
  3. **取消隐藏与持久化（10.2，3 项）**：再次 `ToggleHidden(Omega)` 返回 true → `Hidden=false`、`HiddenCount=0`、恢复 `Delta,Kilo,Omega,Alpha,Bravo`；通知并落盘 false（磁盘全部 false）；新 `LibraryStore.Load()` 全部 false。
  4. **显示已隐藏与隐藏项位置（10.3，4 项）**：再次隐藏 Omega 后 `LibraryShowHidden=true` → `FilteredGames` 重新含 Omega 且保持排序位置 `Delta,Kilo,Omega,Alpha,Bravo`；通知含 `LibraryShowHidden`/`LibraryEmptyHint`，`settings.json` 为 true；开启状态下再隐藏 Bravo → HiddenCount=2、列表仍 5 个且顺序不变；再取消隐藏 Bravo → HiddenCount=1、顺序不变。
  5. **组合筛选与四档排序（10.4，14 项）**：关闭显示已隐藏 → 排除 Omega 得 `Delta,Kilo,Alpha,Bravo`；+仅收藏 → `Delta,Kilo`（未收藏 Omega 不出现）；仅收藏时隐藏 Kilo → 只剩 `Delta`，`FavoriteCount` 仍 2、库仍 5 条；+搜索 `Ki`（只匹配隐藏的收藏 Kilo）→ 空且收藏空态提示保留；+搜索 `Om`（只匹配隐藏的未收藏 Omega）→ 空；+搜索 `De` → `Delta`；开启显示已隐藏后仍只显示 `Delta`（不取消仅收藏）；显示已隐藏+仅收藏+搜索 `Ki` → `Kilo`；显示已隐藏+仅收藏+空搜索+排序 0 → `Delta,Kilo`（含隐藏）；显示已隐藏+全量：排序 0 → `Delta,Kilo,Omega,Alpha,Bravo`、排序 1 → `Omega,Delta,Alpha,Bravo,Kilo`、排序 2 → `Alpha,Bravo,Delta,Kilo,Omega`、排序 3 → `Omega,Kilo,Delta,Bravo,Alpha`、回到排序 0 → `Delta,Kilo,Omega,Alpha,Bravo`（隐藏项按正常排序位置参与）。
  6. **全部隐藏与空态/重启（10.5，7 项）**：再隐藏 Delta/Alpha/Bravo → `HiddenCount=5`、`Games`/`Library` 仍各 5 条且全部在内存；`LibraryShowHidden=false` → `FilteredGames` 空，`LibraryEmptyHint` 精确等于「当前有 5 个已隐藏的游戏，开启「显示已隐藏」可查看。」；即使 `FavoriteOnly=true` 仍优先返回全隐藏句；开启显示已隐藏 → 5 个全部可见、顺序 `Delta,Kilo,Omega,Alpha,Bravo`、`HiddenCount=5`、提示回到通用句；新 VM `vm7` 重启恢复 `LibraryShowHidden=true`、5 条全部 `Hidden=true` 且全部可见、收藏仍 2、排序 0；`vm7` 关闭显示已隐藏 → 空列表、HiddenCount=5、全隐藏提示并落盘 false；新 VM `vm8` 重启恢复 `LibraryShowHidden=false`、空列表、HiddenCount=5、全隐藏提示。
  7. **隐藏保存失败回滚（10.6，11 项）**：全员取消隐藏恢复默认后，用 `FileShare.None` 独占 `library.json` 并 `vm5.Refresh()` → `Library.IsWriteBlocked=true`、内存仍 5 条原序；`ToggleHidden(Alpha)` 返回 false；`Hidden` 回滚 false（Library/Games/FilteredGames 三处），`HiddenCount=0`；顺序不变；`Ui.Error` 收到一次「保存隐藏状态失败：读取游戏库失败…」；`StatusText` 含「隐藏未保存」「隐藏状态未改变」且无成功文案；日志新增 `ERROR … 保存隐藏状态失败`；磁盘 `library.json` 字节与点击前完全一致（3007 bytes）；重读磁盘全部 `Hidden=false`；释放文件后 `Refresh()` 解除禁写。
  8. **显示已隐藏设置失败回滚 + 命令 + 收尾（10.7，8 项）**：临时把 `settings.json` 写坏后设 `LibraryShowHidden=true` → 回滚 false、顺序不变；通知回弹 `LibraryShowHidden`、`StatusText` 含「「显示已隐藏」未保存…显示范围…」、日志含「保存显示已隐藏失败」；`Ui.Error` 增量 0（设置类不弹模态框）；损坏 settings 文本未被覆盖（len=33）；写回有效 settings 后再次开启成功并落盘 true；`vm5.ToggleHiddenCommand.Execute(Alpha)` 成功隐藏（HiddenCount=1，`CanExecute` true）；`ToggleHidden(null)` 与不存在 Id 返回 false 且 HiddenCount 不变；收尾取消 Alpha 隐藏、关闭显示已隐藏 → HiddenCount=0、ShowHidden=false、恢复 `Delta,Kilo,Omega,Alpha,Bravo`。
- **第 11 节（10 项，本轮新增静态检查）**：`Models.GameEntry` 的 `public bool Hidden { get; set; }` 存在且不是 `[JsonIgnore]`；`AppSettings.LibraryShowHidden` 字段；XAML「显示已隐藏」CheckBox（CCheck、TwoWay 绑定、中文 Content/Name、`AutomationId=LibraryShowHiddenCheck`）；卡片按钮 `CardHideButton`（`OnCardHideClick`、Name 绑定 `HideAutomationName`、ToolTip 绑定 `HideToolTip`、文本绑定 `HideLabel`）；红色标记条 `CardHiddenBadge`（`HiddenBadgeVisibility`、文字「已隐藏」）+ `IsHidden` 标题灰化 DataTrigger `#8A8170`；Shell `LibraryCard` 隐藏派生属性/`NotifyHiddenChanged`/缓存条件 `old.Game.Hidden == g.Hidden`/`OnCardHideClick` 调 `_vm.ToggleHidden` + `card.NotifyHiddenChanged`；VM `ToggleHidden` 定位 live 对象、`TrySaveLibrary("保存隐藏状态")`、失败回滚及未保存文案；`ToggleHiddenCommand` 构造注册/公开与 `HiddenCount`；`LibraryShowHidden` 的 `TrySaveSettings("保存显示已隐藏")` 与回滚/提示；`RebuildFilteredGames` 的 `!LibraryShowHidden` 过滤及全隐藏空态文案模板。

### 3.3 内置 selftest（Release）：**通过 1399 / 1399，全部通过**

- 运行对象：Release `src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe --selftest`，`Start-Process -Wait` 等待退出；退出码 0。
- 隔离：临时 `GTBOX_DATA_DIR`（运行后清理）；结果行 `结果：通过 1399 / 1399  ✔ 全部通过`（完整日志复制到 `tools/quality-fixes-test/library-favorite/selftest.log`）。既有 1399 项无回归。

### 3.4 证据文件

- `tools/quality-fixes-test/library-favorite/results.txt`：harness 完整逐项结果（176 项，第 10/11 节为本轮新增）。
- `tools/quality-fixes-test/library-favorite/run.log`：本轮最后一次 `dotnet run` 输出（本地 `.log` 证据，被仓库 `*.log` 忽略）。
- `tools/quality-fixes-test/library-favorite/selftest.log`：本轮 Release selftest 完整日志（本地 `.log` 证据）。
- `tools/quality-fixes-test/library-favorite/Program.cs`：可重复运行的 Release harness 源码（含第 10/11 节）。

## 4. 未验证 / 留待主代理（Debug 统一构建 + 真实 UIA）

- **未做真实 UI 点击、未启动/截图新版 Shell 窗口、未用 UIA 实测隐藏控件**。Release 构建成功证明 XAML 已编入 BAML，harness 只验证 VM/存储/设置与 XAML 静态绑定；不能替代真实 UI/UIA/视觉验收。上一轮 Debug exe 不含本轮控件，需主代理统一构建后再验收。
- **主代理 UIA 验收建议**（隔离 `GTBOX_DATA_DIR`、新版 exe、库页 `PageIndex=0`）：
  1. 初始：`LibraryShowHiddenCheck`（CheckBox，Name「显示已隐藏」）未勾选；每张卡片有 `CardHideButton`（Name「隐藏」）；`CardHiddenBadge` 不应在未隐藏卡片出现。
  2. 点击某卡片 `CardHideButton`（按列表项内查找/Aid）：该卡片应从列表消失（默认不显示已隐藏），全库条目数不变（重启后仍可找回）；勾选「显示已隐藏」后该卡片重新出现，带红色「已隐藏」条（Name「已隐藏」，Aid `CardHiddenBadge`）、灰化标题、墨底纸白「取消隐藏」按钮（Name「取消隐藏」），并保持原排序位置；点击「取消隐藏」恢复普通纸底「隐藏」按钮、红条消失，且 `library.json` 中 `Hidden` 为 false。
  3. 「显示已隐藏」开启时点击「隐藏」：卡片留在原位但立即显示已隐藏标记/取消隐藏按钮；再取消隐藏恢复。重启后 `settings.json` 的 `LibraryShowHidden`/`library.json` 的 `Hidden` 持久化均保持。
  4. 组合：勾选「显示已隐藏」+「仅显示收藏」+ 搜索 + 四档排序，核对可见集合与顺序；全部游戏隐藏且关闭显示已隐藏时，`LibraryEmptyState` 可见且说明文本为「当前有 N 个已隐藏的游戏，开启「显示已隐藏」可查看。」（N=隐藏总数），勾选「显示已隐藏」后全部恢复；空态「清除搜索与筛选」不会自动开启显示已隐藏（按提示勾选 `LibraryShowHiddenCheck`）。
  5. 失败路径：默认 `LibraryShowHidden=false` 时独占隔离 `library.json` 后刷新并点击隐藏 → 应有 `ThemedDialog.Error`（「保存隐藏状态失败…」）、卡片保持未隐藏/不消失、状态栏未保存文案；设置保存失败（损坏隔离 `settings.json` 后勾选「显示已隐藏」）→ 复选框应回弹为未勾选 + 状态栏提示，不弹模态框；本轮仅 VM 级实测（harness 第 10.6/10.7 节）。
  6. 视觉版式：右上三个按钮总高 96px（小于封面 100px）不改卡片高度、「取消隐藏」4 字在 52px 宽按钮内是否完整显示、封面底部红条与标题灰化的观感、筛选行新增 CheckBox 后 1280 默认宽是否单行（估算 ~950px < 内容宽 ~992px）或细小折行、1100 最小宽 `WrapPanel` 换行效果，均未做像素验收，建议目视/截图复核；若默认宽度折行观感不佳可反馈调整间距。
  7. 说明：`CardHideButton` 与 `LibraryShowHiddenCheck` 的 UIA Name 都含「隐藏」字样（「隐藏」/「取消隐藏」/「显示已隐藏」）；请优先用 `AutomationId` 区分（`CardHideButton` vs `LibraryShowHiddenCheck`）。显式 `AutomationProperties.Name` 绑定变化后需重新获取 UIA 树读取新 Name。
- 范围与局限：`ToggleHidden` 的保存失败仅在 harness 中通过“独占 library.json → Load 失败禁写 → `Save()` 抛 `StorageWriteException`”路径验证（含回滚/Ui.Error/日志/字节不变），未单独再跑 `.lock` 8 秒超时路径（同一 `TrySaveLibrary` 已在收藏 `ToggleFavorite` 的第 6 节用 `.lock` 超时 8016ms 实测通过）；`LibraryShowHidden` 设置失败通过写坏 `settings.json` 使 `SettingsStore.Save` 抛 `StorageWriteException` 实测。未运行其它 UI E2E/发布/签名流程。

## 5. 复现命令

```powershell
cd E:\Downloads\DeepSeek\GTBox

# 1) Release harness（隔离临时数据；约 10–12 秒，含一次真实的 8 秒锁超时测试）
dotnet run -c Release --project tools\quality-fixes-test\library-favorite\LibraryFavoriteTest.csproj

# 2) Release 内置 selftest（WinExe 需 -Wait 等退出；结果写入 Release 目录 selftest.log）
$tmp = Join-Path $env:TEMP ("gtbox-selftest-favorite-" + [guid]::NewGuid().ToString("N").Substring(0,8))
New-Item -ItemType Directory -Path $tmp | Out-Null
$env:GTBOX_DATA_DIR = $tmp
$p = Start-Process -FilePath (Resolve-Path 'src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe') -ArgumentList '--selftest' -PassThru -Wait
$p.ExitCode
Get-Content 'src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\selftest.log' -Encoding UTF8 -Tail 4
Remove-Item $tmp -Recurse -Force
```
