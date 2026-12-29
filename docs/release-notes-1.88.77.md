# GTBox 1.88.77 发布说明（Round113，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T3-A 启动）**：MZ 原 exe CDP 注入路径（`ElectronHostController`）接入**悬浮层“修改”页快速修改器**（按钮 → `ElectronRuntimeSession.EvaluateStringAsync` → CDP `Runtime.evaluate` → `MvMzModifier` 脚本 → 状态回读 + 落盘日志）；新增 `--cdphosttest=<gameId>` 测试入口；`CdpClient` 接收循环增加断开原因日志。
产品提交：`610bdd6e`（T3-A 功能）→ `fce4b0ec`（CDP 断开诊断日志）；H 安装 `1.88.77+fce4b0ec51ac1183a32d5b7678ce4f4bb8708d67`。
上次 GitHub 推送：Round105（`a6400f84`）；下次推送节点：工作轮 Round115。

## 变更（1.88.77）

- `src/GTBox.Core/Runtime/ElectronRuntimeSession.cs`：新增 `EvaluateStringAsync(expression, timeoutMs=20000)` → `_cdp.EvaluateStringAsync`（CDP Runtime.evaluate，returnByValue），供悬浮层修改器在已附加页面执行 JS。
- `src/GTBox.App/ElectronHostController.cs`（MV/MZ 原窗口 CDP 注入宿主，也是产品“启动游戏后附加运行”所用类）：
  - 构造 `ConstructivistHostOverlayWindow` 时传入 `modifierExecute: ExecuteModifierAsync, modifierState: ReadModifierStateAsync`（此前只有 RGSS `NativeHostWindow` 接了修改器回调，MZ CDP 悬浮层“修改”页按钮不可用）。
  - `ExecuteModifierAsync(action)`：`MvMzModifier.BuildActionScript(action)` → `session.EvaluateStringAsync` → `MvMzModifier.ParseActionResult`；落盘日志 `MZ CDP 悬浮层修改器：<游戏>：<action> → 已执行（<message>；悬浮层按钮→ElectronHostController.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；失败 `WARN … 失败：…`；与其它动作共用 `_actionBusy` 串行。
  - `ReadModifierStateAsync()`：`MvMzModifier.BuildStateScript()` → `EvaluateStringAsync` → `ParseState`（等级/经验/游戏变速/已修改计数，经 CDP 回读真实游戏对象）。
  - `OverlayCheatText` 更新：说明“上方快速修改器按钮经 CDP 直接执行 + F8 游戏内面板”。
- `src/GTBox.App/Program.cs`：新增 `--cdphosttest=<gameId>`（与产品 LaunchAttach 相同的 `ElectronHostController(game, project)` → `Start()` 构造路径；供 UIA 真点悬浮层按钮验收；`GTBOX_HOSTTEST_TIMEOUT_SEC` 超时或悬浮层关闭后退出）。
- `src/GTBox.Core/Runtime/CdpClient.cs`：接收循环在服务器 Close 帧时记录 `CDP 连接被服务器关闭：status/desc`，异常时记录 `CDP 接收循环异常：<类型>：<消息>`（用于定位 MZ CDP 会话断开根因）。
- 版本号 bump 到 1.88.77（六文件）；Debug selftest **1783/1783**、H selftest **1782/1782** 不变。

## 真机验收（T3-A 首轮：Kingdom of Collars，MZ/NW.js 0.48.4，H 1.88.77；审计 `r257-t3-mz-cdp-modifier`）

- 环境：隔离 `GTBOX_DATA_DIR`/APPDATA/TEMP/USERPROFILE；`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；原游戏目录 `E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars`；GTBox 启动原 exe 带本机回环 CDP 端口（`--cdphosttest=<gameId>` 走产品 `ElectronHostController`），不写 `plugins.js`、不改游戏文件。
- `04:12:46` 作弊面板注入 `MZ CDP 作弊面板：Kingdom of Collars：已注入 作弊面板已注入（17168 字符）；F8 打开/关闭`；游戏窗口 `Chrome_WidgetWin_1`「Kingdom of Collars」832×663 @ (544,208,1376,871)；悬浮层展开 (1290,262,1354,306)→(924,262,1354,822)，点“修改”tab。
- 悬浮层 UIA 状态（宿主经 CDP `BuildStateScript` 回读）初始：`Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；按钮全部 enabled。
- 真实鼠标点击悬浮层按钮 → 状态回读 + 落盘日志（`run5`/`run6`）：

| 点击悬浮层按钮 | 状态（UIA，CDP 回读） | 落盘日志 |
|---|---|---|
| `2×` | `游戏变速 ×2 · 已修改 1 项` | `04:12:55 MZ CDP 悬浮层修改器：…：speed:2 → 已执行（游戏变速 ×2…）` |
| `1×` | `游戏变速 ×1 · 已修改 0 项` | `04:13:00 … speed:1 → 已执行（游戏变速 ×1…）` |
| `经验 +1000` | `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `04:13:05 … exp_1000 → 已执行（经验 +1000：Yuuki Lv.5…）` |
| `金币 + 满血` | 状态保持 Lv.5/EXP1,000/已修改1项 | `04:13:12 … preset_gold_full → 已执行（金币 +10000 · 全员满血…）` |
| `一键满级`（run5） | （执行后 CDP 已被远端断开，未见状态回读） | `04:13:10 … max_level → 已执行（已一键满级：Lv.99…）` |

- **发现阻塞缺陷（既有）**：MV/MZ 原窗口 CDP 会话在附加约 28–45 秒后断开（即使纯静置、无任何点击/UIA 也复现：`diag2` 在 24.86s 读取正常、静置后 70.8s 状态为空；数据日志 `04:34:24 WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.`；之后按钮报 `The WebSocket is in an invalid state ('Aborted') for this operation. Valid states are: 'Open, CloseReceived'`，悬浮层显示 `修改器状态不可用：The WebSocket is in an invalid state ('Aborted')…`）。**根因方向**：远端（NW.js/Chromium 游戏 DevTools 服务）异常关闭 WebSocket，非 GTBox 主动断开；导致本会话无法完成 `全部恢复默认`、满级后状态回读等后续动作。
- 因此本轮 T3-A **部分通过**：功能链路（悬浮层按钮→CDP→真实状态回读→落盘日志）已证实，但完整动作序列被 CDP 传输断开阻断，T3-A 尚未完成。

## 门禁与状态

- Debug selftest **1783/1783**（`selftest-debug\logs\selftest-20261230-042910.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-043829.log`）；H CLI bridge PID 14100 / `echo:h-r113` / exit 0 / 309ms。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（`r257-t3-mz-cdp-modifier\*-manifest-compare-after-round113.json`）；Kingdom of Collars 测试前后清单 **1753 文件 / 1,144,631,692B same=true**（`manifest-compare-after-round113.json`；期间一次按键尝试导致新增 `save/file0.rmmzsave`、`save/global.rmmzsave` 已删除还原，后续运行不再按游戏键）。
- H 安装 `1.88.77+fce4b0ec51ac1183a32d5b7678ce4f4bb8708d67`；E dist 保留 1.88.73–1.88.77 五版（移除 1.88.72，由 publish 脚本完成）；G/E 同步 clean；未 push（远端 main `a6400f84…`，下次工作轮 Round115）。

## 边界与下一步（Round114）

- 本轮只验收 Kingdom of Collars；未测 Going To The Caves NTR / 其它 MZ 样本；未做 MZ CDP 翻译全链路（T3-B）与 G4.1（T3-C）。
- **Round114 优先**：修复 MV/MZ 原窗口 CDP 会话断开——`CdpClient`/`ElectronRuntimeSession` 增加断线检测与重连（重连 `/json/list` 目标 → 重建 WS → 校验页面/注入状态是否仍在；页内 cheat/翻译脚本通常仍在），或查明 NW.js 远端关闭原因（对比独立 CDP 客户端/NW.js 版本行为）；修复后补完 `全部恢复默认`/`一键满级` 状态回读，再跑 Caves 样本与多轮暖/冷启动。
- 未 Release/未签名/未推送（Round115 节点）。
