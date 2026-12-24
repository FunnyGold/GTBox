# Round54 安装版 H1.87.65 Electron 显式附加真机验收：Sunmeadow Ranch + 非空标题译文seed（CDP注入/运行时开关/统计/断开保活/重附加；无端口诚实Info）

## 0. 结论（A、B均completed，无产品异常；C普通注入运行旧路径未跑如实列未验）

- 被测 **H1.87.65**：FileVersion **1.87.65.0**，ProductVersion **1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4**，mtime 2026-12-24 08:52:24，SHA256 `59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2`；真实安装 `H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe，无副本/无备份/未改游戏文件/未改真实存档/无Steam；不改源码/不提交。现最终 **GTBox=0 / Sunmeadow Ranch=0**。
- **A 带调试端口 + 非空seed：completed 17/17 checks PASS（09:05:51–09:09:21，含首轮seed准备/最终增强轮）**
  - 预启动真实 `Sunmeadow Ranch.exe --remote-debugging-port=9444 --user-data-dir=<audit temp userdata-ported>`（移除环境变量`ELECTRON_RUN_AS_NODE`）；Electron根 **PID3904**，窗口 **0x7D0994** title`Sunmeadow Ranch` rect160,90,1600×900；进程集 `[2392,3904,9440,17192]`（含Electron子进程）。H PID**19656**。
  - 隔离GTBox data/home仅1条真实Electron库条目（Id b07ed42e5377222ebb25b98a418a035c）；把历史测试seed `tools\compat-electron-sunmeadow\seed-title-translations.project.json`（3,473,564B，Segments12998，Translated非空**61**，内部GameId旧b4c6a973…）复制到隔离 `data\projects\b07ed42e5377222ebb25b98a418a035c.project.json`（H按gid文件名成功加载，无网络/无Provider）。
  - H点`附加运行…`→确认框（ThemedDialog）原文列 **PID 3904 / 端口 9444 / 页面 `app://game/game.html?campaign=sunmeadow-ranch` / Sunmeadow Ranch**；含`已运行 Electron / CDP：只连接本地调试端口注入运行时译文（可开关），不嵌入窗口、不重写游戏文件、不启动新进程；断开附加不会结束你已经打开的游戏`及`若项目里还没有可用译文，会先只连接（不伪造译文）`、`普通双击 / Steam 没有 --remote-debugging-port…需以…启动后再附加`。点确定。
  - overlay独立可见（rect约1674,175,64,44，工具条状态；展开后中文动作）含 **`显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件）`、`运行时翻译：开（点击关闭）`、`运行时统计`、`断开附加`**；不含`结束游戏`、不含`无可用译文`（初版首轮无seed时曾显示无可用译文，复制seed后在H1.87.65变开）。host.log原文：`[09:08:42] INFO 显式附加已运行 Electron：Sunmeadow Ranch（PID 3904，端口 9444，页面 app://game/game.html?campaign=sunmeadow-ranch）；仅连接本地 CDP 注入运行时译文，不嵌入/不启动/不写回，断开附加不结束游戏。`
  - **真实只读CDP探针（`http://127.0.0.1:9444/json/list`→本地页面WebSocket Runtime.evaluate，仅读状态；页面title Sunmeadow Ranch）**证实非空词典注入：`hasGtbox=object, statsFn=function, installed=true, enabled=true, hits=13, sentenceHits=8, subHits=0, uiHits=14, looked=2446, enNodes=190, enHits=11, dictType=object, dictSize=12, title=Sunmeadow Ranch`——seed非空Translated=61但H当前运行时有效字典去重/键数**实测12**，如实记录不伪称61全部生效；页面DOM存在`window.__gtbox`/`__gtboxStats`真实统计对象。
  - **运行时统计动作**：真实点击overlay `运行时统计`成功；overlay显示真实统计JSON原文：`{"installed":true,"enabled":true,"enginePatchRequested":false,"scriptVersion":"p0-3","hits":13,"sentenceHits":8,"subHits":0,"attrHits":0,"enNodes":190,"enHits":11,"uiHits":14,"looked":2446,"misses":2335,"nodes":961,...}`（完整存summary `overlayAfterStatsText`）。
  - **运行时翻译 开→关→开 真实点击**：
    1) 点`运行时翻译：开（点击关闭）`→overlay变 `运行时翻译：关（点击开启）` + Toast `运行时翻译已关闭，已恢复原文`；CDP `enabled=false`、installed=true、hits13、looked2657、sentenceHits8、uiHits14；证明关闭后停止翻译并恢复原文状态。
    2) 点`运行时翻译：关（点击开启）`→overlay变 `运行时翻译：开（点击关闭）` + Toast `运行时翻译已开启`；CDP `enabled=true`、sentenceHits10、uiHits16、looked2879（继续增长）、enNodes197、installed=true；证明再次开启生效。
  - 重复点H主窗`附加运行…`→Info`已有打开的…`并激活已有overlay，无第二host；点overlay `断开附加`→标准MessageBox #32770按钮`是(Y)/否(N)`原文`只断开 CDP / 停止运行时翻译，不会结束你已经打开的游戏。确定断开附加吗？`→点`是(Y)`成功→**overlayGone=394ms**，原Electron根3904 **alive=True**，顶层窗口`Sunmeadow Ranch`仍visible，**同进程集[2392,3904,9440,17192]完全一致**，无新Electron；H appAlive=True、主窗可见。
  - 再点`附加运行…`同实例→确认/确定→overlay成功重新出现；之后强制结束自有H PID19656→原Electron根3904仍alive（`afterHExitRootAlive=true`）；再按自有树 taskkill root3904→最终`finalGtbox=[] / finalElectron=[]`，当前GTBox=0/Sunmeadow=0，无孤儿。
  - 全部A checks=True（17/17）：confirm-lists-pid-port-title、confirm-lists-page、confirm-capability-honest、cdp-attach-logged、overlay-attached-disconnect-label、seed-dictionary-loaded、overlay-runtime-translation-on-and-stats-action、no-new-electron-from-attach、seed-injected-runtime-dict-nonempty-cdp、stats-action-clickable-and-cdp-stats-present、runtime-toggle-off-overlay-and-cdp-enabled-false、runtime-toggle-on-again-overlay-and-cdp-enabled-true、dedup-activates-existing-no-second、disconnect-keeps-existing-electron-alive、disconnect-returns-main、reattach-same-instance、h-exit-keeps-electron。
- **B 无端口普通启动点附加：completed 5/5 checks PASS（09:10:32–09:10:54）**
  - 预启动真实 `Sunmeadow Ranch.exe --user-data-dir=<audit temp userdata-noport>`（**不带**--remote-debugging-port；移除ELECTRON_RUN_AS_NODE）；根 **PID18548**，窗口`0x670972` title`Sunmeadow Ranch` rect160,90,1600×900；进程集 `[17736,18548,19588,20104]`；H PID21008。
  - H点`附加运行…`→弹出诚实 **Info**（ThemedDialog title`GTBox`，按钮仅**`知道了`**，**无确认/无确定取消对**）原文：`检测到正在运行的同款 Electron 游戏，但命令行未带 --remote-debugging-port 调试端口，无法显式附加。\n\n普通双击 / Steam 启动没有开启 CDP，事后无法补开；请关闭后由 GTBox「注入运行」自启，或自行以 --remote-debugging-port=9222 --user-data-dir=… 启动后再点「附加运行…」。\n\n本次不会启动、结束或改动任何进程，也不会修改游戏文件。`
  - 点`知道了`后：无新Electron（newElectronPids=[]，进程集仍[17736,18548,19588,20104]），原根18548 alive/windowVisible/topTitle`Sunmeadow Ranch`；无host/无overlay/无loading窗（hostOrLoadingWins=[], overlayVisible=False）；H appAliveTrue/mainVisibleTrue；从未弹确认/启动/杀原PID。H退出后原Electron仍alive，随后只按自有root18548树清理；finalGtbox=[]/finalElectron=[]，当前0。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | FileVersion1.87.65.0；prod1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4；SHA25659EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2；mtime2026-12-24 08:52:24 |
| 样本/隔离 | 真实`Sunmeadow Ranch.exe`/根`E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64`，真实Electron33.4.11/app.asar；每轮外部`r54-electron-h18765\work\Sunmeadow-r54{,-noport}\{data,home,userdata-*}` fresh；settings echo/不联网/AutoUpdate false；seed为历史静态测试译文（无Provider/网络）；未动真实库/真实项目/真实存档 |
| 脚本 | 基于chona `r53-electron-existing-attach\chona\run-r53.ps1`复制改造：外部`r54-electron-h18765\run-r54.ps1`（A：安装版H、seed复制、CDP只读探针Add-Type历史CdpProbe.cs、overlay动作真实点击开关/统计、断开保活/去重/重附加/自有树清理）；`run-r54-b-noport.ps1`（B：无端口、诚实Info/不确认/不启动/不杀/无host-overlay-loading/清理）；repo副本`tools\compat-open-attach\run-r54.ps1`、`run-r54-b-noport.ps1` |
| 轻证据（repo，12文件/45,968B，无PNG/work） | `tools\compat-open-attach\evidence\library-r54\`：`Sunmeadow-r54\`（summary.json/host.log/uia-confirm.json/uia-overlay-open.json/uia-overlay-after-stats.json/uia-overlay-after-toggle-off.json/uia-overlay-after-toggle-on.json）；`Sunmeadow-r54-noport\`（summary.json/uia-noport-info.json）；根`run-r54-a-console.txt`、`run-r54-b-console.txt`；无大PNG/大日志 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r54-electron-h18765\`（脚本/console/evidence/work；work含隔离seed/userdata，未清理以保留审计；当前无进程） |

## 2. 未验/限制（如实）

- C 可选普通「注入运行」Electron旧路径回归本轮未单独跑（H1.87.65安装版仅验收显式附加A与无端口Info B，时间/优先A/B；历史H1.87.64前旧路径已由历史报告覆盖，本轮不冒充）。
- seed来源为历史测试标题译文（静态、无Provider/网络）；H实测 `Translated`非空61但运行时`dictSize=12`（可能去重/仅保留有效键/实际标题匹配子集）；页面title及hits/统计真实但未逐项验证61条全部UI可见译文或人工阅读译文正确性/质量；CDP只读探针仅读状态，不写DOM/不改游戏；未截像素目视图。
- 断开后H退出原Electron保活验证为真实；最终按自有root taskkill清理（因测试结束不需要保留游戏）；未测试自然游戏退出时overlay自动关闭；B无端口普通启动只验证H1.87.65诚实Info/不杀/不启动，不包含Steam场景真实验证。
- A首轮未加CDP/开关探针的summary被同tag增强轮覆盖，外部audit仅保留最终clean证据；首轮曾发现无seed时overlay“无可用译文”与hostlog无注入行，均为正常无词典状态非bug。无产品异常/无自有残留。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\open-then-attach-electron-h18765-2026-12-24.md`；外部audit同副本`...\r54-electron-h18765\open-then-attach-electron-h18765-2026-12-24.md` |
| 轻证据（repo，12文件/45,968B） | `tools\compat-open-attach\evidence\library-r54\`：`Sunmeadow-r54\`、`Sunmeadow-r54-noport\`、2份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r54-electron-h18765\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r54.ps1`、`run-r54-b-noport.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`及历史`tools\compat-electron-sunmeadow\CdpProbe.cs`只读探针） |
| 相关前序 | 本任务R53只读快查（Sunmeadow Electron33.4.11/app.asar243MB）；`docs\evidence\open-then-attach-multiengine-2026-12-24.md`（R48/49）；chona Round53证据`tools\compat-open-attach\evidence\chona-r53`（Debug11/11） |
| H版本 | 1.87.65.0 / prod1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4 / SHA25659EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
