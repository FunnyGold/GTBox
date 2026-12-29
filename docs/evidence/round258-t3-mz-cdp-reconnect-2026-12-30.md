# Round114 证据（注入主线，T3-A 完成首轮闭环）：MV/MZ 原窗口 CDP 断线自动重连 + Kingdom of Collars（冷/暖）+ Going To The Caves NTR 悬浮层修改器真机通过（1.88.78）

日期：2026-12-30 04:46–05:4x（Asia/Shanghai）
轮次：Round 114（goal round 117；承接 Round113；非推送节点，下次推送工作轮 Round115）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r258-t3-mz-cdp-reconnect`
版本：**1.88.78**（产品提交 `c1cc7df4` → `c973c0fe`；H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`）
性质：**注入主线（T3-A）**：修复 Round113 真机定位的既有缺陷（MV/MZ 原窗口 CDP WebSocket 约 28–45 秒后远端异常断开 → `Aborted` → 悬浮层修改器/状态回读全部失效）；口径不变：悬浮层“修改”页按钮真实点击 → 宿主注入桥 → 真实状态回读。

## 1. 实现（1.88.78，`c1cc7df4` → `c973c0fe`）

- `CdpClient`：新增 `IsOpen`；正常 Dispose/Stop 取消 `_cts` 时不再把 `TaskCanceledException` 记为“CDP 接收循环异常”WARN（真正远端异常仍记 WARN）。
- `ElectronRuntimeSession`：`_cdp` 可替换；保存 `_wsUrl/_targetId`（StartAsync/ConnectExistingAsync 记录 targetId 并传入构造）；`IsTransportFailure(ex)` 识别 `WebSocketException`/`ObjectDisposedException`/`IOException`/WebSocket 状态 InvalidOperationException；`TryReconnectAsync()` 重取 `http://127.0.0.1:{port}/json/list`（沿用启动校验：MV/MZ 仅本机 http/游戏目录 file/chrome-extension 页面 + 回环同端口 ws；Electron 走 `ElectronAttachDiscovery`；优先原 targetId，Electron 显式附加不换页；MV/MZ 原 target 不在时接受通过校验的页面）→ 新建 `CdpClient` → `Runtime.enable`/`Page.enable` → 替换 `_cdp`、释放旧客户端、`ReconnectCount++`（最多 10 次×400ms）；`WithReconnectAsync<T>` 在传输失败时记 `CDP 连接已断开…尝试重连本机调试端口`、重连成功记 `CDP 已自动重连（第 N 次）：<PageUrl>（端口）` 并重试原操作一次；`EvaluateRawAsync/EvaluateStringAsync/StatsAsync/ToggleAsync/ScreenshotAsync/InjectAsync/InjectCheatAsync` 全部走重连助手。
- 版本 1.88.78（六文件）；Debug selftest 1783/1783、H selftest 1782/1782。

## 2. 真机验收 A：Kingdom of Collars（MZ/NW.js 0.48.4）

环境：H 1.88.78，`--cdphosttest=6a38d4746262b5f7548dc70a771fae14`（产品 `ElectronHostController` 路径），隔离 `GTBOX_DATA_DIR`/APPDATA/TEMP/USERPROFILE，`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`，不写 plugins.js；`E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars`（1753 文件/1,144,631,692B）。

### 2.1 冷轮 `r114-mz-cdp-reconnect1`（H `1.88.78+c1cc7df4…`；审计 `run1\mz-cdp-modifier-result.json`）
- `05:13:21` `MZ CDP 作弊面板：Kingdom of Collars：已注入 作弊面板已注入（17168 字符）；F8 打开/关闭`；游戏窗口 `Chrome_WidgetWin_1`「Kingdom of Collars」rect [544,208,1376,871]；悬浮层展开 [1290,262,1354,306]→[924,262,1354,822]；UIA 初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`。
- 真实鼠标点击悬浮层“修改”页按钮 → 状态回读（UIA 文本，宿主经 CDP 读回）+ 落盘日志：

| 步骤 | 按钮（操作入口） | 状态回读 | 落盘日志 |
|---|---|---|---|
| 1 | `2×` | `游戏变速 ×2 · 已修改 1 项` | `05:13:29 … speed:2 → 已执行（游戏变速 ×2…）` |
| 2 | `1×` | `游戏变速 ×1 · 已修改 0 项` | `05:13:34 … speed:1 → 已执行（游戏变速 ×1…）` |
| 3 | `经验 +1000` | `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `05:13:39 … exp_1000 → 已执行（经验 +1000：Yuuki Lv.5…）` |
| 4 | `金币 + 满血` | 保持 `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `05:13:44 … preset_gold_full → 已执行（金币 +10000 · 全员满血…）` |
| — | （远端断开→自动重连） | — | `05:13:47 WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.` → `WARN CDP 连接已断开（The WebSocket is in an invalid state ('Aborted')…），尝试重连本机调试端口 57512…` → `INFO CDP 已自动重连（第 1 次）：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 57512）` |
| 5 | `全部恢复默认` | `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项` | `05:13:49 … restore_default → 已执行（已恢复默认（速度×1、作弊开关关闭、原始等级/经验）…）` |
| 6 | `一键满级` | `Yuuki Lv.99 · EXP 2,547,133 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 1 项` | `05:13:54 … max_level → 已执行（已一键满级：Lv.99…）` |

- `hostExit=0`，无残留进程；Kingdom 清单 **1753/1,144,631,692B same=true**（`manifest-compare-after-round113.json`）。

### 2.2 暖轮 `r114-mz-cdp-reconnect2`（H `1.88.78+c973c0fe…`；审计 `run2\mz-cdp-modifier-result.json`）
- `05:25:24` 注入 17168 字符；初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；`05:25:32/37/42/47` 日志 speed:2 → speed:1 → exp_1000（Lv.5/EXP1,000/已修改1项）→ preset_gold_full；`05:25:52` 远端断开 → 重连（第 1 次，端口 50231）→ `restore_default` 回读 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项` → `max_level` 回读 `Yuuki Lv.99 · EXP 2,547,133 / MAX 99 · 已修改 1 项`；正常关闭后不再有 TaskCanceled WARN；`hostExit=0`、无残留；清单 same=true。

## 3. 真机验收 B：Going To The Caves NTR（MZ/NW.js 0.48.4；`r114-mz-cdp-reconnect-caves1`，H `1.88.78+c1cc7df4…`）

- 数据目录 `work-caves\data`，`--cdphosttest=0002976aff99d08fb5cb6c477c1bca56`；`05:15:47` `MZ CDP 作弊面板：Going To The Caves NTR：已注入 作弊面板已注入（17168 字符）；F8 打开/关闭`；悬浮层展开 [1834,54,1898,98]→[1468,54,1898,614]；UIA 初始 `Takahiro Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`。
- 真点悬浮层按钮：`2×`→`游戏变速 ×2 · 已修改 1 项`（`05:15:56` 日志）；`1×`→`×1·已修改0项`（`05:16:01`）；`经验 +1000`→`Takahiro Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项`（`05:16:06`）；`金币 + 满血`→日志 `preset_gold_full → 已执行（金币 +10000 · 全员满血…）`（`05:16:11`）；`05:16:15` 远端断开 → 自动重连（端口 57777）→ `05:16:16 restore_default`→回读 `Takahiro Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；`05:16:21 max_level`→回读 `Takahiro Lv.99 · EXP 2,547,133 / MAX 99 · 已修改 1 项`。
- `hostExit=0`、无残留；清单 **4726 文件 / 4,435,445,399B same=true**（全量 size+mtime；`js/`、`data/`、根目录文件另做 sha256 哈希子集；`manifest-compare-after-round113.json`）。

## 4. 门禁与状态

- Debug selftest **1783/1783**（`selftest-debug\logs\selftest-20261230-052031.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-052829.log`）；H CLI bridge PID 20592 / `echo:h-r114` / exit 0 / 299ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（`r258-t3-mz-cdp-reconnect\*-manifest-compare-after-round114.json`）。
- H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`；E dist 保留 **1.88.74–1.88.78** 五版（移除 1.88.73）；G/E 同步 clean；未 push（远端 main `a6400f84c568523216a32fc67860ab730f0dab64`；下次工作轮 Round115）；共享任务无 in_progress。

## 5. 边界与下一步（Round115 = 推送节点）

- 验收在标题画面默认队伍下进行（未进入新游戏/地图）；未测 战斗失败/独立开关/预设（我的日常★）等按钮；未做 MZ CDP 翻译全链路（T3-B）、G4.1（T3-C）。
- 远端断开根因未除（NW.js/Chromium 侧约 28–45 秒异常关闭 WS）；GTBox 侧自动重连兜底已真机验证（每轮均在第 4 动作后断开并透明重连继续完成剩余动作）。
- **Round115 计划（推送节点）**：①G/E clean、ff 同步、`git ls-remote` 核对（远端 main 仍 `a6400f84…`）后从 E 镜像 `origin main` **推送**（上次 Round105；含 1.88.72–1.88.78 提交范围），不擅自 Release/签名；②继续 T3-A 补漏（仅测按钮、翻译全链路 T3-B）、T3-C G4.1 启动；③文档/目标/路线图/计划更新。
