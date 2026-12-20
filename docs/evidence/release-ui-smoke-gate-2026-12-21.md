# GTBox 发布质量门禁：真实 UIA 冒烟验收（2026-12-21）

## 1. 结论

**PASS — H 盘安装版 GTBox 1.87.18 通过重新新建的真实 UIA 发布冒烟门禁；未发现真实回归或非确定性失败。**

- 被测文件：`H:\Game\Other\GTBox\GTBox.exe`；FileVersion **1.87.18.0**；ProductVersion **1.87.18+d277c747f5d9c3ebbadbf2fea667466ae40cb4ee**；大小 72,032,360 字节；SHA-256 `1ffbc16043ea4d306dd87461d3487d40eeba9da171eeefeefa248e230167272e`。
- 两次真实运行均 **PASS、退出码 0**：
  - 带固定版本断言 `-ExpectedVersion 1.87.18`：**95/95 检查通过，6/6 主页面 PASS，5/5 设置分节 PASS**，耗时 95.3s（[原始 console.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/console.log>)、[summary.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/summary.json>)、[summary.txt](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/summary.txt>)）。
  - 无参数默认复跑：**94/94 检查通过，6/6 主页面 PASS，5/5 设置分节 PASS**，耗时 96.9s（[原始 console.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-021337-767/console.log>)、[summary.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-021337-767/summary.json>)、[summary.txt](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-021337-767/summary.txt>)）。两次仅差一项：默认复跑未传 `-ExpectedVersion`，故少一条版本前缀检查。
- 规则负控自测：**12/12 PASS**（[selftest-rules.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/selftest-rules.log>)），验证“仅剩 4 个标题栏/命令面板控件”和“侧栏完整但内容区为空”都会被门禁拒绝。
- 工作副本 HEAD 仍为 `2e69b98`（未 commit/push）。本子智能体仅新增/修改 `tools\release-ui-smoke\` 与本报告；产品源码、版本号、Release、签名均未由本子智能体改动。
- 说明：工作树初始干净，但收尾时 `git status` 显示其他并行子任务已改动若干 `docs\`、`src\GTBox.App\MainViewModel.cs`、`src\GTBox.Core\Server\H2RealtimeTranslationService.cs` 等；这些不是本门禁脚本的改动，本子智能体未回退它们。

环境：Windows 11，1920×1080，Windows PowerShell 5.1.22621.4249 STA，进程/窗口按 100% 坐标以 Win32 `SetWindowPos` 固定为 **1100×900**（每页实际 `GetWindowRect` 与 UIA 均校验为该尺寸）。

## 2. 新增门禁文件

| 文件 | 作用 |
|---|---|
| [run-release-ui-smoke.ps1](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/run-release-ui-smoke.ps1>) | 主入口：隔离数据副本、6 次自有 PID 真实启动、页 4 真实 UIA `InvokePattern.Invoke()` 左栏五节、逐页/逐节几何与内容断言、清理、输出逐行 PASS/FAIL + JSON、失败非 0 |
| [uia-rules.ps1](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/uia-rules.ps1>) | 纯规则层：门槛/例外常量、几何（36px/横向溢出）、页面/分节内容断言；被主脚本点源加载，也可离线自测 |
| [test-uia-rules.ps1](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/test-uia-rules.ps1>) | 12 个合成 UIA 快照负控自测，不启动 GTBox、不联网 |
| [README.md](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/README.md>) | 用法、参数、门槛、例外、隔离/清理、输出与验证边界 |

所有 `.ps1` 为 UTF-8 **带 BOM**（Windows PowerShell 5.1 正确解析中文字面量所必需）。默认参数即 H 盘 exe + `data-wiring-visual` 只读模板 + 临时隔离副本 + 1100×900。退出码 `0` = PASS，`1` = FAIL。

## 3. 真实运行结果（主运行 `20261221-020720-348`）

### 3.1 六个主页面（每页单独启动 `GTBOX_NEWFRONT_PAGE=0..5`）

| 页 | 页面 | 结论 | 可见/总 UIA 元素 | 检查的 Button/Edit/ComboBox | 36px 标准 | 合法例外 | 违规/横向越界 | 原始 UIA 快照 |
|---|---|---|---|---:|---:|---:|---|---|
| 0 | 游戏库 | PASS | 929 / 971 | 240 | 102（Button 100、Edit 1、ComboBox 1） | 标题栏 40×28 ×3；卡片 60×32 ×135（More/Favorite/Hide 各 45） | 0 / 0 | [page-0.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/page-0.uia.json>) |
| 1 | 翻译中心 | PASS | 174 / 176 | 45 | 38（Button 34、Edit 3、ComboBox 1） | 标题栏 ×3；列表内多行译文 Edit ×3（高 49/93/96）；滚动条窄 Button 8×29 ×1 | 0 / 0 | [page-1.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/page-1.uia.json>) |
| 2 | 术语表 | PASS | 117 / 117 | 28 | 25（Button 23、Edit 1、ComboBox 1） | 标题栏 ×3 | 0 / 0 | [page-2.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/page-2.uia.json>) |
| 3 | 工具箱 | PASS | 82 / 84 | 13 | 10（Button 10） | 标题栏 ×3 | 0 / 0 | [page-3.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/page-3.uia.json>) |
| 4 | 设置（初始） | PASS | **85 / 85**（门槛 ≥50） | 23 | 20（Button 11、Edit 8、ComboBox 1） | 标题栏 ×3 | 0 / 0 | [page-4.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/page-4.uia.json>) |
| 5 | 更新与关于 | PASS | **107 / 108**（门槛 ≥80） | 15 | 11（Button 10、Edit 1） | 标题栏 ×3；滚动条窄 Button 8×140 ×1 | 0 / 0 | [page-5.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/page-5.uia.json>) |

各页关键内容断言全部为真（UIA 在屏 Name/ ControlType 实际存在）：

- **页 0 游戏库**：`LIBRARY · 游戏库`、搜索 Edit `搜索游戏名或引擎`（190×36）、`＋ 添加游戏`、`补全缺失封面`、卡片 45 张（`CardMoreButton/ CardFavoriteButton/ CardHideButton` 各 45，三个按钮 Name 为 更多操作/收藏/隐藏）、卡片 `注入运行`/`开始翻译`；数据来自隔离副本 45 个游戏条目。
- **页 1 翻译中心**：`TRANSLATION · 翻译`、`翻译中心`，`提取文本`、`开始翻译`、`导出CSV`/`导出JSONL`/`导出分片`/`导出完整JSON`，搜索 Edit `搜索原文或译文`（aid `TranslateSearchBox`，200×36），翻译列表 ListItem；列表内多行译文 Edit 实测 177×36 ×2、177×49、177×93、177×96（超 36 的三项作为多行例外；非列表搜索框仍按 36px 断言）。
- **页 2 术语表**：`GLOSSARY · 术语表`，搜索 Edit `搜索术语原文或译文`，`＋ 新增术语`、`扫描名词…`、`本游戏术语`/`通用术语`、`翻译术语…`、`保存` 等。
- **页 3 工具箱**：`TOOLBOX · 工具箱`，6 个页签按钮全部在屏：`外部文件`、`存档修改`、`pck 工具`、`Unity 汉化包`、`译文清洗`、`原生内存`；`应用清洗`、`重新扫描`、`恢复备份` 与 `CLEANUP · 译文清洗` 内容可见。
- **页 4 设置初始**：可见元素 **85 ≥ 50**；`SETTINGS · 设置`、`设置`、说明文案；左栏五节按钮均存在且 enabled；五节名都在；默认“翻译引擎”真实渲染：ComboBox 1 个（618×36）、Edit 8 个（301×36×2、618×36×3、195/196×36×3）、`API Key`、`接口地址（Base URL）`、`测试连接`、`获取模型`、`检查主备连通性`、`局域网预设`、`恢复默认参数`、备用回退链 Edit `备用引擎回退链`。
- **页 5 更新与关于**：可见元素 **107 ≥ 80**；`UPDATE · ABOUT`、`更新与关于`、`GTBox 是一个本地优先的游戏翻译与运行时运行工作台…`、`WE WORK · 我们怎么做`、`KNOWN LIMITS · 已知边界`、`ROLLBACK · 恢复上次版本`、`恢复上次版本`、`检查更新`、`CURRENT BUILD · 当前版本`、`v1.87.18`、`打开数据目录`、`复制诊断信息`、`GitHub 仓库 ↗`、`问题反馈 ↗`、`更新源（留空 = 用 GitHub 官方清单）`、`启动时自动检查更新`。本次状态为 `可手动检查更新`（未触发自动检查）。

### 3.2 设置页左栏五节：真实 UIA Invoke 后逐节内容

同一 page-4 进程（PID 19788）依次对左栏按钮调用 `InvokePattern.Invoke()`，全部 `invoked=True`；逐节抓取真实内容并评估几何/内容门槛：

| 节 | 点击结果 | 在屏元素 | 非全局侧栏操作控件（门槛） | 仅内容面板操作控件（门槛） | 内容面板内操作控件构成 | 几何 | 原始快照 |
|---|---|---|---:|---:|---|---|---|
| 0 翻译引擎 | PASS，Invoked | 85 | **25 ≥ 15** | **17 ≥ 15** | ComboBox 1、Edit 8、CheckBox 3、Button 5 | 标题栏 ×3 例外，其余均 36，违规 0/越界 0 | [settings-section-0.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/settings-section-0.uia.json>) |
| 1 运行参数 | PASS，Invoked | 156 | **50 ≥ 30** | **42 ≥ 30** | Edit 14、Button 13、CheckBox 13、ComboBox 2 | 标题栏 ×3＋滚动条窄 Button ×1 例外，违规 0/越界 0 | [settings-section-1.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/settings-section-1.uia.json>) |
| 2 数据与备份 | PASS，Invoked | 65 | **15 ≥ 8** | **7 ≥ 6** | Edit 2、Button 4、CheckBox 1 | 标题栏 ×3 例外，违规 0/越界 0 | [settings-section-2.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/settings-section-2.uia.json>) |
| 3 外观与字体 | PASS，Invoked | 68 | **16 ≥ 8** | **8 ≥ 7** | Edit 2、Button 5、CheckBox 1 | 标题栏 ×3 例外，违规 0/越界 0 | [settings-section-3.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/settings-section-3.uia.json>) |
| 4 本地服务 | PASS，Invoked | 64 | **12 ≥ 6** | **4 ≥ 4** | Edit 1、Button 2、CheckBox 1 | 标题栏 ×3 例外，违规 0/越界 0 | [settings-section-4.uia.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/settings-section-4.uia.json>) |

关键真实内容与字段核对（全部通过）：

- **0 翻译引擎**：`翻译引擎`、说明 `选择翻译服务并填写连接参数…`，`API Key`、`模型（OpenAI 兼容接口用）`、`接口地址（Base URL）`、`输入/输出单价 / 1M tokens`、`累计 token 预算上限`、回退链说明；`备用引擎回退链` Edit 值 `echo, mymemory`；供应商 ComboBox 与 8 个输入实际在屏。
- **1 运行参数**：`运行参数`、`并发请求数`、`请求超时`、`失败重试次数`、`最大输出 tokens`、`每批条数`、`每批字符上限`；Edit 实测值包括 `10`（并发）、`30`（超时）、`2`（重试）、`2048`、`16`、`12000`、固定嵌入 1280/720、校准 0/0/100、不透明度 75；`提取与导出选项`、`Unity / XUnity 安装选项`、`内嵌运行窗口行为与悬浮面板设置（04C）`、`悬浮按钮外观与吸附（04J）`、`悬浮面板快捷键` 等正文与按钮真实存在。
- **2 数据与备份**：`数据与备份`、`数据目录`、`回写前自动备份（可撤销本次回写）`、`备份保留份数`、`清空缓存`、`打开数据目录`、`从旧目录导入数据…`、`打开日志`；`数据目录` Edit 的值实测为 `C:\Users\Administrator\AppData\Local\Temp\gtbox-release-ui-smoke\20261221-020720-348\data`（即本次隔离临时副本，非 H 真实目录），`备份保留份数=20`。
- **3 外观与字体**：`外观与字体`、`MV/MZ 字体修复`、`游戏库封面`、`字号`；`选中的字体文件`（412×36）与 `字体字号`（76×36）Edit、`选择字体`、`应用字体修复`、`还原字体`、`重新检测`、`给所有缺封面的游戏批量生成` 按钮均在屏。当前选中游戏（fixture 第一条为 Twine）提示不需要字体修复，但字段与操作仍完整可见。
- **4 本地服务**：`本地服务`、`本机翻译服务`、`端口（1024-65535，超出自动取最近有效值）`、`实时补译（H2 · 实验性，默认关闭）`、`启用实时补译…`；`本地服务端口` Edit 值 `8971`、`启动服务`、`日志`、`http://127.0.0.1:8971` 均可读。未点击启动/停止或应用/保存类按钮。

## 4. 规格门槛与例外（脚本内固化）

### 4.1 36px 高度规则与例外

- 对每页初始快照及设置五节快照，筛选在屏（`IsOffscreen=false` 且有有效正宽高）的 **Button / Edit / ComboBox**，断言 `|height - 36| <= 0.6px`。CheckBox/Text/ListItem 不参与高度统一断言（与任务及 1.87.17 统一口径一致）。
- 明确例外（仅以下；其余任何高度偏离计入 `violations`，打印 `ct / Name / AutomationId / 矩形 / reason` 并 FAIL）：
  1. **标题栏 40×28**：Name ∈ {`折叠到任务栏`，`放大或还原窗口`，`关闭窗口`} 且宽 40、高 28（±0.6）。
  2. **卡片紧凑 60×32**：AutomationId ∈ {`CardMoreButton`，`CardFavoriteButton`，`CardHideButton`} 且宽 60、高 32（±0.6）；本次 45 张卡三按钮各 45 个全部 60×32。
  3. **滚动条窄滑块/翻页按钮**：Button 宽 `<15px`（UIA 常报 8px 宽、aid `PageDown/PageUp` 或空名称），不计入操作控件、不参与横向溢出检查；本次页 1 的 `8×29`、设置“运行参数”的 `8×309`、页 5 的 `8×140` 属此类。9px 以上普通窄按钮仍会被检查。
  4. **翻译中心多行译文 Edit**：仅 page=1，Edit 中心点落在翻译列表 `ListItem` 内（搜索框不在列表内），且高 `36–96px`（±0.6）。本次实际 49/93/96 三个通过；非翻译列表的 Edit 高度非 36 会 FAIL。
- 两次真实运行全部页面/分节 `violations=0`；其余所有普通 Button/Edit/ComboBox 实际均为 36px。

### 4.2 无横向溢出

- 对所有在屏、非滚动条元素（含 Text/Image/CheckBox/自定义控件）：`x >= window.left` 且 `x + w <= window.right + 2px`。`ScrollBar`、`Thumb`、宽 `<15px` 的 Button 不参与。
- 本次六页与五节 `overflow=0`；包含 1100 宽最窄主窗口下翻译中心换行操作栏、运行参数公式/悬浮面板等宽内容均未越出窗口。任何越界元素都会打印 `ct/Name/Aid/矩形/right/window` 并计入 JSON。

### 4.3 空白回归防线（可抓“仅剩 4 个标题栏控件”）

- 页 4 初始：可见 UIA 元素 **≥50**（实测 85）；`SETTINGS · 设置`、说明、五节名、`API Key`/`接口地址（Base URL）` 等默认节关键文案；左栏五节按钮 5 个全部 enabled；默认节 ComboBox≥1、Edit≥8（页面断言）/≥6（最低构成）、Button≥5。
- 每节双击防线：① `nonNav` 操作控件门槛 `[15, 30, 8, 8, 6]`（排除全局侧栏；包含 3 标题栏 + 5 左栏分节按钮 + 内容面板控件；实测 `[25, 50, 15, 16, 12]`）；② **仅内容面板内**操作控件门槛 `[15, 30, 6, 7, 4]`（实测 `[17, 42, 7, 8, 4]`，排除标题栏/左栏五节/全局侧栏）；③ 每节关键文案组与控件类型最低数量（见 README 表）；④ 内容字段值断言（隔离数据目录、备份保留数、本地端口）。
- **负控证据**：`test-uia-rules.ps1` 中“仅剩 4 个标题栏/命令面板控件”的合成快照被页面门槛（visible-count、key-texts）与节门槛（pane-ops、non-nav-ops）拒绝；“侧栏 5 按钮/标题栏/大标题都在但内容区为空”的更强回归模型也让页面/节门槛 FAIL；不存在仅因左栏按钮或标题栏存在就误判 PASS 的情况。实际 1.87.17 二进制不在本机可用测试路径中，未直接启动 1.87.17 做对照；本防护以本次真实 1.87.18 运行 + 负控合成回归模型验证。

## 5. 隔离、清理与原始证据

- **模板只读**：`E:\Downloads\DeepSeek\gtbox-library-test\data-wiring-visual`，复制前后 137 个文件、164,655,195 字节的聚合 SHA-256 均为 `dcea030a87585cc959dc86d7519e0788baa89c4b98e4fddba889827691038c0e`，`fixture-source-unchanged=PASS`。模板目录从未传给被测进程作为 `GTBOX_DATA_DIR`。
- **运行副本**：`%TEMP%\gtbox-release-ui-smoke\<stamp>\data` 仅通过本次自有进程环境传入。副本内只改写：42 处 `library.json` 的 `CoverPath`（由 H 真实 covers 绝对路径重映射到临时副本 covers，残留 H `GTBox` 引用 0）、临时 `settings.json` 的 `UpdateAutoCheck=false` / 回环更新源 `http://127.0.0.1:9/...disabled.json` / 请求窗口宽高。数据目录 Edit 亦可证应用实际使用该临时副本。
- **H 真实数据不碰**：启动前检测无其他 GTBox；H `data` 仅以顶层文件元数据（5 个：长度/LastWriteTimeUtc）前后对比，`h-real-data-metadata-unchanged=PASS`；未读取其内容，未写入。H 安装版 exe 为只读启动。
- **进程清理**：两次运行各自启动 6 个自有 PID，退出全部确认；`cleanup-owned-processes` PASS（stillRunning=none），清理后 `Get-Process GTBox` 数 0。只清理本脚本记录的 PID，不关闭外部 GTBox。
- **临时数据清理**：两次运行结束 `data.isolatedDirRemoved=true`，`%TEMP%\gtbox-release-ui-smoke` 下无遗留 run 目录；输出（含原始快照）保留在仓库工具目录。
- **应用日志**：本次运行隔离 app 日志追加内容复制到 [app-logs/gtbox-20261221.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/app-logs/gtbox-20261221.log>)，只有普通的“列表只显示前 3000 条”INFO，无异常/崩溃。
- 默认未保留临时副本；如需复核可重跑（每次输出目录按毫秒时间戳新建，脚本可重复）。

### 5.1 过程披露（正式门禁之前的探索性探测）

- 在写正式脚本前的 `_probe*.ps1` 探测阶段，临时副本最初仍保留模板的 `UpdateAutoCheck=True`，H 版 GTBox 启动时因此执行过一次自身内置的自动更新检查（仅将结果写入临时副本，`上次检查` 从模板的 01:14 变为 01:45）；未下载、未安装、未发布任何内容，也未改模板源或 H 数据（模板哈希前后和 H 元数据检查均正常）。探针脚本与临时探测数据已清理。
- **正式门禁脚本已修正**：每次在临时副本中将 `UpdateAutoCheck=false` 并把 `UpdateFeedUrl` 置为 `127.0.0.1:9` 的回环占位；两次正式运行的页 5 均显示 `可手动检查更新`、`上次检查：2026-12-21 01:14`（仍为模板值），未触发自动更新检查。未点击 `检查更新`、GitHub/反馈等外部动作。子智能体未调用外网工具、未做 Release/签名。
- 因此本门禁不验证“真实自动更新检查/下载/回滚”的联网行为（见未验证项）。

## 6. 负控自测（合成分支）

`powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\release-ui-smoke\test-uia-rules.ps1` → **SELFTEST RESULT: PASS (12/12 passed)**（[selftest-rules.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/selftest-rules.log>)）：

- 合法：标题栏 40×28 / 卡片 60×32 / 滚动条窄 Button 8×29 通过；page=1 列表内多行 Edit 49/93/96 全部通过。
- 必拦：普通 Button 高 35、Edit 高 34 + ComboBox 高 37、非翻译中心页 Edit 高 60、翻译中心搜索框（非列表）高 60、卡片 `CardMoreButton` 60×31、标题栏按钮 40×29、Text/Button 右缘越界（`x+w > right+2`）、仅剩 4 个标题栏/命令面板控件的设置页、侧栏完整但内容区为空的设置页。
- 合法最小设置页（55 个可见元素、五节按钮、默认节 8 个 Edit + ComboBox + 5 按钮 + 3 CheckBox）通过页面门槛。

## 7. 未验证项与限制（如实说明）

1. **像素视觉未验证**：本子智能体为纯文本模型，不能看图；全部结论来自真实 UIA 几何/Name/AutomationId/ValuePattern 与进程/文件证据。未做截图目视、OCR、颜色/对比度/字重/抗锯齿/文字裁切/叠盖遮挡的像素级检查——UIA 中矩形与文案存在不等于视觉上完美，发布前若需视觉门禁仍需人工或截图比对。
2. **仅验证 H 1.87.18 与 1100×900 单尺寸**：未测 1280×860 默认尺寸、更大窗口、高 DPI 缩放、多显示器；未测 1.87.17 故障版（本机无该 exe）或开发 Debug 构建；负控用合成快照模拟空白回归，不等价于真实运行旧版。
3. **只读冒烟，不测业务事务**：未点击提取/开始翻译/导出/写回/还原备份/清空缓存/启动服务/应用字体/安装 XUnity/恢复上次版本/检查更新/打开目录/GitHub 等有副作用或外联的按钮，故不验证保存、队列执行、更新下载校验回滚、本地服务监听、字体写入、外部对话框流程等；只证明这些页面/节/字段真实渲染、可读、几何符合规格，左栏五节切换可真实 UIA Invoke。
4. **不同 fixture 的数据相关文案可能变化**：断言面向本次 45 卡、选中 Twine 游戏、端口 8971、字体路径为空等数据状态；如换其他 `-DataDir`，个别数值/状态（例如启动服务/停止服务、字体覆盖提示、是否已有备份）会改变；关键文案组已对动态状态采用“启动服务或停止服务”等 OR 形式，但发布门禁默认应使用本次固定 fixture。
5. **自动更新检查被测试夹具禁用**：未验证 1.87.18 真实外网更新检查成功/失败分支与下载进度 UI；`UpdateFeedUrl` 仅为回环占位，`检查更新` 按钮只断言存在、未触发。
6. **UIA 稳定性依赖**：极慢机器/高负载下可调大 `-StartupTimeoutSec`、`-PageSettleMs`；本次在同一台机连续两次运行均稳定 PASS；如果未来 UIA 树持续变化产生偶发失败，应保留 `summary.json` 与原始快照排查，而不是放宽空白页/尺寸门槛。

## 8. 原始证据路径索引

- 主运行目录：`E:\Downloads\DeepSeek\GTBox\tools\release-ui-smoke\runs\20261221-020720-348\`（[console.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/console.log>)、[summary.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/summary.json>)、[summary.txt](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/summary.txt>)、`page-0..5.uia.json`、`settings-section-0..4.uia.json`、[app-logs/gtbox-20261221.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-020720-348/app-logs/gtbox-20261221.log>)）。
- 默认参数复跑目录：`E:\Downloads\DeepSeek\GTBox\tools\release-ui-smoke\runs\20261221-021337-767\`（[console.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-021337-767/console.log>)、[summary.json](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-021337-767/summary.json>)、[summary.txt](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/20261221-021337-767/summary.txt>)）。
- 负控自测原始日志：[runs/selftest-rules.log](<E:/Downloads/DeepSeek/GTBox/tools/release-ui-smoke/runs/selftest-rules.log>)。
