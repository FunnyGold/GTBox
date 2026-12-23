# Round37 翻译中心布局修复 — 独立只读审查（2026-12-23）

- **审查对象**：工作根 `H:\File\DeepSeek\GTBox` 基线 HEAD `375013c0`（1.87.52）；chona task-207 未提交产品 diff：**仅 `src\GTBox.App\Views\ConstructivistShellWindow.xaml`**（`git diff --numstat` 最终 **+37/-36**，其中 1 行是 lead 并发把版本标签 v1.87.52→v1.87.53；chona 布局改动为 +36/-35）。另见 lead 的并发版本/发布文件改动（README/csproj/iss/publish.ps1），非本次布局审查范围。
- **权限/方法**：只读静态审查 + 复核 lead/chona 的 UIA 几何快照与自检日志；**未编译、未运行 GUI/游戏、未改产品/脚本、未联网**；唯一写入本报告。本模型无图像输入且 modlens 无 vision provider，无法目视 PNG；结论基于最终 XAML 结构、CSS 式 WPF 布局推导与 `r37-layout-audit-chona`（19:00:51–19:01:04 UIA 快照）逐项几何计算。
- **最终审计快照**：`H:\File\DeepSeek\gtbox-audit-20261223\r37-layout-audit-chona\{snap-1100x900,snap-1280x860,snap-1440x900,snap-1600x900,snap-1920x1040}.json`（对应 XAML 布局与当前一致，仅当前工作树多 lead 的 v1.87.53 文本；审计后 build-debug 已被 chona 清理）；chona 自检日志 `tools\compat-ui-transfer\evidence\selftest-r37-layout-debug.log` **1526/1526 PASS**、几何对比 `r37-layout-geometry.txt`、报告 `docs\evidence\translation-center-layout-fix-2026-12-23.md`（运行证据由 chona/lead 提供，本审查未独立运行）。

## What this change does（这次改动做什么）

仅改 XAML 排版：①筛选行原 `Grid` 内左 `StackPanel` + 右 `HorizontalAlignment=Right` 搜索框会重叠，改为两列 `*/Auto`，左列 `WrapPanel` 放四个筛选 chips（可换行），右列 `TranslateSearchBox Width=200 Margin=8,0,0,0 VerticalAlignment=Top`；②次级辅助 `WrapPanel` 所有子项 bottom margin 统一到 8px（含 OCR label/Combo、状态与结果文本、CheckBox、队列摘要），两条分隔线由拉伸改成 `Width=2 Height=26 VerticalAlignment=Center Margin=0,0,10,8`；③主操作行左组按钮/任务状态及右组按钮 bottom margin 6→8，右组前两按钮 right 6→8（最右保持0），左组原 right8 不变；④四个筛选 chip bottom margin 4→8（lead/library 复核后补修）。不改绑定、x:Name、事件、AutomationProperties、行为、命令、文案或其它产品代码。

## 结论（Verdict）

**Ship。最终快照无 must-fix；布局修复有效且无新重叠/越界。**

- 基线 1100×900 的 2 处真实重叠（已翻译 x457..575 × 搜索框 x558..758 重叠17px、面积612；失败 x580..650 × 搜索框重叠70px、面积2520）**均消失**。
- 最终五尺寸（1100×900 / 1280×860 / 1440×900 / 1600×900 / 1920×1040）对 UIA 中所有可见交互控件（Button/CheckBox/ComboBox/TextBox，x≥250）两两矩形相交检测：**interactive overlaps=0**；超出右侧内容边界（窗口宽-30）越界=0；baseline 仅 1100 有 2 对重叠，其余为0。逐项计算见下。

## Must fix（阻断项）

无。（审查期间未发现需要阻断的布局/语义回归。）

## Should fix / Nice to have（非阻断）

1. **主操作行 bottom margin 6→8 与筛选 chips bottom 4→8 是超出“右组水平 gap、辅助栏 gap”最小范围的顺手统一**（XAML :826-851、:1023-1026）。效果：主行换行 gap 6→8（1100 y194→202），主行→辅助栏可见 gap 16→18（1100 238→256；≥1280 194→212），筛选 chip 换行 gap 4→8（1100 y475→483），辅助栏行高略增（1280 两行由40+? 增至44+?，1440/1600 第二行因 divider 行高34），导致筛选/列表整体下移：1100 筛选 y423→439（+16），1280 y363→373（+10），1440/1600 y343→363（+20），1920 y341→351（+10）。五尺寸几何无重叠/看清底边控件仍在；列表区域高度相应减少最多~20px，900 高下仍正常显示（UIA 仍有列表/表格/状态行）。如必须保持“主行→辅助栏16px”，可把辅助 WrapPanel 顶部 `Margin="0,8,0,0"` 改 6（抵消主行+2）；否则当前 8px 行距一致、视觉更统一，可保留。
2. **未目视 PNG / 未测高 DPI 与动态长文本极端**：本审查无图像通道；UIA 快照使用固定夹具文本（翻译任务状态短、队列摘要“空 · 在下方…”208px、预估结果237/238px、重复状态42px）。若实际任务状态很长或术语/预估结果达 MaxWidth（220/240/260/220px）仍可能使辅助栏多换一行；WrapPanel 会自动换行不会重叠，但具体行数/下方内容高度未逐一实测。建议 lead/library 目视 1100 与 1440 截图和 125%/150% DPI；不属于阻断。
3. **XAML-only 范围确认**：chona 布局 diff 仅 `ConstructivistShellWindow.xaml`：仅改 Margin/Height/VerticalAlignment/Border 属性、过滤行 StackPanel→WrapPanel+两列 Grid、TextBlock/TextBox 附着属性；未改命令/事件/绑定/x:Name/AutomationProperties/ToolTip/文案；无产品副作用。lead 并发版本号 v1.87.53 属发布收尾，不计入本审查。chona 自检 1526/1526（与上一版一致）由我读过日志尾部确认写有 PASS；UIA 快照为 lead/chona 实跑，未独立运行。

## 逐尺寸几何复核（来自最终 19:00–19:01 UIA 快照，独立脚本计算）

| 尺寸 | 筛选 chips 几何 / 与搜索框 | 搜索框 x,y（基线 x） | 主操作行 | 辅助栏行与 gap | 交互重叠 / 越界 |
|---|---|---|---|---|---|
| **1100×900** | row1 全部258..364、待翻译369..452（y439..475），row2 已翻译258..377、失败382..452（y483..519）；搜索 x558..758、y439..475；水平 gap row1 106/106、row2 181/106；row2 在搜索下方 y483>475，无交叠；chip 行间 475→483=**8** | x558,y439（基线x558） | 已换行：row1 y158..194（提取..暂停），row2 重新翻译 y202..238（194→202 gap**8**，基线6）；右组 x699..821/829..939/947..1070 单排 y158..194，right gap8，末按钮右缘1070=1070内容界 | row1 按钮 y256..292，row2 按钮/Combo y300..336，QueueSummary y344..357；gap 292→300=**8**、336→344=**8**；主行→辅助256−238=**18** | 重叠0（28交互控件）/越界0 |
| **1280×860** | row1 全部258..364、待翻译369..452、已翻译457..575、失败580..650（y373..409）；搜索 x738..938 同一排；距失败88px、距已翻译163；无重叠 | x738,y373（基线x738） | 单排 y158..194；左组含重翻 x614..710；右组 x879..1001/1009..1119/1127..1250，right gap8，右缘1250=内容界 | row1 y212..248（整包..剪贴板、OCR x1032..1144、截图/预估? 此尺寸截图/预估在row2），row2 截图/预估 y256..292、CheckBox y266..282、预估文本 y267..281、QueueSummary y267..281；按钮行 gap 248→256=**8**；row2 控件 center均274；行内垂直中心一致 | 重叠0（30）/越界0 |
| **1440×900** | chips 全部258..364、待翻译369..452、已翻译457..575、失败580..650 y363..399；搜索 x898..1098；距失败248 | x898,y363（基线x898） | 单排 y158..194；右组 x1039..1161/1169..1279/1287..1410，right gap8，右缘1410=内容界 | row1 y212..248（整包..预估，含OCR/截图/预估按钮）；row2 只剩预估结果/CheckBox/QueueSummary：CheckBox y261..277、文本 y262..276（center269），row可见gap248→261=**13**（≥8；divider ink居中于同row中心269）；辅助总高44+34=78 | 重叠0（30）/越界0 |
| **1600×900** | 同1440 chips；搜索 x1058..1258；距失败408 | x1058,y363（基线x1058） | 单排；右组 x1199..1321/1329..1439/1447..1570，right gap8，右缘1570=内容界 | 同1440：row1 212..248，row2 CheckBox y261..277、文本 y262..276，gap**13**，center269 | 重叠0（31）/越界0 |
| **1920×1040** | chips 258..650 y351..387；搜索 x1378..1578；距失败728 | x1378,y351（基线x1378） | 单排；右组 x1519..1641/1649..1759/1767..1890，right gap8，右缘1890=内容界 | **交互控件单排** y212..248（按钮/Combo、CheckBox y222..238、文本 center230，全部同心）；QueueSummary 文本另起第二行 y256..269；248→256=**8**（基线状态文本 y250 gap4） | 重叠0（32）/越界0 |

- **Divider/CheckBox/TextBlock 垂直居中**：XAML `Border Width=2 Height=26 VerticalAlignment=Center Margin=0,0,10,8`。WPF WrapPanel 行 slot 高=该行最大外高度（含 margin）；所有子项 bottom margin=8 后，间距公式一致：有按钮行 slot高=44（按钮36+8），无按钮仅有 divider/text/checkbox 行 slot高=34（divider26+8）；`VerticalAlignment=Center` 让 ink 中心统一为“slot 中心−4”（因底部 margin8、top0）：例如 1280 row2 按钮 center274、CheckBox center274、文本 center274（divider ink应256+5=261..287 center274）；1440 row2 无按钮行 CheckBox/文本 center269、divider ink 256..282 center269；1920 row1 按钮/CheckBox/文本 center230、divider ink 217..243 center230；1100 三行按钮 center274/318、CheckBox/文本 center318、QueueSummary 350.5。**分隔线不会撑高行/错位**，各子项视觉中心对齐。
- **边界/换行**：1100 右组变宽4px后仍单排（宽371 < 可用812），左组仍如基线换行且状态可随重翻同排；≥1280 右组均单排、最右按钮右缘=窗口−30 不溢出；1280 右组左移4px（x879 vs 基线883），与左组末尾710/状态739仍有>130px间隔；各尺寸搜索框 x 与基线完全一致（列1 Auto=200+左margin8，右对齐等价），y 随上方间距增加而下移但不与筛选/其它控件重叠。筛选 row1 按钮与搜索同排但不接触（1100 hgap106 最小）；row2 只在左列且位于搜索下方。

## 未验/风险（如实）

- 本审查未编译/未启动 GUI/未跑 Selftest；依赖 lead/chona 的 UIA 最终快照与自检日志（1526/1526）。WPF 实际字体渲染/字体替换（不同系统雅黑版本）可能使按钮宽度有数px浮动（UIA 中“已翻译 16,838”按钮宽度由基线118变119已见），当前 1100 行宽余量（第二排到550列界有98px、第一排末452距搜索106px）充足；更窄窗口（<1100，低于 MinWidth）与高 DPI/不同缩放未测。
- 未目视 PNG（本模型无图像输入，modlens 无 provider）；截图 `H:\File\DeepSeek\gtbox-audit-20261223\r37-layout-audit-chona\translate-*.png` 可由 lead/library 目视复核。未测动态长状态/长术语文本/预计结果最宽 MaxWidth 导致的额外换行；未测打开地图队列/查找替换面板后的下方挤压（面板自带 ScrollViewer/动态高度，本轮未改）。
- 当前工作树在审计后又加入 lead 的 v1.87.53 文本（XAML 第177行）与版本/csproj/README 改动；布局相关行与 19:01 审计时一致，本审查确认新增的仅版本标签，不影响几何。工作树另见 untracked `docs\evidence\translation-center-layout-fix-2026-12-23.md`（chona 报告）、`tools/compat-ui-transfer\evidence\r37-layout-geometry.txt`、`r37-audit.log`、selftest log 等证据；由 lead 决定是否随版本归档，不属产品代码。

## 证据行号索引（最终工作树；仅 XAML 布局）

- `src\GTBox.App\Views\ConstructivistShellWindow.xaml`
  - 主操作行左组（:826-841）：Margin right均为8、bottom均8（原6）；x:Name/Click/Command/Automation 均未变。
  - 右组（:844-852）：Apply/Undo right 8 bottom8；RestoreLatest right0 bottom8（原right6/bottom6）；右组外层 `Grid.Column=1 HorizontalAlignment=Right VerticalAlignment=Top` 未变，最右按钮右缘仍=内容右界（1100→1070/1280→1250/1440→1410/1600→1570/1920→1890）。
  - 次级辅助工具栏（:857-897）：所有 Button/CheckBox/TextBlock bottom8（原4）；OCR Combo `Margin=0,0,6,8`（原 right5 bottom4）；两 Border `Width=2 Height=26 VerticalAlignment=Center Background=#17140F Margin=0,0,10,8`（原 `Margin=0,1,10,5` 拉伸）；WrapPanel 顶部 `Margin=0,8,0,0` 保持。
  - 筛选行（:1020-1029）：`<Grid Grid.Row="0" Margin="0,0,0,6">` → `Grid.ColumnDefinitions * / Auto`；`WrapPanel Grid.Column="0" Orientation="Horizontal"` 内四 chips `Margin=0,0,5,8`（原0/最后无margin、bottom0）保持 Tag0-3/Click/Button/TextBlock x:Name不变；`TextBox Grid.Column="1" x:Name=TranslateSearchBox Width=200 Margin="8,0,0,0" VerticalAlignment="Top" Style=CSearchBox TextChanged=OnTranslateSearchChanged ToolTip/Tag/AutomationProperties.Name` 全部保留。
  - 版本标签 :177（lead 并发 v1.87.52→v1.87.53，不属布局）。
- 几何证据：`H:\File\DeepSeek\gtbox-audit-20261223\r37-layout-audit-chona\snap-*.json`（19:00:51–19:01:04五次采集，144/147/150/155/172元素）、`translate-*.png`、`sizes.json`、`audit-run.log`；`tools\compat-ui-transfer\evidence\{r37-layout-geometry.txt,selftest-r37-layout-debug.log,r37-audit.log}`；基线对照 `H:\File\DeepSeek\gtbox-audit-20261223\r37-layout-audit`（lead 18:41 未覆盖）。
- 本轮只写本报告；未改产品/脚本/配置，未 commit/push/Release/联网，未碰真实游戏/库。
