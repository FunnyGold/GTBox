# Round122 证据（注入主线，T3-C 收尾验证）：RUNMODE 完整 GUI 链路真机通过（1.88.80，无产品改动）

日期：2026-12-30 07:4x–07:5x（Asia/Shanghai）
轮次：Round 122（goal round 125；承接 Round121；非推送节点，下次推送工作轮 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r266-t3c-runmode-gui-e2e`
版本：产品保持 **1.88.80**（无代码改动；H 安装 `1.88.80+b2b7ae804bb2932908b59076fa059907b8cb5673`）
性质：**注入主线（T3-C 产品化收尾验证）**：真机驱动 GTBox 主界面——游戏库卡片“运行”→运行方式弹窗（5 项）→选第 3 项“启动游戏后注入并嵌入（MZ 实验）”→“以所选方式运行”→`CdpEmbedHostWindow` 打开→CDP 注入/嵌入→悬浮层“修改”页 `2×`/`1×`→关闭宿主/主壳清理。

## 1. 方法
- 审计脚本 `r266-t3c-runmode-gui-e2e\runmode_gui_e2e_audit.py` + `uia-dump-aid.ps1`（在 uia-dump.ps1 基础上增输出 `aid=AutomationId`）；独立隔离 `work\data`（library.json 仅 Kingdom 条目，EngineId=mz；**无项目文件**）、`work\home`。
- 启动 `GTBox.exe`（无参数=主壳 `GTBox — 游戏翻译工作台`），隔离 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；UIA 找 `RunModeButton`（“运行”）真实鼠标点击→弹窗→按 AutomationId 点击 `RunModeLaunchAttachEmbedButton` 与 `RunModeConfirmButton`→等宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）`→等日志“已嵌入游戏窗口”→宿主截图 OCR→悬浮层 UIA 真点“修改”页 `2×`/`1×`→关宿主→关主壳→清单。

## 2. run2 结果（H `1.88.80+b2b7ae80…`，H 日志 07:47:5x；`run2\runmode-gui-e2e-result.json`、`run2\*.json` UIA、`work\evidence\gui-*.png`、`runmode-gui-e2e2.out.txt`）
- 主窗口 `GTBox — 游戏翻译工作台` hwnd 4396142 rect [320,110,1600,970]；UIA `RunModeButton`（name=运行，aid=RunModeButton，enabled=True，rect x733 y651 42×36）真实点击 → 弹窗 `运行 · Kingdom of Collars`（hwnd 见 `dialog`）。
- **运行方式弹窗选项（UIA `aid/name/enabled`）**：`RunModeEmbedButton` 嵌入模式 True；`RunModeLaunchAttachButton` 启动游戏后附加运行 True；**`RunModeLaunchAttachEmbedButton` 启动游戏后注入并嵌入（MZ 实验） True**；`RunModeLaunchOnlyButton` 仅打开游戏（无注入）True；`RunModeAttachExistingButton` 附加到已打开的游戏… False；`RunModeCancelButton` 取消；`RunModeConfirmButton` 以所选方式运行 True。`radioEmbedLaunch={"found":true,"enabled":true,"name":"启动游戏后注入并嵌入（MZ 实验）"}`。
- 选第 3 项 → 点“以所选方式运行” → 约 1s 后出现宿主窗口 **`GTBox · Kingdom of Collars（CDP+嵌入）`** hwnd 4068466 rect [320,110,1600,970]。
- 文件日志：`[07:47:53] MZ CDP 嵌入宿主：已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 53580，PID 17048）` → `[07:47:53] 项目无译文：先只附加（翻译开关不可用）`（**说明**：真实主壳按游戏根 `.gtbproj` 规则解析项目，本隔离 data 无游戏根项目，故无译文；`data/projects` legacy 路径仅在 `--cdpembedhosttest`/`--cdphosttest` 未注册游戏根的测试入口生效）→ `[07:47:56] 作弊面板已注入：作弊面板已注入（17168 字符）；F8 打开/关闭` → `[07:47:56] 找到游戏主窗口 hwnd=0x35151A` → `[07:47:56] 已嵌入游戏窗口（gameHwnd=0x35151A，已嵌入游戏窗口）`；`embedded=True`、`embedFailedEarly=False`。
- 宿主 OCR（嵌入后，无译文→英文原文）：`… Kingdom of Collars New Game Continue Options`（english 命中 new/continue/options、chinese 无）。
- 悬浮层“修改”页（操作入口=悬浮层按钮真点；真实状态=UIA 文本，宿主经 CDP 回读）：UIA 初始 **`Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`**；真点 `2×` → **`Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×2 · 非战斗 · 已修改 1 项`**，日志 `[07:48:06] MZ CDP 嵌入宿主：修改器：speed:2 → 游戏变速 ×2` + `[07:48:06] MZ CDP 悬浮层修改器：Kingdom of Collars：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；真点 `1×` → `… 游戏变速 ×1 · 非战斗 · 已修改 0 项`（`[07:48:10]` 日志）。悬浮层标题文本含 `MV/MZ 原窗口 · CDP 注入 + 原窗口嵌入（实验）`。
- **关闭宿主窗口（WM_CLOSE）**：+3s `Game.exe`=0、宿主窗口已消失、**主壳仍存活**（`mainAlive=True`；设计：宿主是其 Owned 窗口，关闭不退出 GTBox 主界面）。
- **关闭主壳**：`mainExit=0`；+1s `GTBox.exe`=0、`Game.exe`=0；无残留进程。
- **清单**：原始对比 before 1753 → after 1754：新增 **`.gtbox/cache/translation-cache.json`**（GTBox 主壳加载游戏/项目时自写于游戏根 `.gtbox/cache/` 的翻译缓存，属主壳自身行为；非宿主/注入所写；`TranslationProject` 为空时仅写空缓存）。审计已删除该测试新增的 `.gtbox/cache/translation-cache.json` 与空 `.gtbox` 目录还原；还原后全量 sha256 对比 **1753/1753、1,144,631,692B、same=true**（`manifest-compare-after-round122-clean.json`）。
- 排查：run1 中悬浮层截图 430×560（已展开）但 UIA 空——因 r266 目录只放了 `uia-dump-aid.ps1`、缺 `uia-dump.ps1`，悬浮层 dump 静默失败；补文件后 run2 通过（审计脚本问题）。run1 产生的 `.gtbox/cache` 也已清理。

## 3. 结论与边界
- **RUNMODE 完整 GUI 链路真机通过**：主界面游戏库“运行”→运行方式弹窗（新增第 3 项 enabled）→确认→`CdpEmbedHostWindow` 打开→CDP 附加/作弊注入/嵌入→悬浮层“修改”页真实按钮→CDP 执行/状态回读→关闭宿主结束游戏→关闭主壳干净退出。Round121 遗留的“未端到端驱动”缺口补齐。
- 边界：本轮 GUI 流程**无译文项目**（主壳按游戏根 `.gtbproj` 解析；`data/projects` legacy 仅在测试入口生效），故 OCR 为英文原文、翻译开关禁用（`项目无译文`）；“嵌入+译文注入（3 条）+翻译关/开 OCR”已在 Round120/121 的 `--cdpembedhosttest` 隔离 data/projects 流程真机验证。未修改产品代码；未把 `.gtbproj` 写入真实游戏目录（保持清单一致）。
- 状态：产品保持 1.88.80（H `1.88.80+b2b7ae80…`）；Debug1783/H1782 复用 Round121 门禁；E dist 1.88.76–80；G/E 同步 clean；未 push（非节点，下次 Round125）；无残留进程；共享任务无 in_progress。
- 下一步 Round123：继续 T3-C 原型完善（加载条/取消/失败回退自动切换/输入缩放/多轮冷启）或 T3-B 补漏（其余按钮/进入游戏后补测）；Round125 推送准备（本地/E 领先多个提交，Round125 一并推送）。
