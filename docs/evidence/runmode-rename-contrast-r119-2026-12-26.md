# R119 运行弹窗改名 + 文字可读性真机验证报告

日期：2026-12-26（+08:00）；仓库：`H:\File\DeepSeek\GTBox`；基线 HEAD `78de9a86`（1.87.86，未 bump / 未 commit / 未 push）。本任务只改运行弹窗/卡片入口相关文案与模板；未碰 Runtime、Electron、Dictionary、其它窗口、真实 H 数据或 APPDATA，也未测试魔女游戏。

## 0. 改动文件

| 文件 | 改动 |
|---|---|
| `src/GTBox.App/RunModeDialog.cs` | 用户可见“运行方式”统一为“运行”；RadioButton 改用显式纸底黑边 ControlTemplate/Style；ContentPresenter 内显式 TextBlock 前景绑定；全禁用时确认按钮不再灰字落红底 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml` | 卡片按钮 `Content/Name` 改为 `运行`，ToolTip 改“选择运行：…”；`AutomationId="RunModeButton"` 不变 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs` | 注释与执行失败提示改为“运行失败：” |
| `tools/release-ui-smoke/uia-rules.ps1` | 游戏库卡片动作规则旧名期望 `运行方式…` → `运行`（保留原 UTF-8 BOM，解析 0 错） |
| `tools/release-ui-smoke/README.md` | 页面 0 规则说明同步为 `运行`/`开始翻译` |

未改任何 `AutomationId`（`RunModeButton/RunModeDialog/RunModeEmbedButton/RunModeLaunchAttachButton/RunModeLaunchOnlyButton/RunModeAttachExistingButton/RunModeCancelButton/RunModeConfirmButton` 全部原样）；未改 `RunModeChoices`/枚举/API。

## 1. 隔离与真机方法

- 外部 audit 根：`H:\File\DeepSeek\gtbox-audit-20261224\r119-runmode\`；世界复制自 `r110-ui-readability\chona\work\worldA` 的 `data/home`（robocopy exit 1=已复制）。每次进程用 `GTBOX_DATA_DIR` 指向该副本，`APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE` 指向该 audit 的 `home`。
- **基线**：用户已安装 H `H:\Game\Other\GTBox\GTBox.exe`（FileVersion 1.87.86.0，Product `1.87.86+8aac7262…`，SHA256 `2AD9633C…D07A51`）；04:34 启动，自有 PID 10176。真实 UIA/RawClick 点 `RunModeButton`，等弹窗出现后整屏 `CopyFromScreen`，按 UIA 窗口矩形裁剪为 `baseline-dialog.png` 并保存 `baseline-uia-dialog.json`。
- **修复后**：App Debug 构建到 `r119-runmode\build-debug`，0 错误（日志 `build-debug.log`）；04:51 用同一隔离世界启动该 Debug exe（自有 PID 13284），同样真实点击 `RunModeButton` 采集 `after-dialog.png` / `after-uia-dialog.json`。
- **像素对比度算法**（`scripts/analyze.py`）：对每个 UIA 可见 Text/RadioButton/Button 元素矩形，取矩形内**实际截图**最高频 RGB 为 `bg`，取相对 `bg` WCAG 相对亮度对比度最大且出现次数 ≥3 的像素色为 `fg`（过滤 1–2 像素的抗锯齿边缘色）；对比度按 WCAG 2.x：`(L亮+0.05)/(L暗+0.05)`。100% DPI/1920×1080，UIA 与截图像素一致。另对每个 RadioButton 左侧 32px 指示器区域单独采样圆点/边框色。
- **OCR**：本机 `rapidocr_onnxruntime`（`scripts/ocr.py`）分别识别修复前后弹窗截图，结果 `baseline-ocr.json` / `after-ocr.json`。

## 2. 根因（实测，不是猜测）

1. **默认 RadioButton 模板 + 应用级隐式 TextBlock 样式**：`Themes/Theme.xaml` 的 `TextColor=#E9EDF5` 隐式 `TextBlock` 前景，盖过了 `RadioButton.Foreground=#17140F` 继承/TextElement 设置。基线弹窗三行选项标题文字像素主色实测均为 `#E9EDF5`（近白偏蓝）落在纸底 `#FFF9EC` 上；且默认未选中/禁用圆点模板为浅灰。
2. 第一次仅加显式模板、仍在 ContentPresenter 外层设 `TextElement.Foreground` 时，实测标题仍是 `#E9EDF5`（OCR 仍漏掉选项标题）。改为在 **`ContentPresenter.Resources` 内放更近作用域的隐式 `Style TargetType="TextBlock"`，用 `AncestorType=RadioButton` 绑定 Foreground/FontFamily/FontSize/FontWeight** 后，标题实际像素才落到 `#17140F`（启用）/`#453E32`（禁用），OCR 重新识别出三个选项标题。该做法与 `Themes/Constructivist.xaml` 中 `CButtonBase` 已修好的 `ContentPresenter.Resources` 同一模式。

## 3. 修复前 vs 修复后实测颜色/对比度（全部来自真实截图）

| 元素 | 修复前（fg / bg，对比度） | 修复后（fg / bg，对比度） |
|---|---|---|
| kicker `RUN · 运行`（原 `RUN MODE · 运行方式`） | `#C8251C` / `#F5EEE0` = **4.87:1** | `#C8251C` / `#F5EEE0` = **4.87:1** |
| 标题 `运行 · Sunmeadow Ranch-win32-x64` | `#17140F` / `#F5EEE0` = **15.91:1** | `#17140F` / `#F5EEE0` = **15.91:1** |
| 说明“不修改游戏文件…” | `#3A3428` / `#F5EEE0` = **10.69:1** | `#3A3428` / `#F5EEE0` = **10.69:1** |
| **选项 1 标题** `1. 嵌入模式`（禁用） | `#E9EDF5` / `#FFF9EC` = **1.12:1** ❌ | `#453E32` / `#F0E8D9` = **8.68:1** ✅ |
| **选项 2 标题** `2. 启动游戏后附加运行`（启用，默认选中+初始焦点） | `#E9EDF5` / `#FFF9EC` = **1.12:1** ❌ | `#17140F` / `#FFF3D6` = **16.66:1** ✅ |
| **选项 3 标题** `3. 仅打开游戏（无注入）`（启用未选中） | `#E9EDF5` / `#FFF9EC` = **1.12:1** ❌ | `#17140F` / `#FFF9EC` = **17.50:1** ✅ |
| 选项说明 1（嵌入） | `#453E32` / `#FFF9EC` = **10.07:1** | `#453E32` / `#FFF9EC` = **10.07:1** |
| 选项说明 2 / 3 | `#453E32` / `#FFF9EC` = **10.07:1** | 同左 **10.07:1** |
| 禁用原因（两条） | `#A51F16` / `#FFF9EC` = **7.13:1** | 同左 **7.13:1** |
| `次级入口` | `#C8251C` / `#F5EEE0` = **4.87:1** | 同左 **4.87:1** |
| 附加到已打开的游戏…（按钮及字） | `#17140F` / `#EFE6D4` = **14.82:1** | 同左 **14.82:1** |
| 附加说明 | `#453E32` / `#F5EEE0` = **9.15:1** | 同左 **9.15:1** |
| 取消（按钮及字） | `#17140F` / `#EFE6D4` = **14.82:1** | 同左 **14.82:1** |
| 确认 `以所选方式运行`（信号红白字） | `#FFFFFF` / `#C8251C` = **5.62:1** | 同左 **5.62:1** |
| 新增禁用徽标 `不可用`（仅禁用行） | — | `#7A1A13` / 采样底 `#F0E8D9` = **8.69:1**；禁用行整体亮/暗字可读 |
| **圆点/边框：嵌入（禁用）** | `#C9C8C5` / `#FFF9EC` = **1.59:1** ❌（主色 `#E6E6E6`） | `#5C5446` / `#F0E8D9` = **6.14:1** ✅（环外 `#F8F1E3`） |
| **圆点/边框：启动后附加（选中+焦点）** | `#212121` / `#FFF9EC` = 15.35:1（仅选中项环深） | `#17140F` / `#FFF3D6` = **16.66:1** ✅；选中圆点实测像素 `#C8251C` |
| **圆点/边框：仅打开（启用未选中）** | `#8B8A87` / `#FFF9EC` = **3.29:1** ❌ | `#17140F` / `#FFF9EC` = **17.50:1** ✅ |

汇总：修复前 15 个 UIA Text 中 3 个低于 4.5:1（全部为单选标题，1.12:1），3 个 RadioButton 行采样分别 1.59 / 15.35 / 3.29；**修复后 15/15 Text ≥4.5:1，最低 4.87:1；3/3 RadioButton 行与指示器全部达标（文字最低 8.68:1，圆点/边框最低 6.14:1）**。完整色板/直方图见 `baseline-contrast.json` / `after-contrast.json`。

OCR 对照：基线只勉强识别 “O1.嵌入模式”(0.7809)，未识别选项 2 标题，选项 3 只识别出缺字 “3.仅打开游戏（无注入”(0.8489)；修复后识别出 “○ 1. 嵌入模式”(0.7659)、“不可用”(0.7399)、“2. 启动游戏后附加运行”(0.8007)、“3. 仅打开游戏（无注入）”(0.7622)。标题/说明/取消/确认/附加/footer 前后均能识别（“RUN · 运行” OCR 为近似 “RUN ·运行”，低置信度来自中英混排空格）。

## 4. 新模板的显式状态设计（全实色，不用大透明度）

`RunModeDialog.RadioTemplateXaml`（XamlReader.Parse，每个对话框共享 Style）：

- 结构：`Root` Border（2px 隐框/选中黑框/焦点红框）+ 24px 圆环（22px、2px）+ 10px 红点（`#C8251C`）+ 绑定内容的 ContentPresenter + 禁用徽标 `不可用`。
- 启用未选中：底 `#FFF9EC`、字 `#17140F`、环 `#17140F`。
- 选中：底 `#FFF0C8`、黑边 `#17140F`、红点可见（实测选中未聚焦行 `#17140F/#FFF0C8` = 16.22:1）。
- 鼠标悬停：底 `#FFE7AE`，实测第三行悬停 `#17140F/#FFE7AE` = **15.12:1**（`keys-02-hover-third.png`）；按下 `#F7D78A`。
- 键盘焦点：2px 信号红边 `#C8251C` + 底 `#FFF3D6`，实测聚焦未选中第三行 = **16.66:1**（`keys-03-after-down.png`）；焦点移走后原选中行 `#FFF0C8` 16.22:1。
- 禁用：底 `#F0E8D9`、字 `#453E32`（8.68:1）、环/点 `#5C5446`（对底 6.14:1）、显示 `不可用` 徽标；不降透明。
- 每行高度仍 40、`RunModeEmbedButton` 等 RadioButton 仍 690×40；选项文字起点由 627 调到 646，说明/禁用原因缩进同步到 644 对齐；标题 26px 粗体 `#17140F`、说明 `#3A3428`、禁用原因 `#A51F16` 均有显式前景。
- 全禁用边界（`first is null`）：`RunModeConfirmButton` 原先把前景改 `#6E6758` 叠在信号红+CButtonBase 禁用透明度上，理论对比不足；代码改为纸底 `#EFE6D4` + 深字 `#17140F` + 黑边。此边界未单独真机建图采样，仅代码色值核算（主题 0.84 透明度叠纸底后深字仍约 >10:1）；真实 Electron 弹窗确认按钮为启用红白字 5.62:1，已实测。

## 5. 键盘 / 无障碍 / Esc 实测（Debug 隔离自有 PID 13728，05:01）

`scripts/probe-keys.ps1` 用真实 `SendKeys` 发给前台弹窗并用 UIA 读 `SelectionItemPattern.IsSelected` / `HasKeyboardFocus` / `FocusedElement`：

| 操作 | 实测结果 |
|---|---|
| 打开弹窗初始 | `selected=[RunModeLaunchAttachButton]`、焦点 `RunModeLaunchAttachButton`（默认第一可用=启动后附加）；禁用嵌入被跳过，正确 |
| 鼠标悬停第三行（不点击） | 底 `#FFE7AE`、字 `#17140F` 15.12:1，说明悬停触发器真实生效（`keys-02-hover-third.png`） |
| 方向键 `↓` | 焦点移到 `RunModeLaunchOnlyButton`（`keys-03-after-down.png`，焦点底 `#FFF3D6` 16.66:1）；选中项仍为启动后附加，WPF RadioButton 方向键先移焦点 |
| 空格 | 选中变为 `[RunModeLaunchOnlyButton]`，焦点同在 LaunchOnly（`keys-03b-after-space.png`：LaunchOnly 聚焦选中 16.66:1，LaunchAttach 变未选中 17.50:1） |
| `↑` | 焦点移回 `RunModeLaunchAttachButton`（选中仍保持 LaunchOnly，直到再空格；WPF Toggle 行为，不是回归） |
| `Tab` | 焦点前进到下一个可聚焦控件 `RunModeLaunchOnlyButton`（单次实测；未跑完整 Tab 循环） |
| `Esc` | 弹窗关闭，仅剩主窗 `GTBox — 游戏翻译工作台`（`probe-keys.txt`） |
| 无障碍 | 6 个关键 Aid 全部保留且可见；三个 RadioButton Name 仍为 纯标题（嵌入模式 / 启动游戏后附加运行 / 仅打开游戏（无注入））；可选性/禁用由 UIA `IsEnabled` 正确反映；禁用行新增可见/OCR 的 `不可用` 徽标 |

注：`probe-keys.ps1` 的 `ReadState` 以 UIA `SelectionItemPattern` 为主。两个代理的 H 实例（PID 2348、20540）在共享桌面上一直存在，但所有探针都只用自己启动 PID 的主窗/弹窗与真实输入；未干预其它实例。收到 lead 协同提醒后，探针 `finally` 已改为**只 `taskkill /PID 自有PID /T /F`**，不再按 `GTBox`/`Sunmeadow Ranch` 进程名清理；基线/修复探针清理日志中 Sunmeadow 列表为空，最终按键探针只清理自有 PID 13728（`alive=False`），当前 audit `r119-runmode` 下已无自有 GTBox 进程存活。

## 6. 改名验收（UI/UIA/源码）

- 卡片按钮：修复后主窗 UIA `RunModeButton` → `name='运行'`（42×36，enabled=True）；ToolTip 源文 `选择运行：嵌入模式 / 启动游戏后附加运行 / 仅打开游戏（无注入）/ 附加到已打开的游戏；不修改游戏文件`（保留“不修改游戏文件”）。
- 弹窗窗口 `Title` / UIA 根名：`运行 · Sunmeadow Ranch-win32-x64`；头部 kicker：`RUN · 运行`；弹窗 UIA 根 `AutomationProperties.Name="运行"`。
- 确认按钮保留 `以所选方式运行`（不含“运行方式”，不破坏按名称找确认键的旧脚本）；“选择运行”仅用于卡片 ToolTip/可访问名说明，不残留旧组合词。
- 弹窗 UIA 可见名称列表（`after-dialog-names.txt`）搜索 `运行方式`：**0 命中**；截图 OCR 文本也无“运行方式”（仅标题栏/主标题变为“运行 · …”，kicker “RUN · 运行”）。
- 源码 `git grep -n '运行方式' -- src/GTBox.App` 剩余均为注释或自检日志标题（`SelfTest.RunMode.cs` 的检查项名称、`SelfTest.RuntimePlanner.cs` 的检查项名称、`MainViewModel*.cs` 注释、`RunModeChoices.cs` 注释），不进入任何窗口 UI。
- **范围外待办（已 04:40 消息告知 lead）**：`src/GTBox.App/MainViewModel.Pipeline.cs:156` 的用户可见 ToolTip 仍是 `选中游戏后会显示对应的运行方式（注入 / 嵌入 / 不支持）`。该文件不在我的写作用域，未擅自修改；请 lead/该文件 owner 把“运行方式”改为“运行”。若该 ToolTip 实际可触发，这是唯一剩余的用户可见旧名。

## 7. 构建与测试结果

- **Debug 构建**：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -o r119-runmode\build-debug` → **EXIT=0，0 errors，33 warnings**（均为既有警告）。日志 `build-debug.log`。
- **完整自检**：隔离 `GTBOX_DATA_DIR=r119-runmode\selftest\data` + 隔离 APPDATA/TEMP/USERPROFILE，运行 `build-debug\GTBox.exe --selftest`（约 59s）。
  - 第一次因审计目录不是仓库子目录、缺少 `tests\fixtures`，`TestTrialDemo` 在 `SelfTest.Commands.cs:51` 空引用提前结束（251/253）；将仓库 `tests`（含 fixtures）复制到 audit 根 `r119-runmode\tests` 后重跑。
  - 最终日志 `selftest-20261226-045755.log`（轻副本 `evidence/r119-runmode/selftest-r119.log`）：**结果：通过 1610 / 1610 ✔ 全部通过；`[FAIL]` 0 条**。自检未出现旧文案断言失败，故无需修改 SelfTest 断言；`SelfTest.RunMode.cs` 测试标签里的“运行方式能力解析”属于非 UI 日志文本，保持未动。
- **release-ui-smoke**：仅更新规则源期望与 README 文案；恢复 `uia-rules.ps1` 的 UTF-8 BOM 后 PowerShell 5.1 `Parser::ParseFile` **0 错**；`git diff --check` 通过。时间盒内**未重跑完整 release-ui-smoke**（会另起 6 个页面进程，且当前桌面有其他代理的 H 实例），需 lead 在发布前统一重跑或由 smoke owner 确认。
- 未改真实 H 安装、未读写真实 H 数据/APPDATA、未 bump 版本、未 commit/push。仓库工作区另有其他代理正在进行的 `JsTemplateExtractor.cs`/`electron-template-extractor/Program.cs` 改动，与本任务无关未触碰。

## 8. 轻证据清单（`tools/compat-electron-sunmeadow/evidence/r119-runmode/`，27 files，约 675 KB）

- 截图：`baseline-dialog.png`（旧白色选项字）、`after-dialog.png`（新深色选项字+圆点+不可用徽标）、`keys-01-default.png`、`keys-02-hover-third.png`、`keys-03-after-down.png`、`keys-03b-after-space.png`
- UIA：`baseline-uia-dialog.json`、`after-uia-dialog.json`、`baseline-dialog-names.txt`、`after-dialog-names.txt`
- 像素/OCR：`baseline-contrast.txt/.json`、`after-contrast.txt/.json`、`keys-03-after-down-contrast.json`、`keys-03b-after-space-contrast.json`、`baseline-ocr.json`、`after-ocr.json`
- 日志：`build-debug.log`、`selftest-r119.log`、`probe-baseline-console.txt`、`probe-after-console.txt`、`probe-keys-console.txt`
- 脚本：`analyze.py`、`ocr.py`、`probe.ps1`、`probe-keys.ps1`（可复跑；完整 audit 中间件在 `H:\File\DeepSeek\gtbox-audit-20261224\r119-runmode\`）

未解/限制：① `MainViewModel.Pipeline.cs:156` 旧 ToolTip 在范围外，需 lead 一行修改；② 未重跑完整 release-ui-smoke；③ 全禁用确认按钮为代码色值核算，未单独真机截图；④ 键盘只实测单次 Tab（未测完整循环/Shift+Tab），悬停/焦点/禁用/选中均已像素验证；⑤ 未在多 DPI 下复测。
