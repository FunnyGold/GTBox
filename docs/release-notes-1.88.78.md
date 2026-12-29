# GTBox 1.88.78 发布说明（Round114，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T3-A 完成首轮闭环）**：MV/MZ 原窗口 CDP 注入路径**断线自动重连**——修复 Round113 真机发现的“CDP WebSocket 约 28–45 秒后远端异常断开 → Aborted → 悬浮层修改器/状态回读/统计全部失败”缺陷；修后 Kingdom of Collars（冷/暖两轮）与 Going To The Caves NTR 均完整通过悬浮层“修改”页真机验收。
产品提交：`c1cc7df4`（自动重连）→ `c973c0fe`（正常取消不误报 WARN）；H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`。
上次 GitHub 推送：Round105（`a6400f84`）；下次推送节点：工作轮 Round115。

## 变更（1.88.78）

- `src/GTBox.Core/Runtime/CdpClient.cs`：新增 `IsOpen`（`_ws.State == Open`）；正常 Dispose/Stop 取消 `_cts` 时不再把 `TaskCanceledException` 记成“CDP 接收循环异常”WARN（真正远端异常仍记 WARN）。
- `src/GTBox.Core/Runtime/ElectronRuntimeSession.cs`：
  - `_cdp` 改为可替换；记录 `_wsUrl/_targetId`，会话启动/显式附加时保存页面 targetId。
  - `IsTransportFailure(ex)`：识别 `WebSocketException`/`ObjectDisposedException`/`IOException`/`InvalidOperationException`（WebSocket 状态错误或“CDP 连接已断开”）。
  - `TryReconnectAsync()`：重取 `http://127.0.0.1:{port}/json/list`（沿用启动时的页面校验：MV/MZ 仅本机 http/游戏目录 file/chrome-extension 页面 + 回环同端口 ws；Electron 走 `ElectronAttachDiscovery`；优先原 targetId 重连，Electron 显式附加不换页；MV/MZ 原 target 不在时接受通过校验的页面）→ 新建 `CdpClient` → `Runtime.enable`/`Page.enable` → 替换 `_cdp`，旧客户端释放，`ReconnectCount++`；最多等 10 次×400ms。
  - `WithReconnectAsync<T>`：传输失败 → 记 `CDP 连接已断开…尝试重连本机调试端口` → 重连成功记 `CDP 已自动重连（第 N 次）：<PageUrl>（端口）` → **重试原操作一次**。
  - `EvaluateRawAsync`/`EvaluateStringAsync`/`StatsAsync`/`ToggleAsync`/`ScreenshotAsync`/`InjectAsync`/`InjectCheatAsync` 内部 CDP 调用全部走重连助手（页面未重载时已注入的作弊面板/翻译 hooks/`__gtbGameSpeed`/`__gtbModOriginal` 保持，重连后按原逻辑继续；不重启游戏、不写游戏文件）。
- 版本号 bump 到 1.88.78；Debug selftest **1783/1783**、H selftest **1782/1782**。

## 真机验收（H 1.88.78+c973c0fe；`--cdphosttest=<gameId>` 走产品 ElectronHostController；隔离 data/APPDATA；`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；不写 plugins.js）

### A. Kingdom of Collars（MZ/NW.js 0.48.4，冷轮 `r114-mz-cdp-reconnect1` + 暖轮 `r114-mz-cdp-reconnect2`）
- 冷轮（H c1cc7df4）：`05:13:21` 作弊面板已注入 17168 字符；悬浮层“修改”页 UIA 初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；真实鼠标点击悬浮层按钮 → 状态回读（UIA 文本=宿主经 CDP 读回）+ 落盘日志：

| 点击悬浮层按钮 | 状态回读 | 落盘日志 |
|---|---|---|
| `2×` | `游戏变速 ×2 · 已修改 1 项` | `05:13:29 … speed:2 → 已执行（游戏变速 ×2…）` |
| `1×` | `游戏变速 ×1 · 已修改 0 项` | `05:13:34 … speed:1 → 已执行（游戏变速 ×1…）` |
| `经验 +1000` | `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `05:13:39 … exp_1000 → 已执行（经验 +1000：Yuuki Lv.5…）` |
| `金币 + 满血` | `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `05:13:44 … preset_gold_full → 已执行（金币 +10000 · 全员满血…）` |
| （远端断开→自动重连） | — | `05:13:47 WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.` → `WARN CDP 连接已断开（…Aborted…），尝试重连本机调试端口 57512…` → `INFO CDP 已自动重连（第 1 次）：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 57512）` |
| `全部恢复默认` | `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项` | `05:13:49 … restore_default → 已执行（已恢复默认（速度×1、作弊开关关闭、原始等级/经验）…）` |
| `一键满级` | `Yuuki Lv.99 · EXP 2,547,133 / MAX 99 · 游戏变速 ×1 · 已修改 1 项` | `05:13:54 … max_level → 已执行（已一键满级：Lv.99…）` |

- 暖轮（H c973c0fe，`r114-mz-cdp-reconnect2`）：`05:25:24` 注入；同样动作顺序，`05:25:52` 远端断开 → 自动重连（第 1 次，端口 50231）→ `restore_default` 状态回读 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`、`max_level` → `Yuuki Lv.99 · EXP 2,547,133 / MAX 99 · 已修改 1 项`；正常关闭后不再出现 TaskCanceled WARN；两轮均 `hostExit=0`、无残留进程、Kingdom 清单 **1753 文件 / 1,144,631,692B same=true**（`manifest-compare-after-round113.json` 冷轮与暖轮均同）。

### B. Going To The Caves NTR（MZ/NW.js 0.48.4，`r114-mz-cdp-reconnect-caves1`，H c1cc7df4）
- `05:15:47` 作弊面板已注入 17168 字符；UIA 初始 `Takahiro Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；日志 `05:15:56/05:16:01/05:16:06/05:16:11` speed:2→speed:1→exp_1000（`Takahiro Lv.5`）→preset_gold_full；`05:16:15` 远端断开→自动重连（端口 57777）→ `05:16:16 restore_default`（回读 `Takahiro Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`）→ `05:16:21 max_level`（回读 `Takahiro Lv.99 · EXP 2,547,133 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 1 项`）；`hostExit=0`、无残留；清单 **4726 文件 / 4,435,445,399B same=true**（全量 size+mtime；js/、data/、根目录文件另做 sha256 哈希子集；`manifest-compare-after-round113.json`）。

> 说明：远端（NW.js/Chromium DevTools）仍会约每 ~28–45 秒异常关闭一次 WebSocket（未改游戏/NW.js，属既有远端行为）；本轮在 GTBox 侧以透明重连化解——单次动作/状态读取遇到断开会自动重连后重试成功，日志可见重连记录，未发现重连后页内状态丢失（`__gtbModOriginal`、`__gtbGameSpeed`、作弊面板均在）。

## 门禁与状态

- Debug selftest **1783/1783**（`r258-t3-mz-cdp-reconnect\selftest-debug\logs\selftest-20261230-052031.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-052829.log`）；H CLI bridge PID 20592 / `echo:h-r114` / exit 0 / 299ms。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（`r258-t3-mz-cdp-reconnect\*-manifest-compare-after-round114.json`）。
- H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`；E dist 保留 **1.88.74–1.88.78** 五版（移除 1.88.73）；G/E 同步 clean；未 push（远端 main `a6400f84c568523216a32fc67860ab730f0dab64`；下次工作轮 Round115）。

## 边界

- 两样本验收均在标题画面（默认队伍 `Yuuki`/`Takahiro` 已在 `$gameParty`）下进行，未进入新游戏/地图；未测战斗失败/独立开关/预设（我的日常★）等其余按钮；未做 MZ CDP 翻译全链路（T3-B）与 G4.1（T3-C）。
- 远端断开根因未除（NW.js 侧）；自动重连属 GTBox 侧兜底，若远端长期不可达（`/json/list` 失败 ≥10 次）则按原错误抛出并记日志。
- 未 Release/未签名/未推送（Round115 节点）。
