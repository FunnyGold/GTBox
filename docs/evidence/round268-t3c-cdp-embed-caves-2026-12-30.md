# Round124 证据（注入主线，T3-C）：第二样本 Going To The Caves NTR 在统一嵌入宿主 CdpEmbedHostWindow 回归通过（1.88.81，无产品改动）

日期：2026-12-30 08:2x–08:3x（Asia/Shanghai）
轮次：Round 124（goal round 127；承接 Round123；非推送节点，下一轮 **Round125 为推送节点**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r268-t3c-cdp-embed-caves`
版本：产品保持 **1.88.81**（无代码改动；H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`）
性质：**注入主线（T3-C）**：Kingdom 已在新嵌入宿主验证（Round120/121）；本轮用第二 MZ 样本 Going To The Caves NTR（此前仅在 ElectronHostController 路径跑过 Round114）回归 `CdpEmbedHostWindow` 的 CDP 附加→作弊注入→原窗口嵌入→宿主渲染→悬浮层“修改”页真点→关闭宿主 `killGame:true`→清理→清单。

## 1. 方法
- 审计脚本 `r268-t3c-cdp-embed-caves\mz_cdp_embed_proto_caves_audit.py`：基于 r264 脚本的 Caves 变体（替换 GAME_ROOT/Title、`WORK=HERE/work-caves`、**无项目译文**、跳过翻译开关 OCR 段、Caves 4.4GB 用轻量清单=全量 size+mtime + `js/`、`data/`、根目录文件 sha256 哈希子集）。
- 环境：H 1.88.81，`--cdpembedhosttest=0002976aff99d08fb5cb6c477c1bca56`（产品 `CdpEmbedHostWindow`），隔离 `GTBOX_DATA_DIR/APPDATA/TEMP/USERPROFILE`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、不写 plugins.js；游戏 `E:\Other\Game\F95Zon\RPG\[RPG] Going To The Caves NTR`。

## 2. 结果（`r268-t3c-cdp-embed-caves\run1`；H `1.88.81+998f0d01…`；hostPid 33408）
- 宿主窗口 `GTBox · Going To The Caves NTR（CDP+嵌入）` hwnd 4130868 rect [320,110,1600,970]；`embedded=True`、`embedFailedEarly=False`。
- 文件日志：`[08:23:15] 启动原 exe 并等待本机回环调试端口…` → `[08:23:17] 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 52358，PID 23796）` → `[08:23:17] 项目无译文：先只附加（翻译开关不可用）` → `[08:23:20] 作弊面板已注入：作弊面板已注入（17168 字符）；F8 打开/关闭` → `[08:23:20] 找到游戏主窗口 hwnd=0x271634` → `[08:23:21] 已嵌入游戏窗口（gameHwnd=0x271634，已嵌入游戏窗口）`。
- 宿主 OCR（嵌入后，无译文→英文原文）：`… Going in the caves NTR … New Ga 仳 Continue Options Caves` → 英文命中 **new/continue/options**。
- 悬浮层“运行”页文本含 `运行时翻译：无可用译文`；**“修改”页**（操作入口=悬浮层按钮真实鼠标点击；真实状态=UIA 文本，宿主经 CDP 回读）初始 **`Takahiro Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`**；真点 `2×` → **`Takahiro Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×2 · 非战斗 · 已修改 1 项`**，日志 `[08:23:30] MZ CDP 嵌入宿主：修改器：speed:2 → 游戏变速 ×2` + `[08:23:30] MZ CDP 悬浮层修改器：Going To The Caves NTR：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；真点 `1×` → **`… 游戏变速 ×1 · 非战斗 · 已修改 0 项`**（`[08:23:35]` 日志）。
- 关闭宿主窗口（WM_CLOSE）：`hostExit=0`；+2s `Game.exe`=0、`GTBox.exe`=0（`StopAsync(killGame:true)` 生效）；无残留进程。
- **清单**：Caves **4726 文件 / 4,435,445,399B same=true**（全量 size+mtime；`js/`、`data/`、根目录文件 sha256 哈希子集）；elapsed 35.1s。

## 3. 结论与边界
- **结论**：`CdpEmbedHostWindow` 在第二 MZ 样本（Caves）上同样通过：CDP 附加/作弊注入/嵌入/宿主内渲染/悬浮层修改器（`2×`/`1×`）/关闭宿主结束本次游戏（0 残留）/清单一致；与 Kingdom（Round120/121）形成两样本证据。
- 边界：本轮 Caves 无项目译文（English 原文；译文+嵌入+翻译开关 OCR 仅 Kingdom harness 验证过）；仅测标题画面 `Takahiro Lv.1` 与 `2×`/`1×`；未测进入游戏/战斗/地图、其余修改器按钮、输入/缩放/Alt+Enter/多轮冷启；未修改产品代码。
- 状态：产品保持 1.88.81（H `1.88.81+998f0d01…`）；Debug1783/H1782 复用 Round123 门禁；E dist 1.88.77–81；G/E 同步 clean；未 push（非节点；**下一轮 Round125 为推送节点**）；共享任务无 in_progress。

## 4. 下一步 Round125（推送节点）
- G/E clean、ff 同步、`git ls-remote` 核对后从 E 镜像 `origin main` 推送（上次 Round115 `0375ae3f`；将包含 1.88.79–1.88.81 及 Round115 后全部文档提交：Round115 收尾、Round116–124 记录/发布说明/证据），不擅自 Release/签名；推送后更新交接/目标/路线图/计划并记录远端 main SHA 与范围。
