# Round113 证据（注入主线，T3-A 启动）：MZ 原 exe CDP 注入路径接入悬浮层“修改”页快速修改器 + Kingdom of Collars 真机验收 + CDP 远端断开缺陷定位（1.88.77）

日期：2026-12-30 03:3x–04:4x（Asia/Shanghai）
轮次：Round 113（goal round 116；承接 Round112；非推送节点，下次推送工作轮 Round115）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r257-t3-mz-cdp-modifier`
版本：**1.88.77**（产品提交 `610bdd6e` → `fce4b0ec`；H 安装 `1.88.77+fce4b0ec51ac1183a32d5b7678ce4f4bb8708d67`）
性质：**注入主线**（T3-A：MZ 原 exe CDP 注入路径的 GTBox 悬浮层作弊/修改器，按“GTBox 软件 UI 真实点击 → 注入桥 → 真实状态回读”口径验收）。

## 1. 目标

Round112 计划：启动 T3-A——盘点 MZ CDP 模式悬浮层“修改”页是否有 CDP 执行/状态回读接线，缺则补，再做 Kingdom of Collars 真机验收。

## 2. 代码实现（1.88.77）

- `ElectronRuntimeSession.EvaluateStringAsync(expression, timeoutMs=20000)`：CDP `Runtime.evaluate`（returnByValue）。
- `ElectronHostController`（MV/MZ 原窗口 CDP 注入宿主；产品 LaunchAttach 路径 `MainViewModel.Runtime.cs:201` 使用的同一类）：
  - 构造悬浮层时传入 `modifierExecute: ExecuteModifierAsync, modifierState: ReadModifierStateAsync`（此前仅 RGSS `NativeHostWindow` 接了修改器回调；MZ CDP 路径悬浮层“修改”页无可用回调）。
  - `ExecuteModifierAsync(action)`：`MvMzModifier.BuildActionScript(action)` → `session.EvaluateStringAsync` → `ParseActionResult`；落盘 `MZ CDP 悬浮层修改器：<游戏>：<action> → 已执行（<msg>；悬浮层按钮→ElectronHostController.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；失败 `WARN …`；`_actionBusy` 串行。
  - `ReadModifierStateAsync()`：`MvMzModifier.BuildStateScript()` → `EvaluateStringAsync` → `ParseState`（Lv/EXP/MAX/游戏变速/已修改计数，经 CDP 从真实 `$gameParty` 等读回）。
  - `OverlayCheatText` 更新为“上方快速修改器按钮经 CDP 直接执行 + F8 游戏内面板”。
- `Program.cs`：新增 `--cdphosttest=<gameId>`（与产品 LaunchAttach 相同的 `new ElectronHostController(game, project)` → `Start()` 路径；UIA 真点悬浮层；`GTBOX_HOSTTEST_TIMEOUT_SEC` 超时/关闭悬浮层退出）。
- `CdpClient.ReceiveLoopAsync`：Close 帧/异常时写入 WARN 日志（定位断开根因；不改变行为）。
- 版本 1.88.77（六文件）；Debug selftest 1783/1783、H selftest 1782/1782。

## 3. 真机验收（Kingdom of Collars，MZ/NW.js 0.48.4，H 1.88.77；审计脚本 `mz_cdp_modifier_audit.py`）

### 3.1 环境
- 游戏：`E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars`（1753 文件 / 1,144,631,692B）；隔离 `GTBOX_DATA_DIR`、APPDATA/LOCALAPPDATA/TEMP/USERPROFILE、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；启动命令 `GTBox.exe --cdphosttest=6a38d4746262b5f7548dc70a771fae14`（产品 `ElectronHostController` → `ElectronRuntimeSession.StartAsync` 启动原 exe 带 `--remote-debugging-port` → `CdpClient`）。
- 结果目录：`run4`（引导遮挡导致点击无效的排查）、`run5`/`run6`（主验收）、`diag`/`diag2`（静置复现）、`work\data\logs\gtbox-20261230.log`、`work\evidence\ov-*.png`。

### 3.2 链路证据（run5/run6）
- `04:12:46`（run5）/`04:16:48`（run6）`MZ CDP 作弊面板：Kingdom of Collars：已注入 作弊面板已注入（17168 字符）；F8 打开/关闭`；游戏窗口 `Chrome_WidgetWin_1`「Kingdom of Collars」rect [544,208,1376,871]；悬浮层展开 [1290,262,1354,306]→[924,262,1354,822]；UIA 点“修改”tab。
- 初始状态（悬浮层 UIA，宿主经 CDP 回读）：`Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；按钮 一键满级/经验+1000/游戏变速 0.5×/1×/2×/4×/战斗失败/金币+满血/全开/我的日常★/+新建/切换全部独立开关/全部关闭/全部恢复默认 全部 enabled。
- 真实鼠标点击（UIA 元素中心）与回读：

| 步骤 | 点击悬浮层按钮（操作入口） | 状态回读（UIA 文本，CDP） | 落盘日志（data logs，run6） |
|---|---|---|---|
| 03 | `2×` | `游戏变速 ×2 · 已修改 1 项` | `04:16:57 MZ CDP 悬浮层修改器：…：speed:2 → 已执行（游戏变速 ×2…）` |
| 04 | `1×` | `游戏变速 ×1 · 已修改 0 项` | `04:17:02 … speed:1 → 已执行（游戏变速 ×1…）` |
| 05 | `经验 +1000` | `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `04:17:07 … exp_1000 → 已执行（经验 +1000：Yuuki Lv.5…）` |
| 06 | `金币 + 满血` | `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `04:17:12 … preset_gold_full → 已执行（金币 +10000 · 全员满血…）` |
| 07 | `全部恢复默认` | 失败：`修改器状态不可用：The WebSocket is in an invalid state ('Aborted')…` | `04:17:17 WARN … restore_default：…Aborted…` |
| run5 06 | `一键满级` | （执行后 CDP 已断，无状态回读） | `04:13:10 … max_level → 已执行（已一键满级：Lv.99…）` |

- run5 顺序为 2×→1×→经验+1000→一键满级；run6 顺序为 2×→1×→经验+1000→金币+满血→全部恢复默认→一键满级。两次均在约第 4 个动作后（附加后约 28–43 秒）CDP 断开。
- 清单：run5/run6/diag2 结束 `manifest same=true`（1753/1,144,631,692B）；`hostExit=0`，无残留进程。
- 排查记录：run4 因未设 `GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`，新手引导浮层截获点击（无任何“MZ CDP 悬浮层修改器”日志、状态不变）；设环境变量后点击生效。run4 期间曾向游戏窗口发送 ENTER 尝试进入新游戏，游戏自行产生 `save/file0.rmmzsave`、`save/global.rmmzsave`（manifest before 中不存在）；已删除这两个新文件与空 `save` 目录还原，后续运行不再向游戏发键、清单保持 same=true。

### 3.3 既有缺陷定位：MV/MZ 原窗口 CDP 会话约 28–45 秒后远端断开
- `diag2`（H 1.88.77+fce4b0ec，纯静置对照）：`04:33:56` 作弊面板注入完成；`04:33:56–04:34:2x` 状态回读正常（24.86s 事件读到 `Yuuki Lv.1…`）；此后不点击、不 UIA；70.8s 事件状态文本为空；数据日志 **`[04:34:24] WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.`**；随后点击 `2×`/`1×` 报 `The WebSocket is in an invalid state ('Aborted') for this operation. Valid states are: 'Open, CloseReceived'`。
- 结论：断开由**远端（NW.js/Chromium DevTools 服务）异常关闭 WebSocket**（无关闭握手）引起，非 GTBox 主动断开、非修改器动作触发（静置也复现）。断开后页内已注入脚本/F8 面板一般仍在运行，但宿主经 CDP 的状态回读/统计/快速修改器全部失效（`Aborted`）。
- 影响：本轮 T3-A **部分通过**（按钮→CDP→回读链路成立；完整动作序列被既有 CDP 传输缺陷阻断，`全部恢复默认`/满级后状态回读未完成）。

## 4. 门禁与状态

- Debug selftest **1783/1783**（`r257-t3-mz-cdp-modifier\selftest-debug\logs\selftest-20261230-042910.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-043829.log`）；H CLI bridge PID 14100 / `echo:h-r113` / exit 0 / 309ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（`*-manifest-compare-after-round113.json`）。
- H 安装 `1.88.77+fce4b0ec51ac1183a32d5b7678ce4f4bb8708d67`；E dist 保留 **1.88.73–1.88.77** 五版；G/E 同步 clean；未 push（远端 main `a6400f84c568523216a32fc67860ab730f0dab64`；下次工作轮 Round115）；共享任务无 in_progress。

## 5. 边界与下一步（Round114）

- 仅测 Kingdom of Collars；未测 Going To The Caves NTR 等其它 MZ 样本；未做 MZ CDP 翻译全链路（T3-B）、G4.1（T3-C）。
- **Round114 优先：修复 MV/MZ 原窗口 CDP 会话断开**——在 `CdpClient`/`ElectronRuntimeSession` 增加断线检测与重连（重新取 `/json/list` 目标 → 重连 WS → 校验页面/注入状态是否仍在、必要时重注入/重装作弊面板），或查明 NW.js 远端关闭原因（独立 CDP 客户端/版本对比）；修复后补完 `全部恢复默认`/`一键满级` 状态回读并跑 Caves 样本 + 冷/暖多轮。
- 证据目录：`r257-t3-mz-cdp-modifier\run5\mz-cdp-modifier-result.json`、`run6\mz-cdp-modifier-result.json`、`diag2\diag-idle-result.json`、`work\data\logs\gtbox-20261230.log`、`work\evidence\ov-*.png`、`manifest-compare-after-round113.json`。
