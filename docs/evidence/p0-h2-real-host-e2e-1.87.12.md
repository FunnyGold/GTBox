# P0 H2 真实宿主深验：自然新游戏/开场事件回填与多宿主接管（task-59，1.87.12 周期）

- 任务：`task-59`（接续 task-53 / `p0-h2-real-host-1.87.9.md`）；执行者 `h2-real-host-e2e`；窗口 2026-12-20 14:48–15:28（Asia/Shanghai）。
- 工作副本 `E:\Downloads\DeepSeek\GTBox`（HEAD `ad4f035` 基线，其它 agent 仍有并行改动）；隔离环境沿用 `E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\`。
- 结论（按优先级）：
  1. **自然游玩路径：完成。** 真实 WebView2 `RuntimeHostWindow` 中，在真实 `Scene_Title` 调用真实 `SceneManager._scene.commandNewGame()`（新游戏命令入口由探针调用，**非键鼠点击**）→ 约 1 秒后进入真实 `Scene_Map`（`mapId=4`，玩家位于 (1,1)，`interpreterRunning=true`）→ **样本自带**的开场自动事件（`Map004` EV001，`trigger=3` autorun）被真实事件解释器自然执行 → 真实引擎自建 `Scene_Map._messageWindow` 自然显示「请输入主角的名字。」→ H2 在约 250–500ms 后回填为「【译】请输入主角的名字。」（`applied=1,restarts=1,responsesOk=1,providerTokens=165`），假 Provider 收到该原文。**本次未修改 Map004 或添加任何事件**；`rpg_windows.js` 一行未改，样本自带的 MPP_MessageEX 等 30+ 插件保持启用。**未手动 `new Window_Message`**。
  2. **多宿主接管：部分完成。** 同一 GTBox 打开 A、B 两个运行时宿主（两个隔离库条目，指向同一隔离 MV 副本）：A token 指纹 `92bb318b`，B 接管后 token 指纹 `ab8a5e04`（不同）；B 自然开场消息同样触发假 Provider 并 `applied=1`；A 旧 token 被探针在页面内复测 → **HTTP 401 `{"ok":false,"error":"unauthorized"}`**。关闭 B 后：外部 POST `/h2/translate` → **404**；A 旧页仍保留旧 `__gtboxH2` 对象（`enabled:true, wrapped:true, tokHash:92bb318b`），旧 token 复测为网络错误（404 无 CORS），**A 不会自动恢复/重装**（确认旧窗需重注入这一已知限制的直接证据；设置开关重装后的恢复未测）。导航/重载接管未测。
  3. **预算/限流：未验证。** 没有达到每会话请求/字符预算或服务端 UsageLedger 预算；无客户端 `blockedBudget`/`clientBudgetExhausted` 或服务端 `budget_exhausted` 观测数据。

## 1. 被测二进制与会话

| 项 | 值 |
|---|---|
| 被测程序（已重建） | Debug `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`，2026-12-20 14:25:18；WebView2 命令行 `--webview-exe-version=1.87.11+3b38724…` |
| GTBox.exe SHA-256 | `9884CFACEFA02D0EC15D1D60CC5742BB485FB7E67318A210C430EBCE729BBD42`（195,072 B；运行前后一致） |
| GTBox.dll SHA-256 | `FB3C22315DF40324EF3D965FF392570426B2A0F09A9A32E0A522A90B65D83CD6`（2,236,928 B；运行前后一致） |
| GTBox.Core.dll SHA-256 | `F2069A4260E5B32A7598584BA2C349926E8931D4E456E02CDB031486BB95A89D`（1,885,696 B；运行前后一致） |
| 已装 H（未运行） | `H:\Game\Other\GTBox\GTBox.exe` 72,028,650 B，14:37:30，SHA-256 `6BD9577BAD853CE621B120F735C9F90084986BE9AFBC9D9CC1DF0A8C1583B7D8`；本报告不涉及该二进制 |
| 隔离目录 | `<root>\data`（`GTBOX_DATA_DIR`）；FakeOpenAi 仅 `127.0.0.1:18980`（本轮 `--delay 150`）；beacon 仅 `127.0.0.1:18990`；本机翻译服务 `127.0.0.1:18971`；未访问外网/真实 Key/真实 H 数据 |
| fixture 现状 | `games\H2MvReal` 为 task-53 的隔离 MV 1.6.2 样本副本（去 audio/movies）；`www\js\rpg_windows.js` SHA-256 `B13AF49DBB1AC2AD1754A7E2838510D297D1A47E9D89125B3A880B6E72D3D264` 未改；`www\data\Map004.json` **未修改**；`www\index.html` 仅探针 `<script>` 一行（本轮先指 `js/h2_probe_natural.js`，多宿主轮指 `js/h2_probe_multi.js`）；探针均为测试用注入脚本，不属于产品 |
| 探针原则 | 页面内脚本只记录状态并经本机 beacon 回传（不写 token 原文，只写 `tokHash=fnv32(token)` 8 位指纹）；多宿主轮命令通道 `/cmd` 只读 `logs\cmd.json`，页面执行"用自己的 token 复测/触发"并上报状态码 |

## 2. 自然游玩路径证据（已归档 `tools\quality-fixes-test\h2-real-host\evidence-run2-natural\`）

运行 1（14:53–14:55，GTBox PID 20948，探针 `h2_probe_natural.js`，**无任何新 `Window_Message`、无任何地图改动**）：

| 本地时间 | 探针事件 | 关键数据 |
|---|---|---|
| 14:54:15.xxx | `newgame-call` | `scene:"Scene_Title"`, `receipt:{ok:true,enabled:true,wrapped:true}`, `via:"SceneManager._scene.commandNewGame()"`, 此前 `stats.requestsSent:0` |
| 14:54:16 | `scene-changed` | `scene:"Scene_Map"`, `mapId:4`, `px:1, py:1`（真实新游戏流程由 `DataManager.setupNewGame()` 进入样本起始地图 `System.startMapId=4`） |
| 14:54:18（ms 5251） | `msgwin-text` | `msgWinText:"请输入主角的名字。"`，`msgAll:"请输入主角的名字。"`，`scene:"Scene_Map"`, `interpreterRunning:true`, `msgWindow:true`；`stats:{looked:1,queued:1,requestsSent:1,responsesOk:0,applied:0,restarts:0,requestsInFlight:1,charsSent:9}` |
| 14:54:18.791→.983（fake） | 假 Provider 日志 | `seq:1 request texts:["请输入主角的名字。"]`, `langLine:"源语言：日语；目标语言：简体中文"`；`response elapsedMs:193, promptTokens:110, completionTokens:55, totalTokens:165` |
| 14:54:19（ms 5751） | `msgwin-text` | `msgWinText:"【译】请输入主角的名字。"`；`msgAll` 仍为原文「请输入主角的名字。」（翻译只改窗口文本，不改 `$gameMessage`）；`stats:{requestsSent:1,responsesOk:1,restarts:1,applied:1,cacheHits:1,providerTokens:165,failures:0,lastError:""}` |
| 14:54:27 / 14:55:00 | 稳态与 `natural-end` | `scene:"Scene_Map"`, `msgWindow:true`, `msgWinOpen:255, msgWinVisible:true`, `msgWinText:"【译】请输入主角的名字。"`；`stats` 保持 `looked:1,sent:1,ok:1,applied:1`，无重复请求；页面无 error/console-error |

说明：

- 开场事件是真实样本 `www\data\Map004.json` 的 `EV001`（位于 (1,1)，`pages[0].trigger=3` 自动执行，列表含真实 `EventCommand 101/401`），进入地图后由 `Game_Map`→`Game_Event.checkEventTriggerAuto()`→`Game_Interpreter` 自然执行；显示窗口是真实 `Scene_Map` 自己创建的 `_messageWindow`（MV 1.6.2 `rpg_windows.js` + 样本启用的 MPP_MessageEX 等插件），H2 外层包装的是这个真实 `Window_Message.prototype.startMessage`。探针只调用 `commandNewGame()` 并观察，**没有调用 `new Window_Message`、没有直接调用 `startMessage()`、没有改地图数据**。
- 限定：`commandNewGame()` 由探针脚本调用（等价于点击标题「新游戏」命令），不是真实鼠标/键盘点击；对话停在开场文本「请输入主角的名字。」，未做真实姓名输入/后续剧情对话/翻页选择。
- 该样本是汉化后的中文版：原文是中文「请输入主角的名字。」，源语言设置 ja 的 `sourcePattern` 含汉字因此仍被 H2 视为未命中并送翻；假 Provider 返回 `【译】`+原文回显，**不是真实中文译文**。
- 运行 2（多宿主轮，GTBox PID 15748）重新打开 A 时同样自然触发并回填：`tokHash:92bb318b`，14:59:45 `newgame-call`（ms 2006）→ 14:59:46 `Scene_Map`（ms 3012）→ 14:59:48 原文 `msgwin-text`（ms 5001, sent=1, ok=0）→ 约 250ms 后 `【译】请输入主角的名字。`（ms 5251, sent=1, ok=1, applied=1）；fake seq1 14:59:48.390 收原文，198ms 响应（证据在 `evidence-run2-multi\`）。
- 截图：`docs\evidence\h2-real-host-e2e-natural-message.png`（14,145 B，1280×860 原图；本模型无图像输入，未目视/OCR 核读；画面文字结论以页面探针 `msgWinText`/`msgAll` 为准）。

## 3. 多宿主接管证据（已归档 `evidence-run2-multi\`）

准备：隔离 `library.json` 增加第二隔离库条目 `h2-mv-real-b`（与 A 指向同一隔离副本 `H2MvReal`，各自 `projects\h2-mv-real*.project.json` 均有 1 条种子译文使现有字典补丁可装）；`settings.json` 中 `RealtimeFallbackEnabled=true`、Provider 仍指本机 FakeOpenAi；经真实 UIA 点击卡片 A 与卡片 B 的「注入运行」按钮分别打开两个独立 `GTBox · H2 Real Host MV Sample` / `… Sample B` 窗口（`uia-cardbutton.ps1`）。

| 步骤 | 证据 |
|---|---|
| 打开 A | 探针 nonce `y5k591-x8yk`：`tokHash:92bb318b`，`h2:"object", enabled:true, wrapped:true`，自然开场原文→`【译】…`，`applied:1` |
| 打开 B（第二个宿主，15:23:45） | 新窗口/新页面 nonce `3s9q26-s5j9`，`tokHash:ab8a5e04`（≠ A `92bb318b`）；`h2-change` Scene_Title ms 2000 已 `h2:object wrapped:true receipts ok/enabled/wrapped:true`，即 B 安装时已接管当前 H2 会话 |
| B 自然流程 | `newgame-call` Scene_Title ms 2000 → `scene-changed` Scene_Map ms 3015 → `msgwin-text:"请输入主角的名字。"` ms 5001（`sent=1, ok=0`）；fake `seq:2` 15:23:50.181 收到 `texts:["请输入主角的名字。"]`，15:23:50.333 响应 `elapsedMs:151,totalTokens:165`；B `natural-end` ms 62001 `stats:{requestsSent:1,responsesOk:1,applied:1,restarts:1,cacheHits:1}`（B 的中间译文 `msgwin-text` 跳变未被探针采到，`applied=1/cacheHits=1` 与 fake seq2 证明其回填；A 轮则直接采到了 `【译】…` 文本） |
| A 旧 token 复测（B 打开期间，15:26:41） | 经 `/cmd` 令 A 页面用自己持有的旧 token POST 本机 `/h2/translate`：`cmd-result nonce=y5k591-x8yk tokHash=92bb318b status:401 body:{"ok":false,"error":"unauthorized"}`。该复测是探针直接 fetch，不经过 H2 客户端队列，因此 A `stats.authFailed` 仍显示 False（未观察 H2 客户端自身再次发消息后的自动停发） |
| 正常关闭 B（WM_CLOSE，15:27 左右） | B 窗口消失；外部伪 token `POST /h2/translate` → **404** `未知路径：/h2/translate`（此时 GTBox 主窗口与宿主 A 仍开，服务 18971 仍在） |
| 关闭 B 后 A 状态（15:27:39） | A 页面仍为 `scene:"Scene_Map", msgWinText:"【译】请输入主角的名字。"`，`h2:"object", enabled:true, wrapped:true, tokHash:"92bb318b"`（旧页对象未被拆除；释放在服务端，B 的 Release 只清当前会话/禁用 H2Options，未通知/重装 A）。A 页面内用旧 token 复测 → `status:0, "Failed to fetch"`（服务端 H2 已禁用返回 404 且无 CORS 头，页面 fetch 表现为网络错误；外部 HTTP 客户端直测为 404） |
| A 是否自动恢复 | 未恢复：关闭 B 后 A 仍是旧的失效 token/对象，直到设置切换或重注入；**通过设置开关或重载让 A 重新安装/轮换 token 的恢复路径本轮未测**（task-53 已测单宿主关开设置重装）。导航/返回标题/浏览器 reload 接管本轮**未测** |

## 4. 预算/限流：未验证

- 本轮未执行 41 条以上原文或长字符累积测试；未观测 `blockedBudget>0`、`blockedQueue>0`、`clientBudgetExhausted:true`、`serverBudgetExhausted:true` 或服务端 `budget_exhausted`/429。
- 因此「达到预算后原文保留、停止发请求、cached 仍可用」本轮没有真机证据，仍需后续补测。
- 多宿主/多请求统计中 `failures` 均为 0、`blockedBudget` 均为 0（仅证明未触限，不证明限额行为正确）。

## 5. 未验证/限制汇总

1. 未用真实鼠标/键盘点标题「新游戏」或按键推进剧情；`commandNewGame()` 与 `Scene_Map` 开场显示均由真实引擎执行、由探针触发/观察。
2. 对话文本是样本自带汉化后的中文开场文本「请输入主角的名字。」；假 Provider 仅回显 `【译】` 前缀，不是实际中文翻译质量。
3. 多宿主：只验证了 A/B 各自自然开场 1 次回填、B 接管 token 轮换、A 旧 token 401、关 B 后端点 404、A 旧页不自动恢复；未验证 H2 客户端在 A 再次自然发消息时 `authFailed` 停发行为，未验证 A 经设置重装/重注入后恢复，未验证第三宿主/交替接管/同时关闭顺序。
4. 导航/重载接管、预算/限流均未验证（见 §4）。
5. CDP 仍不可用（沿用 task-53 结论，未重试）；观测仍来自隔离 fixture 探针回传；`/h2/translate` 200 由 H2 客户端计数/回填与假 Provider 日志反推，无 WebView2 抓包。
6. 截图未做目视/OCR 核读。

## 6. 清理与交付物

- 清理：本轮启动的 GTBox PID 20948（自然轮，已正常关闭）、15748（多宿轮，已 WM_CLOSE + 强制清理）、FakeOpenAi PID 42004/30464、beacon PID 36328/30852 均已退出；端口 18971/18980/18990/19222 无监听；无残留 `h2-real-host` WebView2 进程。
- 仓库新增/更新范围：本报告、`docs\evidence\h2-real-host-e2e-natural-message.png`、`tools\quality-fixes-test\h2-real-host\` 下新增脚本与证据目录 `evidence-run2-natural\`（自然轮 fake 日志、probe.jsonl、gtbox 日志、UIA、截图副本）、`evidence-run2-multi\`（多宿主 fake 日志、probe.jsonl、cmd.json、UIA）。未改产品源码/版本号，未 commit/push/Release/签名。
- 新脚本：`h2_probe_natural.js`（自然新游戏观测探针）、`h2_probe_multi.js.tpl`（含命令通道的多宿主探针模板，`__PROBE_TAG__` 占位）、`beacon_server_cmd.py`（带 `/cmd` 通道的本机 18990 记录服务）、`uia-cardbutton.ps1`（按卡片标题点「注入运行」）、`add_second_game.py`、`inspect_map2.py`、`inspect_startmap.py`。
- 隔离环境原件保留在 `<root>\logs-natural-run\` 与 `<root>\logs\`，审计目录 `tools\` 下同名脚本可复核。
