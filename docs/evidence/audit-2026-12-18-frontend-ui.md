# GTBox 1.85.33 新前端六页 / 弹层 / 命令面板 真实 UI 审计（2026-12-18 晚）

- 审计角色：只读前端 UI 审计子智能体 `audit-frontend-pages`；未改任何生产源码，未 build，未提交/推送/发布，未触碰 H 安装目录。
- 被测程序：`dist\GTBox-1.85.33-win-x64\GTBox.exe`（FileVersion 1.85.33.0，界面左下角 v1.85.33）。**未使用** `src\GTBox.App\bin\Debug\...\GTBox.exe`，因为实测该 Debug 产物仍是 **1.85.32**（见 L4），不能代表 1.85.33 的对比度/DataGrid 修复。
- 隔离数据：`E:\Downloads\DeepSeek\gtbox-audit-20261218\frontend-ui\data`，仅从 `H:\Game\Other\GTBox\data` 只读复制 `library.json/settings.json/glossary.json/translation-cache.json/cheats/covers/projects`。测试期间只修改该副本：新建标签 `TestTag`（写入副本 `tags.json`，挂到首卡 Ashfall）、把通用术语“勇者→勇士”的启用由 true 改为 false（副本 `glossary.json`）。H 数据未被写入。
- 环境：`GTBOX_DATA_DIR=<隔离 data>`、`GTBOX_NEWFRONT_PAGE=0..5` 各独立启动；PID 记录在隔离目录 `pid.txt`，仅操作自启 PID（20240 / 53504 / 44660 / 54220 / 24408 / 54168），全部已关闭；收尾 `Get-Process GTBox` 为空。
- 方法：Windows PowerShell 5.1 + UIAutomation（Invoke/SelectionItem/ValuePattern、真实鼠标点击/键盘 SendKeys）、`PrintWindow` 主窗截图、`CopyFromScreen` 抓取独立弹层/子窗（Windows 弹层不在主窗 PrintWindow 中）。脚本 `frontend-ui\ui.ps1`，UIA 快照 `frontend-ui\dump-*.txt`。
- 证据目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\frontend-ui\`（截图 + dump，共 78 个文件）。

## 一、问题清单

### High

#### H1 漏翻检查窗口的清单文字几乎不可见（旧隐式 TextBlock 前景漏修）

- **文件/控件**：`src\GTBox.App\ResidueWindow.xaml.cs` → `BuildTemplate()`（第 121–138 行）构造的 `TextBlock`（正文与 `Note`）；由翻译中心页“漏翻检查”打开的子窗 `漏翻检查 · <游戏名>`（`860×640`，内含 `ListBox`）。
- **复现**：翻译中心（页 1，项目 Ashfall RPG v0.6.4，已载入 16838 条）→ 点击右上“漏翻检查” → 约 2–3 秒后弹出“漏翻检查报告”窗口 → 观察清单区。
- **预期**：清单正文（待补翻英文原文）与说明（“引擎能提取、项目里没有”）为深色文字压在纸底/卡底；与 1.85.33 修复后的六页风格一致。
- **实际**：清单每一行几乎全白/极浅灰（与 `#EFE6D4/CCard` 背景对比约 1.02:1），肉眼只能隐约看到文字轮廓，无法阅读；标题、统计行、底部“把「未提取」加入项目 / 复制清单 / 关闭”三个按钮正常。UIA 能读到 `ListItem` 文本（如 `Length decides how deep you reach her…`），说明数据已加载，是前景色未设置导致。
- **根因（静态核对）**：`ResidueWindow` 合并了 `Constructivist.xaml`，窗口自身前景为墨色，但 `BuildTemplate()` 用 `FrameworkElementFactory` 新建的 `TextBlock` **没有显式设置 `Foreground`**，也未在窗口资源里覆盖应用级 `Themes\Theme.xaml` 的隐式 `TextBlock` 浅色前景（`#E9EDF5`）。1.85.33 的根修只覆盖 4 个 ContentPresenter 模板（CButtonBase/CGridHeader/CCombo/CCheck），没有覆盖此代码建模板；`contrast-audit-2026-12-18.md` 也把 `ResidueWindow` 列为“未启动实拍”。
- **证据截图**：`frontend-ui\page1-misscheck-window.png`（清单整体发白，仅按钮与标题可读）；`frontend-ui\dump-page1-misscheck2.txt`（ListItem/Text 的可见文本）。
- **建议**：`BuildTemplate()` 里为正文 `text.SetValue(TextBlock.ForegroundProperty, …CInk…)`、`meta` 同理设 `CMuted`（不要用 0.65 透明度叠浅色）；或在 `ResidueWindow` 资源中加本地隐式 `TextBlock` 样式绑定到 `{DynamicResource CInk}`。并补一条真实开窗的对比度/像素验收（该窗是用户处理“漏翻”的主工作区，非装饰）。

### Medium

#### M1 漏翻检查清单不换行、出现横向滚动条，长文本在窗口内被裁切

- **文件/控件**：`ResidueWindow.xaml.cs` 的 `ListBox`（`list`）+ `BuildTemplate()`：`TextWrapping=Wrap` 但 ListBox 默认 `ScrollViewer.HorizontalScrollBarVisibility=Auto`，无限宽度测量使换行失效。
- **复现**：同 H1 打开“漏翻检查”；看清单底部有整条横向滚动条；条目字形保持单行，右侧超出 860 宽窗口被截断；UIA 中 `ListItem` 宽 `918`，大于窗口内容宽（~824）。
- **预期**：长原文在窗口宽度内换行，不出横向滚动条（或明确横向滚动但可读）。
- **实际**：`ListItem` 实测 `rect=557,342,918x39`，`Text` 出现 `x=56…` 等异常越界坐标；底部横向滚动条贯穿窗口。
- **证据**：`page1-misscheck-window.png`、`dump-page1-misscheck2.txt`。
- **建议**：给 ListBox 外层/项目容器设 `ScrollViewer.HorizontalScrollBarVisibility="Disabled"`（或 `HorizontalContentAlignment=Stretch`），让 160 字截断的文本正常换行。

#### M2 游戏库与翻译中心“搜索/筛选无结果”时整块空白，无空态提示与清除入口

- **文件/控件**：`Views\ConstructivistShellWindow.xaml` 游戏库卡片 `List`（约 `LibraryPage`）与翻译中心列表；对应搜索框/筛选 chips（“待翻译 0”“翻译中”等）。
- **复现 A（游戏库）**：页 0 → 右上搜索框输入 `zzzznotexist` → 截图；或点“翻译中”筛选（当前 0）。
- **复现 B（翻译中心）**：页 1 → 搜索框 `TranslateSearchBox` 输入 `zzzz`；或点“待翻译 0”筛选。
- **预期**：显示“没有匹配的游戏/暂无待翻译条目”、说明当前筛选条件，并提供“清除搜索/查看全部”按钮（术语表页有同类空态，可复用）。
- **实际**：筛选条下方整片空白，只剩表头/统计数字（游戏库仍显示“45 个游戏”）；无任何文案、无清除按钮、无 `AutomationId` 可读提示；UIA dump 中无“无/没有/暂无”类文本。用户会误以为加载失败或列表卡死。
- **证据**：`frontend-ui\page0-search-empty.png`、`page0-filter-empty.png`、`page1-search-empty.png`、`page1-filter-empty.png`；`dump-page0-search-empty.txt`、`dump-page1-search-empty.txt`。
- **建议**：为两个列表分别加空态 View（区分“本游戏一条都没有”和“当前搜索/筛选无匹配”），带重置筛选按钮；筛选计数 0 的 chip 仍可点击没问题，但结果区必须有反馈。

### Low / UX / 可访问性

#### L1 术语表批量操作按钮在无选中/空表时仍可点，且“没有选中任何术语”提示与行状态变化不一致（待复核）

- **文件/控件**：`ConstructivistShellWindow.xaml` 第 1140–1155 行附近工具栏“删除选中 / 启用 / 停用 / 锁定 / 解锁 / 保存 / 替换旧译法”；`ConstructivistShellWindow.xaml.cs:1213-1220`、`MainViewModel.SetGlossaryEnabled`。
- **复现**：页 2 默认“本游戏术语（0）”（空表）→ 点“启用”，按钮 `en=True`，页面无内联禁用原因；切“通用术语（1）”，选中“勇者/勇士/全局”行后，用 UIA 选中行动作再点“停用”。
- **实际**：① 空表/未选中时“启用、停用、锁定、解锁、删除选中、保存、替换旧译法”仍全部可用（仅“撤销替换”正确禁用），与说明“批量操作仅作用于表格选中行”不符；没有选中时按钮不禁用、无 hover/内联提示，只有点击后弹模态。② 操作“停用”后弹出模态“没有选中任何术语。”，但同一时刻 dump 里该行“启用”列已从 `val=[True]` 变为 `val=[False]`（截图单元格复选框也未再显示打勾）——提示与状态自相矛盾。此现象可能受 UIA 选择/点击时序或前一次“启用”提示延迟影响，**列为待主代理复核**，不据此断言根因。
- **证据**：`page2-initial.png`、`page2-general.png`、`page2-row-selected2.png`、`page2-after-disable2.png`；`dump-page2-after-disable2.txt`（`MessageText=没有选中任何术语。`、`列显示索引: 4 … val=[False]`）。
- **建议**：给按钮加 `CanExecute`（`SelectedItems.Count>0`）并向用户显示禁用原因（tooltip/说明）；`SetGlossaryEnabled` 在 `list.Count==0` 时直接 return，不弹模态，避免与异步选择状态打架；同时核对 `DataGrid.CommitEdit`/`ApplyGlossaryFilter` 是否清空 `SelectedItems`。

#### L2 搜索输入框均无占位符/可访问名称

- **文件/控件**：游戏库顶部 `Edit`（`rect 1162,210,190x35`，`Name=[] aid=[]`）；术语表顶部 `Edit`（同位置，无 Name/aid）；翻译中心 `TranslateSearchBox`（有 aid 但 `Name=[]`，无可见 placeholder）。
- **复现**：分别打开页 0/1/2 看右上输入框；UIA dump 中 `Edit` 的 `name=[]`。对比：标签编辑层 `NewTagNameBox` 有 `Name=[新标签名称]` 且带 ToolTip，是正面例子。
- **实际**：三页搜索框是一个空白黑框，用户只能从位置猜用途；读屏没有名称。游戏库/术语表也没有像其他按钮那样给出“搜索…”提示。
- **证据**：`page0-initial.png`、`page1-initial.png`、`page2-initial.png`；`dump-page3*.txt` 无关；`dump-page0-initial.txt`。
- **建议**：设 `AutomationProperties.Name="搜索游戏"` 等，并在框内加浅色 placeholder（如“搜索标题 / 引擎 / 路径…”），或左侧加放大镜+标签；透明度/对比按正文 AA 处理。

#### L3 命令面板的可访问名称与首项提示遮挡

- **文件/控件**：`CommandPalette.cs` 动态创建的 `ListBox/ListBoxItem`、顶部 `Edit`、提示 `ToolTip`。
- **复现**：任意页按 `Ctrl+K` → 截图；UIA dump。
- **实际**：命令列表项 `Name=[GTBox.App.MainViewModel+PaletteItem]`（读屏只能念出内部类名，不能读出“跳到 翻译中心”等命令名）；`Edit` `Name=[]`（只有 ToolTip 文案“输入页面名或动作”）。打开瞬间 ToolTip 浮层（`rst 659,413,126x33`）压在第一条命令上方，遮住首项上半部分；列表项高约 17–18px，偏密。文字本身红底白字/纸底墨字可读。
- **证据**：`palette-open.png`、`dump-palette-open.txt`。
- **建议**：`ListBoxItem` 设 `AutomationProperties.Name`（绑定命令标题）；Edit 设 Name；首次打开不要自动弹 ToolTip（或 `IsOpen=False`/延迟），首项与列表顶部留出 4–6px 间距。

#### L4 仓库标准 Debug 产物仍是 1.85.32，与工作树 1.85.33 不一致（测试/运维风险）

- **文件**：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`。
- **复现**：`(Get-Item …).VersionInfo.FileVersion` → `1.85.32.0`（20:25:14）；`dist\GTBox-1.85.33-win-x64\GTBox.exe` → `1.85.33.0`（20:28:58）。用该 Debug exe 以隔离 data 启动，界面左下角显示 v1.85.32，并弹出“发现新版本 1.85.33（约 190.6 MB）…”更新确认框：其 `MessageText` 为原始 Markdown（含 `#`/`##`/`-`），UIA 文本高约 1276px、窗口 520×1100、`OkButton/CancelButton` 位于 y≈1360 超出窗口；未对该旧产物截图/逐像素验证，**仅记录为观察**，不列为 1.85.33 缺陷。
- **建议**：统一最后构建/清理旧 Debug 输出，避免后续审计误用；如需确认更新提示对长 Markdown 的展示，再单独在 1.85.33 上构造隔离 feed 复验。

#### L5（观察，不计缺陷）游戏库搜索 `RPG` 的结果包含显示标题不含 RPG 的卡片

- **复现**：页 0 搜索 `RPG` → 16,838 统计不变，列表出现“無知っ娘マオ… / A Nursery T… / LonaRPG”等，其中部分卡片引擎标签为“RPG Maker MV”。若搜索范围包含引擎/路径/别名则属预期；本次未读搜索实现确认，**列为待核对**而非 bug。

## 二、已核实通过项（1.85.33，1280×860，默认状态）

- **六页启动**：`GTBOX_NEWFRONT_PAGE=0..5` 各自独立启动成功，无崩溃/黑屏；左下角统一 v1.85.33；六个左导航项与页面标题、双语 eyebrow 均渲染正确，构成主义配色与字体清晰。
- **游戏库（页 0）**：45 条真实库、9 张可见卡、45 个 `CardMoreButton` 均 38×38；卡片“更多”“开始翻译”“注入运行”、标签筛选/统计可读（对比度修复生效，旧问题“更多/未选中 chip 发白”未复现）；搜索 `RPG` 即时过滤；`zzzznotexist`/“翻译中 0”无结果（见 M2）；点“更多”→ 弹出三项菜单 `打标签…/日语区启动/删除`，纸底墨字/红字，无缺字（`page0-more-popup.png`，独立弹层用 CopyFromScreen 抓取，与 UIA 的 `CardMenuEditTags/CardMenuJapanese/CardMenuRemove` 对应）；“打标签…”打开标签编辑层：遮罩、标题《Ashfall RPG v0.6.4》、空库提示、输入框、6 色块、完成/添加标签均可读；空名点“添加标签”→ 内联红字“标签名称不能为空。”；输入 `TestTag` 添加成功 → 弹层内出现勾选行+“删除标签”，背景卡片即时出现红色 chip 与标签筛选 “TestTag 1”；Esc 后遮罩消失（`TagEditorOverlay` 节点为 0）；删除确认框文案完整（“从游戏库移除《Ashfall RPG v0.6.4》？只移除库内记录，不删除游戏本体/文件夹；翻译记录会保留。”），点“取消”后对话框消失、45 条卡片仍在（`page0-delete-dialog.png` 由 CopyFromScreen 抓取；`dump-page0-after-cancel.txt`）。
- **翻译中心（页 1）**：项目 Ashfall RPG v0.6.4（已译 16838/16838 100%）加载；四步流程条、统计、5 个操作按钮、筛选 chips、列表 9 行原文/译文编辑框、右侧进度卡与“翻译并导出 JSON/仅导出已译 JSON”均显示可读；`TranslateSearchBox` 输入 `zzzz` 与“待翻译 0”筛选即时清空列表（空态缺失见 M2）；点“漏翻检查”→ 窗口“漏翻检查报告 · Ashfall RPG v0.6.4”出现，统计行、按钮和关闭均正常（清单对比度/换行见 H1/M1）。
- **术语表（页 2）**：“本游戏术语（0）”显示专门空态“本游戏还没有专属术语”+说明；切“通用术语（1）”显示 1 行数据“勇者→勇士→全局”，勾选框可见；“撤销替换”正确禁用；“停用”可把行启用值从 True 改为 False（但见 L1 的提示一致性问题）；只读的列表选中态在截图中可读（无明显白字压浅底）。
- **工具箱（页 3）**：六个页签 `外部文件/存档修改/pck 工具/Unity 汉化包/译文清洗/原生内存` 文字清晰；UIA 依次点击六个页签均切换面板并截图（`page3-save/pck/unity/clean/native.png`、对应 dump），未崩溃；默认启动恢复上次页签为“译文清洗”（本副本 settings 记忆）；“译文清洗”空态文案“0 条可清洗/还没扫描。先点「扫描译文」，看清要改什么再应用。”清楚，禁用“应用清洗”与可用“重新扫描/恢复备份”区分明显；`pck 工具`/`Unity 汉化包`/`原生内存` 面板已加载（未逐控件点功能）。
- **设置（页 4）**：默认“翻译引擎”分区；五个分区按钮 `翻译引擎/运行参数/数据与备份/外观与字体/本地服务` 均可点并切换，分别截图；翻译引擎下拉用真实鼠标展开后显示 7 项（OpenAI 兼容接口（推荐）/MyMemory（免费）/DeepL API/LibreTranslate/Google 翻译（免费接口）/本地测试（回显）等），浅底深字可读（选中条为系统浅蓝，属已知主题不一致，无对比问题）；“关闭模型的思考过程（并非所有模型都支持）”复选框、输入单价/token 上限、额外参数 JSON、测试连接/获取模型/局域网预设/恢复默认参数均可见；`外观与字体`、`本地服务` 等分区渲染正常（仅截图未逐项交互）。
- **更新与关于（页 5）**：`v1.85.33`；状态“暂无可用更新/已是最新（1.85.33）/阶段：已是最新”；“立即更新/取消下载”正确禁用，“恢复上次版本”禁用并给出原因“暂无可恢复的旧版本：每次开始更新前会自动备份当前程序，校验通过后这里才可恢复。”；“启动时自动检查更新”复选框、检查更新按钮、更新源 URL、GitHub 仓库/问题反馈/关于数据等区块可见；上次检查时间显示正常。
- **命令面板**：`Ctrl+K` 打开独立子窗“命令面板”（640×450），显示 18 条命令（跳到 翻译中心/术语表/工具箱/设置/更新与关于、添加游戏、扫描文件夹、提取文本、开始翻译、回写游戏文件、还原最近备份、漏翻检查、在 GTBox 里运行、打开日志目录），首项红底白字选中；视觉可读（问题见 L3）。**Enter 执行、搜索过滤、Esc 关闭未取得有效结论**：测试键盘的 `SetForegroundWindow(main)` 会把焦点从 owned 子窗抢走，导致 Enter/Esc 可能发到主窗；现象（按 Enter 后页面未切换、再按 Ctrl+K 出现第二层）不能归因为产品 bug，归入未验证。

## 三、未检查 / 未验证项

- 悬停/按下/焦点态逐控件实拍；125%/150% DPI、多显示器、窗口最小化/缩放（未调用 Resize）；长标题/长标签溢出仅看到单行省略，未逐项验证 ToolTip。
- 游戏库：“扫描文件夹”全流程（未在本轮触发扫描）；标签删除确认与真正删除；日语区启动开关；大库滚动性能。
- 翻译中心：行内编辑保存、队列/翻译进行中/失败/取消/重试等运行态；仅本地模型提示的准确性；“仅导出已译 JSON”和“试翻一段”未点。
- 术语表：新增术语对话框、扫描名词、翻译术语、导入/导出、冲突检查、替换旧译法/撤销替换实际执行；行内编辑译文与保存；多选（Ctrl/Shift）；删除选中；搜索框无数据搜索。
- 工具箱：`外部文件` 选文件后表格/扫描、`存档修改` 的各输入与按钮、`pck 工具`、`Unity 汉化包`、`原生内存` 各控件的实际功能与禁用原因；只验证了页签切换与默认空态/静态外观。
- 设置：翻译引擎的“测试连接/获取模型/局域网预设/恢复默认参数”实际点击结果；`数据与备份` 的打开目录/备份/恢复按钮；`外观与字体`/`本地服务` 的输入与保存；ComboBox 键盘选择与选项切换后的状态同步。
- 更新与关于：检查更新、立即更新/下载/取消、恢复上次版本、链接实际打开（未点击外链）；更新失败/下载中状态；“立即更新”禁用原因只在状态行看到“暂无可用更新”，未验证可更新时按钮是否启用。
- 命令面板：Enter 执行、输入过滤、无结果空态、Esc 关闭、上下键选择；受本轮键盘焦点方式限制未取得有效证据。
- 宿主窗口（NativeHostWindow/RuntimeHostView/RuntimeHostWindow）、各宿主内嵌游戏 UI、ResidueWindow 的“复制清单/加入项目/关闭”按钮功能、ThemedDialog 的其它实例（仅见删除确认框与“没有选中任何术语。”提示框）；覆盖层预览窗。
- 未做像素级颜色采样：H1 的 1.02:1 由主题色（旧隐式 `#E9EDF5` 对纸底 `#EFE6D4`）与截图目视共同判断；与 `contrast-audit-2026-12-18.md` 同口径。

## 四、证据索引（均在 `E:\Downloads\DeepSeek\gtbox-audit-20261218\frontend-ui\`）

| 对象 | 截图 / dump |
|---|---|
| 页 0 初态/搜索/空态/筛选空态 | `page0-initial.png`、`page0-search-rpg.png`、`page0-search-empty.png`、`page0-filter-empty.png` |
| 页 0 更多菜单/标签编辑层 | `page0-more-popup.png`、`page0-tag-editor.png`、`page0-tag-empty-name.png`、`page0-tag-added.png`、`dump-page0-tag-*.txt`、`dump-page0-after-esc.txt` |
| 页 0 删除确认/取消后 | `page0-delete-dialog.png`（CopyFromScreen）、`dump-page0-delete-dialog.txt`、`dump-page0-after-cancel.txt` |
| 页 1 初态/空态/漏翻检查 | `page1-initial.png`、`page1-search-empty.png`、`page1-filter-empty.png`、`page1-misscheck-window.png`、`dump-page1-misscheck2.txt` |
| 页 2 初态/通用术语/选中/停用 | `page2-initial.png`、`page2-general.png`、`page2-row-selected2.png`、`page2-after-disable2.png`、`dump-page2-after-disable2.txt` |
| 页 3 六页签 | `page3-initial.png`（译文清洗默认）、`page3-save.png`、`page3-pck.png`、`page3-unity.png`、`page3-clean.png`、`page3-native.png` 及对应 dump |
| 页 4 五分区/下拉 | `page4-initial.png`、`page4-combo-open.png`、`page4-runtime.png`、`page4-data.png`、`page4-appearance.png`、`page4-server.png` |
| 页 5 更新与关于 | `page5-initial.png`、`dump-page5-initial.txt` |
| 命令面板 | `palette-open.png`、`palette-after-enter.png`、`dump-palette-open.txt`、`dump-palette-after-enter.txt` |
| 工具脚本 | `ui.ps1`、`parsecheck.ps1`、`pid.txt` |
