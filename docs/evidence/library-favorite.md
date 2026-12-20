# 游戏库收藏（Favorite）功能实现与验证报告

- 任务：`task-62`「游戏库收藏功能：Favorite 持久化切换 + 库卡片收藏按钮/星标 + 收藏优先排序（保持现有搜索/筛选/标签）+ 测试」
- 执行：子智能体 `lib-favorite-dev`
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，main HEAD `57c04c3`（v1.87.12），初始工作树干净
- 日期：2026-12-20
- 状态：**实现完成，Release harness 63/63、Release selftest 1399/1399；真实 UI 点击/UIA 实测未做，留待主代理统一构建/UIA 验收**（未 commit/push/Release/签名/改版本号，未重建 Debug）

## 1. 改动文件（严格限于授权作用域）

| 文件 | 改动 |
|---|---|
| `src/GTBox.App/MainViewModel.cs` | 新增 `ToggleFavorite(GameEntry?)` / `ToggleFavoriteCommand` / `FavoriteCount`；构造、`Refresh()`、`RebuildFilteredGames()` 的排序改为收藏优先；保存失败回滚 + `Ui.Error`/日志/状态栏提示 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml` | 卡片右上角「更多」下新增同宽竖排「收藏」按钮（☆ 收藏 / ★ 已收藏）；排序说明文案更新为「收藏优先 · 最近启动 ↓」 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs` | `LibraryCard` 新增 `IsFavorite/FavoriteGlyph/FavoriteLabel/FavoriteToolTip/FavoriteAutomationName` 与 `NotifyFavoriteChanged()`；新增 `OnCardFavoriteClick`；`RefreshLibraryCards` 缓存条件加入 `Favorite` |
| `tools/quality-fixes-test/library-favorite/` | 新建 Release harness（`LibraryFavoriteTest.csproj`、`Program.cs`）及运行证据 `results.txt`、`run.log`、`selftest.log` |
| `docs/evidence/library-favorite.md` | 本报告 |

未改动：`src/GTBox.Core/Models.cs`（`GameEntry.Favorite` 已存在且为普通可 JSON 序列化属性，无需加属性）、版本号、其它页面/文件。`git status` 中 `tools/quality-fixes-test/h2-real-host/…`、`docs/evidence/p0-h2-real-host-edge-1.87.13.md` 等为其它子智能体的并发产物，本任务未触碰。

## 2. 行为说明

### 2.1 收藏切换与持久化（`MainViewModel.ToggleFavorite`）

- `public bool ToggleFavorite(GameEntry? game)`：按 `Id` 定位 **库内 live 对象**（`Library.Games`），记录 `oldValue`，翻转 `Favorite`，随后走既有 `TrySaveLibrary("保存收藏状态")` → `Library.Save()`（跨进程锁 + 基线/磁盘/内存三方合并 + 原子替换）。
- 保存成功：`StatusText` 显示「已收藏《…》，已优先排在游戏库最前」或「已取消收藏《…》」；`RebuildFilteredGames()` 让 `FilteredGames` 立即按新顺序重建；`OnPropertyChanged(nameof(FavoriteCount))`；返回 `true`。
- 保存失败（`Library.Save()` 抛 `StorageWriteException`）：`TrySaveLibrary` 内 `ReportStorageError("保存收藏状态", ex)` 已写入 `Log.Error("保存收藏状态失败：…")`、调用 `Ui.Error`（Shell 中为 `ThemedDialog.Error` 模态提示）、状态栏置失败；随后 `Favorite` 回滚为 `oldValue`，`FilteredGames` 不重建（顺序不变），`StatusText` 明确改为「收藏未保存，收藏状态未改变（原游戏库未被覆盖）」/「取消收藏未保存，已恢复为已收藏状态（原游戏库未被覆盖）」，返回 `false`。**不把未落盘的改变留在内存/界面，不假成功。**
- `ToggleFavoriteCommand = new RelayCommand(p => ToggleFavorite(p as GameEntry))` 已在构造函数初始化，参数为 `GameEntry`；当前卡片按钮通过 code-behind 事件调用 `_vm.ToggleFavorite(card.Game)`。
- `public int FavoriteCount => Games.Count(g => g.Favorite)` 只读统计（未新增“仅看收藏”筛选，任务中为可选项）。

### 2.2 排序语义（保持既有比较器）

统一比较键：**`Favorite` 降序 → `LastLaunchAt` 降序 → `Title` 升序**（`OrderByDescending(x => x.Favorite).ThenByDescending(x => x.LastLaunchAt).ThenBy(x => x.Title)`）。

- 构造时 `Games`、`Refresh()` 的 `Games`、以及 `RebuildFilteredGames()` 过滤后的 `FilteredGames` 均使用该比较键。
- `RebuildFilteredGames()` 的搜索条件（匹配 `DisplayTitle` / `Title` / `EngineName`，忽略大小写，空搜索不过滤）**原样保留**；排序只作用于命中集合内部，不改变命中集合。
- Shell 现有状态筛选（全部/已译完/翻译中/未翻译/不可运行）与自定义标签筛选位于 `RefreshLibraryCards()` 中，按 `_vm.FilteredGames` 的既有顺序 `continue` 过滤；本任务未改这些筛选条件或其命中语义，筛选后的相对顺序自然继承「收藏优先 + 原比较器」。标签/状态筛选与收藏同时生效时，收藏项只要命中筛选即排在命中集最前。
- 运行时切换收藏不重排 `Library.Games` / `Games` 集合本身（保持 `Library.Games` 加载顺序与 `Games` 的对象集合；`FilteredGames` 是唯一可见顺序来源）；重启或 `Refresh()` 后 `Games` 也按同一比较键重建。`LibraryStore.Save()` 保持 `Library.Games` 的对象引用不变。

### 2.3 UI（游戏库卡片收藏按钮）

- 位置：卡片右上角原「更多」按钮下方；两者装入 `StackPanel Grid.Column="3"` 竖向排列，同为 **52×32**、间距 4px，竖排总高 68px < 封面 100px，不增加卡片高度、不改变列定义与标题截断规则；`CardMoreButton` 的 `AutomationId`/Name/点击逻辑保留。
- 未收藏：纸底 `#EFE6D4` + 墨色粗边 `#17140F` + 墨字「☆ 收藏」；悬停红边红字。
- 已收藏：**红底 `#C8251C` + 墨色粗边 + 白字「★ 已收藏」**（沿用构成主义红/墨/纸三色）；悬停时 `DataTrigger` 在后声明，仍保持红底白字，仅沿用 `CButtonBase` 模板的 0.90 透明度反馈。
- 数据绑定：`FavoriteGlyph`（★/☆）、`FavoriteLabel`（已收藏/收藏）、`FavoriteToolTip`、`FavoriteAutomationName` 均由 `LibraryCard.IsFavorite => Game.Favorite` 计算；点击 `OnCardFavoriteClick` 后：调 `_vm.ToggleFavorite(card.Game)` → `card.NotifyFavoriteChanged()`（通知上述属性）→ `RefreshLibraryCards()`（按 VM 已重建的 `FilteredGames` 顺序最小移动/复用既有卡片对象，保留封面与选中对象）。
- 缓存：`RefreshLibraryCards()` 的卡片缓存命中条件加入 `old.Game.Favorite == g.Favorite`，确保 Favorite 是卡片可视状态的一部分。
- UIA：`AutomationProperties.AutomationId="CardFavoriteButton"`、`AutomationProperties.Name="{Binding FavoriteAutomationName}"`（未收藏「收藏」/已收藏「取消收藏」，均含「收藏」字样）、`ToolTip` 绑定 `FavoriteToolTip`（中文：未收藏「收藏此游戏，收藏后优先排在最前」；已收藏「已收藏，排在游戏库最前；点击取消收藏」）。
- 排序提示文案由「排序：最近添加 ↓」改为「排序：收藏优先 · 最近启动 ↓」（原「最近添加」与实际 `LastLaunchAt` 降序不符）。

## 3. 验证记录

### 3.1 Release 构建

命令（工作目录 `E:\Downloads\DeepSeek\GTBox`）：

```
dotnet build -c Release tools\quality-fixes-test\library-favorite\LibraryFavoriteTest.csproj -v:q --nologo
```

结果：**已成功生成**（`GTBox.App` XAML 已编译进 Release 输出，`src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe` 时间戳 2026-12-20 16:05:29）。仅有仓库既有警告（`NU1510`、`CS0162/CS8600/CS8602/CS8604/CA1416` 等），**无新增编译错误**；本任务未重建 Debug（`src\GTBox.App\bin\Debug\…\GTBox.exe` 时间戳仍为 2026-12-20 14:25:18，未变）。

### 3.2 收藏功能 Release harness：**PASS 63 / FAIL 0**

命令：

```
dotnet run -c Release --project tools\quality-fixes-test\library-favorite\LibraryFavoriteTest.csproj
```

- 隔离：harness 在启动时把 `GTBOX_DATA_DIR` 指向 `%TEMP%\gtbox-library-favorite-<pid>-<rand>` 并 `AppPaths.Initialize(临时目录)`；预写 `settings.json` 关闭 `AutoCoverOnLaunch`/`UpdateAutoCheck`；不触碰真实用户数据、不访问网络、不启动游戏/窗口；结束后删除临时目录。测试日志与结果保存在 `tools/quality-fixes-test/library-favorite/results.txt`、`run.log`。
- 覆盖与结果（详细逐项见 `tools/quality-fixes-test/library-favorite/results.txt`）：
  1. **旧库默认值**（4 项）：预置 JSON 故意不含 `Favorite` 字段 → 加载后 3 个游戏全部 `Favorite=false`；初始顺序保持 `LastLaunchAt` 降序 `Omega,Delta,Kilo`；`FavoriteCount=0`。
  2. **收藏与持久化**（7 项）：`ToggleFavorite(Delta)` 返回 true；`Library.Games/Games/FilteredGames` 同一对象引用且 `Favorite=true`；`FilteredGames` 变 `Delta,Omega,Kilo`；磁盘 `library.json` 仅 Delta 为 true；新 `LibraryStore.Load()` 仍 true；重启新 VM 仍已收藏且 Delta 置顶。
  3. **再次切换取消收藏**（5 项）：`ToggleFavorite` 返回 true；`Favorite=false`、顺序恢复 `Omega,Delta,Kilo`；磁盘全部 false；新 `LibraryStore.Load()` 仍 false；重启新 VM 仍 false 且原序恢复。
  4. **排序与搜索兼容**（12 项）：收藏 Delta → `Delta,Omega,Kilo`；搜索 `l` → `Delta,Kilo`；搜索 `o` → `Omega,Kilo`（未收藏保持 3000>1000）；搜索 `ta` → `Delta`；无匹配为空；清空恢复；**搜索中收藏 Kilo** → 命中集变 `Kilo,Omega`；清空后 `Delta,Kilo,Omega`（收藏组内 2000>1000）；取消 Delta → `Kilo,Omega,Delta`；取消 Kilo → `Omega,Delta,Kilo`。
  5. **同 `LastLaunchAt` 的 Title 次序**（4 项）：新增 Alpha/Bravo 同 `LastLaunchAt=1500` → 全未收藏 `Omega,Delta,Alpha,Bravo,Kilo`；收藏 Bravo → `Bravo,Omega,Delta,Alpha,Kilo`；取消恢复。
  6. **保存失败回滚（一）——读阻塞禁写**（11 项）：用 `FileShare.None` 独占打开 `library.json` 后 `Refresh()` → `Library.IsWriteBlocked=true`（保留内存 5 个游戏与原序）；`ToggleFavorite` 返回 false；Favorite 回滚为 false（三处）；顺序不变；`Ui.Error` 收到且仅收到一次「保存收藏状态失败：…」；StatusText 含「未保存/未改变」且无成功文案；日志记录 `ERROR … 保存收藏状态失败`；磁盘字节与点击前**完全一致**（2899 bytes）；重读磁盘仍全部未收藏；释放文件后 `Refresh()` 解除禁写。
  7. **保存失败回滚（二）——真实写锁失败**（10 项）：独占 `library.json.lock` → `ToggleFavorite` 实测等待 **8015ms** 后返回 false；`Library.LastSaveError` 为「保存游戏库失败：等待数据文件锁超时（8 秒）…」；Favorite 回滚 false（Library/Games/FilteredGames）；顺序不变；`Ui.Error` 再收到一次含锁超时原因的保存失败；StatusText 不假成功；磁盘字节完全一致；释放锁后可正常收藏，恢复后 `Delta,Omega,Alpha,Bravo,Kilo` 且磁盘仅 Delta=true；日志含第二次失败的锁超时文案。
  8. **XAML/代码静态检查**（10 项）：收藏按钮事件/`CardFavoriteButton`、UIA 名称与 tooltip 绑定/中文收藏态、已收藏 DataTrigger 红底白字与 ★/☆、排序说明文案、`CardMoreButton` 保留、Shell 调用 `_vm.ToggleFavorite`+`NotifyFavoriteChanged`、缓存条件含 Favorite、`ToggleFavoriteCommand`、VM 三处排序键、`TrySaveLibrary("保存收藏状态")`+回滚文案。

### 3.3 内置 selftest（Release）：**通过 1399 / 1399，全部通过**

- 运行对象：Release 输出 `src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe --selftest`。
- 隔离：以临时目录设置 `GTBOX_DATA_DIR` 后启动（`GTBox.exe` 为 WinExe，PowerShell 需等待进程退出/用 `Start-Process -Wait` 读取结果；结果写入 Release 目录的 `selftest.log`，已复制为 `tools/quality-fixes-test/library-favorite/selftest.log`）。
- 结果行：`结果：通过 1399 / 1399  ✔ 全部通过`。与基线 1399 项一致，无回归。

### 3.4 证据文件

- `tools/quality-fixes-test/library-favorite/results.txt`：harness 完整逐项结果（63 项）。
- `tools/quality-fixes-test/library-favorite/run.log`：最后一次 `dotnet run` 输出（仓库 `*.log` 忽略规则下为本地证据文件，已存在于工作副本；`results.txt` 为可由 harness 重新生成的可跟踪证据）。
- `tools/quality-fixes-test/library-favorite/selftest.log`：Release selftest 完整输出（末尾为 1399/1399；同为本地 `.log` 证据文件）。
- `tools/quality-fixes-test/library-favorite/LibraryFavoriteTest.csproj`、`Program.cs`：可重复运行的 Release harness 源码。

## 4. 未验证 / 留待主代理

- **未做真实 UI 点击、未启动/截图新版 Shell 窗口、未用 UIA 实测收藏按钮**：按分工，Debug 1.87.11 真机/UI 由其它 agent 使用，本任务不重建 Debug、不抢占；Release harness 只验证 VM/存储/绑定路径静态存在与 XAML 已成功编译，**不能替代真实 UI 点击**。UI 视觉效果（按钮宽度、红底白字对比、竖排与卡片边距）仅按布局尺寸推算（52×32×2+4=68 < 封面 100），未做像素/截图验收。
- **待主代理统一构建/UIA 验收建议**：
  1. 用包含本次改动的新版 Release（或主代理统一构建的版本）启动隔离数据；准备至少 2–3 个游戏，确认未收藏卡片按钮显示「☆ 收藏」、`AutomationId=CardFavoriteButton`、`Name=收藏`。
  2. 点击某非首位卡片的收藏按钮 → 按钮变红底白字「★ 已收藏」、`Name` 变「取消收藏」、该卡片移到列表首位；再点 → 恢复原序；检查 `library.json` 中 `Favorite` 值及重启后保持。
  3. 失败路径的真实模态弹窗（`ThemedDialog.Error`）仅由 VM 层捕获 `Ui.Error` 间接验证，未在真实窗口点击；可另用独占 `library.json.lock` 验证弹窗/状态栏（等待约 8 秒）。
  4. 卡片宽度/文字的像素观感与既有标签/状态筛选叠加后的 UI 表现建议目视复核（本任务未改标签/状态筛选代码）。
- 回归范围：只对 Release selftest 1399 项与本功能 harness 63 项负责；未运行其它 UI E2E/签名/发布流程。
