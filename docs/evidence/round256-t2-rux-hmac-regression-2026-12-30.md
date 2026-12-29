# Round112 证据（注入主线，T2 收尾回归 + T3 规划）：rux（RGSS300）/HeNTeRia 在 1.88.76 HMAC 认证探针下回归（1.88.76，无产品改动）

日期：2026-12-30 03:0x–03:3x（Asia/Shanghai）
轮次：Round 112（goal round 115；承接 Round111；非推送节点，下次推送工作轮 Round115）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r256-t2-rux-hmac-regression`
版本：产品保持 **1.88.76**（无代码改动；H 安装 `1.88.76+2ef6675da965506238481543f3d974fc9874bb1e`）；G/E 文档提交见文末。
本轮性质：**注入主线（T2 收尾回归）**：在 HMAC 认证探针（`833FCD38…`）上复跑 rux（RGSS300.dll）与 HeNTeRia，补齐 Round111 未重跑的两种游戏；并产出 T3（MZ CDP + G4.1）规划（§4）。口径不变：作弊必须经 GTBox 悬浮层 UI 按钮 → 宿主注入桥 → 回读真实状态；F8/脚本安装不计入。

## 1. 目标

Round112 计划：① rux（RGSS300）在 1.88.76 认证探针下复跑（悬浮层修改器/标题回归）；② HeNTeRia 回归；③ T2 收尾/边界；④ T3（MZ CDP + G4.1）规划；⑤ Round115 推送准备。

## 2. rux 回归（`r112-rux-hmac`，H 1.88.76，inject=1，无脚本安装）

脚本：`r256-t2-rux-hmac-regression\rux_embed_overlay_hmac_audit.py`（基于 Round110 `r253` 脚本改造：独立 RGSSEval 回读改为 **悬浮层 UIA 状态文本**解析，因为认证会话后外部旧入口被禁用；导航仍为真实按键，**移除 fallback 夹具**）。审计输出：`r256-t2-rux-hmac-regression\run\rux-hmac-overlay-result.json`、`run\ov-*.png`、`run\*.json`（UIA）、`rux-hmac.out.txt`；宿主数据 `...\data\rux-h18725-r112-rux-hmac\`。

- 归属/注入：`gamePid=32192`；探针模块 **`GTBoxRgssProbe32-833FCD383330.dll`**（base 240320512，即新 HMAC 探针 833FCD38…）；日志 `03:11:37 注入桥：探针已附加（gameHwnd=0x1016C2，RGSS300/301 双库探针，HMAC-SHA256 会话 6d802900c05365a2）` → `03:12:08 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）`；首帧等待 `15061ms` luma=126.2。
- **负向认证测试**：外部直接调旧 `GTBoxRgssRun('1+1')` → `wait=0, rc=-2013`（认证会话已建立，旧入口禁用）。说明：认证后外部 audit 不能再直接 RGSSEval 读/写 marker（设计目标）；真实状态读回改为悬浮层 UIA 状态文本（由宿主经认证 Eval 回读）。
- 导航：真实按键 UP+ENTER 进新游戏（`navFallback=false`，未用夹具）；宿主全屏切换短暂最小化后恢复（hostRect 320,110,1600,970；gameRect 412,140,1508,962），`mapReady=true` 134.92s。
- 悬浮层“修改”页（UIA 状态文本 → 解析）：初始 `金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项`。

| 操作入口（GTBox 悬浮层“修改”页按钮，真实鼠标点击） | 点击坐标 | 悬浮层状态（UIA，宿主经 HMAC 会话 Eval 回读） | 断言 |
|---|---|---|---|
| `金钱 +10000` | 1199.5,368.5 | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项` | gold 0→10000 ok |
| `无敌` | 1263.0,368.5 | `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 1 项` | god false→true, modified 1 ok |
| `穿墙` | 1306.0,368.5 | `金币 10,000 · 无敌 开 · 穿墙 开 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 2 项` | wall false→true, modified 2 ok |
| `全部恢复默认` | 1199.0,398.5 | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项` | gold 保留 10000, god/wall=false, modified 0 ok |

- 四条落盘日志（`logs\gtbox-20261230.log`）：`03:13:16 悬浮层修改器：金钱 +10000 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`、`03:13:22 无敌开关`、`03:13:27 穿墙开关`、`03:13:32 全部恢复默认（无敌/穿墙/不遇敌/移速）`。
- 结果：`hostTestExit=0`，`elapsedSec=175.9`，`wmClose=true`，**无残留进程**；rux 清单 same=true（1965 文件/518,701,725B，见 §5）。
- 结论：**RGSS300 路径在 HMAC 认证探针下通过**（rux 使用 RGSS300.dll；探针双库查找 + 认证会话一次建立、后续悬浮层/实时地图/live-map 均正常）。

## 3. HeNTeRia 标题回归（`r112-hent-hmac-title`，H 1.88.76，inject=1）

脚本：`r252-t2-overlay-modifier2\overlay_title_state_probe.py hent ... r112-hent-hmac-title 110`；输出 `r256-t2-rux-hmac-regression\hent-title\title-state-result.json`、`uia-1.json`、`uia-2.json`、`hent-hmac-title.out.txt`；数据 `...\data\hent-h18725-r112-hent-hmac-title\`.

- 日志：`03:16:18 嵌入首帧等待完成：15071ms luma=177.2` → `03:16:23 注入桥：探针已附加（gameHwnd=0x416CE，RGSS300/301 双库探针，HMAC-SHA256 会话 edabd945ba266a92）` → `03:16:54 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）`（`loadedAtSec=77.2`）。
- 悬浮层打开（collapsed 1514,194,1578,238 → opened 1148,194,1578,754），“修改”tab 找到；8 个按钮 `金钱 +10000 / 无敌 / 穿墙 / 不遇敌 / 移速 1× / 2× / 4× / 全部恢复默认` 全部 **enabled=false**；状态文本：`等待进入游戏（标题画面/尚未开始游戏）… 进入后可修改 金币/无敌/穿墙/不遇敌/移速` + `修改器状态（只读摘要）`（inGame=`$game_map.map_id>0` 为 false 的预期行为）。
- 结果：`exit=0`，`elapsed=130.8`，`wmClose=true`，**无残留进程**。HeNTeRia 仅标题画面回归（未进入 Scene_Map 做修改器操作）。

## 4. T3 规划（MZ CDP 完整产品 + G4.1；下轮起执行）

依据现有资产盘点（`MvMzInjector.cs`、`CdpClient.cs`、`RuntimeHostWindow.xaml.cs`、`MvMzModifier.cs`、`MvMzCheats.cs`、`NativeEmbedSession.cs`、`RuntimeHostPlanner.cs`、`MvMzMapProbe.cs`、`RuntimeInjection.cs`）：

- 现状两条 MZ/MV 路线并存：
  1. **WebView2 托管路线**（`RuntimeHostWindow`）：GTBox 自己起本地服务 + WebView2 加载游戏 web 根 → `AddScriptToExecuteOnDocumentCreatedAsync` 注入脚本、`CoreWebView2.ExecuteScriptAsync(MvMzModifier.BuildActionScript/BuildStateScript)` 做修改器。已有悬浮层“修改”页与 Quick Modifier 逻辑。
  2. **原 exe CDP 注入路线**（`MvMzInjector.LaunchAsync` → `--remote-debugging-port=<port>` → `CdpClient` 连 DevTools → `EvaluateAsync/RuntimeInjection`）：历史已有 MZ 产品 CDP 注入/翻译/F8 面板证据（G2.2/G3.2，H1.87.94 等），但尚未按 2026-12-29 新口径（悬浮层修改器按钮经 GTBox UI → 注入桥 → 回读）系统真机验收，也未与嵌入/G4.1 一体化。
- T3 分阶段（预计 6–10 轮，Round113 起）：
  - **T3-A（优先，~2 轮）MZ 原 exe CDP 作弊验收（新口径）**：选 `Kingdom of Collars`（MZ）与 `Going To The Caves NTR`（MZ）作为样本；经 GTBox 产品启动原 exe 带调试端口 → `CdpClient` 连接 → 注入作弊/修改器脚本（不写 plugins.js、不改游戏文件）→ **悬浮层“修改”页按钮真实点击** → CDP `Evaluate` 执行 → 读回真实状态（金币/无敌/穿墙/不遇敌/移速/已修改项）并落盘日志 + 清单一致 + 干净退出。若现有悬浮层在 CDP 模式无按钮，则按 `RgssModifier` 范式为 MV/MZ CDP 会话补 `BuildModifierButtons/State` UI 接线（这是 T3-A 的实现重点）。
  - **T3-B（~1 轮）MZ CDP 翻译全链路回归**：标题/菜单中文正文 OCR/真实读回、注入脚本不写游戏文件、失败/无端口诚实提示与回退（旧 NW 提示）。
  - **T3-C（~2 轮）G4.1 注入+嵌入一体化**：隐藏宿主 → 启动原 exe（带 CDP 端口并早期注入）→ 嵌入原 exe 顶层窗口（复用 `NativeEmbedSession` 的 `StartAsync/Embed/TryRecoverGameWindow` 与 1.87.88 旧句柄恢复）→ 就绪（游戏真实画面/注入回执）→ 显示宿主；失败回退覆盖/OCR/仅打开；取消只清本次不杀外部已开游戏；冷/暖/多轮稳定性。**风险**：`NativeEmbedSession` 当前主要服务 VX Ace/原生窗口，NW.js/MZ 可能多窗口、启动慢、或 CDP 端口与嵌入窗口句柄归属需重新识别；先做只读审计与最小实验。
  - **T3-D（~1 轮）MV 旧 NW 路线**：C 类 loader/native 后备评估或诚实提示（不伪造注入）。
  - **T3-E（~1 轮）门禁/文档/推送**：Debug/H selftest、清单、E 镜像、Round115 推送节点。
- T3 验收口径（先写后做）：所有作弊记录写明操作入口=GTBox 哪个悬浮层按钮、CDP 调用证据（请求/响应摘要、注入脚本回执）、真实状态读回值；不把脚本安装/F8 面板当本轮验收。

## 5. 门禁与状态（本轮无代码改动，复用 Round111 门禁证据）

- 产品保持 **1.88.76**（`2ef6675d`），H 安装 `1.88.76+2ef6675da965506238481543f3d974fc9874bb1e`；Debug selftest **1783/1783**（`r255-t2-rgss-hmac\selftest-debug\logs\selftest-20261230-020912.log`）、H selftest **1782/1782**（`r255-t2-rgss-hmac\verify\h-selftest\logs\selftest-20261230-022719.log`）、H CLI bridge PID20848/echo:h-r111/exit0/317ms。
- 三游戏清单（本轮复核）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（`r255-t2-rgss-hmac\*-manifest-compare-after-round111.json`，均 same=true）；本轮运行后无残留进程。
- E dist 保留 **1.88.72–1.88.76** 五版；G/E 同步 clean；未 push（远端 main `a6400f84c568523216a32fc67860ab730f0dab64`；下次推送工作轮 Round115）。共享任务无 in_progress。

## 6. 边界

- 认证会话后外部 audit 不能直接 RGSSEval（-2013），本轮 rux/hent 的真实状态读回依赖 GTBox 宿主经 HMAC 会话的 Eval（悬浮层 UIA 状态文本 + 落盘日志），这是新口径下的预期证据链。
- HeNTeRia 仅标题回归；rux 验收处于开场对话 Scene_Map（地图 3、player(20,9)），未推进到自由行走。
- T3 尚未进入实现/真机；本轮仅规划（§4）。
- 未 Release/未签名/未推送（Round115 节点）。
