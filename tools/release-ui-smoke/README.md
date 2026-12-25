# GTBox 发布 UIA 冒烟门禁

面向 GTBox Windows WPF 安装版的真实 UIA 冒烟脚本，用于在发布前拦截 **1.87.17 设置页内容整块消失** 一类“编译通过但真实页面空白/残缺”的回归，并同时检查 1.87.17 起统一的 36px 控件规格与横向溢出。

## 快速运行

在仓库根目录执行（必须 Windows PowerShell 5.1 STA，脚本为 UTF-8 BOM）：

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\run-release-ui-smoke.ps1
```

固定版本门禁可加 `-ExpectedVersion 1.87.18`：

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\run-release-ui-smoke.ps1 -ExpectedVersion 1.87.18
```

不启动被测程序、只验证规则灵敏度的负控自测：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\release-ui-smoke\test-uia-rules.ps1
```

退出码：`0` = PASS；`1` = FAIL（任何门槛失败、异常、清理失败均非 0）。

## 默认参数

| 参数 | 默认值 | 说明 |
|---|---|---|
| `-ExePath` | `H:\Game\Other\GTBox\GTBox.exe` | 被测安装版；记录文件/产品版本与 SHA-256 |
| `-DataDir` | `E:\Downloads\DeepSeek\gtbox-library-test\data-wiring-visual` | **只读模板**；每次运行复制到临时目录，模板不会被传给被测进程 |
| `-OutDir` | `tools\release-ui-smoke\runs\<yyyyMMdd-HHmmss-fff>` | 原始日志/快照/摘要输出目录 |
| `-TempRoot` | `%TEMP%\gtbox-release-ui-smoke` | 隔离数据临时根目录 |
| `-WindowWidth` / `-WindowHeight` | `1100` / `900` | 用 Win32 `SetWindowPos` 固定窗口；UIA 以实际窗口矩形校验（容差 1px） |
| `-ExpectedVersion` | 空 | 非空时断言安装版 FileVersion/ProductVersion 以该版本前缀开头 |
| `-KeepTempData` | 关闭 | 保留临时副本供审计；默认运行结束删除本次临时副本 |
| `-StartupTimeoutSec` | `35` | 等待自有进程主窗口超时 |
| `-PageSettleMs` | `1800` | 启动后初始等待；随后轮询 UIA 元素数稳定（连续两次一致） |

## 冒烟内容

### 1. 六个主页面：每个页面单独真实启动进程

分别设置 `GTBOX_NEWFRONT_PAGE=0..5` 独立启动，同一进程只检查对应页面（页 4 再逐节点击）。只定位本次启动 PID 的可见顶层窗口，不依赖、不激活、不关闭启动前已存在的其他 GTBox 进程。

| 页 | 页面 | 关键断言（在屏 UIA Name 与控件类型） |
|---|---|---|
| 0 | 游戏库 | `LIBRARY · 游戏库`；搜索框 `搜索游戏名或引擎`；`＋ 添加游戏`；卡片三按钮 Aid `CardMoreButton/CardFavoriteButton/CardHideButton` 数量一致且各为 60×32（或空态文案）；`运行方式…`/`开始翻译` |
| 1 | 翻译中心 | `TRANSLATION · 翻译`、`翻译中心`；`提取文本`、`开始翻译`；`导出CSV`/`导出JSONL`/`导出分片`/`导出完整JSON`；`搜索原文或译文`；翻译列表行；至少 1 个列表内多行译文 Edit（>36 且 ≤96）真实存在 |
| 2 | 术语表 | `GLOSSARY · 术语表`；`搜索术语原文或译文`；`新增术语`、`扫描名词`、`本游戏术语`、`通用术语` |
| 3 | 工具箱 | `TOOLBOX · 工具箱`；6 个页签按钮均可见：`外部文件`、`存档修改`、`pck 工具`、`Unity 汉化包`、`译文清洗`、`原生内存`；`应用清洗`/`重新扫描`/`恢复备份` |
| 4 | 设置（初始） | 在屏 UIA 元素 ≥ **50**；`SETTINGS · 设置`、`设置`、五节名；左栏五节按钮均存在且 enabled；默认节真实渲染：ComboBox≥1、Edit≥8（实现断言≥6）、按钮≥5，含 `API Key`、`接口地址（Base URL）`、`测试连接`、`获取模型`、`检查主备连通性` |
| 5 | 更新与关于 | 在屏 UIA 元素 ≥ **80**；`UPDATE · ABOUT`、`更新与关于`；`WE WORK · 我们怎么做`；`KNOWN LIMITS · 已知边界`；`ROLLBACK · 恢复上次版本`；`恢复上次版本`、`检查更新` 按钮；`CURRENT BUILD · 当前版本` 与 `v1.87.18`（从被测 exe 版本推导）；`打开数据目录`、`复制诊断信息`、GitHub/反馈；更新源标签与 Edit |

### 2. 设置页五节：真实 UIA Invoke 左栏按钮并逐节断言真实内容

在同一 page-4 进程中，对左栏 `翻译引擎 / 运行参数 / 数据与备份 / 外观与字体 / 本地服务` 依次通过 UIAutomation `InvokePattern.Invoke()` 点击，等待树稳定后抓取快照。不仅检查左栏按钮还在，还断言内容面板内的操作控件数量、关键文案与字段名/值：

| 节 | 非全局侧栏在屏操作控件 实际/门槛（含 5 节按钮+3 标题栏） | 仅设置内容面板内操作控件 实际/门槛 | 关键真实内容 |
|---|---|---|---|
| 0 翻译引擎 | 25 / ≥15 | 17 / ≥15 | `翻译引擎`、`API Key`、`接口地址（Base URL）`、`测试连接`、`获取模型`、`检查主备连通性`、`备用引擎回退链` Edit、供应商 ComboBox |
| 1 运行参数 | 50 / ≥30 | 42 / ≥30 | `并发请求数`、`请求超时`、`失败重试次数`、`每批条数`、`提取与导出选项`、`Unity / XUnity 安装选项`、`悬浮面板快捷键`；面板内 Edit≥10、数值型 Edit≥6、ComboBox≥1、按钮≥10、CheckBox≥10 |
| 2 数据与备份 | 15 / ≥8 | 7 / ≥6 | `数据目录`、`回写前自动备份`、`备份保留份数`、`清空缓存`；`数据目录` Edit 的值必须等于本次隔离临时副本路径（证明没有用真实 H 数据）；`备份保留份数` 为数值 |
| 3 外观与字体 | 16 / ≥8 | 8 / ≥7 | `外观与字体`、`MV/MZ 字体修复`、`字号`、`应用字体修复`、`还原字体`、`重新检测`、`游戏库封面`；`选中的字体文件` 与 `字体字号` Edit |
| 4 本地服务 | 12 / ≥6 | 4 / ≥4 | `本地服务`、`端口`、`启动服务`或`停止服务`、`实时补译`、`127.0.0.1`；`本地服务端口` Edit 为 1024–65535 整数 |

- “操作控件” = 在屏且矩形有效的 `Button / Edit / ComboBox / CheckBox`；宽度 `<15px` 的滚动条翻页 Button 不计入操作控件。
- “设置内容面板内” = `x >= window.left + 400` 且 `y >= window.top + 160`（1100×900 下即 x≥490、y≥239；排除全局侧栏、左栏五节按钮与标题栏）。
- 空白回归防线：即使标题栏/左栏按钮都还在、内容区完全为空，五节的“paneOps”都是 0，必然 FAIL；仅剩 4 个标题栏/命令面板控件时，页面4的可见数门槛（50）与默认节 ComboBox/Edit/Button 门槛也同样 FAIL。`test-uia-rules.ps1` 对这两种回归模型做了负控自测。

### 3. 尺寸规格与例外（在屏 Button/Edit/ComboBox，高必须 36px）

- 标准：`|h - 36| <= 0.6px`；不检查 CheckBox/Text/ListItem 等高度。
- 允许例外，除此之外任何偏离都会计入 `violations`、打印 `ct / Name / Aid / 矩形` 并 FAIL：
  1. 标题栏按钮：Name 属于 `折叠到任务栏 / 放大或还原窗口 / 关闭窗口`，且宽高为 `40×28`（±0.6）。
  2. 卡片紧凑三按钮：AutomationId 属于 `CardMoreButton / CardFavoriteButton / CardHideButton`，且宽高为 `60×32`（±0.6）。
  3. 滚动条窄滑块/翻页 RepeatButton：`ControlType=Button` 且宽 `<15px`（UIA 可能显示为 `PageDown/PageUp` 或空名称；不计入操作控件、不参与横向溢出检查）。
  4. 翻译中心列表内多行译文 Edit：仅限 page=1，Edit 中心点位于翻译列表 `ListItem` 内（排除搜索框），且高在 `36–96px`（±0.6）。其它页面/搜索框/不在列表中的 Edit 偏离 36 照样 FAIL。
- 例外计数保留在每页/每节 `geometry.exceptionCounts` 中，原始快照包含全部元素，可逐项复核。

### 4. 无横向溢出

对所有在屏非滚动条元素（包括 Text/Image/CheckBox 等）断言：
`x >= window.left` 且 `x + w <= window.right + 2px`。滚动条相关元素（`ScrollBar`、`Thumb`、宽 `<15px` 的滚动条 Button）不参与此断言；越界元素逐项打印并写入 `geometry.overflow`，非空即 FAIL。

## 数据隔离与清理（不碰真实 H 数据）

1. `-DataDir` 只是只读模板。脚本先计算模板全部文件清单与聚合 SHA-256（复制前/后各一次），不把模板目录传给被测进程。
2. 用 `robocopy` 复制到 `%TEMP%\gtbox-release-ui-smoke\<stamp>\data`，仅把该临时副本路径放入本次自有进程的 `GTBOX_DATA_DIR` 环境（通过 `ProcessStartInfo.EnvironmentVariables`，不修改当前 shell 的环境）。
3. 临时副本内只做三项测试夹具修正（均只写临时副本）：
   - `library.json` 中指向 H 真实 covers 的 42 处绝对路径重映射到临时副本的 `covers`；若残留任何 `H:\Game\Other\GTBox` 路径，脚本直接抛错拒绝运行；
   - `settings.json` 中强制 `UpdateAutoCheck=false`、`UpdateFeedUrl=http://127.0.0.1:9/gtbox-release-ui-smoke-update-feed-disabled.json`，防止门禁自身启动时触发外网更新检查；并把 `WindowWidth/WindowHeight` 写入请求尺寸；
   - 运行期间产生的隔离 `logs` 追加内容复制到输出 `app-logs\` 留证。
4. H 真实安装版只读启动文件，运行参数/用户数据完全不从 `H:\Game\Other\GTBox\data` 读取。脚本只读取 H 真实数据目录若干顶层文件（本次 5 个）的长度/LastWriteTimeUtc 作前后对比，不读取数据内容。
5. 脚本按自己记录的 PID 清理每次启动的进程（先 `Stop-Process`，必要时 `taskkill /PID /T /F` 仅限自有 PID），等待退出并检查；不会杀掉启动前已有的其他 GTBox。默认运行结束删除本次临时数据目录，输出目录保留。
6. 如果本机已有其他 GTBox 在运行：脚本记录 PID 并提示，不依赖它们；UIA 始终使用自有 PID+窗口句柄，不激活也不关闭其他实例。

## 输出

默认 `tools\release-ui-smoke\runs\<stamp>\`：

- `console.log`：带时间戳的动作日志与逐页/逐节 `[PASS]/[FAIL]` 行；
- `summary.json`：最终 verdict/exitCode、exe 信息（版本+SHA256）、窗口规格、`gateSpec`（全部门槛/例外）、每个页面与设置节的检查与几何统计、所有检查扁平表、数据隔离信息、清理记录；
- `summary.txt`：同上人类可读摘要；
- `page-0.uia.json` … `page-5.uia.json`：六个主页面的完整原始 UIA 元素快照（ControlType/Name/AutomationId/Class/Enabled/IsOffscreen/坐标宽高/Value）；
- `settings-section-0..4.uia.json`：真实点击五节后的原始 UIA 快照；
- `app-logs\`：本次运行期间隔离 app 日志的追加内容；
- 自测原始日志可用 `...\test-uia-rules.ps1 > runs\selftest-rules.log` 保存。

## 负控自测（test-uia-rules.ps1）

12 个用例全部通过才 exit 0：合法例外（标题栏/卡片/滚动条/译文多行）可接受；普通 Button 35px、Edit 34px、ComboBox 37px、卡片 60×31、标题栏 40×29、非翻译中心/非列表内多行 Edit、横向越界必须 FAIL；仅剩 4 个标题栏/命令面板控件的设置页、以及侧栏仍全但内容区空的设置页必须被页面/节门槛拒绝；最小完整设置页应通过。

## 已验证/未验证边界

- 已验证环境：Windows 11（10.0.19041+ WPF .NET 10）1920×1080、Windows PowerShell 5.1 STA；H 安装版 1.87.18（FileVersion 1.87.18.0，ProductVersion 1.87.18+d277c747…）。当前证据见 `docs\evidence\release-ui-smoke-gate-2026-12-21.md`。
- 本门禁只覆盖 **1100×900 单尺寸**、六页初始渲染与设置五节切换/关键字段/几何；不点击有副作用的业务按钮（不执行提取/翻译/写回/检查更新/恢复版本/启动服务等），不验证保存、翻译队列、更新下载、回滚事务等业务流程。
- 只做 UIA 几何/名称/Value 断言，**不做像素级颜色/对比度/裁切/字体渲染检测**；纯文本模型不能看图，像素视觉仍需人工/截图复核。
- 脚本依赖 UIA 树稳定轮询（元素数连续两次一致后抓取）；极慢机器可调大 `-StartupTimeoutSec` / `-PageSettleMs`。若 UIA 树持续变化导致误报，应保留 `summary.json` 与原始快照排查，而不是跳过门槛。
- 临时副本关闭了自动更新检查并替换更新源；因此不验证 1.87.18 的自动更新检查实际网络行为。脚本本身不访问外网。
