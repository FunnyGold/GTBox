# R119b 窗口按钮对比度修复报告（旧工程迁移弹窗 + 剪贴板翻译浮窗）

日期：2026-12-26；仓库 `H:\File\DeepSeek\GTBox`；基线 HEAD `78de9a86`（未 bump / 未 commit / 未 push）。按 lead 任务只改 `src/GTBox.App/ProjectFileDialogs.cs`、`src/GTBox.App/Views/ClipboardTranslateWindow.xaml`（`.xaml.cs` 已正确置 `IsEnabled`，无需改）及本报告/轻证据；未改其它页面/审计报告，未触碰真实 H 数据/APPDATA/真实游戏目录。

## 1. 根因与本轮修复

### 1.1 `ProjectFileDialogs.cs`（`ProjectDialogUi` + 两个独立 Window）

根因与审计 `window-contrast-audit-r119` 一致：两个 Window 没有合并 `Constructivist.xaml`，`ProjectDialogUi.PaperButton()/SignalButton()` 只查 `Application.Current.TryFindResource(...)` → 返回 `null` → `Btn()` 的 `Style=null` → WPF 默认 Aero 按钮浅灰底；内容自动生成的 `TextBlock` 又吃到 `Theme.xaml` 的隐式前景 `#E9EDF5`，`立即迁移`/`暂不迁移` 实测 `#E9EDF5 / #DDDDDD` = 1.16:1。

修复（`ProjectDialogUi`）：

- 新增 `ApplyTheme(Window w)`：把 `pack://application:,,,/GTBox;component/Themes/Constructivist.xaml` 合并进**该窗口自己的** `Resources.MergedDictionaries`（幂等）；`TranslationProjectChoiceDialog` 与 `LegacyMigrationDialog` 构造函数开始即调用。
- `PaperButton(Window? owner=null)` / `SignalButton(Window? owner=null)`：先 `owner.TryFindResource("CButtonPaper"/"CButtonSignal")`，再退回 `Application.Current.TryFindResource`；两个窗口的所有 `Btn(..., owner: this)` 调用都传入自身，因此能拿到本地合并的 `CButtonBase` 模板。
- `Btn()`：无论样式是否命中，都**显式落地实色**并在 `IsEnabledChanged` 时重算：
  - 纸底按钮（`暂不迁移`、`手动选择其他文件…`、`取消`）：纸底 `#EFE6D4` + 深字 `#17140F` + 黑边 `#17140F`；
  - signal 启用（`立即迁移`、`使用所选`）：红底 `#C8251C` + 白字 `#FFFFFF` + 红边；
  - signal 被禁用：不再灰字落红底，切换为纸底 `#EFE6D4` + 深字 `#17140F` + 黑边（主题 `CButtonBase` 的禁用 0.84 仅轻微压暗，深字仍高对比）；
  - 极端兜底（主题字典连本地也加载失败、`style==null`）：Btn 自带 36px 高、2px 黑边/红边、纸底/信号底与 `ContentPresenter.Resources` 颜色绑定的 ControlTemplate，并把 `Content` 改为显式设置 Foreground 的 TextBlock；不会再落回默认浅灰按钮 + 隐式白字。
- `AutomationId`/`Name`、点击事件、`SelectedPath` 与迁移逻辑全部未动；两个按钮高度从系统默认 21px 恢复为构成主义 36px（UIA 实测 96×36）。

### 1.2 `ClipboardTranslateWindow.xaml`（剪贴板翻译浮窗）

根因与审计一致：`FlatButton` 的 `ContentPresenter` 没有把内容前景绑到按钮自身，`Theme.xaml` 隐式 `TextBlock` 前景 `#E9EDF5` 盖过 `Foreground`，纸底 `✕`/`关闭`（局部 `Foreground=#17140F`）被绘成近白；`IsEnabled=False` 触发器又把整个 `Bd` 的 `Opacity` 压到 0.4，令 `复制译文`/`重新翻译` 禁用态整体消隐。

修复（只改 XAML）：

- `Border x:Name="Bd"` 增加 `BorderBrush`/`BorderThickness` 的 `TemplateBinding`，禁用时可画实线边框。
- `ContentPresenter` 增加 `TextElement.Foreground/FontFamily/FontSize/FontWeight` 的 `TemplateBinding`，并在 `ContentPresenter.Resources` 放更近作用域的隐式 `Style TargetType="TextBlock"`，把 `Foreground/FontFamily/FontSize/FontWeight` 绑定到 `RelativeSource AncestorType={x:Type Button}`。这样按钮局部字色（`✕`/`关闭` 的 `#17140F`、`复制译文` 的白、`重新翻译` 的白）、触发器的禁用字色都能真实作用到生成的 TextBlock。
- `IsMouseOver=True`：整件 `Opacity` 由 0.86 调为 **0.94**（保留悬停反馈，同时保证红底白字仍 ≥4.5:1）。
- `IsEnabled=False`：不再用 0.4/半透明；改为实色纸底 `#EDE3D0`、深棕字 `#453E32`、`#6E6758` 1px 边框、`Opacity=1`，并保留 `Cursor=Hand` 之外的状态由禁用默认行为处理。关闭按钮带局部 `Foreground=#17140F`，即使禁用也仍是深字（局部值优先），不会变成隐藏字。

## 2. 真机验证（LegacyMigrationDialog，Debug 隔离构建）

- 外部 audit：`H:\File\DeepSeek\gtbox-audit-20261224\r119b-window-contrast\`；用自有隔离数据 `work\data`（从上一轮已隔离的 `r119-runmode\work\data` 复制）与 `work\home`。
- **安全夹具**：没有直接运行审计的旧 work（其旧工程迁移目标指向 `E:\Other\Game\...` 真实游戏目录）。新造最小夹具：`work\data\library.json` 唯一的游戏 Id=`r119b-legacy-fixture-0001`、Title=`R119b迁移夹具`、RootDir/ExePath=`...\r119b-window-contrast\work\fakegame`；旧工程 `work\data\projects\r119b-legacy-fixture-0001.project.json`（SourceLang=ja、TargetLang=zh-CN、Segments=[]、ProviderId=echo）；`settings.LastGameId=""`、`UpdateAutoCheck=false`、feed 指向 `127.0.0.1:9`。弹窗 UIA 列表逐字确认旧路径在 audit、目标为 `...\r119b-window-contrast\work\fakegame\R119b迁移夹具.zh-CN.gtbproj`，全部在隔离目录内。
- **构建**：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -o r119b-window-contrast\build-debug` → **EXIT=0，0 errors，33 warnings（既有）**；`evidence\build-debug.log`。
- 真实启动 Debug exe（`Product=1.87.86+78de9a86...`，SHA256 `255B8E83...`），真实 `WinProbe.RealClick`；每个场景使用新自有 PID，只 `taskkill /PID 自有PID /T /F`，未按进程名清理。

### 2.1 修复后实测颜色 / WCAG 对比度（真实截图裁剪 820×560，`analyze.py` 像素法）

弹窗标题 `旧翻译工程迁移确认`，rect `(550,260,820,560)`；按钮 UIA 实测均为 **96×36** 且 enabled：

| 元素 | 修复前（审计实测） | 修复后（本次真机实测） |
|---|---|---|
| `立即迁移` signal 按钮文字 | `#E9EDF5` on `#DDDDDD` = **1.16:1** ❌ | `#FFFFFF` on `#C8251C` = **5.62:1** ✅ |
| `立即迁移` 按钮本体 | `#707070` on `#DDDDDD` ≈ **3.65:1** ❌ | `#FFFFFF` on `#C8251C` = **5.62:1** ✅（整按钮矩形采样） |
| `暂不迁移` 纸底按钮文字/本体 | `#E9EDF5` on `#DDDDDD` ≈ **1.16:1** ❌ | 常态 `#17140F` on `#EFE6D4` = **14.82:1** ✅；鼠标悬停（Opacity .94 合成）`#2E2A24` on `#F0E7D5` = **11.61:1** ✅ |
| kicker `LEGACY PROJECTS · 旧翻译工程迁移` | — | `#C8251C` on `#F5EEE0` = **4.87:1** ✅ |
| 说明文字段（含“暂不迁移不会移动/删除任何文件…”） | — | `#6E6758` on `#F5EEE0` = **4.86:1** ✅ |
| 待迁移列表项文字 | — | `#0E0E10` on `#FFFFFF` = **19.28:1** ✅ |

- `cancel.png` / `cancel-contrast.json`（05:22，自有 PID 20360）：鼠标真实点击 **`暂不迁移`（Aid `LegacyMigrationCancelButton`）** 后约 2s 出现主窗 `GTBox — 游戏翻译工作台`；`BEFORE legacyExists=True targetExists=False` → `AFTER legacyExists=True targetExists=False`，旧工程未移动/删除，功能正确。
- `migrate.png` / `migrate-contrast.json`（05:23，自有 PID 3804）：鼠标真实点击 **`立即迁移`（Aid `LegacyMigrationConfirmButton`）**。点击前 `legacyExists=True targetExists=False`；点击后 `legacyExists=False targetExists=True`；目标文件 JSON 实读 `format=gtbox-translation version=1 gameId=r119b-legacy-fixture-0001 targetLang=zh-CN segments=0`，旧 `.project.json` 已删除；说明按钮/事件与迁移链路均工作、未破坏迁移语义。该次 `Get-MainWindow` 在 20s 内未看到主窗（窗口列表仅见瞬时 `GTBox `）；随后用同一份已迁移数据重新启动 Debug exe（自有 PID 18592），7s 时正常出现 `GTBox — 游戏翻译工作台` 且 UIA 正常（`post-migrate-window.png`），确认迁移结果可正常再次启动。**限制**：点击“立即迁移”后主窗立即可见这一瞬态没有在该次运行中截到，只验证了文件迁移成功 + 重启可见主窗，建议 lead 如需要再观察一次该过渡。
- `TranslationProjectChoiceDialog`：与 `LegacyMigrationDialog` 共用 `ProjectDialogUi.ApplyTheme` + `Btn(..., owner:this)` 同一代码路径，静态上同根因已消除（3 个按钮：`使用所选` signal 红白、`手动选择其他文件…`/`取消` 纸底深字）；**本时间盒未到达该弹窗真实 UI**（模板无多份有效 `.gtbproj` 的夹具，未为此改造游戏），但不再有 `style=null` 路径。
- 编译 + 完整隔离自检：沿用 `r119-runmode\tests` 已配置 `tests/fixtures` 复制到 `r119b-window-contrast\tests`，`build-debug\GTBox.exe --selftest` → **EXIT=0，59.2s，结果：通过 1610 / 1610 ✔ 全部通过；`[FAIL]` 0 条**（`evidence\selftest-r119b.log`）。

## 3. 剪贴板翻译浮窗验证（静态绑定 + 设计色对比度）

未按全局热键真实开窗（共享桌面上有并行 H 实例，全局 `Ctrl+Alt+Shift+F9/F8` 会受注册顺序/其它实例影响，且时间盒不足；与审计原状态一致），采用 `scripts/verify_clipboard.py` 对 XAML 做结构断言 + 对设计色按 WCAG 相对亮度计算，输出 `clipboard-contrast-static.json`：

- 8/8 静态绑定检查 PASS：ContentPresenter.Resources 存在隐式 TextBlock 样式；Foreground 绑定到 `AncestorType Button`；禁用不再含 0.4；禁用实色 `#EDE3D0`/`#453E32`/边框 `#6E6758` 1px/`Opacity=1`；Border 有 BorderBrush/Thickness TemplateBinding。
- 对比度计算（全部 ≥4.5）：

| 状态 | 颜色 | 对比度 |
|---|---|---|
| `✕` / `关闭` 纸底按钮 | `#17140F` on `#F5EEE0` | **15.91:1**（修复前受隐式前景约 1.12 量级） |
| `复制译文` 启用（深底白字） | `#FFFFFF` on `#17140F` | **18.37:1** |
| `重新翻译` 启用（红底白字） | `#FFFFFF` on `#C8251C` | **5.62:1** |
| `复制译文` 禁用（修复后实色） | `#453E32` on `#EDE3D0` | **8.30:1**（修复前整件 Opacity .4 后约 1.9–2.2:1） |
| `重新翻译` 禁用（修复后实色） | `#453E32` on `#EDE3D0` | **8.30:1**（同上） |
| `复制译文` 悬停（.94 合成纸底） | `#FEFEFD` on `#24211C` | **15.89:1** |
| `重新翻译` 悬停（.94 合成纸底） | `#FEFEFD` on `#CB3128` | **5.19:1**（仍 ≥4.5） |
| `关闭/✕` 悬停（.94 合成纸底） | `#24211C` on `#F5EEE0` | **13.89:1** |
| kicker / error status | `#C8251C` on `#F5EEE0` | **4.87:1** |
| 辅助标签/状态（muted） | `#6E6758` on `#F5EEE0` | **4.86:1** |
| SourceBox / TargetBox | `#17140F` on `#F5EEE0` / `#F5EEE0` on `#17140F` | **15.91:1 / 15.91:1** |

**未验/限制**：剪贴板浮窗的真实窗口截图/热键开窗未测（上述为静态绑定+设计色计算）；`TranslationProjectChoiceDialog` 未真机到达；“立即迁移”后主窗瞬态见 2.1；未重跑完整 release-ui-smoke。

## 4. 轻证据清单（`tools/compat-ui/evidence/r119b-window-contrast/`）

- 截图：`cancel.png`（旧迁移弹窗修复后，常态按钮）、`migrate.png`（再次打开，暂不迁移处于真实鼠标悬停态）、`post-migrate-window.png`（迁移后重启主窗）
- UIA：`cancel-uia.json`、`migrate-uia.json`
- 像素对比：`cancel-contrast.txt/.json`、`migrate-contrast.txt/.json`
- 剪贴板静态/色值：`clipboard-contrast-static.txt/.json`
- 日志：`build-debug.log`、`selftest-r119b.log`、`probe-cancel-console.txt`、`probe-migrate-console.txt`、`probe-cancel.txt`、`probe-migrate.txt`
- 脚本：`probe-legacy.ps1`、`verify_clipboard.py`、`analyze.py`

完整 audit 中间件在 `H:\File\DeepSeek\gtbox-audit-20261224\r119b-window-contrast\`；所有自有 PID（20360 / 3804 / 18592）均已退出，未触碰其它代理的 H/Sunmeadow 进程，未读写真实 H 数据/真实游戏目录。
