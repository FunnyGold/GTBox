# Round57 Electron显式附加安全/边界（H1.87.65安装版）：不安全调试地址拒绝 / port=0动态端口不支持 / 确认前目标消失竞态（C未跑）

## 0. 结论（A/B产品行为均PASS；C可选竞态未跑如实列未验；现GTBox=0/Sunmeadow Ranch=0）

- 被测 **H1.87.65**：FileVersion **1.87.65.0**，ProductVersion **1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4**，mtime 2026-12-24 08:52:24，SHA256 `59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2`；真实安装 `H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe；不改源码/不提交；无副本/备份/未改游戏文件或存档/无Steam。每轮隔离GTBox data/home+seed、Electron显式`--user-data-dir=<audit work\userdata-ported>`，移除`ELECTRON_RUN_AS_NODE`；只操作自有Electron/H；真实OS `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch` mtime仍`2026-12-22 20:25:36`未变。
- **A `UnsafeAddress`（`--remote-debugging-address=0.0.0.0`）：产品拒绝行为PASS；脚本1项监听校验False为预期偏差非产品**
  - 启动真实Sunmeadow args：`--remote-debugging-port=9544 --remote-debugging-address=0.0.0.0 --user-data-dir="...work\Sunmeadow-r57-UnsafeAddress\userdata-ported"`（移除ELECTRON_RUN_AS_NODE）；根 **PID21184**，窗口 **0xA1068A** title`Sunmeadow Ranch` rect160,90,1600×900；自有进程集 `[2284,15636,20660,21184]`；H PID**17816**。
  - **实际Chromium监听实测**：`Get-NetTCPConnection -State Listen -LocalPort 9544` → **`127.0.0.1:9544 pid=21184`，`unsafeListenNonLoopback=False`**；只读`GET http://127.0.0.1:9544/json/list` OK，page=`app://game/game.html?campaign=sunmeadow-ranch`，title=`Sunmeadow Ranch`。即本机Electron33虽命令行带`--remote-debugging-address=0.0.0.0`，实际监听仅loopback（如实记录，不假定0.0.0.0真实暴露；无论实际绑定如何，H发现侧均按命令行不安全地址过滤）。
  - H真实点击`附加运行…`→仅弹**Info**（ThemedDialog title`GTBox`，非确认框`isConfirm=False`，无继续附加/无取消+确定确认对；按钮仅`知道了`），原文：`未检测到正在运行的 Electron 游戏。\n\n请先自行以 --remote-debugging-port=9222 --user-data-dir=… 启动该游戏（或由 GTBox「注入运行」自启），再点「附加运行…」。\n\n本次不会自动启动新游戏，也不会改动任何进程。`（注意：H对地址不安全候选与其它无资格候选统一走“未检测到”Info，未单独说明“不安全地址”，但诚实不连接/不启动/不杀；候选由`ElectronAttachDiscovery.HasUnsafeDebugAddress`在发现侧过滤，源码已核对）。
  - 点`知道了`后观察5s：`newElectronPids=[]`、pids仍`[2284,15636,20660,21184]`、`overlayVisible=False`、`hostOrLoadingWins=[]`、无CDP连接/无注入（H Info路径直接return）；原Electron root21184 **alive=True**、顶层窗口`Sunmeadow Ranch` visible=True；H appAlive=True/mainVisible=True；无loading/无新进程/无误杀。记录后清理自有H PID17816与自有Electron树root21184；最终`finalGtbox=[]/finalElectron=[]`，当前0。
  - 脚本checks：`edge-info-honest-not-confirm=True`、`edge-no-new-electron-no-cdp-attach-no-overlay-no-host-loading=True`、`edge-original-electron-alive-visible-H-alive-main-visible=True`、`h-exit-keeps-electron=True`；唯一`edge-own-electron-launched-and-cdp-actually-listening=False`是脚本初版要求nonLoopback监听、实际Chromium仅loopback（json/list已OK/root已启动），**脚本监听校验问题非产品**；已如实记录未改产品。
- **B `PortZero`（`--remote-debugging-port=0`动态端口）：产品诚实Info拒绝行为PASS；脚本收尾Save-Json阻塞已由lead终止，证据取完整console/uia-info**
  - 启动真实Sunmeadow args：`--remote-debugging-port=0 --user-data-dir="...work\Sunmeadow-r57-PortZero\userdata-ported"`；根 **PID11572**，窗口 **0x8605CA** title`Sunmeadow Ranch` rect160,90,1600×900；H PID**4628**（main 0x830674）。
  - **实际动态端口存在**：`userdata-ported\DevToolsActivePort`存在，内容 `[50649 / /devtools/browser/0b453e9a-2359-417d-aed1-a36b6634283a]`，即Chromium实际选了动态端口**50649**；H不猜动态端口，按命令行`--remote-debugging-port=0`解析为无效/未提供。
  - H真实点击`附加运行…`→仅Info（ThemedDialog title`GTBox`，`isConfirm=False`，无确认；按钮仅`知道了`），原文：`检测到正在运行的同款 Electron 游戏，但命令行未带 --remote-debugging-port 调试端口，无法显式附加。\n\n普通双击 / Steam 启动没有开启 CDP，事后无法补开；请关闭后由 GTBox「注入运行」自启，或自行以 --remote-debugging-port=9222 --user-data-dir=… 启动后再点「附加运行…」。\n\n本次不会启动、结束或改动任何进程，也不会修改游戏文件。`（对port=0与无端口统一诚实说明；不要求H发现随机端口50649）。
  - 点`知道了`后：`newElectronPids=[]`、无CDP连接/无注入、`overlayVisible=False`、`hostOrLoadingWins=[]`；原Electron root11572 **alive=True**、窗口`Sunmeadow Ranch` visible=True；H appAlive=True/mainVisible=True；无新Electron/无loading/无误杀。清理自有H PID4628与自有Electron树root11572；当前GTBox=0/Sunmeadow=0。
  - **脚本问题如实记录**：B轮PowerShell在cleanup输出后`Save-Json`最终序列化收尾阻塞（CPU空转>2min，lead已终止PID1108），未生成summary.json；产品动作/Info/观察/清理均已执行完毕且console完整。证据采用完整`run-r57-b-portzero-console.txt`+`uia-info.json`，并据此重建轻量`summary.txt`（明确标注reconstructed/脚本收尾问题，非产品bug）；未重跑B（按lead指示取现有证据）。
- **C 可选“确认前目标消失”竞态：本轮未跑（时间/优先A/B，如实列未验）**；不声称验证。lead/后续如需可单独派单。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.65.0 / prod1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4 / SHA59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe（Electron33.4.11）；A/B各fresh外部`r57-electron-attach-edge\work\Sunmeadow-r57-{UnsafeAddress,PortZero}\{data,home,userdata-ported}`；settings echo/不联网；seed复制projects gid；APPDATA等隔离给H；Electron显式audit user-data-dir；无真实OS用户数据写入 |
| 脚本 | 外部`r57-electron-attach-edge\run-r57-edge.ps1`（基于R54安装版脚本改：`-Mode UnsafeAddress|PortZero`；启动带目标不安全/0端口Electron→读实际监听/DevToolsActivePort→H点附加→读Info/不确认/不连接/不overlay/无新Electron/原Game活/H活→清理）；repo副本`tools\compat-open-attach\run-r57-edge.ps1`；B收尾Save-Json阻塞为脚本问题，已如实记录 |
| 轻证据（repo，7文件/25,753B，无PNG/work） | `tools\compat-open-attach\evidence\library-r57\`：`Sunmeadow-r57-UnsafeAddress\`（summary.json原脚本生成/summary.txt紧凑/uia-info.json）；`Sunmeadow-r57-PortZero\`（uia-info.json/summary.txt按完整console重建注明）；根`run-r57-a-unsafe-console.txt`、`run-r57-b-portzero-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r57-electron-attach-edge\`（脚本/console/evidence/work隔离data/home/userdata；work保留供审计；当前无进程） |

## 2. 未验/限制（如实）

- C可选确认前目标消失竞态未跑（不冒充）；未测试实际0.0.0.0远程可达性（本机Electron33仅loopback监听，已如实记）；未进行CDP连接/注入尝试（产品故意不连接，CDP探针仅用于已启动Electron侧读json/list验证其真实可服务）；未人工逐像素目视Info窗口；未测非本机网络/其它Electron版本对remote-debugging-address绑定行为差异。
- A Info为统一“未检测到正在运行的 Electron 游戏”文案（未单独点名“不安全地址已拒绝”）；行为满足不确认/不连接/不启动/不杀，但若未来需更明确解释不安全地址可另提改进建议（非本轮缺陷断言）。
- B脚本final Save-Json阻塞是脚本收尾问题（非产品）；B summary.txt为重建；当前最终0、无自有残留。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\electron-attach-edge-2026-12-24.md`；外部audit同副本`...\r57-electron-attach-edge\electron-attach-edge-2026-12-24.md` |
| 轻证据（repo，7文件/25,753B） | `tools\compat-open-attach\evidence\library-r57\`：`Sunmeadow-r57-UnsafeAddress\`、`Sunmeadow-r57-PortZero\`、2份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r57-electron-attach-edge\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r57-edge.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`） |
| 相关前序 | `docs\evidence\open-then-attach-electron-h18765-2026-12-24.md`（R54）；`docs\evidence\electron-selflaunch-regress-2026-12-24.md`（R55）；`docs\evidence\electron-natural-exit-2026-12-24.md`（R56） |
| H版本 | FileVersion1.87.65.0；ProductVersion1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4；SHA25659EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
