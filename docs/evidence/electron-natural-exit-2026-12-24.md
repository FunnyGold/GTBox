# Round56 Electron 自然退出回归（H1.87.65安装版）：adopt显式附加 / 旧自启运行期间外部WM_CLOSE自有Electron → overlay自动消失、H主窗存活前台、无残留

## 0. 结论（A/B均completed、自然退出行为全部PASS；无overlay linger/H崩溃/假死；现GTBox=0/Sunmeadow Ranch=0）

- 被测 **H1.87.65**：FileVersion **1.87.65.0**，ProductVersion **1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4**，mtime 2026-12-24 08:52:24，SHA256 `59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2`；真实安装 `H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe；不改源码/不提交；无副本/备份/未改游戏文件或存档/无Steam。**外观关闭只用外部Win32 `PostMessage(WM_CLOSE=0x0010)` 发给自有Electron主窗口；未点H的任何结束/断开/关闭动作，未对Electron taskkill**（脚本显式`taskkillUsedOnElectron=false`；清理仅在本轮证据记录后正常收尾自有H/已退出树）。
- **A 显式附加(adopt)期间自然退出 `Sunmeadow-r56-Attach`：completed 15/15 checks PASS（09:30:31–09:31:20）**
  - 预启动真实Sunmeadow带 `--remote-debugging-port=9444 --user-data-dir=<audit work\userdata-ported>`（移除ELECTRON_RUN_AS_NODE；隔离GTBox data/home+seed gid b07ed42e…；H PID**19988**，H main hwnd0x93068A；Electron根 **PID12296**，窗口 **0xA609C6** title`Sunmeadow Ranch` rect160,90,1600×900；预启动进程集见summary `pidsBeforeAttach`）。
  - H真实点`附加运行…`→确认框列PID12296/端口9444/页面`app://game/game.html?campaign=sunmeadow-ranch`/标题+诚实说明→确定；overlay独立可见，动作`显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件）| 运行时翻译：开（点击关闭）| 运行时统计`（含断开附加，不含结束游戏）；只读CDP注入证实`hasGtbox=object,statsFn=function,installed=true,enabled=true,hits=13,sentenceHits=8,subHits=0,uiHits=14,looked=2446,enNodes=190,enHits=11,dictSize=12,title=Sunmeadow Ranch`；运行时开关开→关→开亦全PASS（CDP enabled false/true，统计增长），为自然退出前正常可用状态。
  - **仅外部 `PostMessage(hwnd=0xA609C6, WM_CLOSE 0x0010)` posted=True**（未点击任何H动作、未taskkill）→实测：
    - `electronGoneMs=1837ms`：自有Electron根+子进程全退出，`residualElectronPids=[]`；
    - `overlayGoneMs=1837ms`：H overlay与Electron同刻自动消失（`overlayStillVisible=false`，远小于8s，无linger）；
    - `mainVisibleMs=336ms`；`mainForegroundMs=1837ms`（自然退出完成时H主窗已visible且foreground）；
    - `appAlive=True`、`mainVisible=True`、`mainForeground=True`、`hostOrLoadingWins=[]`、无新Electron/无崩溃/无loading；H PID19988在执行清理前仍活。
  - 记录后cleanup自有H PID19988；最终`finalGtbox=[] / finalElectron=[]`。A全部15项checks=True（含新增 `A-natural-only-WM-CLOSE-own-electron-tree-gone-residual0=True`、`A-overlay-auto-gone-not-linger-over-8s=True`、`A-H-app-alive-main-visible-foreground-no-host-or-loading=True`；前段确认/overlay/CDP注入/开关/统计检查也全True）。
- **B 旧「注入运行」自启期间自然退出 `Sunmeadow-r56-SelfLaunch`：completed 8/9 checks PASS（唯一False为脚本查主数据日志通道，非产品；全部功能/自然退出checks=True；09:31:39–09:32:03）**
  - 不预启动Electron；隔离GTBox data/home/seed+APPDATA/LOCALAPPDATA/USERPROFILE/TEMP到audit home；H PID**10368**（main hwnd0x440AFA）真实点原`注入运行`→**H自己拉起Electron root PID19508 `--remote-debugging-port=49737`**，窗口 **0xBE099A** title`Sunmeadow Ranch` rect160,90,1600×900；自有进程集`[3980,15944,16176,19508]`。
  - overlay动作`运行时翻译：开（点击关闭）| 运行时统计 | 结束游戏 | 关闭工具栏`（无断开附加）；CDP只读：`hasGtbox=object,installed=true,enabled=true,hits=5,sentenceHits=0,subHits=0,uiHits=0,looked=496,enNodes=261,enHits=5,dictSize=12,title=Sunmeadow Ranch`；真实点overlay日志tab捕获原文 `[09:31:48] 启动游戏并等待调试端口… / [09:31:49] 已附加：app://game/game.html?campaign=sunmeadow-ranch（端口 49737） / [09:31:50] 注入完成（词典 12 条）`（`uia-overlay-log.json`/summary）。
  - **仅外部 `PostMessage(hwnd=0xBE099A, WM_CLOSE 0x0010)` posted=True**（未点H任何动作、未taskkill）→实测：
    - `electronGoneMs=1222ms`：H自有Electron根+子进程全退出，`residualElectronPids=[]`；
    - `overlayGoneMs=1541ms`：旧路径overlay自动关闭（`overlayStillVisible=false`，≤8s，无linger；比游戏树晚约319ms）；
    - `mainVisibleMs=748ms`；`mainForegroundMs=1222ms`；`appAlive=True`、`mainVisible=True`、`mainForeground=True`、`hostOrLoadingWins=[]`、无loading/无崩溃；
    - H PID10368清理前仍alive；最终cleanup自有H→`finalGtbox=[] / finalElectron=[]`，当前0。
  - 新增B自然退出checks全True：`B-natural-only-WM-CLOSE-H-own-electron-tree-gone-residual0=True`、`B-overlay-auto-gone-not-linger-over-8s=True`、`B-H-app-alive-main-visible-no-host-or-loading=True`。`oldpath-hostlog-selflaunch-attach-or-inject=False`同R55：控制器`启动游戏/已附加/注入完成`写overlay日志tab（B已真实读到原文），`data\logs\gtbox-*.log`主数据日志仅列表提示104B；非产品失败。
- **用户数据隔离**：A的Electron显式`--user-data-dir=<audit work\userdata-ported>`；B的H/Electron继承隔离APPDATA等，隔离`home\AppData\Roaming\Sunmeadow Ranch`实际创建（summary `isolatedHomeRoaming=[Sunmeadow Ranch]`）；真实OS `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch` mtime仍为R55核对的2026-12-22 20:25:36未写（R56 B同样隔离env）；未触碰真实库/真实项目/存档。
- **未发现产品bug**：两路径overlay均在≤1.9s自动消失，无>8s linger、H无崩溃/假死/loading，H回主窗alive/visible/foreground，自有树残0。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.65.0 / prod1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4 / SHA59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe（Electron33.4.11）；A预启动带port+audit user-data-dir、H隔离data/home+seed；B不预启动、H隔离env/seed+自启带动态port；每轮外部`r56-electron-natural-exit\work\Sunmeadow-r56-*\{data,home,userdata-*}`fresh；settings echo/不联网；无真实OS写入 |
| 脚本 | 外部`r56-electron-natural-exit\run-r56-attach-exit.ps1`（由r54安装版脚本改：保留隔离env/seed/确认/overlay/CDP只读探针/开关统计；弃用去重/断开/重附加，改外部PostMessage WM_CLOSE并记录自然退出时序/overlay自动消失/H状态）；`run-r56-selflaunch-exit.ps1`（由r55脚本改：不预启动、H点注入运行自启、CDP/overlay日志，弃用结束游戏/关闭工具栏点击，改WM_CLOSE自然退出）；repo副本`tools\compat-open-attach\run-r56-attach-exit.ps1`、`run-r56-selflaunch-exit.ps1` |
| 轻证据（repo，13文件/52,654B，无PNG/work） | `tools\compat-open-attach\evidence\library-r56\`：`Sunmeadow-r56-Attach\`（7文件：summary.json/host.log/uia-confirm/uia-overlay-open/after-stats/toggle-off/on）；`Sunmeadow-r56-SelfLaunch\`（4文件：summary.json/uia-overlay-open/uia-overlay-log/host.log）；根`run-r56-a-console.txt`、`run-r56-b-console.txt`；无大PNG/大日志 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r56-electron-natural-exit\`（脚本/证据/console/work隔离data/home/userdata；当前无进程） |

## 2. 未验/限制（如实）

- C可选“连接前目标消失/连接失败不杀”本轮未跑（时间优先A/B自然退出且均完成；如实列未验）。
- WM_CLOSE为外部Win32 PostMessage到自有Electron主窗口，未出现游戏保存/退出确认弹窗（两路径均直接自然关闭）；未人工逐像素目视画面/译文质量；A轮未再做真实断开重附加（前R54已完成）；B主数据日志通道差异已如实在报告/证据说明；seed为历史静态测试译文（有效字典实测12/hits5或13），未逐项人工核对所有UI译文。
- 无产品异常/无overlay linger/H崩溃/残留；最终GTBox=0/Sunmeadow=0，A/B隔离work保留供审计。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\electron-natural-exit-2026-12-24.md`；外部audit同副本`...\r56-electron-natural-exit\electron-natural-exit-2026-12-24.md` |
| 轻证据（repo，13文件/52,654B） | `tools\compat-open-attach\evidence\library-r56\`：`Sunmeadow-r56-Attach\`、`Sunmeadow-r56-SelfLaunch\`、2份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r56-electron-natural-exit\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r56-attach-exit.ps1`、`run-r56-selflaunch-exit.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`与历史`tools\compat-electron-sunmeadow\CdpProbe.cs`只读探针） |
| 相关前序 | `docs\evidence\open-then-attach-electron-h18765-2026-12-24.md`（R54）；`docs\evidence\electron-selflaunch-regress-2026-12-24.md`（R55） |
| H版本 | FileVersion1.87.65.0；ProductVersion1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4；SHA25659EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
