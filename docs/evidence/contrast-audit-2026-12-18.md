# GTBox 新前端文字对比度审计（2026-12-18）

审计范围：`src\GTBox.App` 新构成主义前端的共享模板、主窗口六页、标签编辑层、命令面板、对话框与宿主窗口的静态核对。未改业务逻辑、Models、更新、存储、CLI、版本号，未发布、未安装、未提交。

## 1. 结论与根因

- 新前端窗口合并了 `Themes\Constructivist.xaml`，但 `App.xaml` 仍把旧 `Themes\Theme.xaml` 作为应用级资源，其中**隐式 `TextBlock` 样式把前景设为旧浅色 `Text`（#E9EDF5）**。字符串 `Content`（“更多”“RPG 1”“完成”“添加标签”“重新扫描”等）由 `ContentPresenter` 生成文本时，`TextElement.Foreground="{TemplateBinding Foreground}"` 没有把按钮的 `Foreground` 真正传到生成的文字；旧隐式样式胜出，于是纸底 `#EFE6D4` 上出现 `#E9EDF5` 浅字，对比度约 **1.02:1**。深色按钮上的白字反而“碰巧”可读；浅色系统/不同默认前景下会随继承来源变化。
- **主代理的主题修复方向正确**：在 `CButtonBase`、`CGridHeader`、`CCombo`、`CCheck` 的 `ContentPresenter.Resources` 中放入只针对 `TextBlock` 的隐式样式，将 `Foreground` 绑到最近的祖先控件。实测“更多”、标签筛选、标签编辑层、设置页下拉/复选/按钮均恢复为深字压浅底或白字压深底。
- 该隐式样式**只作用于没有显式 `Foreground` 的 `TextBlock`**：于是背景色（`Background`）不被覆盖，绝大多数已有显式墨色/白色文字的按钮保持原色，不会出现白字被强行改暗；同时它也能修正无显式前景的内容模板生成文字。本次实拍未见底色或显式彩色文字被改坏。
- 副作用/边界：卡片“更多”现在用显式 `TextBlock Foreground="#17140F"`，其 `Button.Style` 中悬停 `Foreground=#C8251C` 对显式文本不生效，悬停只变红边框、文字仍深墨色（仍清晰；若要文字变色，可去掉显式 `TextBlock` 改为字符串 `Content`，或把 TextBlock 前景绑到祖先 Button）。其它带显式前景的 `TextBlock` 同理会忽略按钮前景触发器，这是 WPF 局部值优先级，不是本次修复引入的回归。

## 2. 本次新增修复：整体透明度造成的禁用/悬停低对比

`CButtonBase` 原先对整件 `Border` 用 `Opacity` 表达状态，文字与底色一起被冲淡。更新页（第 6 页）实拍显示禁用的“立即更新”“取消下载”“恢复上次版本”以及工具箱页的“重新扫描”明显发灰；按主题色实算：

| CButtonBase 状态 | 修改前 | 修改后 | Signal（白字压红底）合成对比度 | Paper（墨字压纸底） | Ink（纸白字压墨底） |
|---|---:|---:|---:|---:|---:|
| 悬停 | 0.82 | **0.90** | 约 4.34 → **4.91:1** | 11.66:1 | 12.41:1 |
| 按下 | 0.65 | **0.86** | 约 3.23 → **4.67:1** | 10.42:1 | 11.08:1 |
| 禁用 | 0.38 | **0.84** | 约 1.97 → **4.50:1** | 9.69:1 | 10.30:1 |

- 修复只在 `Themes\Constructivist.xaml` 的 `CButtonBase` 三个透明度数值，保留纯 `Opacity` 反馈，不改变背景、边框、Content、命令或业务；禁用态依然比可用态淡，但文字可辨。
- 上述对比度是按 `#C8251C`、`#FFFFFF`、`#EFE6D4`、`#17140F`、`#F5EEE0` 做 alpha 合成后的**颜色级估算**，不是逐像素/字体抗锯齿测量；悬停和按下未实拍，只有静态/数值核对。
- 实拍复核：`page5.png`（修前）→ `page5-after-opacity-fix.png`（修后）；`page3.png`（修前）→ `page3-after-opacity-fix.png`（修后）。修后“立即更新”“恢复上次版本”“重新扫描”文字均可读，且仍保留较淡的可用性差别。

## 3. 实际构建、隔离与实拍

- 标准 `src\GTBox.App\bin\Debug\...\GTBox.exe` 被主代理的 GTBox 进程 `47768` 占用，普通 `dotnet build ... -c Debug` 报 MSB3027/MSB3021。我**没有关闭该进程**，改用同一份当前工作树与同一 Debug 配置，仅重定向输出到隔离目录：
  `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -p:BaseOutputPath=E:\Downloads\DeepSeek\contrast-audit-work\bin\`，构建成功 **0 错误，15 个原有警告**；产物 `contrast-audit-work\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（最终重建时间 2026-12-18 20:22:20）。标准 Debug 输出仍需主代理在自己结束旧实例后重跑一次，以便最终用户运行的标准产物包含透明度修复。
- 隔离数据：从真实只读源 `H:\Game\Other\GTBox\data` 只复制 `library.json`、`settings.json`、`glossary.json`、`covers\`、`projects\` 到 `contrast-audit-work\data`，以 `GTBOX_DATA_DIR` 指向该目录，未写 H 盘。源数据没有 `tags.json`；为了覆盖“卡片标签 chips / 标签筛选 / 标签编辑 / 删除标签”，只在**隔离目录**补了 5 个标签（纯爱、悬疑、科幻、剧情、日常，含浅色与深色底）并给前三条游戏挂上 `TagIds`。这是测试夹具，不是 H 的真实标签数据。
- 实拍：1280×860，每页独立启动当前隔离 Debug 实例，用 `PrintWindow` 采集只属于自启动 PID 的窗口；UI Automation 用于读取控件与触发“更多→打标签…”和展开设置页 ComboBox。未使用主代理窗口、未写真实数据。
- 清理：全部 `contrast-audit-work\bin\...\GTBox.exe` 自启进程已关闭；检查后只剩主代理的 `47768`。隔离工作目录与证据保留供主代理复核。

## 4. 六页与关键弹层实拍结果

截图目录：`docs\evidence\contrast-audit-20261218-2023\`

| 对象 | 证据文件 | 结果 |
|---|---|---|
| 游戏库页（修后） | `page0-after-opacity-fix.png`、`baseline-page0.png` | 45 条真实库；9 张可见卡片“更多”均为深墨字浅底方框，可读；5 个状态筛选及 6 个标签筛选（深底白字/浅底墨字）清晰；卡片标签 chips（纯爱/悬疑、科幻/剧情/日常）深字压红/赭底与白字压绿/蓝/灰底可读；顶部操作“扫描文件夹/＋添加游戏”、卡片“注入运行/开始翻译”可读。 |
| 更多菜单 | `more-menu-popup.png` | 弹层单独截得 188×106：纸底黑字“打标签… / 日语区启动 / 删除”，危险项红字；可读。 |
| 标签编辑弹层 | `tag-editor.png` | 标题、说明、标签行（复选框+颜色块+名称）、每行红框“删除标签”、红色“完成 / 添加标签”、输入框及色块均可见；无白字压纸底。 |
| 翻译中心 | `page1.png` | 顶部三个操作、步骤条、筛选 chips、状态行/进度、输入译文、红底“翻译并导出 JSON”与浅底“仅导出已译 JSON”均清晰。 |
| 术语表 | `page2.png` | 默认“本游戏术语”空表：黑底表头的白字（“原文/译文/范围/分类/启用/备注”）、页签/按钮、禁用“撤销替换”均可读；禁用项在透明度修复后按同一模板应更清晰（本页未另拍修后）。**数据行与选中态未验证，见风险项。** |
| 工具箱 | `page3.png` → `page3-after-opacity-fix.png` | 工具页签、主操作、黑色表头白字、说明均清晰；禁用“重新扫描”修前灰淡，修后明显可读。只实拍了默认“外部文件”页签。 |
| 设置页 | `page4-settings.png`、`settings-combo-popup-baseline.png` | 分区导航、关闭态 ComboBox（“本地测试（回显）”）、CheckBox 标签、输入框、红/浅操作按钮均清晰；展开的下拉层 6 项为浅底深字，可读（选中条为系统默认蓝色，未统一成构成主义主题，但无对比问题）。只验证了“翻译引擎”分区。 |
| 更新与关于 | `page5.png` → `page5-after-opacity-fix.png` | 修前禁用“立即更新/取消下载/恢复上次版本”淡到难辨；修后白字红淡底与深字浅底均可读；可用“检查更新”“GitHub 仓库↗ / 问题反馈↗”等正常。 |

说明：`PrintWindow` 的图像仅窗口客户区；弹层是独立 HWND，因此菜单/下拉是单独 PNG，而非主窗合成图。没有对此三类控件做 OCR，目视读图结合控件树和 XAML；颜色对比为确定性计算。

## 5. 静态审计清单与结果

方法：递归盘点 `src\GTBox.App` 下排除 `obj/bin` 的全部 `.xaml` 与 `.cs`；提取 218 行控件标签、996 行颜色/透明度、135 行代码侧 UI/颜色，逐项看共享模板、窗口资源合并、字符串 Content、硬编码前景/背景、Opacity、模板触发器、代码动态前景。未把旧测试自测代码纳入运行时 UI 结论。

| 文件/族 | 核对重点 | 结果 |
|---|---|---|
| `Themes\Constructivist.xaml` | 四个修复点、CButton 变体、触发器、未覆盖的控件类型 | 主修复有效；`CButtonBase` 悬停/按下/禁用透明度另修见第 2 节；无额外背景触发器。 |
| `Views\ConstructivistShellWindow.xaml/.cs` | 大量字符串/显式 `TextBlock` 按钮、上下文菜单、标签筛选/编辑、页签动态着色、DataGrid | 字符串按钮由共享模板恢复；`CLibraryContextMenu/CLibraryMenuItem` 显式前景与模板绑定正常（实拍菜单可读）；`UpdateChipGroup/UpdateToolboxTab/ApplyGlossaryTabVisuals` 同时改动态背景与对应 TextBlock 前景，深浅组合一致；标签编辑行单独生成文本，显式前景。**DataGrid 选中/悬停与旧隐式 Cell/Row 样式冲突，见第 6 节未修项。** |
| `CommandPalette.cs` | 代码创建 TextBox/ListBox/ListBoxItem 模板 | 显式设置纸底 `#F5EEE0`、墨字 `#17140F`；项模板 hover 为 `#E4D8BF` 底+墨字，selected 为 `#C8251C` 底+白字；提示 `#6E6758` 压纸底约 4.52:1（刚好达 AA 正文线，字号仅 11）。静态通过，未启动实拍。 |
| `ThemedDialog.xaml` | 字符串“取消/确定”按钮、标题栏 | 两按钮分别继承 `CButtonPaper`/`CButtonSignal`，已由同一共享模板修复；标题栏浅字压墨底正常。未弹窗实拍。 |
| `NativeHostWindow.xaml`、`RuntimeHostView.xaml`、`RuntimeHostWindow.xaml` | 资源合并、字符串 Content 按钮、显式文字、CheckBox | 均合并 `Constructivist.xaml`；按钮多为字符串 Content 的 CButtonPaper/Ink/Signal，随共享模板获益；显式 TextBlock 前景与各自背景（纸/卡/墨）匹配。未启动宿主/游戏，未实拍。 |
| `ResidueWindow.xaml.cs` | 代码构造按钮、复制清单 | 运行时合并 Constructivist；按钮用 CButtonInk / CButtonPaper(+显式墨色) / CButtonSignal，共享模板覆盖字符串 Content。未实拍。 |
| `Controls\EmptyState.xaml`、`HostTitleBar.xaml`、`PageHeader.xaml`、`PipelineBar.xaml`、`SplitButton.xaml` | 图标装饰透明度、宿主标题按钮、流水线步骤按钮 | 图标 `Opacity=0.7` 为装饰；其余是旧主题专用透明/自定义模板，本次没有证据表明新主窗实际使用；未启动宿主，未实拍，不作通过结论。 |
| `Views\ConstructivistOverlay*` 预览/视图 | 硬编码颜色、CheckBox/按钮、标签文本 | 静态盘点；多处显式 `#17140F` 浅底、白字深底，`#C8251C`/`#F5EEE0` 深底、`#D8A03A` 点缀。未逐个启动；封面占位文字 `#A69A82` 压 `#E4D8BF` 约 1.97:1，是装饰性占位（非关键操作文字），未修，建议后续换更深铜灰。 |
| `Themes\Theme.xaml`、`Custom.xaml` | 旧应用级隐式 TextBlock、ComboBoxItem、DataGridCell/DataGridRow、ToolTip、Menu/ContextMenu | **仍是当前新前端的实际后备资源**（不是纯旧路径）：旧 TextBlock 隐式样式正是根因；旧 ComboBoxItem/Cell/Row 隐式样式对未显式设样式的新控件仍有影响，见第 6 节。未直接改旧主题以免影响旧窗口。 |
| 代码动态配色 | `UsesDarkText`、状态画刷、ActionForeground、卡片标签、Chip group、宿主覆盖层 | 卡片标签按色亮度选深/浅字，`#C8251C/#35583F/#2563EB/#6B7280` 等白字与 `#D8A03A` 深字组合正常；状态色配合纸底（`#35583F`/`#C8251C`）可达标；覆盖层代码存在动态 active Signal 配白字、非 active Card 配墨字，未见纸底硬编码白字。未对覆盖层全交互实拍。 |

## 6. 仍需主代理处理 / 未验证项

1. **高优先：新前端 DataGrid 的选中/悬停可能把墨字压到旧主题深色底。** 新壳的 `FilteredGlossary`、`ExternalRows`、`FilteredSaveFields` DataGrid 只显式换列头（`ColumnHeaderStyle=CGridHeader`）、行背景和 `Foreground="#17140F"`，没有覆盖 `CellStyle`/`RowStyle`。`Themes\Theme.xaml` 的应用级隐式 `DataGridCell` 在 `IsSelected=True` 时把背景设为 `#1E2740`，墨字 `#17140F` 压该底按颜色估算仅约 **1.24:1**；隐式 `DataGridRow` 的 `IsMouseOver` 背景 `#171E2A` 也有同类风险（是否覆盖新 DataGrid 的行背景还取决于隐式优先级，需实际看）。本次术语表默认空表，未触发选中行，**未实拍确认，也未改动**；建议主代理在“通用术语”或有数据/外部文件行上点选/悬停复现，给新壳 DataGrid 定义自己的 `CellStyle`（选中底色换纸红或浅赭并配高对比前景）与 `RowStyle`，并实拍验收。
2. **CCombo 下拉项没有自己的 ItemContainerStyle/ItemTemplate 兜底。** 当前 5 处 CCombo（作弊热键/速度、翻译服务、悬浮面板热键/按钮大小）都显式写了 `ItemTemplate` 的墨色 TextBlock，所以实测下拉浅底深字可读；但模板弹出层是浅色 CCard，而项容器仍用 WPF 默认主题（选中条为系统蓝，见截图），未来若新增纯字符串项的 CCombo，可能落入旧隐式 TextBlock `#E9EDF5` 压 `#F5EEE0`（约 1.02:1）。建议统一补 CCombo 的 ComboBoxItem 样式与弹层主题，属于防回归，不是当前实拍缺陷。
3. **实拍覆盖限制**：六页均在 1280×860、默认状态；未覆盖悬停/按下/禁用各变体的逐控件实拍，悬停与按下只有颜色公式；未截图 `ThemedDialog`、`CommandPalette`、`ResidueWindow`、NativeHost/RuntimeHost 宿主及其嵌入游戏、覆盖层预览窗、设置分区 1–4、工具箱页签 1–5、术语表“通用术语”/工具页有数据行、术语表编辑态及多选、更新失败/下载中状态、标签实际删除（避免无关修改）、长文本换行/100–200% DPI/高对比系统主题。上述只能标为静态核对或未验证，不能写“全部视觉验收通过”。
4. 主代理原先对 `CButtonBase/CGridHeader/CCombo/CCheck` 的修改未发现破坏背景或显式彩色文字的证据；但应用级 `Theme.xaml` 仍是根因的底座，若只在窗口合并新字典，旧隐式样式仍会污染未定样式的新控件（如上述 DataGrid/CComboBoxItem）。长期建议把新前端需要的隐式默认值（TextBlock/TextBox/ComboBoxItem/DataGridCell/Row）在 `Constructivist.xaml` 或新壳资源中显式隔离，或让新窗口不继承旧应用级隐式样式，而不是改所有旧窗口。
5. 标准 Debug 输出路径被主代理旧进程锁定，本次只在隔离 `BaseOutputPath` 完成 Debug 构建和复验；最终合并后请主代理再以常规输出重建并确认标准 `bin\Debug` 可执行文件已包含最终改动。

## 7. 工作树改动归属

- 主代理原有未提交：`Themes\Constructivist.xaml`（四个 ContentPresenter 隐式 TextBlock 绑定）、`Views\ConstructivistShellWindow.xaml`（“更多”改显式 TextBlock）。
- 本次审计新增：仅 `Themes\Constructivist.xaml` 中 `CButtonBase` 的 `IsMouseOver/IsPressed/IsEnabled` 透明度 0.90/0.86/0.84 及中文注释（其余四个修复点未改）；新增本报告与 `docs\evidence\contrast-audit-20261218-2023\` 实拍文件。未改其它 UI/业务文件。
