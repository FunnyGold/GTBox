# R119 其它独立窗口/弹窗低对比审计（只读）

- 日期：2026-12-26（Asia/Shanghai）
- 仓库：`H:\File\DeepSeek\GTBox` HEAD `78de9a86`；被审计安装版：`H:\Game\Other\GTBox\GTBox.exe`，ProductVersion `1.87.86+8aac7262c70084a7e9e85d35fb3026373a2b4108`，SHA256 `2AD9633C57B93D632A7888F444A4E387F3D2D94E3F06D5AB7A0A12B591D07A51`
- 审计目录：`H:\File\DeepSeek\gtbox-audit-20261224\r119-window-contrast`
- 证据镜像：`tools/compat-ui/evidence/r119-window-contrast/`
- 范围：不抢写 `RunModeDialog.cs` / Shell 源码；不改产品源码、不 commit/push/bump；只读源码 + 自有隔离数据目录真实启动（`GTBOX_DATA_DIR` 指向审计 work 副本，APPDATA/LOCALAPPDATA/TEMP 全部隔离；未触碰真实 H 数据，未启动任何游戏）。仅清理自己启动的精确 PID。
- 方法：静态读 XAML/代码；真实启动 1.87.86，UIA 取文字/控件或按钮矩形，真实鼠标点击；对窗口截图裁剪后按 UIA 矩形统计主背景色 + 文字主色（`bg`=矩形内出现最多的颜色，`fg`=出现≥3次且与 bg 对比度最高的颜色，WCAG 2.x 相对亮度公式）；OCR 用 RapidOCR。所有比例均为 sRGB 估算（抗锯齿边缘可能让“最亮像素”略偏乐观；未考虑 ClearType 亚像素）。脚本位于审计目录 `scripts/`（`launch.ps1`、`inspect.ps1`、`clickat.ps1`、`wins.ps1`），对比度/OCR脚本调用 runmode 审计已有的 `analyze.py` / `ocr.py`（只读复用）。

## 1. 结论（按严重度）

| 严重度 | 窗口 / 触发路径 | 问题文字 / 控件 | 实测或静态颜色（hex） | 对比度估计 | 最小修复 | 归属建议 |
|---|---|---|---|---|---|---|
| **P0 实测** | **旧翻译工程迁移确认**（`LegacyMigrationDialog`，`ProjectFileDialogs.cs:110-145`）。触发：启动时数据目录存在旧 `.project.json`，主窗前弹“旧翻译工程迁移确认”。隔离 fixture 可稳定复现。 | 底部两按钮：`立即迁移`（Aid `LegacyMigrationConfirmButton`）、`暂不迁移`（Aid `LegacyMigrationCancelButton`）。UIA 实测按钮矩形约 96×21（系统默认按钮高度），不是 CButton 的 36 高。 | 按钮背景 **#DDDDDD**；按钮内的 Text 实测 **#E9EDF5**（= Theme.xaml 隐式 TextBlock 的 TextColor）；整按钮最大对比实体为 **#707070**。截图 `legacy-migration.png`，`legacy-migration-contrast.json`。 | **1.16:1**（#E9EDF5 on #DDDDDD，几乎不可读）；按钮本体 #707070 on #DDDDDD 仅 3.65:1。 | 根因：`ProjectDialogUi.PaperButton()/SignalButton()`（24-25 行）用 `Application.Current.TryFindResource("CButtonPaper"/"CButtonSignal")`，但 App.xaml 只合并了 Theme.xaml + Custom.xaml，**没有 Constructivist.xaml**，返回 null → `Btn()`（35-42 行）把 `Style` 置 null，且没有 RunModeDialog.MakeButton（136-142 行）那样的显式兜底颜色。修：`ProjectDialogUi.Build` 的 Window.Resources 合并 `pack://application:,,,/GTBox;component/Themes/Constructivist.xaml` 并用本地 `TryFindResource`；或 `Btn()` 直接用 `FindResource` + 当 Style 为 null 时显式设 `Background/Foreground/BorderBrush/BorderThickness`，并给 ContentPresenter 加 Resources 的 TextBlock Foreground 绑定（参考 Constructivist.xaml `CButtonBase` 40-44 行 / RunModeDialog `MakeButton` 136-142 行）。 | **可一并修**（与 runmode 同一类根因，但改的是 `ProjectFileDialogs.cs` 不是 RunModeDialog；若 runmode 代理只动 RunModeDialog，则另立小任务/由审阅者带修）。 |
| **P0 静态高置信** | **选择翻译工程**（`TranslationProjectChoiceDialog`，`ProjectFileDialogs.cs:52-107`）。触发：当前游戏目录存在多份有效 `.gtbproj`，从翻译/运行入口弹“选择翻译工程 · 游戏名”。**fixture 未到达**（模板里没有多份有效工程的游戏）。 | 3 按钮：`使用所选`（`TranslationFileUseSelectedButton`，signal）、`手动选择其他文件…`（`TranslationFilePickOtherButton`）、`取消`（`TranslationFileChoiceCancelButton`）。与上表完全共用 `ProjectDialogUi.Btn`。 | 静态：Style=null → 系统默认按钮背景约 #DDDDDD；按钮内文字被全局隐式 TextBlock 样式（Theme.xaml:90-95，`Foreground={StaticResource Text}`=#E9EDF5）覆盖。列表白底行不受影响（默认 ListBoxItem 继承系统黑字；LegacyMigration 实测行文字 #17140F/#100D0A on #FFFFFF，19.37:1）。 | 预计 **1.16:1**（同 LegacyMigration 实测）。 | 同 P0 上一条；一处修 `ProjectFileDialogs.cs` 的 `Build/Btn` 同时覆盖两个 Window。 | **同上，可与上一条一并修**。 |
| **P0 静态，需热键实测确认** | **剪贴板翻译浮窗**（`ClipboardTranslateWindow.xaml/.cs`，独立 Window，**未合并 Constructivist**）。触发：注册的全局热键 `Ctrl+Alt+Shift+F9`，或热键 `Ctrl+Alt+Shift+F8` 框选 OCR 后进入本窗。**未真实开窗**（热键为系统级；同一桌面另有其他代理的 GTBox/热键实例，避免误触或抢触发，仅静态）。 | 纸底按钮 `✕`（第 54 行）与 `关闭`（第 66 行）：`Style=FlatButton`，`Background="#F5EEE0"`，`Foreground="#17140F"`。`FlatButton`（8-26 行）的 `<ContentPresenter>`（19 行）**没有** `TextElement.Foreground="{TemplateBinding Foreground}"`/ContentPresenter.Resources 的 TextBlock 绑定，与 Constructivist `CButtonBase`（40-44 行）不同；应用级隐式 TextBlock 样式会将内部文字覆盖为 #E9EDF5（与 LegacyMigration 按钮同一机制）。 | 静态：若机制一致，#E9EDF5 on #F5EEE0；按钮背景纸底 #F5EEE0。 | **约 1.02:1**（#E9EDF5 on #F5EEE0），P0 级不可读。若隐式样式未穿透，则恢复预期 #17140F on #F5EEE0=15.91:1，所以需开窗确认；但代码路径与已实测的默认按钮白字同源。 | 给 `FlatButton` 的 ContentPresenter 加 `TextElement.Foreground="{TemplateBinding Foreground}"` + ContentPresenter.Resources 的 TextBlock Foreground 绑定；更稳的是直接使用 `CButtonBase`/`CButtonSignal`/`CButtonPaper`（合并 Constructivist.xaml）。同时保留窗口自有的深色/红色主按钮对比。 | **另立任务**（`ClipboardTranslateWindow.xaml` 独立文件；与 runmode 不是同一控件）。 |
| **P1 静态（按设计色确定）** | 同上剪贴板翻译浮窗；翻译/OCR 进行中。`ClipboardTranslateWindow.xaml.cs:37-38、85-86` 将 `CopyButton`/`RetryButton` 置 `IsEnabled=false`。 | `复制译文`、`重新翻译` 禁用态。FlatButton 模板 `IsEnabled=False` 时把整个 Border `Opacity` 设 **0.4**（XAML 23 行）。 | 设计色：白字 #FFFFFF / 背景 #17140F（重试为 #C8251C）；整件 0.4 叠到纸底 #F5EEE0 后：背景约 **#9C978C**，文字约 **#F9F5EC**。 | 估算 **约 2.7–2.8:1**（<3；重试红按钮同法衰减也落至接近值，具体因源色略有差异）。 | 禁用态不要压低整个 Border 的 Opacity；改用明确的禁用配色（例如纸底深棕字，或保持 ≥0.84 并对禁用按钮使用实色）——参考 Constructivist `CButtonBase` 55-58 行与 RunModeDialog 的禁用实色方案。 | 同 P0 剪贴板任务，一并改。 |
| **P2 实测** | 工具箱页（与主窗同 HWND，`ConstructivistShellWindow.xaml`）。触发：左栏“工具箱”；当前显示“外部文件 / 存档修改 / pck 工具 / Unity 汉化包 / 译文清洗 / 原生内存”工具页。截图 `tools.png`，`tools-contrast.json`。 | 禁用按钮 `应用清洗`（`enabled=False`）。 | 文字实测 #FDFCFA；背景实测 #CF453C（主色红 #C8251C 经禁用态淡化的实际采样）。 | **4.48:1**（略低于 AA 4.5；白字仍可读，属边缘）。 | 若要保持 AA：把 CButtonSignal 的禁用态改为实色深红/深字（不降整件透明度），或只降低边框/填充透明度而文字保持纯白。 | 另立 P2（可随下次 Shell 样式清理） |
| **P2 实测** | 游戏库主页（同 HWND）自动采样中的一项：`Twine / SugarCube（HTML）` 引擎/标签文字。截图 `main.png`、`main-contrast.json`。 | 某游戏卡片上的引擎标签（仅自动采样命中，未逐一核对控件样式）。 | 采样 fg #A69A82 on bg #E4D8BF。 | **1.97:1**（但采样可能落在封面边缘/半透明叠层，需目视确认后才能定性；不当作确定缺陷）。 | 若确认是 CPaperDark 上的 CMuted/半透明文字，改用 CInk 或 #6E6758（#6E6758 on #E4D8BF=3.97，仍不足 4.5；建议直接用 #17140F）。 | 观察项/另立 P2 |
| **P2 静态** | 命令面板 `CommandPalette.cs`（独立 `Window`，代码构建，**未合并 Constructivist**，自有墨/纸/红硬编码）。触发：左栏底部“命令面板 Ctrl+K”或 Ctrl+K。**未开窗实测**。 | 搜索占位文字“搜索页面或动作…”（63 行）`Foreground=#8A8170`，13px 普通字重，落在搜索框纸底 #F5EEE0 上。 | #8A8170 on #F5EEE0；对照 #8A8170 on #EFE6D4=3.11。 | **3.33:1**（13px 正文不达 4.5；可读但偏淡）。提示行 #6E6758 on #EFE6D4 = 4.52:1 达标；列表项自定义 #17140F、选中白字 on #C8251C=5.62:1 达标。 | 占位色改为 #6E6758（4.86:1 on #F5EEE0）或更深。 | 另立 P2（低优先，不属 runmode 范围）。 |
| **观察，非缺陷** | 构造主义加载窗 `ConstructivistLoadingWindow.xaml`（独立 Window，**未合并 Constructivist**，使用 2 个默认 WPF Button：20-21 行关闭 ×、41-42 行“取消启动”）。触发：从库启动游戏/加载运行时。未真实捕获到加载瞬间。 | `×`：Background Transparent、Foreground #F5EEE0，位于深色标题条 #17140F；`取消启动`：Background #C8251C、Foreground White。两者虽走默认 WPF 模板，但文字理论上被隐式 TextBlock 覆盖成 #E9EDF5 后仍落在深底/红底。 | #E9EDF5 on #17140F≈16:1；#E9EDF5 on #C8251C=**4.79:1**（刚过 AA；若实际渲染成纯白则 5.62:1）。 | 对比度不构成 P0/P1；但系统默认按钮圆角/悬停 chrome 与整窗直角风格不一致（仅一致性）。 | 可选：改用 CButtonSignal / 自绘 Flat，统一风格；不是本轮对比度必修。 | 另立（样式统一，低优先）。 |
| **通过（静态）** | `ThemedDialog.xaml/.cs`（构造主义系统通知，独立 Window）。触发：大量确认/错误/信息弹窗。 | 正文 `MessageText` #17140F on #EFE6D4；标题 #F5EEE0 on #17140F；`CancelButton` 用 CButtonPaper（已合并 Constructivist，CButtonBase 有 ContentPresenter 资源绑定）；`OkButton` 用 CButtonSignal 白字 on #C8251C。 | 正文 #17140F on #EFE6D4=14.82:1；标题 #F5EEE0 on #17140F=15.91:1；红按钮白字 on #C8251C=5.62:1。 | 预期 ≥14.8:1（正文）、5.62:1（红按钮）；未见 P0/P1 风险。未逐一点击实测。 | 无需修；可在回归时点开一个 ThemedDialog.Info/Error 采样确认。 | 不需 |
| **通过（静态）** | `TranslationTransferDialog.xaml/.cs`（译文交换；独立 Window，合并 Constructivist）。 | 正文/Lead/FormatDesc 均 #17140F on #EFE6D4；PathText #6E6758；选项按钮 `TransferOptionButton` 继承 CButtonPaper，内部 TextBlocks 显式 #17140F / #6E6758（代码 96-99 行）；底部按钮 CButtonSignal/CButtonPaper。 | 正文 15.9:1；Path 4.86:1（on #F5EEE0）/4.52:1（on #EFE6D4）；选项副标题 #6E6758 on #F5EEE0=4.86。 | 预期 ≥4.5；未真实到达（导入格式歧义时才弹）。 | 无需修。 | 不需 |
| **通过（受限，静态）** | `ResidueWindow.xaml.cs`（漏翻检查报告；独立 Window，构造函数 34 行合并 Constructivist；所有按钮用 CButton*）。 | 标题 CInk；计数 CMuted；动态项模板显式 #17140F/#6E6758 on CCard #F5EEE0。 | 15.9:1 / 4.86:1。 | 文字预期达标；**未到达**（需先跑“漏翻检查”生成报告）。唯一未验证：分组列表的默认分组标题（代码 79 行 GroupDescriptions，无自定义 GroupStyle）是否受应用隐式浅色 TextBlock 影响；未实测，列为待验证，不定性。 | 若后续实测分组头偏淡：加 GroupStyle HeaderTemplate 显式 CInk。 | 待验证（低优先） |
| **通过（静态）/未到达** | `NativeHostWindow.xaml`、`RuntimeHostWindow.xaml`（均合并 Constructivist.xaml：各 18 行）；`RegionSelectOverlay.xaml`（深色半透明遮罩 #55000000 + #17140F 标签底 + #F5EEE0 字）；运行时覆盖层窗口 `ConstructivistHostOverlayWindow.cs`、`ConstructivistMiniMapWindow.cs`（深色运行时 HUD，不属库页弹窗；HostOverlay 1265 行有原生 `MessageBox.Show` YesNo 确认，由系统主题绘制，不归 GTBox 样式）。 | — | — | 静态未见纸底白字；未进入游戏/运行时，未实测。`MessageBox.Show` 的系统样式对比度不在本审计范围。 | 不需针对本轮修。 | 不需 |
| **不属用户流程** | `ConstructivistOverlay*PreviewWindow.xaml`（04F/04G/04K 等开发者预览窗口；其中若干不合并主题，但内嵌 `ConstructivistOverlay*View.xaml` 多数自身合并 Constructivist，Preview 背景 #14110D 或 #EFE6D4）。 | — | — | 开发用预览，非库页入口；未逐一实测；不作为本轮 P0/P1。 | 如需全量清理，另立开发工具任务。 | 不属 |

## 2. 实测通过 / 未发现低对比的页面

- **主游戏库**（`GTBox — 游戏翻译工作台`，`main.png` / `main-contrast.json`）：130 条 Text 中 6 条被自动采样标 <4.5；其中 5 条是卡片文字叠在封面图上（背景采样被图片污染，不能当作纯色 UI 对比度缺陷），只有上表 `Twine / SugarCube（HTML）` 一项留作观察。
- **设置 › 翻译引擎**（`settings.png` / `settings-contrast.json`）：51 条 Text，**0 条 <4.5**；两个 CheckBox 文案实测 `#17140F on #F5EEE0`=15.91:1；标签/说明 `#6E6758 on #F5EEE0`=4.86:1。CheckBox 虽然 UIA 是默认 CheckBox 类型，但实际文字为深色（未出现白字）。
- **设置 › 数据与备份**（`settings-data.png` / `settings-data-contrast.json`）：47 条 Text，**0 条 <4.5**；含“回写前自动备份”CheckBox、`数据目录`编辑框、`备份保留份数`等。未发现默认控件白字。
- **工具箱**：62 条 Text，仅禁用按钮“应用清洗”4.48:1（上表 P2），其余达标。

## 3. 未到达/未覆盖声明

- 真实到达并截图：旧翻译工程迁移确认、游戏库、设置›翻译引擎、设置›数据与备份、工具箱。
- 未真实到达（仅静态/未审）：选择翻译工程（无多份有效 .gtbproj 的 fixture 游戏）、剪贴板翻译浮窗（未按全局热键）、译文交换弹窗、ResidueWindow、加载窗、运行时宿主/嵌入窗口、覆盖层 HUD 与预览窗口、系统 `MessageBox`、文件选择系统对话框。
- Shell 内其它“页面/卡片”弹窗（术语表、翻译中心、帮助/关于/许可、导入导出、更新、添加游戏、扫描、运行方式/Resume、对局内面板等）与主窗同属 `ConstructivistShellWindow.xaml`，**不是独立 XAML Window**；本轮未逐个点击。静态 XAML 控件扫描结果：Shell 中没有未指定 Style 的 CheckBox/RadioButton/ComboBox/DataGrid/TabControl；ListBox（132/445/1107/1361/1392 行）均有本地 ItemContainerStyle/ItemTemplate，3 个卡片 Button（582/604/638 行）通过属性元素 `.Style` 指定样式（587/610/645 行），故未发现“默认 WPF 控件白字落纸底”的明显入口；但其中的内嵌动态模板/DataGrid 单元格/分组头未实测，不能等同于全量通过。
- 未覆盖真实用户数据、未运行 H 游戏、未测试魔女的侵袭；未改产品源码，未改 RunModeDialog.cs（其他代理在工作树中修改，本报告未将其计入缺陷，也未对其改动做回归验证）。
- 未按进程名清理任何进程；只按 `work\pid.txt` 记录的本次自有 PID 停止自有实例。

## 4. 证据清单（审计目录及仓库镜像）

| 文件 | 内容 |
|---|---|
| `legacy-migration.png` | 旧翻译工程迁移确认真实窗口截图（820×560，裁剪自屏幕） |
| `legacy-migration.uia.json` / `legacy-migration-contrast.json` / `legacy-migration-ocr.json` | 该窗口 UIA、逐 Text/Button 像素对比、OCR |
| `main.png` / `main.uia.json` / `main-contrast.json` / `tools.png` / `tools.uia.json` / `tools-contrast.json` | 主库、工具箱真实截图与对比测量 |
| `settings.png` / `settings.uia.json` / `settings-contrast.json`、`settings-data.png` / `settings-data.uia.json` / `settings-data-contrast.json` | 设置两节真实截图与对比测量 |
| `probe.txt`、`*‑inspect.txt`、`scripts/` | 启动日志、UIA 枚举原文、可复现脚本 |

本地运行记录（仅供参考）：隔离数据副本 `work\data`（模板 `H:\File\DeepSeek\gtbox-library-test\data-wiring-visual` 的副本；H 真实路径在副本中重映射，未传给进程原模板）；自有 GTBox PID 记录在 `work\pid.txt`，审计结束已仅终止该精确 PID 及其子进程。
