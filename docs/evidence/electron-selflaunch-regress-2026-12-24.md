# Round55 Electron 普通「注入运行」旧自启路径回归（H1.87.65安装版）：自启带port+seed注入 / 结束游戏杀自有树残0 / 关闭工具栏仅断CDP不杀

## 0. 结论（A旧路径自启+注入+结束游戏；B关闭工具栏；均completed、产品行为通过；现GTBox=0/Sunmeadow Ranch=0）

- 被测 **H1.87.65**：FileVersion **1.87.65.0**，ProductVersion **1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4**（实际按文件 `1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4`）；SHA256 `59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2`；真实安装 `H:\Game\Other\GTBox\GTBox.exe`。不改源码/不提交；真实Sunmeadow原exe无副本无备份未改游戏文件/存档/Steam；**不预启动Electron**（每轮由H自己拉起）。
- **用户数据安全隔离**：H用独立`GTBOX_DATA_DIR`、`APPDATA`/`LOCALAPPDATA`/`USERPROFILE`/`TEMP`/`TMP`全部指向本轮外部audit `work\Sunmeadow-r55-<Action>\home`，H的Electron自启子进程继承该环境（H `ElectronRuntimeSession.BuildStartInfo`仅移除`ELECTRON_RUN_AS_NODE`，不改APPDATA）。两轮实测Electron均在隔离home创建 **`home\AppData\Roaming\Sunmeadow Ranch`**（时间09:19:33/09:23:01）；真实OS `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch` mtime **2026-12-22 20:25:36 未变**（只读核对，未触碰真实用户配置/存档）。隔离有效，未写真实OS用户数据。
- **A 结束游戏轮 `Sunmeadow-r55-EndGame`：completed；7项脚本检查中6项功能PASS（唯一False为脚本误查主日志通道，非产品）**
  - H PID**11708**，隔离library仅Sunmeadow条目+seed `data\projects\b07ed42e5377222ebb25b98a418a035c.project.json`（3,473,564B，Segments12998，Translated非空61）；H主窗真实点原 **`注入运行`** clicked=True → **H自启Electron带动态端口**：root **PID3064**，命令 `"E:\...\Sunmeadow Ranch.exe" --remote-debugging-port=52232`；窗口 **0x90068A** title`Sunmeadow Ranch` rect160,90,1600×900；自有进程集 `[1604,3064,9500,12528]`；无预启动进程。
  - overlay独立可见，动作原文：**`运行时翻译：开（点击关闭）`、`运行时统计`、`结束游戏`、`关闭工具栏`**；**不含`断开附加`**（旧自启normal模式正确动作；非adopt模式）。
  - 只读CDP探针（`/json/list`本地端口52232→Runtime.evaluate，页面title`Sunmeadow Ranch`）：`hasGtbox=object, statsFn=function, installed=true, enabled=true, hits=5, sentenceHits=0, subHits=0, uiHits=0, looked=496, enNodes=261, enHits=5, dictType=object, dictSize=12` → 旧自启路径非空seed字典已注入、运行时翻译开、hits>0/dictSize>0。
  - **真实点overlay`结束游戏`**→标准MessageBox `#32770` 原文 `是(Y) || 否(N) || 结束游戏进程？`→真实点是(Y)动作成功→**H自有Electron根+所有子进程全消失 `allOwnElectronGoneMs=236ms`，residualPids=[]**；H `appAlive=True`、主窗`GTBox — 游戏翻译工作台` visible、overlayGone=True。随后cleanup强制结束自有H PID11708；最终`finalGtbox=[] / finalElectron=[]`，当前0。未误杀无关进程（无其它Electron）。
  - 说明：脚本check `oldpath-hostlog-selflaunch-attach-or-inject=False`因查`data\logs\gtbox-*.log`仅104B且只有`[09:19:31] INFO 列表只显示前 3000 条（当前筛选共 12998 条）…`；ElectronHostController的`启动游戏并等待调试端口/已附加/注入完成`写的是**overlay日志tab**（`_log`），不走GTBox.Core主数据日志，R54显式附加host.log同样只有一行；非产品失败。B轮真实打开overlay日志tab已捕获到原文（见下）。
- **B 关闭工具栏轮 `Sunmeadow-r55-CloseToolbar`：completed；8项检查中7项功能PASS（同上唯一False=主日志通道；overlay日志check True）**
  - H PID**20592**，H真实点`注入运行`→自启Electron root **PID21336**，命令 `--remote-debugging-port=52625`；窗口 **0x8C09B2** title`Sunmeadow Ranch` rect160,90,1600×900；自有进程集 `[9492,10284,14912,21336]`。
  - overlay初始动作原文：`运行时翻译：开（点击关闭） | 运行时统计 | 结束游戏 | 关闭工具栏`（无断开附加）；CDP探针：`hasGtbox=object,statsFn=function,installed=true,enabled=true,hits=5,sentenceHits=0,subHits=0,uiHits=0,looked=496,enNodes=261,enHits=5,dictSize=12,title=Sunmeadow Ranch`。
  - **真实点击overlay `日志` tab** 读到控制器日志原文（存入`uia-overlay-log.json`/summary `overlayLogText`）：`[09:23:00] 启动游戏并等待调试端口…` / `[09:23:01] 已附加：app://game/game.html?campaign=sunmeadow-ranch（端口 52625）` / `[09:23:01] 注入完成（词典 12 条）`；随后切回`运行`tab。
  - **真实点击overlay `关闭工具栏`**→MessageBox #32770原文 `是(Y) || 否(N) || 关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？`→真实点是(Y)动作成功→**overlayGoneMs=351ms、overlayGone=True**；随后H自启的Electron **仍全部alive**：pidsAfter=`[9492,10284,14912,21336]`（与关闭前完全一致）、rootAlive=True、顶层窗口`Sunmeadow Ranch` visible=True；H `appAlive=True`、mainVisible=True。证明旧设计关闭工具栏仅断CDP/停止翻译，不结束H自启的游戏。
  - 记录后按测试收尾：**只清理本轮H自启的自有Electron树 root21336（taskkill /PID /T /F）与自有H PID20592**；最终`finalGtbox=[] / finalElectron=[]`，当前GTBox=0/Sunmeadow=0，无孤儿。
- **共同**：无预启动Electron；H自启端口为动态分配52232/52625（非固定）；两轮均用同一隔离seed，CDP `dictSize=12`/hits5实测；H主数据日志与overlay控制器日志通道不同已如实说明；未发现产品异常。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.65.0 / prod1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4 / SHA59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2；mtime2026-12-24 08:52:24 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe（Electron33.4.11/app.asar243MB）；每轮外部`r55-electron-oldpath\work\Sunmeadow-r55-<Action>\{data,home}`fresh；settings echo/不联网/AutoUpdate false；seed复制到`data\projects\b07ed42e5377222ebb25b98a418a035c.project.json`（只读seed不改源）；APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP隔离到audit home；真实OS AppData未改 |
| 脚本 | 外部`r55-electron-oldpath\run-r55-oldpath.ps1`（复用R54安装版H隔离env/seed/CdpProbe只读探针；`-Action EndGame|CloseToolbar`：不预启动、H点`注入运行`、等H自启带port进程/窗口/overlay、CDP统计、overlay日志tab原文、真实动作+确认+结果校验、仅清自有Electron树/H）；repo副本`tools\compat-open-attach\run-r55-oldpath.ps1` |
| 轻证据（repo，9文件/37,615B，无PNG/work） | `tools\compat-open-attach\evidence\library-r55\`：`Sunmeadow-r55-EndGame\`（summary.json/uia-overlay-open.json/host.log主数据日志104B）；`Sunmeadow-r55-CloseToolbar\`（summary.json/uia-overlay-open.json/uia-overlay-log.json/host.log）；根`run-r55-endgame-console.txt`、`run-r55-closetoolbar-console.txt`；无大PNG/大日志 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r55-electron-oldpath\`（脚本/证据/console/work隔离data/home/seed/userdata；work保留以证明隔离home中Sunmeadow Ranch目录；当前无进程） |

## 2. 未验/限制（如实）

- C可选“自然退出Electron窗口观察overlay自动关闭”本轮未跑（时间优先A/B功能）；未测Steam场景；未人工逐像素目视画面/译文质量。
- seed为历史静态测试译文（无Provider/网络），CDP实测有效字典`dictSize=12`（Translated非空61）与hits5，未逐项验证所有UI译文；只读CDP探针不写DOM。
- 旧自启normal模式控制器日志在overlay日志tab（B轮已捕获原文），不在GTBox.Core主数据日志；脚本主日志检查False已如实列明，非产品异常。
- EndGame轮首次运行未加overlay日志tab抓取；overlay日志原文证据来自CloseToolbar轮（同一旧自启路径），EndGame核心kill/hits/overlay均独立验证；CloseToolbar首次names抓取遇未激活运行tab，已重跑clean且overlay日志/动作checks全True；两轮最终summary干净，最终无自有残留。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\electron-selflaunch-regress-2026-12-24.md`；外部audit同副本`...\r55-electron-oldpath\electron-selflaunch-regress-2026-12-24.md` |
| 轻证据（repo，9文件/37,615B） | `tools\compat-open-attach\evidence\library-r55\`：`Sunmeadow-r55-EndGame\`、`Sunmeadow-r55-CloseToolbar\`、2份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r55-electron-oldpath\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r55-oldpath.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`与历史`tools\compat-electron-sunmeadow\CdpProbe.cs`只读探针） |
| 相关前序 | `docs\evidence\open-then-attach-electron-h18765-2026-12-24.md`（R54显式附加Sunmeadow带端口/seed CDP开关/断开保活；R54 C旧自启未验本轮补齐） |
| H版本 | FileVersion1.87.65.0；ProductVersion1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4；SHA25659EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
