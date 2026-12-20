# P0 H2 真实 WebView2 运行时宿主端到端验证（task-53，1.87.9 周期）

- 任务：`task-53`（在 GTBox 真实 `RuntimeHostWindow`（WebView2）上验证 H2 实时补译全链路；此前只有 Core 回环、模拟宿主门控与源码契约）。
- 执行：子智能体 `h2-real-host-e2e`；工作副本 `E:\Downloads\DeepSeek\GTBox`，`main` HEAD `ad4f035`，执行窗口 2026-12-20 11:25–11:46（Asia/Shanghai）。
- 一句话结论：**通过（受下述限定）。真实 GTBox Debug 构建的 `RuntimeHostWindow` + 真实 WebView2 Runtime `159.0.4402.72` + 隔离的真实 MV 1.6.2 样本 `rpg_windows.js` 运行到 `Scene_Title`；默认关闭时页面无 `__gtboxH2`、假 Provider 零请求、`/h2/translate` 404；在真实设置页勾选开启后，宿主注入回执 `ok:true,enabled:true,wrapped:true`，页面内真实 `Window_Message.startMessage()` 的未命中原文经本机服务送到假 OpenAI 并在约 300ms 内回填到 `_textState.text` 与 H2 会话缓存；关闭开关、停服、重启服务、关闭宿主后的释放/轮换/401/404 均符合预期，日志与 settings 不含 token。**
- 同时如实声明：**CDP remote debugging 未打通**，观测通过隔离 fixture 内追加的探针脚本回传；译文来自假 Provider 的 `【译】` 回显（不是真实中文译文）；触发方式是在真实 `Scene_Title` 页面上创建真实 `Window_Message` 并调用 `startMessage()`，不是自然游玩到剧场对话。

## 1. 被测二进制与环境指纹

| 项 | 值 |
|---|---|
| 被测程序 | Debug 构建 `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（UI 自报 `v1.87.7`，WebView2 命令行 `--webview-exe-version=1.87.7+4b63c26a…`） |
| GTBox.exe SHA-256 | `898112BCDD1DF27A7276A3792714CA78E14834612032775C7F70E3FF7FFC6292`（195,072 字节，2026-12-20 10:39:33，执行前后一致） |
| GTBox.dll SHA-256 | `1DECEB6C457806120997495A75B7E42117917F739506BA1DB428FD546F87BDF0`（2,231,808 字节，10:39:33） |
| GTBox.Core.dll SHA-256 | `2628066AD98FE9272E84985A0DB91A6EF5364603FBF2FD1624821BBFA15AF3A1`（1,885,184 字节，10:16:31） |
| 已装 H（未运行本任务） | `H:\Game\Other\GTBox\GTBox.exe` 1.87.8，SHA-256 `4AB1B4AF658C0FB436871937E87F42AB113D11836FB04BE348D014AE8C1AB9FF`（72,026,592 字节，10:59:08）；未用其 `data` 目录 |
| WebView2 Runtime | `C:\Program Files (x86)\Microsoft\EdgeWebView\Application\159.0.4402.72\msedgewebview2.exe`（GTBox 子进程实际命令行） |
| 环境 | Windows；.NET SDK 10.0.403；Python 3.13 + websocket-client 1.9.2；机器视觉不可用（截图仅原件留档，未人工/OCR 核读） |

说明：另一 agent 正并行修改源码（F28 ExactOnly，`git status` 可见 `MainViewModel.GamePatch.cs`、`ConstructivistShellWindow.xaml`、`GamePatch.cs` 等改动），本任务**未重建**、未改任何产品源码；被测 Debug exe/dll 的字节在 10:16/10:39 后未被替换（SHA-256 记录如上）。因此本报告证据对应 **1.87.8 逻辑 + 当前 Debug exe**，不是 1.87.8 安装版二进制，也不含 F28 并行改动。

## 2. 隔离环境与 fixture

全部隔离数据在仓库外 `E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\`（下称 `<root>`）；不读取/写入 H 的真实数据，不访问外网，不使用真实 Key。

| 项 | 内容 |
|---|---|
| 数据目录 | `<root>\data`，由 `GTBOX_DATA_DIR` 强制指定（`AppPaths.Initialize` 对强制目录不走旧数据导入）；`<root>\data\logs\gtbox-20261220.log` 证明写入隔离目录 |
| 游戏副本 | `<root>\games\H2MvReal`：从 `gtbox-audit-20261220\h2-realtime-spike\mv-sample` robocopy `/E /XD audio movies`，520,900,847 字节（源 729,438,294 字节）；`Game.exe` 为 MZ 占位（宿主不启动 exe） |
| 真实 MV 引擎 | 副本 `www\js\rpg_windows.js` 182,643 字节，SHA-256 `B13AF49DBB1AC2AD1754A7E2838510D297D1A47E9D89125B3A880B6E72D3D264`，未改动；`rpg_core/managers/objects/scenes/sprites.js`、`index.html`、`data\*.json` 原样复制 |
| fixture 唯一改动 | **仅**在隔离副本 `www\index.html` 的 `</body>` 前追加 `<script type="text/javascript" src="js/h2_probe.js"></script>`（1,663 → 1,734 字节；原件在审计目录 `tools\index.html.orig`）。另写入 `www\js\h2_probe.js`（探针+触发）。真实 `rpg_windows.js` 一行未改。 |
| 项目字典 | `<root>\data\projects\h2-mv-real.project.json` 仅 1 条既有译文（`これは既存の訳です。`→`这是已有词典的译文。`），使宿主现有字典补丁有内容可注入并且不命中待测原文；该条未被本次触发使用 |
| 设置 | `<root>\data\settings.json`：`ProviderId=openai`、`BaseUrl=http://127.0.0.1:18980/v1`、`Model=fake-local-model`、`ApiKey=sk-local-fake-not-a-secret`（占位假 Key，10:39 前日志无真实 Key）、`LocalServerPort=18971`、`UseGlossary=false`、`CacheEnabled=false`、`ContextScope=off`、`UpdateAutoCheck=false`、`UpdateFeedUrl=""`；其余外网 Provider 全部 `Enabled=false`、BaseUrl=`http://127.0.0.1:9/disabled`；初始 `RealtimeFallbackEnabled=false` |
| 假 Provider | 仓库自带 `tools\ui-lifecycle-regression\fake-openai` 构建输出到 `<root>\tools\fake-openai-bin`，仅监听 `127.0.0.1:18980`，延迟 200ms，固定回显 `【译】原文`；请求/响应逐条写 `<root>\logs\fake-openai.jsonl` |
| 探针日志服务 | `<root>\tools\beacon_server.py` 仅监听 `127.0.0.1:18990`，记录 `new Image().src` 的 `/log?ev=&d=` 到 `<root>\logs\probe.jsonl`（完整 399 个 snap + 事件；关键摘要在 `tools\quality-fixes-test\h2-real-host\evidence\probe-key-events.jsonl`） |

## 3. 观测方式：CDP 未打通 → 页面探针回传

- 尝试：两次分别用 PowerShell `Start-Process`（第一次）与 Python `subprocess.Popen(env=…)`（第二次）在 GTBox 进程环境中设置 `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=19222 --remote-allow-origins=*`。GTBox 的 `RuntimeHostWindow.xaml.cs:604` 调用 `CoreWebView2Environment.CreateAsync(null, udf)`（未显式传 options）。
- 结果：两次实际 `msedgewebview2.exe` 命令行（父进程为 GTBox PID）均**不含** `--remote-debugging-port`；`http://127.0.0.1:19222/json/version`、`/json/list` 均连接失败；UIA 能读到的 WebView2 仅 `ControlType.Pane`「一个童谣故事 / 一个童谣故事 - Web 内容」，不能执行脚本。GTBox `RuntimeHostWindow` 自己的进程内访问接口不对外暴露。
- 替代观测（未改产品源码）：在**隔离 fixture 副本** `index.html` 追加探针 `<script>`，比 GTBox 的 `ExecuteScriptAsync` 更早加载；探针每 250ms 读取 `window.__gtbox`/`window.__gtboxH2`/`__gtboxH2LastReceipt`/`__gtboxH2.stats()/cached(TARGET)`/`Window_Message.prototype.startMessage.__h2Wrapped`/`SceneManager._scene` 并经本机 18990 回传。`__gtboxH2` 出现且 `enabled && wrapped` 时，探针在页面内 `new Window_Message(new Rectangle(0,300,Graphics.boxWidth,178))`、`SceneManager._scene.addChild(win)`（当时为真实 `Scene_Title`）、`$gameMessage.clear(); $gameMessage.add(TARGET); win.startMessage();`，然后轮询真实 `win._textState.text` 与 `__gtboxH2.cached(TARGET)`。
- 探针**不记录** token 原文：只记录 `tokHash=fnv32(cfg.token)`（8 位十六进制指纹）用于判断轮换；释放测试在页面内用先前 token 发 fetch，只上报 HTTP 状态/错误码。
- 因此：`__gtboxH2`/回执/回填的证据是**真实 WebView2 页面内真实对象与真实 MV `Window_Message` 实例上的状态**（由页面探针读取），不是模拟宿主；但**没有 CDP 会话、没有 DevTools 协议输出、没有 WebView2 网络抓包**。

## 4. 真实主机默认关闭（验证目标 1）

前置：GTBox PID `18880` 启动（`--version` 式 UI 自报 1.87.7），真实 UIA 选中导航「01 游戏库」→ `InvokePattern.Invoke` 按钮「注入运行」；窗口列表出现 `GTBox · H2 Real Host MV Sample`（hwnd 5245354，父进程 18880）与 `GTBox 覆盖层`；WebView2 子进程 `159.0.4402.72` 读取隔离 user-data-dir `<root>\data\webview2\h2-mv-real\EBWebView`；UIA 读到宿主内 WebView2 Pane 名称「一个童谣故事」，探针随后报告 `scene=Scene_Title` —— 真实 MV 样本在真实 WebView2 中启动成功。

| 证据 | 结果 |
|---|---|
| `evidence\probe.jsonl` 11:37:37–11:38:24（关闭态 47 秒） | `scene:"Scene_Title"`, `gt:true`（既有 `__gtbox` 字典补丁已安装）, `h2:"undefined"`, `wrapped:false`, `receipt:null` |
| `evidence\fake-openai.jsonl` | 仅 `{"port":18980,"delayMs":200,"type":"ready"}` 一行；**无任何 request/response** |
| 外部 `POST http://127.0.0.1:18971/h2/translate`（带 32 个 0 伪 token，正文为待测句） | HTTP **404**，`未知路径：/h2/translate` |
| `/health` | `provider:"openai"`, `baseUrl:"http://127.0.0.1:18980/v1"`, `requests:2`（均为启动后 UI 读取等既有机内请求，未到假 Provider），`errors:0` |
| `evidence\uia-enabled.txt`（开启前同一设置页读取） | 文本「实时补译：关（默认；未命中的原文保持原样）」 |

## 5. 真实主机开启 H2 → 未命中原文补译并回填（验证目标 2）

通过真实 UIA 操作主窗口导航「05 设置」→ 按钮「本地服务」（InvokePattern）→ 勾选框「启用实时补译（未命中原文按需机翻并回填；…）」用 TogglePattern 由 Off→On。宿主仍开着（未重启页面）；探针 250ms 轮询到宿主注入的 H2 脚本已生效：

| 时间（本地） | 事件/证据 | 内容 |
|---|---|---|
| 11:42:38 snap | 开启前最后一拍 | `h2:"undefined", wrapped:false, gt:true` |
| 11:42:39 trigger | 探针触发 | `scene:"Scene_Title", wrapped:true`；真实 `startMessage.__h2Wrapped===true` |
| 11:42:39 snap / 回执 | `__gtboxH2LastReceipt` | `{ok:true, enabled:true, wrapped:true, error:""}`；`h2:"object"`, `enabled:true`, `tokHash:"e140dafd"` |
| 11:42:39 msg n=1（dt=151ms） | 请求中 | `_textState.text:"古い門は内側から施錠されている。"`（原文保持）；`requestsSent:1, responsesOk:0, queued/restarts/applied:0` |
| 11:42:39.776 fake 请求 seq=2 | 假 Provider 收到 | `POST /v1/chat/completions`，`texts:["古い門は内側から施錠されている。"]`，`langLine:"源语言：日语；目标语言：简体中文"`；11:42:39.978 响应，`elapsedMs:202`，`promptTokens:110, completionTokens:55, totalTokens:165` |
| 11:42:40 msg n=2（dt=301ms） | 回填成功 | `_textState.text:"【译】古い門は内側から施錠されている。"`；`cache:"【译】古い門は内側から施錠されている。"`；`requestsSent:1, responsesOk:1, restarts:1, applied:1, providerTokens:165, failures:0, timeouts:0, lastError:""` |
| 11:42:40 msg n=4（dt=601ms）及以后 | 真实 MV 正常收尾 | `_textState` 已为 `null`（真实 MV 打字结束 `onEndOfText` 清空），`cache` 仍为译文；`applied:1` 不变；窗口保留在场景中等待输入 |
| 11:42:46 及 11:43:09 snap | 稳态 | `gt:true, h2:"object", receipt.ok/enabled/wrapped:true, cache:"【译】…"`，`stats.looked:1, requestsSent:1, responsesOk:1, restarts:1, applied:1, providerTokens:165`；没有第二条原文请求 |
| fake 日志总行数 | 保持 5（ready + seq1/seq2 各 request/response） | 开启期间无额外/重复请求；401 由 §6 页面内旧 token 测试覆盖 |
| UIA 状态文本（`evidence\uia-on3.txt`） | 宿主接入确认 | 「实时补译：已接入当前 MV/MZ 宿主（http://127.0.0.1:18971/h2/translate）」 |

补充：

- 第一次开启（11:38:26，probe v1）同样得到 `receipt {ok:true,enabled:true,wrapped:true}`、fake seq=1（响应 `elapsedMs:242`，见 fake 日志）与 `responsesOk:1, applied:1, restarts:1, providerTokens:165`、`_textState.text` 与 `cache` 变为 `【译】…`；v2（11:42:39）以更清晰的分拍 `msg` 重跑得到上表。两次 fake 请求合计 seq=1、2，内容一致。
- **状态变为「没有 H2 应答前先保留原文，回包后替换」**：`_textState.text` 与 `__gtboxH2.cached(TARGET)` 在回包前为 `null`/原文，回包后为 `【译】` 前缀文本，`applied:1`。因假 Provider 是 `【译】原文` 回显，页面文本并非真实中文翻译，只证明**真实回填链路**（H2 客户端只在 HTTP 200 且 JSON `ok:true` 时计 `responsesOk` 并 `applyNow`，故 `/h2/translate` 在该请求上为 200，系由客户端统计与回填结果反推；未在服务端侧抓包）。
- 截图：`docs\evidence\h2-real-host-mv-realtime-top.png`（1,831,870 字节，1280×860，11:39 首次回填后对宿主窗口 `CopyFromScreen` 的原图；本模型无图像输入、modlens 未配置视觉 Provider，**未对截图做 OCR/目视核读**，画面文字结论以页面探针状态为准）。
- 未观察到 H2 抛错：探针全程未记录 `window-error`/`unhandled-rejection`/`console-error`/`trigger-error`；`stats.failures:0, timeouts:0, lastError:""`, `authFailed:false`。

## 6. 释放路径与 token 轮换（验证目标 3）

| 操作（真实 UI/系统） | 页面探针证据（`<root>\logs\probe.jsonl`） | 服务端/外部证据 |
|---|---|---|
| 勾选框 On→Off（11:40:49，probe v1；服务仍运行） | `h2:"undefined", wrapped:false, cache:null`；已显示的消息文本保留（旧消息不回溯）；`receipt` 不再有对象 | `/h2/translate`（伪 token POST）→ **404**；`settings.json` `RealtimeFallbackEnabled=False`；UIA 状态「实时补译：关（默认；未命中的原文保持原样）」；fake 日志无新增请求 |
| 再次开启 → 停服务（11:43:10，v2） | 页面 `__gtboxH2` 被删除：`h2:"undefined", wrapped:false, tokHash:null`；探针用旧 token（指纹 `e140dafd`）在页面内复 POST → `status:0, error:"Failed to fetch"`（服务已停，网络层失败；不是 401/404） | 端口 18971 不再监听；外部 POST「无法连接到远程服务器」；UIA 状态「实时补译：已开启，但本机翻译服务未运行，暂不生效…」；fake 日志无新增 |
| 重新点「启动服务」（11:43:36，真实 UI） | 宿主自动重装：`h2:"object", wrapped:true, enabled:true, receipt:{ok:true,enabled:true,wrapped:true}, tokHash:"916c6cf2"`（≠ 旧 `e140dafd`），新会话缓存空、`requestsSent:0`；探针用**旧 token** 页面内 POST → **401**，响应体 `{"ok":false,"error":"unauthorized"}` | `/health` 200；fake 日志总行数保持 5（旧 token 请求未触达 Provider） |
| 勾选框 Off（11:44:35，服务仍运行；v2） | `h2:"undefined", wrapped:false`；页面内用旧 token `916c6cf2` POST → `status:0 "Failed to fetch"`（页面语义：服务端 404 未带 ACAO，CORS 失败；不等于 404 未发生） | 外部伪 token POST → HTTP **404** `未知路径：/h2/translate`；`settings.json` `RealtimeFallbackEnabled=false`；UIA 状态「实时补译：关…」 |
| 再勾选框 On（11:45:36，服务仍运行） | 新 `tokHash:"8b14e22b"`（第三个）；页面内用上一 token `916c6cf2` POST → **401** `{"ok":false,"error":"unauthorized"}`；新会话 `enabled:true, wrapped:true, requestsSent:0` | fake 日志仍无新增；UIA 状态「已接入当前 MV/MZ 宿主」 |
| 正常关闭运行时宿主（WM_CLOSE，11:45:50 左右；主窗口/服务仍开） | （页面已关闭，无法再探针） | 外部 POST（伪 token）→ **404** `未知路径：/h2/translate`；`/health` → **200**（本机服务仍在跑，仅 H2 端点因宿主关闭释放） |
| 正常关闭 GTBox 主窗口 → 停 fake/beacon 进程 | — | 进程 18880、5308、38272 均退出；监听端口 18971/18980/18990/19222 计数 0；无 `h2-real-host` user-data-dir 的 msedgewebview2 残留；隔离日志 `[11:43:10] 本机翻译服务已停止`（打印两行，见 §8） |

结论：**关闭设置即时拆页内桥并禁用端点；停服释放旧会话；重启服务轮换 token，旧 token 401；关闭宿主释放端点（404）；未见 token 复用或旧 token 继续可用。**

## 7. token / 日志无泄漏检查

- 对 `<root>\data\settings.json`、`<root>\logs\*`（含 `probe.jsonl`、`fake-openai.jsonl`、UIA 文本、stdout）与 `<root>\data\logs\gtbox-20261220.log` 扫描 `[0-9a-fA-F]{32,}`：**全部 0 命中**（没有任何 32/64 位 hex 形式 token/密钥）。
- `settings.json` 中与 token/实时补译相关的键仅 `RealtimeFallbackEnabled`（以及 UI 既有的 `Usage*Tokens*` 用量键、`MaxTokens`）；无 token/endpoint/script 字段。脚本运行期间 `settings.json` 仅写布尔开关（最终值 `true`，因最后一步重新开启并只关闭了宿主；隔离目录，非真实用户数据）。
- 全文件扫描 `X-GTBox-H2-Token|"token"|cfg\.token|sk-local`：日志 0 命中；settings 仅命中占位假 Key `sk-local-fake-not-a-secret`（非真实 Key、非 H2 token）。
- `probe.jsonl` 只含 `tokHash` 8 位 FNV 指纹（`e140dafd` → `916c6cf2` → `8b14e22b`）与 `oldHash` 8 位指纹，不写 `cfg.token` 原值；`oldtoken-result` 响应体只有 `{"ok":false,"error":"unauthorized"}`。UIA/gtbox 日志无脚本/token/原文正文（gtbox 日志只有启停通知与迁移提示）。
- 真实 Key/外网：未读取、未发送；所有请求仅 `127.0.0.1`（18971 GTBox 本机服务、18980 FakeOpenAi、18990 beacon、19222 尝试的 CDP 端口未监听）。FakeOpenAi 只收到 2 次文本请求（均为待测句），无其它外发。

## 8. 发现/观察（无已证实产品缺陷）

1. **CDP 环境变量未生效（验证方法障碍，不是已证实产品缺陷）**：`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS` 在本机该 WebView2 Runtime/SDK 组合下未出现在浏览器命令行，`/json` 不可达。若后续需要 CDP/网络抓包证据，需要在启动 WebView2 时显式传 `CoreWebView2EnvironmentOptions.AdditionalBrowserArguments`（需改产品代码/测试宿主，不在本任务写范围），或由主代理安排独立小宿主验证。本报告结论不依赖 CDP。
2. **停服日志重复一行**：11:43:10 隔离日志 `本机翻译服务已停止` 出现两次（11:43:10 两行）。推测 `StopServer` 被 UI 或关闭路径触发两次，无功能影响，未深入；H2 释放观察正确。
3. **关闭时页面内旧 token 检查得到 `Failed to fetch` 而非 404**：禁用状态下服务端 404 响应不带 CORS 头，页面 `fetch` 只能看到网络错误；外部 HTTP 客户端直测为 404。两者一致，不构成缺陷。
4. 运行至 `Scene_Title` 的日志/探针中无页面错误；H2 首次真实开启时 `receipt.wrapped=true`（无需等待重试）；两次实际翻译均只发 1 条原文、1 次请求、1 次回填，未重复发送/未额外调用 Provider。

## 9. 未验证项 / 限制（诚实声明）

1. **CDP 未打通**：无 `Runtime.evaluate`、无 DevTools 网络记录、无 WebView2 侧 HTTP 抓包；`/h2/translate` 的 HTTP 200 由 H2 客户端 `handleResponse` 仅在 `status===200 && ok===true` 才计 `responsesOk` 并 `applyNow` 的统计/回填结果反推，外部直测只覆盖 404（默认/关闭/关宿主）与页面内旧 token 401。服务端单次请求日志未直接记录 `/h2/translate` 200 行。
2. **未做自然游玩触发**：未点「新游戏」进入地图/事件/真实剧场对话、未翻页/选择/存读档；触发是在真实 MV 样本 `Scene_Title` 上创建真实 `Window_Message` 实例并手动调用真实 `startMessage()`，由探针驱动。真实 MV 正常消息窗流程（打字机、等待输入、翻页、`Window_Message` 与现有字典补丁/作弊面板共存、MPP_MessageEX 等插件）未在本任务验证。
3. **译文不是真实中文**：假 Provider 返回 `【译】`+原文回显；只证明回填/缓存/统计链路通，不证明真实翻译质量、真实 Provider 协议/计费/限流。
4. **被测二进制不是 1.87.8 安装版**：使用 Debug 1.87.7+4b63c26 exe（构建于 F28 等并行源码改动之前）与隔离数据；未运行 `H:\Game\Other\GTBox\GTBox.exe` 1.87.8，也未覆盖 F28 ExactOnly 并行改动。版本号/Release/签名未做。
5. **未验证多宿主并发接管**（后开接管旧宿主、旧页 401 后停发）、导航/重新注入时的 H2 释放、页面内 `__gtboxH2.dispose()` 与设置切换竞争、预算/限流（40 条/8000 字符等）满额行为；仅验证单宿主主路径与上述释放路径。
6. **截图未做视觉/OCR 核读**：本模型无图像输入、本机 modlens 无视觉 Provider；截图仅作为原图留档（大小/来源可复核），不作为文字结论的直接依据。
7. 未测试真实用户数据/旧版 settings 迁移（仅手工旧 JSON 逻辑在 1.87.7 报告已测）、未测 `--hosttest`（确认其三参构造不启用 H2，未用作证据）、未测真实外网/Freesound/真实 Key。

## 10. 交付物与复现

- 工具/脚本：`tools\quality-fixes-test\h2-real-host\`（`README.md`、`launch_gtbox.py`、`write_configs.py`、`patch_index.py`、`h2_probe.js`、`beacon_server.py`、`uia-dump.ps1`、`uia-act.ps1`、`win_close.py`、`shot_window.ps1`、`extract_probe.py`、`pick_lines.py`）。
- 证据（仓库内脱敏副本）：`tools\quality-fixes-test\h2-real-host\evidence\`：
  - `fake-openai.jsonl`（1089 字节；ready + seq1 + seq2 request/response）
  - `probe.jsonl`（244,689 字节，399 snap 全量 + 事件）与 `probe-key-events.jsonl`（49 行关键事件/状态跳变）
  - `gtbox-20261220.log`（1469 字节）
  - `uia-host-disabled-all.txt`、`uia-enabled.txt`、`uia-off2.txt`、`uia-after-stop.txt`、`uia-on3.txt`（UIA 阶段快照）
  - `h2-real-host-mv-realtime-top.png`（截图副本）
- 原始隔离环境（未清空，供复核）：`E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\`（`data`、`games\H2MvReal`、`logs`、`tools`；已被强制关闭的 GTBox/FakeOpenAi/beacon 进程均已退出）。
- 仓库改动范围：仅新增 `tools\quality-fixes-test\h2-real-host\` 与 `docs\evidence\p0-h2-real-host-1.87.9.md`、`docs\evidence\h2-real-host-mv-realtime-top.png`；未改产品源码/版本号，未 commit/push/Release/签名。
