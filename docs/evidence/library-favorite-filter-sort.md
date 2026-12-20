# 游戏库收藏增强（仅显示收藏 + 排序方式选择）实现与验证报告

- 任务：`task-63`「游戏库收藏增强：仅显示收藏筛选 + 排序方式选择（收藏优先/最近启动/名称）+ 收藏计数/空态；VM+XAML+Release harness」
- 执行：子智能体 `lib-favorite-dev`
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，main HEAD `1cdb5b5`（v1.87.13，已包含上一轮收藏功能），本轮开始时工作树干净
- 日期：2026-12-20
- 状态：**实现完成；Release harness 110/110 PASS；Release selftest 1399/1399 PASS；真实 UI 点击/UIA/截图未做（按分工留主代理统一构建 Debug 后验收）**。未 commit/push/Release/签名/改版本号；本轮未执行任何 Debug 构建

## 1. 改动文件（严格限于授权作用域）

| 文件 | 改动 |
|---|---|
| `src/GTBox.Core/AppEnvironment.cs` | `AppSettings` 新增 `LibraryFavoriteOnly`（bool，默认 false）、`LibrarySortMode`（int，默认 0）两字段；旧 settings JSON 缺字段时按 CLR 默认值加载 |
| `src/GTBox.App/MainViewModel.cs` | 新增 `LibraryFavoriteOnly`、`LibrarySortMode`、`LibrarySortOptions`、`LibrarySortDescription`、`LibraryEmptyHint`、`NormalizeLibrarySortMode`、统一排序器 `OrderLibraryGames`；`RebuildFilteredGames` 应用仅收藏筛选与所选排序；构造/`Refresh` 使用统一排序器；设置切换同步保存、失败回滚；`RemoveGameAsync` 补发 `FavoriteCount` 通知 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml` | 游戏库筛选行由 `StackPanel` 改为 `WrapPanel`，原 5 个状态 chips 不动；新增「仅显示收藏」CheckBox（CCheck）与排序 ComboBox（CCombo，宽 170）；原静态排序文本改为绑定 `LibrarySortDescription`；空态说明改为绑定 `LibraryEmptyHint` |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs` | 仅 1 行改动：`OnClearLibraryFiltersClick`（空态「清除搜索与筛选」）同时复位 `_vm.LibraryFavoriteOnly = false` |
| `tools/quality-fixes-test/library-favorite/Program.cs` | 扩展 Release harness：原 63 项保留（仅更新 2 条因排序重构/文案绑定而变化的静态断言）+ 第 8 节动态测试 37 项 + 第 9 节静态检查 10 项 = **110 项** |
| `tools/quality-fixes-test/library-favorite/results.txt`、`run.log`、`selftest.log` | 本轮重新运行生成的证据（`*.log` 为本地证据，被仓库忽略规则忽略） |
| `docs/evidence/library-favorite-filter-sort.md` | 本报告 |

未改动：`src/GTBox.App/MainViewModel.HiddenSettings.cs`（设置属性放在 `MainViewModel.cs` 收藏区域更集中）、`src/GTBox.Core/Models.cs`、`GTBox.App.csproj`/版本号、其它模块/页面。上一轮报告 `docs/evidence/library-favorite.md` 保持原样。

## 2. 行为说明

### 2.1 “仅显示收藏”筛选：`LibraryFavoriteOnly`

- `public bool LibraryFavoriteOnly`：默认 `false`；读取/写入 `Settings.LibraryFavoriteOnly`（`AppSettings` 新字段，默认 false）。
- setter：值未变直接返回；变更时先写入 `Settings.LibraryFavoriteOnly`，同步 `TrySaveSettings("保存收藏筛选", showDialog: false)`：
  - 成功：`OnPropertyChanged()`（属性名 `LibraryFavoriteOnly`）→ `RebuildFilteredGames()` → `StatusText` 提示已开启/已关闭。
  - 失败（`StorageWriteException`）：回滚 `Settings.LibraryFavoriteOnly = !value`，`OnPropertyChanged()` 让控件回到旧值，`StatusText = "「仅显示收藏」未保存，已恢复为原来的显示范围（原设置未被覆盖）"`；**不重建 `FilteredGames`、不改变顺序、不将新值留在内存**。失败由 `TrySaveSettings` 内 `ReportStorageError(..., showDialog: false)` 写 `Log.Error("保存收藏筛选失败：…")` 与失败状态栏，不弹模态框（与设置类既有防抖/静默保存模式一致，详见 §3.3）。
- `RebuildFilteredGames()`：先按 `LibraryFavoriteOnly` 过滤 `Games`（`q.Where(g => g.Favorite)`），再按 `SearchText` 过滤（原有对 `DisplayTitle`/`Title`/`EngineName` 的大小写不敏感匹配不变），最后按当前排序方式排序写入 `FilteredGames`，并在末尾 `OnPropertyChanged(nameof(LibraryEmptyHint))`。
- 与 Shell 既有筛选兼容：Shell 的 `RefreshLibraryCards()` 原本就遍历 `_vm.FilteredGames.ToList()` 后再按 `_libraryFilter`（状态）与 `_tagFilterId`（标签）过滤；本任务只让 `FilteredGames` 的命中集合与顺序变化，未修改 Shell 状态/标签筛选条件，三者可叠加（仅收藏 ∩ 搜索 ∩ 状态 ∩ 标签）。
- 在仅收藏开启期间，若用户在某卡片上**取消收藏**：`ToggleFavorite` 成功后 `RebuildFilteredGames()` 会立即把该游戏移出 `FilteredGames`，Shell 随后刷新卡片列表；这是筛选定义的预期行为，空态提示随之更新。
- `FavoriteCount`（上一轮已加）保持 `Games.Count(g => g.Favorite)`；`RemoveGameAsync` 移除条目后补发 `OnPropertyChanged(nameof(FavoriteCount))`，保证计数不陈旧。

### 2.2 排序方式：`LibrarySortMode`（4 档，满足“至少 3 种”）

| 值 | `LibrarySortOptions` 显示项 | `LibrarySortDescription`（UI 说明绑定） | 排序键 |
|---|---|---|---|
| 0（默认） | 收藏优先 | `排序：收藏优先 · 最近启动 ↓` | `Favorite` 降序 → `LastLaunchAt` 降序 → `Title` 升序 |
| 1 | 最近启动 | `排序：最近启动 ↓` | `LastLaunchAt` 降序 → `Title` 升序（**不看收藏**） |
| 2 | 名称 A→Z | `排序：名称 A→Z` | `Title` 升序 → `LastLaunchAt` 降序（同标题稳定次序） |
| 3 | 名称 Z→A | `排序：名称 Z→A` | `Title` 降序 → `LastLaunchAt` 降序（同标题稳定次序） |

- `public int LibrarySortMode` 默认 0，`get => NormalizeLibrarySortMode(Settings.LibrarySortMode)`；`NormalizeLibrarySortMode(int)` 将 `0..3` 以外的值归一为 0（默认档），因此旧 settings 或外部写入的非法值不会让 ComboBox 越界，下一次成功保存写回合法值。
- 四档共用一个 `OrderLibraryGames(IEnumerable<GameEntry>, int)`：`Title` 沿用既有 `OrderBy(... => g.Title)`/LINQ 默认字符串比较（与旧 `ThenBy(x => x.Title)` 相同，未引入新的文化比较规则）；仅第 2/3 档显式以 `LastLaunchAt` 降序作同标题的稳定二级键。
- `LibrarySortOptions`（`IReadOnlyList<string>`，4 项中文）供 ComboBox `ItemsSource`，其下标与 `LibrarySortMode` 一一对应。
- `VM` 构造：`Settings = SettingsStore.Load()` 后先 `Settings.LibrarySortMode = NormalizeLibrarySortMode(...)`；`Games` 用 `OrderLibraryGames(Library.Games, LibrarySortMode)` 填充；`Refresh()` 同样用 `OrderLibraryGames`。`RebuildFilteredGames()` 对命中集合同样应用 `OrderLibraryGames(q, LibrarySortMode)`。因此排序方式对 `Games`（重启/刷新时）与 `FilteredGames`（当前可见）一致。
- setter：切换时先写 `Settings.LibrarySortMode = next`，同步 `TrySaveSettings("保存排序方式", showDialog: false)`；成功则通知 `LibrarySortMode`、`LibrarySortDescription`，重建 `FilteredGames`，`StatusText = LibrarySortDescription`；失败则 `Settings.LibrarySortMode = old`、`OnPropertyChanged()`（ComboBox 回弹到旧下标），`StatusText = "排序方式未保存，已恢复为原来的排序（原设置未被覆盖）"`，不重建顺序、不更新 `LibrarySortDescription`。

### 2.3 持久化与旧 settings 兼容

- `AppSettings` 新增两字段（见 §1）；`SettingsStore.Load()` 的 `JsonSerializer` 反序列化对缺失字段保持 CLR 默认值：`LibraryFavoriteOnly=false`、`LibrarySortMode=0`，旧版本 settings 无需迁移步骤即可升级；harness 用只含旧字段的真实 `settings.json` 验证。
- `SettingsStore.Save` 仍为跨进程锁 + 基线/磁盘/内存三方合并 + 原子替换；新字段参与序列化/合并，不改变旧字段（如 `AutoCoverOnLaunch`、`UpdateAutoCheck`、`Providers`）的保留行为。
- 两个 setter 采用**同步保存**（`TrySaveSettings(action, showDialog:false)`），非防抖：它们是离散的开/关与下标选择，不存在连续按键风暴；同步保存让失败回滚确定、对 UI 控件可即时回弹。设置文件很小，开销可忽略。若之前有其它属性（如 `LastGameId`）通过 `SaveSettingsDebounced` 尚未落盘，同步保存会把当前 `Settings` 全量写入，随后防抖保存再次写入同值，不丢数据。
- 失败回滚与不假成功：两属性都先改 `Settings` 再保存，保存失败立刻回滚并 `OnPropertyChanged` 通知 UI 回弹、`StatusText` 明确说明未保存；不显示成功文案；因为 `showDialog:false`，**不调用 `Ui.Error`/不弹模态框**（与本仓库其它设置保存的既有模式一致），但 `Log.Error` 已记录具体失败原因。harness 第 8.6 节以写坏 `settings.json` 使 `SettingsStore.Save` 抛 `StorageWriteException` 实测了两属性的回滚、通知回弹、日志、状态栏、损坏文件未被覆盖、恢复后重试成功。
- 说明：设置保存失败后的 `settings.json` 恢复责任在用户/测试；应用下次保存设置时若文件仍损坏会继续拒绝覆盖并提示（`SettingsStore` 既有保护逻辑）。

### 2.4 UI 控件与布局（`ConstructivistShellWindow.xaml`，库页 `LibraryPage` 第 3 行）

- 原筛选行 `<StackPanel Grid.Row="3" Orientation="Horizontal" Margin="0,16,0,0">` 改为 `<WrapPanel Grid.Row="3" Margin="0,16,0,0" VerticalAlignment="Center">`；原 5 个状态 chips（全部/已译完/翻译中/未翻译/不可运行）的 `Tag`/`Click`/`x:Name` 与样式完全不变。
- 新增控件（位于 5 个 chips 之后、同一行）：
  1. **仅显示收藏 CheckBox**：`Style="{StaticResource CCheck}"`（纸底 16×16 方框 + 墨色勾 + 墨色文字，主体字体 `Microsoft YaHei UI`）、`Content="仅显示收藏"`、`Foreground="#17140F"`、`IsChecked="{Binding LibraryFavoriteOnly, Mode=TwoWay}"`、`Margin="16,0,0,0"`、`VerticalAlignment="Center"`；中文 `ToolTip` 说明；`AutomationProperties.AutomationId="LibraryFavoriteOnlyCheck"`、`AutomationProperties.Name="仅显示收藏"`。
  2. **排序 ComboBox**：`Style="{StaticResource CCombo}"`、`Width="170"`、`MinHeight="30"`、`Height="30"`、`Margin="14,0,0,0"`、`ItemsSource="{Binding LibrarySortOptions}"`、`SelectedIndex="{Binding LibrarySortMode, Mode=TwoWay}"`；`ItemTemplate` 为墨色 `TextBlock`；中文 `ToolTip`；`AutomationProperties.AutomationId="LibrarySortCombo"`、`AutomationProperties.Name="排序方式"`。下拉展开/选择由 WPF ComboBox 原生行为提供（UIA ExpandCollapse/SelectionItem）。
  3. **排序说明 TextBlock**：原写死的 `Text="排序：收藏优先 · 最近启动 ↓"` 改为 `Text="{Binding LibrarySortDescription}"`，保持原 `Foreground="#6E6758"`、`FontSize="10.5"`、`VerticalAlignment="Center"`、`Margin="12,0,0,0"`；`AutomationProperties.AutomationId="LibrarySortDescription"`、`AutomationProperties.Name="{Binding LibrarySortDescription}"`。
- 布局：默认窗口 1280 宽时库页内容宽约 992px，5 chips（约 395px 含边距）+ CheckBox（约 95px 含边距）+ ComboBox 170px + 说明（约 155px）合计约 850px，可单行显示；最小窗口 1100 宽时内容约 812px，`WrapPanel` 会把最后的说明/控件自动换到下一行（Grid 第 3 行高为 Auto，后续标签筛选行/卡片区自动下移，不裁剪不重叠）。该尺寸推算未做真实窗口截图验收。
- 空态：`LibraryEmptyState` 仍由 Shell `RefreshLibraryCards()` 在 `wanted.Count == 0` 时显示；其中说明 `TextBlock` 原静态句改为 `Text="{Binding LibraryEmptyHint}"`：
  - `LibraryFavoriteOnly=true` 且整个库没有任何收藏：`还没有收藏的游戏：点击卡片上的「☆ 收藏」加入收藏，之后可在这里只看收藏。`
  - `LibraryFavoriteOnly=true` 且库里有收藏但当前搜索/状态/标签条件下无命中：`当前搜索或筛选条件下没有收藏的游戏，可清除条件后查看全部。`
  - `LibraryFavoriteOnly=false`：沿用 `当前搜索或筛选条件下没有游戏，可清除条件后查看全部。`
- 空态「清除搜索与筛选」按钮（`OnClearLibraryFiltersClick`）：在原有清 `_libraryFilter`/`_tagFilterId`/`_tagFilterSignature`/`SearchText` 的基础上新增 `if (_vm.LibraryFavoriteOnly) _vm.LibraryFavoriteOnly = false;`；随后 `RefreshLibraryCards()` 与 `RefreshTagFilters()`。若该设置保存失败会回滚为 true 并在状态栏提示，空态保持显示，不假成功。排序方式不属于“筛选条件”，清除按钮不会重置 `LibrarySortMode`。
- Shell 其余改动：无。卡片收藏按钮、缓存与 `OnCardFavoriteClick`（上一轮）不变；`FilteredGames.CollectionChanged` 已有刷新订阅，因此切换仅收藏/排序时 `RefreshLibraryCards()` 会按新 `FilteredGames` 顺序重建卡片（保留卡片对象与封面）。

## 3. 验证记录

### 3.1 Release 构建

工作目录 `E:\Downloads\DeepSeek\GTBox`：

```
dotnet run -c Release --project tools\quality-fixes-test\library-favorite\LibraryFavoriteTest.csproj
```

- 编译成功（`GTBox.Core` + `GTBox.App` + harness，XAML 编入 `src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe`，时间戳 2026-12-20 16:42:52）；仅有仓库既有警告，无新增编译错误。
- **未重建 Debug**：本轮未执行任何 Debug 构建；`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe` 的时间戳为 2026-12-20 16:12:43（早于本轮开始的 16:33，系主代理上一轮统一构建），本轮未改变。

### 3.2 收藏 Release harness：**PASS 110 / FAIL 0**

- 隔离：harness 启动时设置 `GTBOX_DATA_DIR=%TEMP%\gtbox-library-favorite-<pid>-<rand>` 并 `AppPaths.Initialize(临时目录)`；预写旧式 `settings.json`（只为隔离关闭 `AutoCoverOnLaunch`/`UpdateAutoCheck`，故意不含本轮新字段）；不启动窗口/游戏、不访问网络；结束后删除临时目录。逐项输出见 `tools/quality-fixes-test/library-favorite/results.txt`。
- 第 0–6 节（53 项）：上一轮既有收藏功能全部保留并通过（旧库默认 Favorite=false、收藏/取消收藏持久化与重启、收藏优先排序与搜索兼容、同 `LastLaunchAt` 的 Title 次序、独占原库禁写失败回滚 11 项、独占 `.lock` 真实 Save 超时 8003ms 后回滚与恢复 10 项）。
- 第 7 节（10 项）：上一轮卡片收藏按钮/XAML/VM 静态检查保留；因排序重构与说明文本改为绑定，更新了 2 条断言：`LibrarySortDescription` 绑定存在、构造/Refresh 调用 `OrderLibraryGames(Library.Games, LibrarySortMode)` 且默认档仍为 `Favorite desc → LastLaunchAt desc → Title asc`。
- **第 8 节（37 项，本轮新增动态测试）**：
  - 旧 settings 兼容（4 项）：初始 `settings.json` 不含两个新字段 → 加载后 `LibraryFavoriteOnly=false`、`LibrarySortMode=0`、`LibrarySortOptions` 为 4 项「收藏优先/最近启动/名称 A→Z/名称 Z→A」；默认排序说明与 `Delta,Omega,Alpha,Bravo,Kilo` 顺序保持；`LibraryEmptyHint` 默认通用句。
  - 仅显示收藏（开启/搜索/关闭，8 项）：开启后仅 `[Delta]`、`Favorite=true` 全命中；属性通知含 `LibraryFavoriteOnly`、`LibraryEmptyHint`；`settings.json` 写入 `LibraryFavoriteOnly=true` 且保留 `AutoCoverOnLaunch=false`；仅收藏 + 搜索 `l` → `[Delta]`（未收藏 Kilo 被排除）；+ 搜索 `o` → 空且空态提示含「没有收藏的游戏」；清空搜索恢复 `[Delta]`；关闭后恢复全量 `Delta,Omega,Alpha,Bravo,Kilo`；关闭时属性通知并持久化 false。
  - 排序四档（7 项）：mode=1 → `Omega,Delta,Alpha,Bravo,Kilo`（收藏 Delta 不再优先；同毫秒 Alpha 在 Bravo 前）；切换触发 `LibrarySortMode`/`LibrarySortDescription` 通知且 `settings.json` 写入 1；mode=2 → `Alpha,Bravo,Delta,Kilo,Omega`；落盘 2；mode=3 → `Omega,Kilo,Delta,Bravo,Alpha`；落盘 3；mode=0 → `Delta,Omega,Alpha,Bravo,Kilo` 且说明恢复默认。
  - 仅收藏 + 排序组合（5 项）：额外收藏 Kilo（FavoriteCount=2，默认排序全量 `Delta,Kilo,Omega,Alpha,Bravo`）；仅收藏 + mode=0 → `Delta,Kilo`；仅收藏 + mode=3 → `Kilo,Delta`；仅收藏 + mode=2 → `Delta,Kilo`；仅收藏 + mode=1 → `Delta,Kilo` 且全部 Favorite=true（仅收藏时四档的差别只体现在收藏子集内部，符合定义）。
  - settings 保存失败回滚（7 项）：临时写坏 `settings.json` 后设置 `LibrarySortMode=2` 返回不变（仍 0、顺序不变），通知回弹、`StatusText` 含「排序方式未保存…已恢复为原来的排序」、日志新增 `保存排序方式失败`；设置 `LibraryFavoriteOnly=true` 同理回滚为 false/全量，状态栏含「未保存…显示范围」、日志含 `保存收藏筛选失败`；`Ui.Error` 增量 0（设置类不弹模态框）；损坏的 `settings.json` 文本未被覆盖。
  - 恢复、非法值归一化与重启持久化（6 项）：写回有效 settings 后 mode=2 保存成功并按名称排序；设置 `LibrarySortMode=99` 归一为 0、顺序恢复收藏优先、磁盘写入 0；设回 mode=2 + FavoriteOnly=true（当前仅收藏集 `Delta,Kilo`）；**新建 VM（模拟重启）**读到 `LibrarySortMode=2`、`LibraryFavoriteOnly=true`，仅显示收藏集且按名称 `Delta,Kilo`；新 VM 关闭仅收藏后全量按名称 `Alpha,Bravo,Delta,Kilo,Omega`；再切回排序 0 得到 `Delta,Kilo,Omega,Alpha,Bravo`。
- **第 9 节（10 项，本轮新增静态检查）**：`AppSettings` 两字段；XAML CheckBox 绑定/中文内容/Aid/Name；ComboBox `CCombo`、Width=170、`ItemsSource=LibrarySortOptions`、`SelectedIndex=LibrarySortMode, TwoWay`、Aid/Name；排序说明文本绑定 `LibrarySortDescription` 且不再写死默认文本；CCheck/CCombo 位于 `WrapPanel`；空态绑定 `LibraryEmptyHint`；Shell 清除筛选复位仅收藏；VM 的 `g.Favorite` 过滤、四档排序表达式、`NormalizeLibrarySortMode`、`LibrarySortOptions`；两个 setter 走 `TrySaveSettings(... showDialog: false)` 且失败回滚/状态栏文案存在。

### 3.3 内置 selftest（Release）：**通过 1399 / 1399，全部通过**

- 运行对象：Release `src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe --selftest`，通过 `Start-Process -Wait` 等待退出；退出码 0。
- 隔离：先设置临时 `GTBOX_DATA_DIR`（运行后清理）再启动；结果行 `结果：通过 1399 / 1399  ✔ 全部通过`（完整日志见 `tools/quality-fixes-test/library-favorite/selftest.log`）。基线 1399 项无回归。

### 3.4 证据文件

- `tools/quality-fixes-test/library-favorite/results.txt`：harness 完整逐项结果（110 项，第 8 节起为本轮新增）。
- `tools/quality-fixes-test/library-favorite/run.log`：本轮最后一次 `dotnet run` 输出（本地 `.log` 证据，被仓库 `*.log` 忽略规则忽略）。
- `tools/quality-fixes-test/library-favorite/selftest.log`：本轮 Release selftest 完整日志（本地 `.log` 证据）。
- `tools/quality-fixes-test/library-favorite/Program.cs`：可重复运行的 Release harness 源码（含本轮 8/9 节）。

## 4. 未验证 / 留待主代理（Debug 统一构建 + 真实 UIA）

- **未做真实 UI 点击、未启动/截图新版 Shell 窗口、未用 UIA 实测新控件**。Release harness 只验证 VM/设置/存储与 XAML 静态绑定；Release 构建成功证明 XAML 已通过编译，但不证明窗口运行时视觉效果与 UIA 行为。上一轮 Debug exe 不含本轮控件，需主代理统一构建后再验收。
- **主代理 UIA 验收建议**（隔离 `GTBOX_DATA_DIR`、新版 exe、库页 `PageIndex=0`）：
  1. 找到 `AutomationId=LibraryFavoriteOnlyCheck`（CheckBox，Name「仅显示收藏」）与 `LibrarySortCombo`（ComboBox，Name「排序方式」）；初始未勾选、下拉选中项应为「收藏优先」、`LibrarySortDescription` 文本应为「排序：收藏优先 · 最近启动 ↓」。
  2. 准备 3+ 个收藏/未收藏混合、不同 `LastLaunchAt`、不同标题且同毫秒 tie 的游戏；依次选择四档排序，核对 `ListBox` 卡片顺序、排序说明文本、以及 `settings.json` 的 `LibrarySortMode`（重启后仍保持）；重点核对 1/2/3 档以及同 `LastLaunchAt` 的 Title 次序。
  3. 勾选「仅显示收藏」：只显示收藏项；再叠加搜索、状态 chip、标签 chip，核对只显示三者交集；取消勾选恢复全量；`settings.json` 的 `LibraryFavoriteOnly` 持久化，重启保持。
  4. 无收藏时勾选「仅显示收藏」应显示 `LibraryEmptyState` 且提示语切换为「还没有收藏的游戏：点击卡片上的「☆ 收藏」加入收藏，之后可在这里只看收藏。」；点击空态「清除搜索与筛选」应复位仅收藏、搜索、状态 chip、标签筛选（保留排序方式）。
  5. 已知预期行为：仅收藏开启时取消某卡片收藏，该卡片立即从筛选结果消失（由 `FilteredGames` 重建 + Shell 刷新），不是丢数据；关闭仅收藏后仍可见。
  6. 设置保存失败路径（写坏隔离 `settings.json` 后切换控件）应看到控件回弹到原值 + 状态栏失败提示，**不弹模态框**；本轮仅 VM 级实测（harness 第 8.6 节），真实控件回弹视觉待 UIA/目视确认。
  7. 视觉版式：1280 宽默认窗口下新增控件应在同一行、不遮挡 5 个 chips/标签筛选/卡片；1100 最小宽下 `WrapPanel` 应自动换行而非裁剪说明文本；ComboBox 高度/下拉弹层与 CCheck 的观感未做像素验收，如窄窗口观感不佳可反馈调整间距或改为独立第二行。
- 范围：未运行其它 UI E2E/更新/签名/发布流程；`selftest` 1399 项与 harness 110 项为本轮全部自动化证据。

## 5. 复现命令

```powershell
cd E:\Downloads\DeepSeek\GTBox

# 1) Release harness（隔离临时数据；约 10 秒，其中含一次真实的 8 秒锁超时测试）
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
