# P0 H2 真机剩余边缘补验：接管后旧页 authFailed 停发、8000 字符预算、rate_limited 尝试（task-65，1.87.15 周期）

- 任务：`task-65`（接续 `p0-h2-real-host-edge-1.87.13.md`）；执行者 `h2-real-host-e2e`；窗口 2026-12-20 17:10–17:28（Asia/Shanghai）。
- 工作副本 `E:\Downloads\DeepSeek\GTBox`（HEAD `ad4f035` 基线，其它 agent 并行改动仍在）；隔离环境沿用 `E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\`。
- **结论：**
  1. **接管后旧宿主 A 的 `authFailed` 自动停发：完成，行为正确。** A 旧页用真实引擎 `Window_Message.startMessage()` 显示第一条新原文 → 旧 token 发一次即得 401 → A 页面内 H2 客户端 `authFailed=false→true, failures 0→1, lastError="unauthorized", requestsSent 1→2`，原文保留、未缓存；再发第二条新原文 → `requestsSent` 仍 2、无新请求、原文保留；FakeOpenAi 全程仅 2 次请求（A 开场、B 开场）。**UI 观察（非功能性 bug，供决定是否做 UI 修复）**：A 宿主窗口 UI 根本没有实时补译状态文本（直接 UIA 子树 14 个后代，无任何“补译/接入”字样）；`RuntimeHostWindow.RealtimeFallbackHostState` 全仓仅在 `RuntimeHostWindow.xaml.cs:59` 声明、无 XAML/绑定引用；主窗口设置页的状态文本「实时补译：已接入当前 MV/MZ 宿主（…）」是 VM 共享状态（此时指向 B，不是 A 的显示）；按源码 A 的内部 `_h2State` 在 B 接管时不被更新（仍为 `active`），页面 `__gtboxH2.enabled` 也仍为 true——若将来把该属性绑到 UI 会显示陈旧的“接入”。已把此观察阶段消息发给 lead。
  2. **客户端 8000 字符预算：完成，行为正确。** 每条约 300 字符 × 26 条发送后 `charsSent=7809`（含开场 9 字符）、`requestsSent=27`（远低于 40 条上限）；下一条 300 字符新原文被客户端字符预算拦截：`blockedBudget 0→1, clientBudgetExhausted=true, charsSent 仍 7809, requestsSent 仍 27`，**原文保留、cache=null**；重发已缓存 300 字文本 → **立即回填**【译】（`applied 27→28, cacheHits 27→28`，请求数不变）；再发新 300 字 → `blockedBudget 1→2`、原文保留。FakeOpenAi 实际收到 **27 次请求、原文合计 7809 字符**（开场 9 + 26×300），无第 28 次。301 字符文本触发 `blockedLength=1`（超 `maxSourceChars=300`）、原文保留、不计预算。
  3. **服务端滑动窗口 429 `rate_limited`（80 请求/16000 字符/60s）：本轮未触发，未验证。** 做了 3 个会话（两次 reload，token `97e8210e → 255e8721 → 6b537b4f`，两次旧 token 均 401、FakeOpenAi 累计 81 次请求）的尝试，但由于串行 40 次请求+reload+工具轮询耗时跨过 60 秒滑动窗口，最早请求已过期，80/60s 窗口始终未满，未收到 `rate_limited`；`maxQueue`/并发 503/失败冷却亦未测。尝试日志保留在 `evidence-edge2-ratelimit-attempt\`，不计为通过项。

## 1. 被测二进制与隔离环境

| 项 | 值 |
|---|---|
| 被测程序（本轮重建的 Debug） | `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`，2026-12-20 16:49:13（任务上下文：1.87.14+1cdb5b5 构建；上一轮 14:25 的 Debug 已被替换，本轮全部使用此新构建） |
| GTBox.exe SHA-256 | `0BF2BC7F4CDE161CC6F1CAD60488B81D56F69ABD1310F8332C9013FF44DB15A8`（195,072 B；运行前后一致） |
| GTBox.dll SHA-256 | `0C30FABCB8F6437B154547BEC51BB5D005A663093E7569F0A9AE05D969E5D69E`（2,244,608 B；运行前后一致） |
| GTBox.Core.dll SHA-256 | `F255622E3B55A25A6D32FC7F0C81272CEDE25DE6F9967C438EB82FD992CAF2EA`（1,886,208 B；运行前后一致） |
| 已装 H（未运行） | `H:\Game\Other\GTBox\GTBox.exe` 72,030,920 B，17:00:52，SHA-256 `D8792B5E425263A02E62A67CA839ACFFBCBADE7530650ABC4374A1FC1493A150` |
| 隔离/探针/假服务 | 隔离数据 `<root>\data`；探针仍是 `games\H2MvReal\www\js\h2_probe_edge.js`（`__PROBE_TAG__=edge`，命令通道 127.0.0.1:18990 `/cmd`）；FakeOpenAi 127.0.0.1:18980；本机翻译服务 127.0.0.1:18971；`RealtimeFallbackEnabled=true`、`UsageBudgetTokens=0`、totals 清零、`CacheEnabled=false`（初始设置）；未访问外网/真实 Key/H 真实数据；`rpg_windows.js`、`Map004.json` 未改 |
| 复用的关键默认值（源码实读） | 客户端 `maxRequestsPerSession=40, maxCharsPerSession=8000, maxSourceChars=300, minIntervalMs=250, maxInFlight=1, maxQueue=4`；服务端 `MaxRequestsPerWindow=80, MaxCharsPerWindow=16000, WindowSeconds=60, MaxConcurrent=2`；`MaxRequestChars=4000`。H2 客户端对 429（任意 code）统一置 `serverBudgetExhausted=true`、`blockedBudget++`、`lastError=code`（本轮仅实际触发过 `budget_exhausted`，`rate_limited` 未触发） |

## 2. 接管后旧宿主 A 真实触发新消息 → authFailed 停发（证据：`evidence-edge2-takeover\`）

GTBox PID 34212（新 Debug），FakeOpenAi PID 41948（delay 20ms，每次 usage 165）；真实 UIA 点卡片 A、B 的「注入运行」打开两个 `RuntimeHostWindow`。

| 阶段（本地时间） | 探针/服务端证据 |
|---|---|
| A 打开（17:13:18–17:13:23） | 页面 nonce `om3mki-p1h2`，`h2-change Scene_Title h2=object tok=ca4e8e2b receipt {ok:true,enabled:true,wrapped:true}`；自然新游戏 → `Scene_Map`（mapId 4）→ 开场原文「请输入主角的名字。」→「【译】请输入主角的名字。」；A `stats: requestsSent1, responsesOk1, applied1, cacheHits1, providerTokens165`；FakeOpenAi **seq1** 收到开场原文 |
| B 打开（17:13:27–17:13:32） | 新窗口/新页面 nonce `g406p5-p8jx`，`tok=83ede6ea`（≠ A `ca4e8e2b`）；B `newgame-call` → `Scene_Map` → 开场被翻译；FakeOpenAi **seq2**（17:13:32.589 收到「请输入主角的名字。」）；B `stats sent1/ok1/applied1/authFailed:false`。A 页面此时仍 `h2:"object", enabled:true, wrapped:true, tokHash:ca4e8e2b` |
| 对 A 发命令 `aa1 burst`（17:14:18，目标 A 页面自己的旧 token 指纹 `ca4e8e2b`） | 探针对 A 的**真实引擎自建** `Scene_Map._messageWindow` 调用 `startMessage()`，依次显示两条新原文（非探针直发 fetch，走完整 H2 外层包装）。 |
| A 第一条新原文「古い門は内側から施錠されている。」 | before `{sent:1, ok:1, applied:1, cache:1, blocked:0}` → after `{sent:2, ok:1, applied:1, cache:1, blocked:0, failures:1, authFailed:true, serverBudgetExhausted:false, clientBudgetExhausted:false, lastError:"unauthorized", providerTokens:165, charsSent:25}`；`immediateText`=`afterText`=`cache` 均为原文，`cache=null`；`msgwin-text` 记录原文「古い門は内側から施錠されている。」，`stats.failures=1, authFailed=true`。**FakeOpenAi 未收到此条**（总请求仍 2 条）。 |
| A 第二条新原文「遠い港の灯台が光っている。」 | before `{sent:2, ok:1, applied:1, cache:1, blocked:0}` → after **完全不变**（`sent:2, failures:1, authFailed:true, lastError:"unauthorized", blocked:0, charsSent:25`）；`waitedMs:5040`（探针等待统计变化超时，不是重试）；`msgwin-text` 记录原文「遠い港の灯台が光っている。」；`cache=null`。**无新请求** |
| A `burst-end`（17:14:24） | `stats:{looked:3, queued:2, requestsSent:2, responsesOk:1, applied:1, failures:1, blockedBudget:0, authFailed:true, lastError:"unauthorized", providerTokens:165, charsSent:25, failedDedupe:0, dedupeHits:0}` |
| 稳态（17:15:16 最后一拍） | A：`scene:"Scene_Map", mapId:4, h2:"object", enabled:true, wrapped:true, tokHash:"ca4e8e2b", msgWinText:"遠い港の灯台が光っている。", msgAll 同原文`；`stats requestsSent:2, responsesOk:1, applied:1, failures:1, authFailed:true, lastError:"unauthorized", blockedBudget:0, providerTokens:165, charsSent:25, enabled:true, wrapped:true`。B：仍 `enabled:true, wrapped:true, tokHash:"83ede6ea", failures:0, authFailed:false, sent1/ok1`。**FakeOpenAi 请求总数仍为 2**（只有两宿主的开场请求） |

结论：A 旧页的 H2 客户端在第一次真实新消息时确实向服务端发了旧 token 请求并收到 401（H2 客户端 `handleResponse` 401/403 分支：`authFailed=true; failures++; lastError="unauthorized"; markFailed`，不重试），之后 `if (stats.authFailed || stats.serverBudgetExhausted) return result;` 使其后的新消息直接保留原文、不再发请求；没有向 Provider 多打一次。B 会话未受影响。

### 2.1 A 的窗口/状态显示观察（供 lead 决定是否 UI 修复）

- 两宿主打开后，直接对 A 窗口句柄（hwnd 32441182）做 UIA：`FromHandle(A).FindAll(Descendants)` 仅 14 个有名字的后代，文本只有标题「H2 Real Host MV Sample」等，**没有任何“实时补译/已接入/补译”状态文字**（`uia-hostA-direct.txt`）。全 PID UIA dump（`uia-ab-before-A-trigger.txt`）中也没有出现 A 的 H2 状态文本。
- 源码事实：`RuntimeHostWindow.RealtimeFallbackHostState`（`RuntimeHostWindow.xaml.cs:59`）全仓仅这一处，`RuntimeHostWindow.xaml` 与其 code-behind 其他位置均无绑定/读取；`Log("实时补译(H2)已注入：…")` 只在 `InstallRealtimeFallbackAsync` 安装成功后写一条历史日志。`_h2State` 仅在自身安装/释放/切换设置/关闭时更新；B 打开时 VM `TryBeginRealtimeFallbackSession` 只 `previous.Dispose()`（旧 session 对象）并换绑当前会话，不会通知 A 页面或 A 窗口。
- 主窗口设置页（`uia-ab-status.txt`）的共享状态文字为：「实时补译：已接入当前 MV/MZ 宿主（http://127.0.0.1:18971/h2/translate）」——它来自 VM 的当前会话（此时是 B），并非逐宿主状态，也没有说 A 已接入。除此之外界面没有把 A 的 `_h2State`/`RealtimeFallbackHostState` 显示给用户。
- 因此：**当前 A 窗口没有可见的“已接入”误文字**；实际“陈旧状态”存在于 A 页面对象（`__gtboxH2.enabled=true`）与 A 的内部 `_h2State`（源码推断仍为 `active`，未释放/未改）。若后续把 `RealtimeFallbackHostState` 绑定到 UI，A 会显示陈旧的 active；且 A 的 `authFailed` 只在页面内部统计里，界面无提示。这是可观测性/潜在 UI 问题而非 H2 功能性缺陷；已阶段消息告知 lead，未改产品。

## 3. 客户端 8000 字符预算（证据：`evidence-edge2-charbudget\`）

GTBox PID 40112（新 Debug），FakeOpenAi PID 36700（`--delay 5`），探针 `h2_probe_edge.js`，nonce 见归档；token 指纹 `2dc386e3`。设置 `UsageBudgetTokens=0`、totals 清零、`RealtimeFallbackEnabled=true`；开场原文「请输入主角的名字。」自然回填后 `requestsSent=1, charsSent=9`。

`burst` 文本设计：`T(n,300)` =「境界の検証文、番号00n、」+「古い門は内側から静かに施錠されている。」重复截到**恰好 300 个 UTF-16 字符**（BMP 日文/汉字/数字，长度=字符数；≤ 客户端 `maxSourceChars=300` 边界）。序列：`T(1..26)`、`T(27)`、`T(1)`（重发已缓存）、`T(28)`、`T(29,301)`（301 字符边界测试）。逐条经真实引擎自建 `Scene_Map._messageWindow.startMessage()`；每条等回包/缓存/拦截后再发下一条。

| 项目（本地 17:17 左右） | 结果 |
|---|---|
| #1 `T(1)`（300 字符） | `sent 1→2, ok 1→2, applied 1→2, cache 1→2, blocked 0, charsSent 9→309`；原文 →「【译】境界の検証文、番号001、…」，`cache` 同译文 |
| #2 `T(2)` | `sent 2→3, ok 2→3, charsSent 309→609`；回填成功 |
| … #25 `T(25)` | before `sent25/ok25/applied25/cache25/blocked0/chars=7209` → after `sent26/ok26/applied26/cache26/chars=7509` |
| #26 `T(26)` | before `sent26/ok26/applied26/cache26/blocked0/chars=7509` → after `sent27/ok27/applied27/cache27/blocked0/failures0/chars=7809, clientBudgetExhausted:false`；回填成功；此时窗口内 `7809+300=8109 > 8000` |
| **#27 `T(27)`（300 字符，新文本）** | before `sent27/ok27/applied27/cache27/blocked0/chars=7809` → after **`sent27/ok27/applied27/cache27/blocked1/failures0/chars=7809, clientBudgetExhausted:true, serverBudgetExhausted:false, lastError:""`**；`immediateText`=`afterText`=原文，`cache=null`，`waitedMs=60`（未发请求，立即拦截）；原文保留「境界の検証文、番号027、古い門は…」 |
| **#28 重发 `T(1)`（已缓存 300 字）** | `immediateText` 已是「【译】境界の検証文、番号001、…」，`afterText`/`cache` 同译文；`applied 27→28, cacheHits 27→28`；`sent` 仍 27、`ok` 仍 27、`blocked` 仍 1、`charsSent` 仍 7809 → **cached 仍回填，不占预算/不发请求** |
| #29 `T(28)`（新 300 字符） | `blockedBudget 1→2`、`sent/ok/applied(28)/cache(28)/charsSent(7809)` 其余不变；原文保留、`cache=null` |
| #30 `T(29,301)`（301 字符，超 `maxSourceChars`） | 等待 5040ms 无统计变化（探针对“无变化”超时）；随后周期 `snap` 显示 `blockedLength:1`、`requestsSent:27`、`charsSent:7809`、`blockedBudget:2`；原文保留、`cache=null`。**301 字符被长度上限拦下，既不发请求也不占字符预算**（`blockedLength 0→1`） |

- 最终聚合（归档 `probe.jsonl` 17:18:43 最后一拍 `snap`）：`looked:30, queued:27, requestsSent:27, responsesOk:27, applied:28, restarts:27, cacheHits:28, failures:0, blockedBudget:2, blockedLength:1, clientBudgetExhausted:true, serverBudgetExhausted:false, lastError:"", charsSent:7809, providerTokens:4455`（`blockedQueue/blockedPattern/dedupeHits` 为 0）。
- FakeOpenAi 日志：**27 条 request**（seq1 开场 9 字符；seq2..seq27 均为 300 字符，最后一条为「…番号026…」），**原文总字符 7809**；没有番号027/028 或 301 字文本的上游请求。Settings 累计：`UsagePromptTokensTotal=2970, UsageCompletionTokensTotal=1485`（=4455=27×165）、`UsageRequestsTotal=27`、`UsageBudgetTokens=0`。
- 说明：字符上限触发在**第 28 次请求前**（已发 27 次 <40 条上限），故确系 `maxCharsPerSession=8000` 先触发。`blockedBudget=2` 来自 #27、#29 两条新文本；缓存重发不计 blocked。`burst-end` 汇总事件本轮未出现在 `probe.jsonl`（探针把 30 条长文本结果放进一次 Image GET 的 URL，推测超过本机记录服务可接受长度/或未及时上报；以逐条 `burst-item` 30 条与周期 `snap` 为证）。`probe.jsonl` 有 2 行因 beacon 多线程并发 append 交错而残缺（测试 harness 伪影，不影响 `burst-item` 与 `snap` 有效记录）。

## 4. 服务端滑动窗口 `rate_limited`（尝试但未触发 → 未验证）

- 目的：在 60s 窗口内超过 80 次 POST 或 16000 未命中字符，观察服务端 429 `rate_limited` 与 H2 客户端如何处理（客户端对任意 429 置 `serverBudgetExhausted=true, lastError=code`）。因服务端 `H2Options` 无 settings 覆盖，只能靠真实请求量硬打。
- 做法与结果（证据 `evidence-edge2-ratelimit-attempt\`，GTBox PID 34764、FakeOpenAi 9320 delay 5ms）：新开 GTBox → 会话1（nonce `tw0eo3-xhnc`，token `97e8210e`）自然开场 + 39 条短日文（「境界の短編検証、番号001。…」）→ `sent40/ok40`；`reload` → 会话2（nonce `knhhze-yqft`，token `255e8721`，旧 token 401）自然开场 + 39 条短日文 → `sent40/ok40`；再 `reload` → 会话3（nonce `e9zlby-03ai`，token `6b537b4f`，旧 token 401）自然开场**仍成功回填**（`sent1/ok1`）。
- 未触发原因：FakeOpenAi 累计收到 81 次请求，但串行 40 条（`minIntervalMs=250` 限制，实际每条约 0.25–0.3s）加 reload、命令轮询/工具间隔，从最早请求到第 81 次已跨过 60 秒，滑动窗口内旧请求已过期，窗口未达到 80 请求（字符数也仅约数百，远低于 16000）。尝试里没有收到 429 `rate_limited`，也没有 `Retry-After`/`maxQueue`/并发 503/失败冷却数据。**此项未验证，不计入通过。** 多次 reload 仍各自正常释放/重装（三个 token 不同、两次旧 token 401、三个会话自然开场回填）作为附带观察。

## 5. 发现 / 限制

- 未发现 H2 功能性产品 bug：接管后的旧客户端确实在第一次 401 后 `authFailed=true` 并停止继续发送，原文保留，cached 与字符预算行为正确。
- **UI/可观测性观察（需 lead 决定是否 UI 修复）**：A 宿主窗口没有实时补译状态显示；`RealtimeFallbackHostState` 未被任何 UI 绑定；主窗口设置状态是共享的当前会话状态（指向 B）；A 的 `_h2State` 与页面 `enabled` 在 B 接管后保持陈旧 active、`authFailed` 不反映到 UI。若产品期望“旧宿主提示已断开/需切回”，当前没有该能力；若只要求不发请求、保留原文，则行为已满足。
- 观测方式沿用：无 CDP/WebView2 抓包，全部来自隔离 fixture 探针的页面状态回传、FakeOpenAi 日志与 UIA；401/429 状态由 H2 客户端精确统计分支 + FakeOpenAi 请求数联合证明。
- 预算/接管轮的 `burst` 各条由探针调用真实引擎自建的 `Scene_Map._messageWindow.startMessage()`（同一被包装原型）；每轮自然开场消息仍是真实新游戏 + 样本自带自动事件驱动。
- 未验证：服务端 `rate_limited` 429（80 请求/16000 字符/60s）、`maxQueue=4`、`MaxConcurrent=2` 503 busy、`failureCooldownMs=15000`、`retry`/`dedupeHits` 特定场景、`abortStale` 取消、`MaxSourceChars` 其他边界、真实中文翻译质量、多宿主恢复路径。截图本轮未新增。
- 测试 harness 伪影：`evidence-edge2-charbudget\probe.jsonl` 有 2 行、`evidence-edge2-ratelimit-attempt\probe.jsonl` 有 2 行因 beacon 的 `ThreadingHTTPServer` 多线程并发 append 到同一文件交错而无法 `json.loads`（原始文件保留；`evidence-edge2-takeover` 191 行全部有效）；所有结论引用的 `burst-item`/`snap`/`h2-change`/`msgwin-text` 关键记录均可解析。

## 6. 清理与交付物

- 清理：本轮启动的 GTBox PID 34212（接管/停发轮）、40112（字符预算轮）、34764（rate_limited 尝试轮）均已正常关闭；FakeOpenAi PID 41948/36700/9320、beacon PID 26372/30116/41276 均已退出；端口 18971/18980/18990/19222 无监听；无 `h2-real-host` user-data-dir 的 msedgewebview2 残留。运行前后 GTBox.exe/dll/Core SHA-256 与 §1 一致，未改产品源码/版本号，未 commit/push/Release/签名。
- 新增工具（`tools\quality-fixes-test\h2-real-host\`）：`uia-handle-dump.ps1`（对指定窗口句柄直接做 UIA 后代导出，用于核 A 窗口是否含 H2 状态文本）；其余复用已有 `h2_probe_edge.js(.tpl)`、`beacon_server_cmd.py`、`launch_gtbox.py`、`uia-act.ps1`、`uia-cardbutton.ps1`、`win_close.py`。
- 证据目录（`tools\quality-fixes-test\h2-real-host\`）：
  - `evidence-edge2-takeover\`：`probe.jsonl`（191 行全有效）、`fake-openai.jsonl`（2 条 request）、`cmd.json`、`gtbox-20261220.log`、`settings.after.json`、`uia-ab-before-A-trigger.txt`、`uia-ab-status.txt`、`uia-hostA-direct.txt`
  - `evidence-edge2-charbudget\`：`probe.jsonl`、`fake-openai.jsonl`（27 条 request/7809 字符）、`cmd.json`、`gtbox-20261220.log`、`settings.after.json`
  - `evidence-edge2-ratelimit-attempt\`：`probe.jsonl`、`fake-openai.jsonl`（81 条 request，未触发 429）、`cmd.json`、`gtbox-20261220.log`、`settings.after.json`
- 隔离原件保留在 `<root>\logs\` 与 `<root>\data\logs\gtbox-20261220.log`；审计目录 `tools\h2_probe_edge.tpl`/`games\H2MvReal\www\js\h2_probe_edge.js` 可复核。
