# P0 H2 真机边缘补验：会话预算/UsageLedger 429 与导航/返回标题/页面 reload（task-61，1.87.13 周期）

- 任务：`task-61`（接续 `p0-h2-real-host-1.87.9.md`、`p0-h2-real-host-e2e-1.87.12.md`）；执行者 `h2-real-host-e2e`；窗口 2026-12-20 15:50–16:10（Asia/Shanghai）。
- 工作副本 `E:\Downloads\DeepSeek\GTBox`（HEAD `ad4f035` 基线，其它 agent 并行改动仍在）；隔离环境沿用 `E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\`。
- **结论：三项真机补验全部完成，未发现产品 bug。**
  1. **服务端 UsageLedger 预算**（`UsageBudgetTokens=200`）：前两条未命中原文各消耗 165 tokens，累计 330 ≥ 200 后第 3 条被服务端拒绝 → H2 客户端收到 **429 `budget_exhausted`** → `serverBudgetExhausted=true, lastError="budget_exhausted", blockedBudget=1, failures=0`，**原文保留**；之后新原文不再发请求（fake 日志共 2 次请求，非 3 次调用 Provider）；再发已缓存文本 **立即回填**（`cacheHits+1, applied+1`，请求数不变）。
  2. **客户端每会话请求预算**（默认 `maxRequestsPerSession=40`，`maxCharsPerSession=8000`，`minIntervalMs=250`，不可经 settings 改）：开场 1 次 + 39 条新文本 = 40 次请求全部成功；第 41 条新文本无请求、**原文保留**、`blockedBudget=1, clientBudgetExhausted=true, cache=null`；再发已缓存文本 **立即回填**（`applied=41, cacheHits=41, requestsSent=40`）；再发第 42 条新文本 `blockedBudget=2`、仍原文、无请求。fake 日志恰好 **40** 次请求。
  3. **引擎内返回标题**（`SceneManager.goto(Scene_Title)`）：页面不重载，**H2 会话保留同 token `3c1c63c8`**（未重建/未换 token）；从标题再次真实新游戏进入 `Scene_Map`，开场原文由 **同会话缓存命中直接回填**（`requestsSent=1` 不变、`cacheHits 1→2`、`applied 1→2`），fake 无新增请求。这是引擎内场景切换，不走 WebView2 导航，符合设计。
  4. **页面 reload**（`location.reload()`）：RuntimeHostWindow **自动释放旧会话并重新注入 H2** → 新页面新 nonce，token 指纹 `3c1c63c8 → 3725dee8`，**旧 token 复测 HTTP 401 `{"ok":false,"error":"unauthorized"}`**；新页面自然新游戏开场仍自动回填「【译】请输入主角的名字。」（新的会话 `sent=1,ok=1,applied=1`，fake seq2 收到原文，21ms 响应）。无人工重开设置/重开宿主。

## 1. 被测二进制与阈值（源码实读）

| 项 | 值 |
|---|---|
| 被测程序（Debug，未重建） | `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`，2026-12-20 14:25:18，WebView2 命令行 `1.87.11+3b38724…`（同 task-59；运行前后 SHA 一致） |
| GTBox.exe SHA-256 | `9884CFACEFA02D0EC15D1D60CC5742BB485FB7E67318A210C430EBCE729BBD42` |
| GTBox.dll SHA-256 | `FB3C22315DF40324EF3D965FF392570426B2A0F09A9A32E0A522A90B65D83CD6` |
| GTBox.Core.dll SHA-256 | `F2069A4260E5B32A7598584BA2C349926E8931D4E456E02CDB031486BB95A89D` |
| 已装 H（本轮未运行） | `H:\Game\Other\GTBox\GTBox.exe` 72,028,661 B，15:39:38，SHA-256 `9C2C2C5642F48AFCE4370A4483644E5A9E50291381E0E63D4433C24082720565`（期间被其它流程更新为 1.87.12；本报告不涉及它） |
| 客户端 H2 默认值（`H2RealtimeBridge.cs`） | `maxRequestsPerSession=40`、`maxCharsPerSession=8000`、`minIntervalMs=250`、`maxInFlight=1`、`maxQueue=4`、`maxSourceChars=300`、`failureCooldownMs=15000`；主机构造时不暴露 settings 覆盖 → **每会话 40 条 / 8000 字符，需重载/新会话重置** |
| 服务端 H2Options 默认值（`H2RealtimeTranslationService.cs`） | `MaxRequestsPerWindow=80`、`MaxCharsPerWindow=16000`、`WindowSeconds=60`、`MaxConcurrent=2`；`LocalTranslationServer.H2Options` 未暴露 settings 覆盖（本轮未改产品）。超限返回 429 `rate_limited`（本报告未测该分支） |
| 可配置总账预算 | `AppSettings.UsageBudgetTokens`（settings.json）；`UsageLedger.CumulativeTokens = UsagePromptTokensTotal + UsageCompletionTokensTotal`；`IsBudgetReached = budget>0 && used>=budget`。H2 服务端把本地翻译预算失败映射为 **429 `{"ok":false,"error":"budget_exhausted","used":…,"budget":…}`**（`H2RealtimeTranslationService.cs:315-329`） |
| Fake Provider | 同仓库 `fake-openai`，本轮 delay：导航 20ms / 服务端预算 20ms / 客户端预算 5ms；每次返回 `usage {prompt_tokens:110, completion_tokens:55, total_tokens:165}`，译文 `【译】原文` |
| 探针 | `h2_probe_edge.js`（本任务新增）：在真实页面内轮询 `__gtboxH2`/`stats()`/`Scene_Map._messageWindow._textState.text`；经 `127.0.0.1:18990/cmd` 接收命令：`title`（`SceneManager.goto(Scene_Title)`）、`reload`（`location.reload()`）、`burst`（逐条用真实引擎创建的 `Scene_Map._messageWindow`：`$gameMessage.clear(); $gameMessage.add(text); w.startMessage()`）、`trigger`、`state`。**不记录 token 原文**，只记 8 位 FNV 指纹；reload 旧 token 仅暂存在 `window.name`（浏览上下文内存、不落盘），新页加载后用它向本机 `/h2/translate` 发一次旧 token 校验并只上报状态码/响应体 |
| 隔离 fixture | 沿用隔离 MV 1.6.2 副本 `games\H2MvReal`；`rpg_windows.js`/`Map004.json` 未改；`index.html` 探针行本轮指向 `js/h2_probe_edge.js`；`Settings.RealtimeFallbackEnabled=true`、`ProviderId=openai` 指 `127.0.0.1:18980/v1`（占位假 Key），其余 Provider 关/禁用；未访问外网/真实 Key/H 真实数据 |

## 2. Round A：服务端 UsageLedger 预算 → 429 budget_exhausted（已归档 `evidence-edge-serverbudget\`）

设置：`UsageBudgetTokens=200`、`UsagePromptTokensTotal=0`、`UsageCompletionTokensTotal=0`、`UsageRequestsTotal=0`、`RealtimeFallbackEnabled=true`；GTBox PID 42584（已正常关闭），探针 nonce `1molma-0mek`、`tokHash=169078a3`。

| 步骤（本地时间） | 原文/缓存 | 发送前 → 发送后关键统计 | 结果 |
|---|---|---|---|
| 自然新游戏开场（15:58:25） | 「请输入主角的名字。」→「【译】请输入主角的名字。」 | `requestsSent 0→1, responsesOk 0→1, applied 0→1, providerTokens 0→165` | fake seq1 收到原文，67ms 响应，165 tokens；累计 165 < 200 |
| Burst #1（15:59:07） | 「境界の鐘は静かに鳴っている。」→「【译】境界の鐘は静かに鳴っている。」（`cache` 同） | before `sent1/ok1/applied1/cache1/blocked0/charsSent9` → after `sent2/ok2/applied2/cache2/blocked0/providerTokens330/charsSent23` | fake seq2 收到原文 15:59:07.283，21ms 响应；累计 330 ≥ 200；`serverBudgetExhausted` 仍 false |
| Burst #2（15:59:07） | 「古い門は内側から施錠されている。」**保持原文**，`cache=null` | before `sent2/ok2/applied2/cache2/blocked0` → after `sent3/ok2/applied2/cache2/blocked1/failures0/serverBudgetExhausted=true/lastError="budget_exhausted"/providerTokens330/charsSent39` | 服务端入口预算检查拒绝 → H2 分支 `status===429 || code==='budget_exhausted'` 置 `serverBudgetExhausted=true`，不缓存、不重启消息窗；fake 无第 3 次请求 |
| Burst #3（15:59:12，新文本） | 「窓の外には雪が降っている。」**保持原文**，`cache=null` | `sent3/ok2/applied2/blocked1` 全部不变，`serverBudgetExhausted=true` | 不再发送（客户端在 `if (stats.authFailed || stats.serverBudgetExhausted) return result;` 早退）；wait 5040ms 超时为探针等待逻辑，不代表重试 |
| Burst #4（15:59:13，缓存命中） | 重发 #1「境界の鐘は静かに鳴っている。」→ **立即**「【译】境界の鐘は静かに鳴っている。」（`immediateText` 已是译文，`cache` 同） | `applied 2→3, cacheHits 2→3`；`sent` 仍 3、`ok` 仍 2、`blocked` 仍 1、`providerTokens` 仍 330 | **cached 仍可用**：缓存命中在预算检查前直接 `applyNow`，不发请求 |
| Burst #5（15:59:18，新文本） | 「遠い港の灯台が光っている。」**保持原文**，`cache=null` | `sent3/ok2/applied3/cache3/blocked1` 不变 | 仍不发请求 |

- `burst-end` 最终 stats：`looked:5, queued:3, requestsSent:3, responsesOk:2, applied:3, restarts:2, cacheHits:3, failures:0, staleResponses:0, authFailed:false, blockedBudget:1, clientBudgetExhausted:false, serverBudgetExhausted:true, dedupeHits:0, lastError:"budget_exhausted", providerTokens:330, charsSent:39`。
- FakeOpenAi 日志：`request` 共 **2** 条（seq1「请输入主角的名字。」、seq2「境界の鐘は静かに鳴っている。」）；**没有第三条**，证明 429 发生在调用 Provider 之前/预算熔断，不是上游失败。
- 云端总账落盘（`settings.after-serverbudget.json`）：`UsagePromptTokensTotal=220, UsageCompletionTokensTotal=110`（合计 330）、`UsageRequestsTotal=2`、`UsageBudgetTokens=200`。
- 说明：`requestsSent` 计 3 是因为第 3 条确实发到了本机 `/h2/translate` 并收到 429；`responsesOk` 仍 2、`applied` 仍 2（429 未回填、不缓存）。

## 3. Round B：客户端每会话 40 条预算（已归档 `evidence-edge-clientbudget\`）

设置：`UsageBudgetTokens=0`（不启用总账预算）、totals/requests 归零；GTBox PID 22568（已正常关闭），探针 nonce（见归档日志）、`tokHash=eb683612`。FakeOpenAi `--delay 5`。开场原文经自然新游戏翻译（第 1 次请求）；随后 `burst` 发送 42 个步骤（39 条新文本 `境界の検証文、番号2です。` … `番号40です。`，再 `番号41です。`、重发 `番号2です。`、`番号42です。`；全部不同且不在项目字典）。

| 步骤 | 原文/缓存与结果 | 统计（before → after） |
|---|---|---|
| 自然开场 | 「请输入主角的名字。」→「【译】请输入主角的名字。」 | `sent 0→1, ok 0→1, applied 0→1`；fake seq1 |
| Burst #1（番号2） | 原文 →「【译】境界の検証文、番号2です。」，`cache` 同 | `sent1→2, ok1→2, cache1→2, blocked0` |
| Burst #2（番号3） | 同上回填 | `sent2→3, ok2→3` |
| Burst #3（番号4） | 同上回填 | `sent3→4, ok3→4` |
| … Burst #38（番号39） | 回填 | before `sent38/ok38/applied38/cache38/blocked0` → after `sent39/ok39/applied39/cache39` |
| Burst #39（番号40） | 回填「【译】…番号40です。」 | before `39/39/39/39/0` → after `sent40/ok40/applied40/cache40/blocked0` |
| Burst #40（**番号41，新文本**） | **保持原文**「境界の検証文、番号41です。」，`cache=null` | before `sent40/ok40/applied40/cache40/blocked0` → after `sent40/ok40/applied40/cache40/blocked1/failures0/clientBudgetExhausted=true/serverBudgetExhausted=false/lastError=""`（`waited 60ms`，未发请求） |
| Burst #41（**重发已缓存番号2**） | **立即**「【译】境界の検証文、番号2です。」（`immediateText` 已译文，`cache` 同） | `applied 40→41, cacheHits 40→41`；`sent` 仍 40、`ok` 仍 40、`blocked` 仍 1 | 
| Burst #42（**番号42，新文本**） | **保持原文**「境界の検証文、番号42です。」，`cache=null` | `sent40/ok40/applied41/cache41/blocked1` → `blocked2`，其余（sent/ok/applied/cache）不变 |

- `burst-end` 最终 stats：`looked:42, queued:40, requestsSent:40, responsesOk:40, applied:41, restarts:40, cacheHits:41, failures:0, blockedBudget:2, dedupeHits:0, clientBudgetExhausted:true, serverBudgetExhausted:false, lastError:"", providerTokens:6600, charsSent:547, requestsInFlight:0`。
- FakeOpenAi 日志：`request` **恰好 40 条**（seq 1–40，seq40 = 「境界の検証文、番号40です。」，5ms 响应）；没有番号41/42 的请求；总用量 `UsagePromptTokensTotal=4400, UsageCompletionTokensTotal=2200`（6600 = 40×165）。
- 触发的是**请求条数预算 40**；此时 `charsSent=547`，远低于 `maxCharsPerSession=8000`。**字符预算（8000）未单独实测**；服务端滑动窗口限流（80 请求/16000 字符/60s → 429 `rate_limited`）也未触及（40 < 80）。
- 观察：`applied` 比 `responsesOk` 多 1、`cacheHits` 也多 1——来自重发已缓存番号2 的一次缓存命中（不经 `responsesOk`）；每成功条目的 `cacheHits` 与 `applied` 同步 +1，与 MPP_MessageEX 环境下的既有行为一致，无异常。

## 4. Round C：返回标题 / 页面 reload（已归档 `evidence-edge-nav\`）

设置：`UsageBudgetTokens=0`、totals/requests 归零、`RealtimeFallbackEnabled=true`；GTBox PID 31352（已正常关闭）；FakeOpenAi `--delay 20`。

| 步骤（本地时间） | 探针事件与数据 | 结论 |
|---|---|---|
| 初次打开宿主（15:55:58–15:56:03） | 初始 nonce `m69gn9-xkoq`；`reload-token-seen tok=3c1c63c8 hadOld=false`；`h2-change Scene_Title ms=2001 object tok=3c1c63c8 receipt ok/enabled/wrapped=true`；`newgame-call count=1 ms=2001` → `Scene_Map ms=3023` → `msgwin-text 原文 ms=5000`（sent1/ok0）→ `【译】请输入主角的名字。 ms=5250`（sent1/ok1/applied1/cacheHits1） | 基线：token `3c1c63c8`，fake seq1 一次请求（15:56:02.849 收到，60ms 响应） |
| 发 `title` 命令（15:56:29） | `title-requested beforeScene=Scene_Map tok=3c1c63c8 stats sent1/ok1/applied1/cacheHits1`；15:56:30 `newgame-call count=2 ms=32500 scene=Scene_Title tok=3c1c63c8`；15:56:31 `scene-changed Scene_Map ms=33618 tok=3c1c63c8`；此后最后一拍（15:56:57）`scene=Scene_Map map=4 msgAll:"请输入主角的名字。" h2=object enabled=true wrapped=true tok=3c1c63c8`，`stats: looked1, requestsSent1, responsesOk1, applied2, restarts1, cacheHits2, failures0` | **引擎内返回标题不触发页面导航**：同页同 nonce、**同 token `3c1c63c8`**；再次新游戏进 Scene_Map，开场消息直接由**同会话缓存命中**回填（`applied 1→2, cacheHits 1→2`，`requestsSent` 仍 1，`responsesOk` 仍 1），**fake 未新增请求**（仍仅 seq1）。第二次的 `msgwin-text` 跳变未被单独记录是因为首帧已是译文且文本值与上一拍相同（探针仅在变化时上报），`applied/cacheHits` 与后续 `msgAll` 证明已回填 |
| 发 `reload` 命令（15:56:58） | `reload-requested nonce=m69gn9-xkoq tok=3c1c63c8`；15:56:59 新页面 nonce **`y2qbxn-yvue`**：`h2-change Scene_Boot ms=265 h2=undefined`（新页先无 H2）→ 15:57:00 `h2-change Scene_Title ms=1501 h2=object tok=3725dee8 receipt ok/enabled/wrapped=true`（RuntimeHostWindow 自动重新注入）；`newgame-call count=1 ms=1501` → `Scene_Map ms=2691` → 15:57:03 `msgwin-text 【译】请输入主角的名字。 ms=4500`（sent1/ok1/applied1/cacheHits1） | **reload 自动释放旧会话并重装 H2**：新页面新会话、**新 token `3725dee8` ≠ 旧 `3c1c63c8`**；新会话自然开场再次回填；fake 新增且仅新增 **seq2**（15:57:03.280 收到原文，21ms 响应，165 tokens） |
| reload 后旧 token 复测 | 新页面从 `window.name` 读取 reload 前保存的旧 token：`reload-old-token-send nonce=y2qbxn-yvue oldHash=3c1c63c8 newHash=3725dee8` → 15:57:00 `reload-old-token-result status:401 body:{"ok":false,"error":"unauthorized"} old=3c1c63c8 new=3725dee8` | **旧 token 在 reload 后立即失效（401）**；新 token 正常服务；新页 `h2-change` 的 receipt `{ok:true,enabled:true,wrapped:true}` |

补充：页面 reload 由 `location.reload()` 触发（探针命令）；RuntimeHostWindow 的导航释放/重装路径（NavigationStarting/OnReload → Release → 新 NavigationCompleted→InjectAsync→InstallRealtimeFallbackAsync）由探针观测到的 `h2=undefined` → 新 token/对象/回执/自然回填完整闭合证明，**过程中未做任何人工设置切换或重开宿主**。`reload-requested` 后旧页的旧 nonce 不再有事件，新 nonce 为 `y2qbxn-yvue`。

## 5. 发现 / 限制 / 未验证

- **未发现产品 bug**：三项行为均符合源码设计；无需向 lead 报告产品缺陷。
- 观测限制：CDP 仍不可用（沿用 task-53 结论）；本轮仍靠隔离 fixture 内探针回传。429 的 HTTP 状态并非由网络抓包直接读取，而是由 H2 客户端 `handleResponse` 仅在 `status===429 || code==='budget_exhausted'` 时置 `serverBudgetExhausted=true/lastError='budget_exhausted'` 的精确统计分支 + fake 仅 2 次请求（无第 3 次上游调用）联合证明；`/h2/translate` 响应文本 `budget_exhausted` 由 H2 服务端源码映射确认。
- 预算轮（Round A/B）的 `burst` 各条是通过探针调用**真实引擎自建**的 `Scene_Map._messageWindow.startMessage()`（同一被 H2 包装的真实原型方法）驱动，**不是自然事件**；每轮的第 1 条开场消息仍是自然新游戏+样本自带自动事件。自然事件对预算无影响，但需区分。
- 未单独测试：`maxCharsPerSession=8000` 字符上限、服务端滑动窗口 429 `rate_limited`（80/16000/60s）、服务端 `MaxSourceChars/MaxRequestChars=300/4000` 边界、`maxQueue=4`、失败冷却 `failureCooldownMs=15000` 计时、`authFailed` 后停发（401 后客户端自身停发）、reload 同时并发在途请求取消（`abortStale`）。
- 探针日志伪影（非产品）：Round A 与 Round B 的 `probe.jsonl` 各有 **1 行**因 beacon 的 `ThreadingHTTPServer` 多线程并发 append 到同一文件时交错而无法 `json.loads`（行内容可见缺了前半个事件对象）；关键 `burst-item`/`burst-end` 记录完整可解析（Round A 91 行有效 + 1 行残缺；Round B 188 行有效 + 1 行残缺；Round C 85 行全部有效）。不影响上述证据；归档保留原始文件以便复核。
- 截图：本轮未新增截图（未索取）；前两轮截图仍在本目录与 `docs\evidence\`。

## 6. 清理与交付物

- 清理：本轮启动的 GTBox PID 31352（导航轮）、42584（服务端预算轮）、22568（客户端预算轮）均已正常关闭（WM_CLOSE + 强制清理兜底）；FakeOpenAi PID 2356/37944/6024、beacon PID 20752/35536/22704 均已退出；端口 18971/18980/18990/19222 无监听；无 `h2-real-host` user-data-dir 的 msedgewebview2 残留。运行前后 GTBox.exe/dll/Core SHA-256 完全一致（见 §1）。未改产品源码/版本号，未 commit/push/Release/签名。
- 新增工具（`tools\quality-fixes-test\h2-real-host\`）：`h2_probe_edge.js.tpl`（模板，`__PROBE_TAG__` 占位）、`h2_probe_edge.js`（本轮实例化探针）。复用的本轮脚本：`beacon_server_cmd.py`（上一轮已入仓）、`launch_gtbox.py`、`uia-act.ps1`、`uia-cardbutton.ps1`、`win_close.py`。
- 证据目录（均在 `tools\quality-fixes-test\h2-real-host\` 下）：
  - `evidence-edge-nav\`：`probe.jsonl`、`fake-openai.jsonl`、`cmd.json`、`gtbox-20261220.log`、`settings.after-nav.json`
  - `evidence-edge-serverbudget\`：同上五件（settings 含 usage 330/预算 200）
  - `evidence-edge-clientbudget\`：同上五件（settings 含 usage 6600/预算 0/requests 40）
- 隔离原件保留在 `<root>\logs\`（最后一轮为客户端预算）与 `data\logs\gtbox-20261220.log`；`<root>\tools\h2_probe_edge.js.tpl`、`games\H2MvReal\www\js\h2_probe_edge.js` 可复核。
