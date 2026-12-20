# “重新翻译”真实 UI/UIA 验收报告（1.87.20 工作树 Debug）

- 最终运行：`run-20261221-042415`（2026-12-21 04:24:15 ～ 04:25:08 +08:00）
- **结论：PASS 35 / FAIL 0 / TOTAL 35，exit 0，FATAL 空。** 未发现需要修复的产品缺陷；未修改任何产品源码/版本号/Release/安装包。
- 验收方式：真实启动 Debug `GTBox.exe`，Windows PowerShell 5.1 STA 经 UIAutomation（真实 `TogglePattern.Toggle()` 勾选 + 真实系统鼠标点击按钮/弹窗）操作隔离数据目录中的测试项目；以 **原始 UIA 日志 + 磁盘项目 JSON + 假 Provider 请求日志** 三方核对。纯文本模型未目视截图，截图仅归档供人工复核。

## 1. 被测构建与隔离环境

| 项 | 值 |
|---|---|
| 被测 EXE | `E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe` |
| ProductVersion | `1.87.19+8154017251002458a5dfe34c24c2e5c40002558c`（Debug 构建里带 1.87.20 未提交改动；源码时间晚于构建已核对：`MainViewModel.Retranslate.cs` 03:41:10，构建 03:53:59） |
| EXE SHA256 / mtime | `970deb56677ce701c73e130f37fdb48078a9fac43c1be4c46e2030dfd20472d1` / `2026-12-21T03:53:59.7398903+08:00` |
| GTBox.dll SHA256 / mtime | `29cce0acd7272c19d0485074c5514298fe46bc2ea47d0d1fbf5ab30522350bee` / `2026-12-21T03:53:59.6465061+08:00` |
| 启动方式 | `GTBOX_DATA_DIR=<隔离目录>; GTBOX_NEWFRONT_PAGE=1`，`Start-Process` 启动 Debug |
| 隔离数据目录 | 主夹具 `runs\run-20261221-042415\data-main`；大夹具 `runs\run-20261221-042415\data-big`（均位于本工具目录下，未使用/未触碰真实 H 数据） |
| 假 Provider | 本工具目录 `fake-provider`（从现有 fake-openai 思路自包含复制并改为带请求序号），最终 run 仅监听 `http://127.0.0.1:55803/v1`，delay=120ms；ApiKey 为假值 `sk-local-fake-not-a-secret`；返回译文 `【新译#<请求seq>】`+原文，保证每轮与旧译/上一轮不同 |
| 设置来源 | 只读借用 `E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json` 模板，再覆盖 Provider=openai、BaseUrl=回环、Concurrency=1、BatchOverride=1、CacheEnabled=false、UseGlossary=false、UpdateAutoCheck=false、AutoCoverOnLaunch=false、FallbackProviderIds=[]、TimeoutSeconds=20、RetryCount=0 等；全程未配置真实 Key、未访问外网 |
| 启动/清理 | 本次脚本启动的 Debug 进程与假 Provider 均在结束时关闭；GTBox 正常退出 exitCode=0；未残留 Debug GTBox 进程；没有触碰验收开始时桌面上的其它进程 |

运行命令（可复跑）：

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\quality-fixes-test\retranslate-ui\run-retranslate-ui.ps1
# 可选：-SkipBig 只跑主夹具；-RunId <名称>；-FakeDelayMs <毫秒>
```

脚本为 UTF-8 BOM（便于 Windows PowerShell 5.1 正确解析中文）；假 Provider 由脚本在首次运行时自动 `dotnet build`（只写本工具目录）。最终数据目录保留供复核，含项目、备份、日志、假 Provider 日志。

## 2. 证据产物（最终 run）

根目录：`E:\Downloads\DeepSeek\GTBox\tools\quality-fixes-test\retranslate-ui\runs\run-20261221-042415\`

| 证据 | 路径 | 说明 |
|---|---|---|
| 原始 UIA 日志 | `raw.log` | 202 行；带毫秒时间戳的完整操作/读回/断言日志，含每条 PASS/FAIL detail |
| 结构化结果 | `checks.json` | 35 个检查项的 id/desc/ok/detail/at、pass/fail、前后二进制哈希、进程与路径信息 |
| 假 Provider 原始日志 | `fake-provider.log` | 10 个 `request`、10 个 `response`、0 个 `error`；含每个请求的 seq、texts、langLine、耗时 |
| 快照 | `snapshots\*.json` | 24 份：初始/后态 UI 树读取（按钮/行/提示/标签）、确认框与完成弹窗正文、重译前后项目摘要、大夹具摘要 |
| 项目与备份 | `data-main\projects\`、`data-big\projects\` | 最终项目 JSON（主夹具 Revision=13；大夹具 Revision=5）与 4 份 `.bak-retranslate-*` 备份（可核对 SHA） |
| 应用日志 | `data-main\logs\gtbox-20261221.log`、`data-big\logs\` | 无 `[ERR]/[ERROR]/[FATAL]` 命中 |
| 截图 | `docs\evidence\retranslate-ui-*.png` | 13 张归档（见 §5），未参与断言 |

工具源码：`tools\quality-fixes-test\retranslate-ui\run-retranslate-ui.ps1`、`tools\quality-fixes-test\retranslate-ui\fake-provider\{FakeProvider.csproj,Program.cs}`。

## 3. 夹具

### 3.1 主夹具 `rtui-main`（Revision=7，初始 SHA256 `1a458cc909b8cf8c80305f78198eb33a66ec925354def4a2effd495399855369`）

| Id | 原文 | 初始译文 | Excluded | 角色 |
|---|---|---|---|---|
| s1 | RT-ALPHA-01：已译第一行，旧译文是错误内容。 | 旧误译一：错误老译文（应被新译替换） | false | 勾选并只重译此条 |
| s2 | RT-BETA-02：已译第二行，搜索只应命中这一行。 | 旧误译二：错误老译文（应被新译替换） | false | 多选后取消；后作为搜索范围目标 |
| s3 | RT-GAMMA-03：已译第三行，未勾选时必须保持旧译文。 | 旧译文三：未选中，必须逐字段保持 | false | 未选中的已译条目，须保持 |
| s4 | RT-DELTA-04：尚未翻译的一行，重译必须跳过。 | （空） | false | 未译，须跳过并保持空 |
| s5 | RT-OMIT-05：已排除且有旧译文的一行，重译必须跳过。 | 排除项旧译：已排除，即使有译文也不应被重译 | true | 已排除但已有译文，任何范围都不得请求/不得改 |

每条还含 File=`www/data/Map001.json`、唯一 Locator=`events[1].pages[0].list[0].parameters[1]#<id>`、Kind=`message`、Speaker=`""`、Failed=false、Error=`""`；项目根 ProviderId=openai、SourceLang=ja、TargetLang=zh-CN、CreatedAt/UpdatedAt/Revision 固定旧值。

### 3.2 大夹具 `rtui-big`（3005 条，Revision=3，初始 SHA256 `f07ebe30482dbb82e2a9462d08e4cae56148a62414b1f8c63c82f4fb58879567`）

- 前 3000 条 `big-u-0001..3000`：原文 `RT3000COMMON 未译缓冲行 Uxxxx：…`，Translated 全为空、未排除。
- 末尾 5 条 `big-t-3001..3005`：原文 `RT3000COMMON 末尾已译行 Txxxx：…`，旧译 `旧译Txxxx：错误老译文…`、未排除。两条前缀共用搜索标记 `RT3000COMMON`。

## 4. 验收结果（RTUI-01 ～ RTUI-35，全部 PASS）

### A. 主夹具（RTUI-01 ～ RTUI-25）

| 检查 | 结果 | 关键实测证据（摘自 raw.log / checks.json） |
|---|---|---|
| RTUI-01 隔离夹具与假 Provider 就绪 | PASS | 5 条夹具；port=55803 仅回环；项目 SHA=1a458c…；Revision=7；fakeReady=True |
| RTUI-02 按钮初始可见/文案/36px | PASS | 翻译中心页，`RetranslateButton`：Name=«重新翻译»、Label=«重新翻译…»（`RetranslateButtonLabel`），rect=`932,268 96x36`，enabled=True，offscreen=False，在主窗 `320,110 1280x860` 内；高度 36 |
| RTUI-03 每行「选择此条」与初始内容 | PASS | 5 行均有 CheckBox Name=«选择此条»、ToggleState=Off、IsSelected=False；原文/旧译/空译显示正确，s4 状态«待翻译»且译文空；chips：全部5/待翻译1/已翻译4/失败0 |
| RTUI-04 勾选 s1 →（1） | PASS | 真实 `TogglePattern.Toggle()`：s1 Toggle Off→On、IsSelected=True；按钮 Name 与 Label 均为«重新翻译所选（1）»，高度仍 36 |
| RTUI-05 再勾 s2 →（2） | PASS | s1、s2 均 On 且 IsSelected=True；按钮 Name/Label=«重新翻译所选（2）»（多选成立） |
| RTUI-06 取消勾选 s2 →（1） | PASS | s2 Off/IsSelected=False；s1 仍 On/True；按钮回«重新翻译所选（1）»，不影响其它勾选 |
| RTUI-07 点按钮出确认框 | PASS | 真实鼠标点击 @(1004,286)，前台匹配；ThemedDialog 窗口标题«GTBox»，按钮«取消/确定»；正文含：范围「所选 1 条」、中的 1 条已译文本（原文约 27 字符）、先备份当前项目文件（.bak-retranslate-yyyyMMdd-HHmmss）、并保存旧译文/失败状态快照、只改这 1 条其他条目不动、强制走当前 Provider「OpenAI 兼容接口」、跳过旧翻译记忆（TM）与旧机翻缓存（不修改人工 TM）、翻译失败或被停止时已完成保留/未完成恢复旧译并保留本次失败原因、会消耗翻译额度、继续？ |
| RTUI-08 确认框点「取消」不改盘 | PASS | 真实鼠标点击«取消»@(1078,684)，对话框关闭、应用回到空闲；项目 SHA 改前后同为 `1a458cc9…55369`，整份项目 JSON 完全不变（Revision=7、UpdatedAt 及全部译文不变） |
| RTUI-09 取消后 0 请求/无备份/选择保留 | PASS | 假 Provider 请求 0→0；备份文件 0→0；按钮仍«重新翻译所选（1）»（Name/Label） |
| RTUI-10 确定后仅 s1 被替换 | PASS | 再次真实点击→确认框→点«确定»→等待完成弹窗«知道了»；s1.Translated：旧误译一 → `【新译#1】RT-ALPHA-01：已译第一行，旧译文是错误内容。`；s1 其余字段（Id/File/Locator/Original/Kind/Speaker/Excluded/Failed/Error）无差异 |
| RTUI-11 其他条目逐字段不变 + 根元数据 | PASS | s2/s3/s4/s5 逐字段差异均为「无」（s2/s3 旧误译仍在、s4 仍空、s5 排除旧译保留且 Excluded=true）；项目根除 Revision/UpdatedAt（及应变的 Segments 内 s1）外其余字段差异「无」 |
| RTUI-12 备份/Revision/落盘 | PASS | 新增 `rtui-main.project.json.bak-retranslate-20261221-042430`，其 SHA256=改前项目 SHA；Revision 7→9，UpdatedAt 1797794656648→1797798271018；项目 SHA 改后 `773ce497d38caaf1eab0a6a149a3247e1fcc9cb78b4b6a8879f452dba15f96b3` 已落盘 |
| RTUI-13 Provider 实际请求与摘要 | PASS | 新增且仅新增 1 个请求 seq=1，texts=[RT-ALPHA-01 原文]（无 s2/s3/s4/s5），1 个 response；完成摘要：`重新翻译完成：新译 1 条，保留旧译文 0 条；新译已保存；范围「所选 1 条」；备份：rtui-main.project.json.bak-retranslate-20261221-042430` |
| RTUI-14 完成后 UI 刷新/按钮 | PASS | s1 行译文框=«【新译#1】…» 状态«已翻译»；s2/s3/s5 旧译、s4 空/«待翻译»；按钮 enabled、可见、高 36，**重译后列表重建使选择清空，按钮回为«重新翻译»/«重新翻译…»（观察项，见 §6）**；进程存活 |
| RTUI-15 取消勾选 s1、恢复未选态 | PASS | 5 行全部 Off/未选中；按钮回«重新翻译»/«重新翻译…»，高 36 |
| RTUI-16 清空选择 + 搜索 RT-BETA-02 | PASS | 搜索框 UIA `ValuePattern.SetValue` 后列表仅 1 行= s2（旧误译仍在），button=«重新翻译»/«重新翻译…»，高 36；已翻译 chip 仍«已翻译 4» |
| RTUI-17 搜索范围确认框 | PASS | 无勾选真实点击按钮→确认框正文：`即将重新翻译「当前搜索“RT-BETA-02”范围」中的 1 条已译文本（原文约 27 字符）。…只改这 1 条，其他条目不动…`；按钮 取消/确定 |
| RTUI-18 搜索范围结果 | PASS | 完成弹窗：`重新翻译完成：新译 1 条，保留旧译文 0 条；新译已保存；范围「当前搜索“RT-BETA-02”范围」；备份：…bak-retranslate-20261221-042437`；仅 s2 变为 `【新译#2】RT-BETA-02：已译第二行，搜索只应命中这一行。`；s1（上一轮【新译#1】）/s3/s4/s5 逐字段差异「无」；根其余字段差异「无」 |
| RTUI-19 搜索范围 provider/备份/UI | PASS | 新增且仅新增 1 请求 seq=2，texts=[RT-BETA-02 原文]；备份 SHA=本轮改前 SHA；Revision 9→11、UpdatedAt 递增、项目 SHA 改变；UI 单行 s2 新译与磁盘一致 |
| RTUI-20 点「已翻译」筛选 | PASS | 清空搜索回 5 行；真实鼠标点击 chip 按钮（TranslateDoneChipText，Button@(782,651)）→列表 4 行：s1、s2、s3、s5，s4 不在；chip=«已翻译 4»；按钮«重新翻译»/«重新翻译…»、高 36、无选择 |
| RTUI-21 已翻译筛选范围确认框 | PASS | 正文：`即将重新翻译「当前“已翻译”筛选范围」中的 3 条已译文本（原文约 84 字符）（另有 1 条未译/已排除/不在当前项目或重复，已跳过）。…只改这 3 条，其他条目不动…跳过旧翻译记忆（TM）与旧机翻缓存…`（s5 被排除；s4 未译不进已译列表） |
| RTUI-22 已翻译筛选重译结果 | PASS | 完成弹窗：`重新翻译完成：新译 3 条，保留旧译文 0 条；新译已保存；范围「当前“已翻译”筛选范围」；备份：…bak-retranslate-20261221-042443`；s1→`【新译#3】…`、s2→`【新译#4】…`、s3→`【新译#5】…`（均与上一轮不同），各自除 Translated 外无差异；s4 仍空、s5 仍排除旧译（差异「无」）；根其余字段差异「无」；Revision 11→13、UpdatedAt 递增 |
| RTUI-23 筛选范围 provider/备份/UI | PASS | 新增且仅新增 3 请求 seq=3,4,5，文本恰为 s1/s2/s3 原文，无 s4/s5；新备份 SHA=本轮改前项目 SHA；UI 仍 4 行且 s1/s2/s3 新译、s5 旧译、s4 不在列表 |
| RTUI-24 切回全部 + 最终 UI/越界 | PASS | 点击 TranslateAllChipText 按钮后 5 行；按钮 Name=«重新翻译»、Label=«重新翻译…»、enabled、offscreen=False、高 36；翻译页可见按钮 38 个，越出主窗 rect 的按钮 0 个；5 个列表行均不横向越界；进程存活 |
| RTUI-25 主夹具日志/无残留错误 | PASS | 主夹具最终进程存活、除主窗外无弹窗；`gtbox-20261221.log`(1272B) 扫描错误命中 0；随后正常关闭 pid=7288 exitCode=0 |

主夹具最终落盘（Revision=13）：s1=`【新译#3】RT-ALPHA-01…`、s2=`【新译#4】RT-BETA-02…`、s3=`【新译#5】RT-GAMMA-03…`、s4=`""`、s5=`排除项旧译…`（Excluded=true）；项目根 GameId=`rtui-main`、ProviderId=`openai` 等保持。

### B. 大夹具 3005 条：当前搜索范围不受列表 3000 显示上限影响（RTUI-26 ～ RTUI-34）

| 检查 | 结果 | 关键实测证据 |
|---|---|---|
| RTUI-26 大夹具写入 | PASS | 3005 条；末尾 5 条 Id=big-t-3001..3005；初始 SHA=`f07ebe30…79567`、Revision=3、UpdatedAt=1797794656648 |
| RTUI-27 上限提示与按钮 | PASS | 搜索 `RT3000COMMON` 后 `TranslateLimitHint`（可见）=`当前匹配 3,005 条，列表仅显示前 3,000 条，请用搜索或筛选缩小范围`；UIA 实际渲染 7 行（虚拟化）；chips：全部 3,005 / 待翻译 3,000 / 已翻译 5 / 失败 0；按钮«重新翻译»/«重新翻译…»、enabled/可见、高 36；翻译页越界按钮 0 |
| RTUI-28 大夹具确认框范围与条数 | PASS | 无勾选真实点击按钮→确认框：`即将重新翻译「当前搜索“RT3000COMMON”范围」中的 5 条已译文本（原文约 260 字符）（另有 3000 条未译/已排除/不在当前项目或重复，已跳过）。` 范围不是可见的 0 条已译，也不是 3000/3005 条 |
| RTUI-29 大夹具完成摘要 | PASS | `重新翻译完成：新译 5 条，保留旧译文 0 条；新译已保存；范围「当前搜索“RT3000COMMON”范围」；备份：rtui-big.project.json.bak-retranslate-20261221-042500` |
| RTUI-30 大夹具磁盘逐条核对 | PASS | 前 3000 条未译缓冲行与初始逐字段差异=0（全部仍空、未被触碰）；末尾 5 条全部变为 `【新译#6..#10】` 前缀 + 原文、不同于旧译、其余字段不变且 Excluded=false；无任何未译行被写入 |
| RTUI-31 大夹具根/备份/落盘 | PASS | Revision 3→5，UpdatedAt 1797794656648→1797798301957，根其余字段差异=0；新增备份 `rtui-big.project.json.bak-retranslate-20261221-042500`，其 SHA=改前项目 SHA `f07ebe30…`；新项目 SHA=`6390130182b9a7a0f516384d202986c47db1a9cb757a674c8f30db128939d49a`；idle=True |
| RTUI-32 大夹具 Provider 请求 | PASS | 新增 5 个请求 seq=6,7,8,9,10，请求文本恰为末尾 5 条（T3001..T3005）原文；其中「未译缓冲行 U」出现 0 次；每条 1 次请求、均有 response |
| RTUI-33 大夹具完成后 UI | PASS | 主窗存活；按钮 h=36、enabled=True、offscreen=False；上限提示仍为`当前匹配 3,005 条，列表仅显示前 3,000 条…`且可见；越界按钮 0；渲染 7 行 |
| RTUI-34 大夹具日志 | PASS | `data-big\logs` 无 [ERR]/[ERROR]/[FATAL] 命中；进程正常关闭（pid=23152，exitCode=0） |

### C. 假 Provider 请求清单（最终 run：10 请求 / 10 响应 / 0 错误）

全部 `langLine=源语言：日语；目标语言：简体中文`，每个请求 `n=1`（Concurrency=1、BatchOverride=1），路径为本地回环 `/v1/chat/completions`：

| seq | 场景 | 请求文本（完整原文） | 对应落地译文前缀 |
|---|---|---|---|
| 1 | 所选 1 条（s1） | RT-ALPHA-01：已译第一行，旧译文是错误内容。 | 【新译#1】 |
| 2 | 搜索 RT-BETA-02（s2） | RT-BETA-02：已译第二行，搜索只应命中这一行。 | 【新译#2】 |
| 3 | 已翻译筛选（s1） | RT-ALPHA-01：已译第一行，旧译文是错误内容。 | 【新译#3】 |
| 4 | 已翻译筛选（s2） | RT-BETA-02：已译第二行，搜索只应命中这一行。 | 【新译#4】 |
| 5 | 已翻译筛选（s3） | RT-GAMMA-03：已译第三行，未勾选时必须保持旧译文。 | 【新译#5】 |
| 6–10 | 大夹具搜索 RT3000COMMON（末尾已译 5 条；按请求顺序） | RT3000COMMON 末尾已译行 T3001/T3002/T3003/T3004/T3005：位于列表第 3001 条之后，必须被当前搜索范围重译。 | 【新译#6】～【新译#10】 |

取消确认框的一轮（RTUI-08/09）**没有**新增请求；s4（未译）与 s5（已排除）从未出现在任何请求 text 中。

### D. 二进制/进程收尾（RTUI-35）

PASS：运行前后 GTBox.exe 与 GTBox.dll 的 SHA256、mtime 一致；本次启动的 Debug GTBox 残留进程数 0；没有重建/修改源码或版本号；未 commit/push。结束时本次假 Provider 已停止。

## 5. 归档截图（13 张，`docs\evidence\`）

`retranslate-ui-initial.png`、`retranslate-ui-selected-1.png`、`retranslate-ui-confirm-selected.png`、`retranslate-ui-completed.png`、`retranslate-ui-search-scope.png`、`retranslate-ui-confirm-search.png`、`retranslate-ui-filter-scope.png`、`retranslate-ui-confirm-filter.png`、`retranslate-ui-final.png`、`retranslate-ui-big-3000-limit.png`、`retranslate-ui-big-confirm.png`、`retranslate-ui-big-completed.png`、`retranslate-ui-big-final.png`。

截图由 `Graphics.CopyFromScreen` 按窗口/对话框真实屏幕矩形保存（大小 9.5KB～112KB 不等）。**纯文本模型未目视这些图片，视觉/配色结论不在本报告断言范围**；所有 PASS 均基于 UIA 读回、磁盘 JSON、假 Provider 日志。

## 6. 观察项（非缺陷，未修改产品）

1. **重译完成后勾选被清空**：成功重译并关闭完成弹窗后，列表刷新使行选择清空，按钮回到「重新翻译」/「重新翻译…」（见 RTUI-14 的完成态 Name=«重新翻译»）。这符合“重译后列表重建”的行为；如需连续重译同一批，需要重新勾选。取消确认框时选择保留（RTUI-09 仍为「重新翻译所选（1）」）。
2. 完成摘要弹窗由 `Ui.Info` 以模态 ThemedDialog 显示，按钮为「知道了」；确认框按钮为「取消/确定」；窗口标题均为「GTBox」，内部标题分别是“重新翻译”/“通知”。自动化定位应按 PID 的顶层窗口差集 + 按钮名，不应按主窗标题唯一匹配。
3. 已排除且有译文的 s5 在「已翻译」筛选中可见（状态「已翻译」），但重新翻译时被正确跳过并在确认框提示「另有 1 条…已跳过」。

## 7. 限制与未验证项

- **未验证真实 Provider/外网/真实 Key/真实 H 数据**：本任务明确隔离，只验证回环假 Provider 的确定性响应（`【新译#N】+原文`）与请求文本/次数；不评估真实模型译文质量、限流、计费或长文本。
- **未验证异常恢复路径**：Provider 失败、停止/取消翻译、token 预算到顶、保存失败/外部版本冲突后的旧译恢复与失败原因展示由后端测试覆盖，本 UI 验收未注入这些故障（假 Provider 始终 200）。
- **未逐键验证鼠标/键盘行选择**：勾选用的是 UIA `TogglePattern.Toggle()`（真实控件操作），未模拟按 Ctrl/Shift 点击行本身；已验证 CheckBox 多选与行 IsSelected、按钮计数联动。也未验证视觉高亮样式。
- **未验证重译期间的重复点击/并发/关闭窗口**：只按正常单次流程验证；`Busy` 守卫存在但未专门注入连点或中途关闭。
- **大夹具仅验证搜索范围**：3005 条下验证的是「搜索 RT3000COMMON + 无勾选」；未在同一规模下再验证「已翻译」筛选或带勾选组合（主夹具已覆盖这些分支）。UIA 对大列表只实际渲染/读取可见的 7 行（WPF 虚拟化），前 3000 条的完整性用磁盘逐字段比对，不靠 UIA 行数。
- **未验证旧 TM/旧机翻缓存实际被绕过的数据结果**：本轮夹具 `UseGlossary=false、CacheEnabled=false` 且未预置 TM/缓存；确认框文案已核对（含跳过旧 TM/旧机翻缓存）。强制跳过旧缓存/TM 的行为由后端测试与代码（`ForceProviderSegmentIds`）覆盖，不在本次 UIA 证据内。
- **桌面/前台依赖**：真实鼠标点击需要交互式桌面且前台窗口为目标；脚本会先 `SetForegroundWindow` 再点击并记录前台匹配（最终 run 全部为 True）。锁屏或用户抢占前台时该脚本会失败，应重新运行。
- **截图未目视**：见 §5。
- **运行期间其他代理/进程可能重建 Debug**：本次最终 run 前后二进制哈希/mtime 一致；若之后 lead 重建发版，需以新构建重新跑本脚本（`last-console.log` 保存了最终运行完整控制台输出）。

## 8. 调试迭代说明（均未计为产品缺陷）

正式 run 前修正了验收脚本自身 4 个问题并清理了对应调试运行目录（最终只保留 `run-20261221-042415`）：

1. 行解析把行号文本“000”当成原文，找不到 `RT-ALPHA-01` → 过滤纯数字索引文本后正常；
2. 读取假 Provider 日志时未用共享读写，抛文件占用 → 改为 `FileShare.ReadWrite|Delete` 流式读取；
3. “根其余字段不变”断言把根 `Segments` 也算入 → 根层只比 `Revision/UpdatedAt/Segments` 之外的字段，Segments 按目标条目逐字段比较；修正后真实功能项全部通过；
4. 大夹具逐条比对用 `Where-Object` 在 3005 条中反复查找导致耗时过长，中止一次后台运行 → 改为按索引线性提取 + 对象级比较后完整通过。

最终 run 的原始记录完整留在 `runs\run-20261221-042415\raw.log`、`checks.json`、`fake-provider.log` 与各快照中，可直接引用。
