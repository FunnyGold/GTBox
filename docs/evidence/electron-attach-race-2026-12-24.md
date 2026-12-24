# Round58 Electron显式附加竞态：确认前目标消失（外部WM_CLOSE自有Electron→再点确定）H不新启/不杀/不卡死，overlay保持可关且日志可读失败原因

## 0. 结论（功能/安全全部PASS；overlay体验有明确半成品态：不自动消失、默认运行页不直显失败原因但日志tab与hostlog清晰可读且可真实关闭；非崩溃/卡死/新启/误杀）

- 被测 **H1.87.65**：FileVersion **1.87.65.0**，ProductVersion **1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4**，mtime 2026-12-24 08:52:24，SHA256 `59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实Sunmeadow原exe；不改源码/不提交；无副本/备份/未改游戏文件或存档/无Steam。每轮隔离GTBox data/home+seed与audit `--user-data-dir=<work\userdata-ported>`，移除`ELECTRON_RUN_AS_NODE`；只操作自有Electron/H；真实OS `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch` mtime仍`2026-12-22 20:25:36`未变。
- **竞态实测（最终clean轮 `Sunmeadow-r58-race`，09:53:36–09:54:12；全部7项checks=True）**
  1. 带 `--remote-debugging-port=9555 --user-data-dir=<audit>` 启动真实Sunmeadow：自有Electron根 **PID19684**，窗口 **0x7F0730** title`Sunmeadow Ranch` rect160,90,1600×900；进程集 `[2468,14876,17288,19684]`；H **PID14064**（main hwnd0x890680），隔离library/seed已就绪（seed3,473,564B）。
  2. H真实点`附加运行…`→确认框出现（ThemedDialog title`GTBox` cls`HwndWrapper[GTBox;;8f447479-3648-4707-9340-d18632df655d]`）；确认文本含 **PID19684 / 端口9555 / 页面 app://game/… / 继续附加**（`isConfirm=True hasPID=True hasPort=True page=True`），**先不点确定**。确认原文存`confirm.txt`（含只连接CDP不嵌入/不启动/不写回/断开不结束/项目无译文先只连接不伪造等）。
  3. **仅外部 `PostMessage(WM_CLOSE 0x0010)` 到自有Electron主窗口hwnd0x7F0730，posted=True；等待根+子进程全退出 `electronGoneMs=237ms`，remaining=[]**（未点H结束/断开/关闭、未对Electron taskkill）。
  4. **再点确认框`确定=True`（clickMs=17ms）**，H尝试连接已不存在PID/port9555。
  5. 观察 **16,244ms**：
     - **不启动新Electron**：全过程`newElectronPids=[]`、`currentOwnElectron=[]`、`ownElectronResidual=[]`，无替代进程、无孤儿；
     - **不杀/不误杀**：原Electron已自行退出；H无额外进程终止动作；
     - **H存活/响应/主窗可见/不卡死不崩溃**：`hAlive=True`、`hResponding=True`、`mainVisible=True`、`appExited=False`、无其它对话框（otherDialogs=[]）；
     - **overlay出现但不会自动消失**：`overlayEver=True overlayFirstMs=0 overlayGoneAtMs=-1`（持续16s+，`overlayStillVisible=True`）；非“失败即自动关”，也非无窗口。
     - **overlay默认页（运行tab）原文UIA names**：`GTBOX · 运行覆盖层 | Sunmeadow Ranch | 显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件） | 关闭 × | 运行 | 状态 | 修改 | 日志 | 运行时翻译：尚未就绪 | 运行时统计 | 截图 | 断开附加 | 关闭工具栏 | …`。其中`运行时翻译：尚未就绪`明确不是“开/可用”，也不伪称成功译文/统计；**但默认页未直接显示“附加失败：进程不存在”**，标题仍沿用通用“显式附加已运行 Electron · CDP 注入”，overlay不自动关（体验caveat，见§2）。
     - **日志tab有清晰可读失败原因（真实点`日志`tab读取）**：原文 `[09:53:49] 显式附加已运行 Electron：PID 19684，端口 9555（只连接本地调试端口注入；不嵌入、不启动、不写回）` / **`[09:53:49] 附加失败：进程 PID 19684 已不存在，无法附加。`**（`overlay-log-tab.txt`全文保存；重复日志两次为H内部同事件记录）。
     - **H主hostlog同样清晰WARN**：`[09:53:49] WARN 显式附加已运行 Electron 失败：Sunmeadow Ranch（PID 19684，端口 9555）：进程 PID 19684 已不存在，无法附加。`（`hostlog.txt`）。
  6. **overlay可真实关闭**：默认页有`断开附加`/`关闭工具栏`/`关闭 ×`；实测真实点`关闭工具栏`→标准MessageBox `#32770` 原文 `是(Y) || 否(N) || 关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？`→真实点是(Y)成功→**overlayGoneMs=152ms，overlayVisible=False**；关闭后 H `appAlive=True / responding=True / mainVisible=True / mainForeground=True`；Electron残0（关闭前后`ownElectronResidual=[]`）。
  7. 记录后仅清理自有H PID14064；最终`finalGtbox=[] / finalElectron=[]`，当前GTBox=0/Sunmeadow=0，无自有残留/无孤儿。
- **判读**：按任务标准——不新启/不杀/不崩溃/不卡死，overlay有可读失败（日志tab+主hostlog）且可真实关闭（关闭工具栏145~152ms内消失，H回到前台可见）→**功能/安全PASS**；不强制要求自动消失。**同时如实标注UX caveat**：overlay不会自动消失，默认“运行”页只显示`运行时翻译：尚未就绪`而未把`附加失败：进程已不存在`呈现在首屏；标题沿用`显式附加已运行 Electron · CDP 注入`，关闭确认仍是通用`游戏会继续运行`文案（实际游戏已退/连接失败）。没有误导“已成功翻译/统计可用”，也没有假成功状态；若产品要求失败态首屏直显原因/自动关闭/专门失败标题，建议chona后续作为UX改进（非本轮安全/稳定性故障断言）。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.65.0 / prod1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4 / SHA59EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
| 样本/隔离 | 真实Sunmeadow Ranch.exe（Electron33.4.11）；fresh外部`r58-electron-attach-race\work\Sunmeadow-r58-race\{data,home,userdata-ported}`；settings echo/不联网；seed复制projects gid；GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP指向audit临时；Electron `--user-data-dir=<audit>`；去除ELECTRON_RUN_AS_NODE；真实OS AppData未写 |
| 脚本 | 外部`r58-electron-attach-race\run-r58-race.ps1`（短分步/硬超时；**全部小txt输出，无大Save-Json收尾**：summary.txt/checks.txt/events.log/overlay-*.txt/hostlog.txt；确认前只外部PostMessage WM_CLOSE自有Electron主窗；等树全退再Invoke确定；16s观察overlay/names/新进程/H响应；真实点日志tab；真实点关闭工具栏并处理#32770确认；清理仅自有H/Electron树）；repo副本`tools\compat-open-attach\run-r58-race.ps1` |
| 轻证据（repo，12文件/20,553B，无PNG/work） | `tools\compat-open-attach\evidence\library-r58\Sunmeadow-r58-race\`：summary.txt、checks.txt、events.log、confirm.txt、hostlog.txt、overlay-observation.txt、overlay-first-names.txt、overlay-later-names.txt、overlay-failure-names.txt、overlay-log-tab.txt、overlay-close-confirm.txt；根`run-r58-race-console.txt`；无大PNG/复杂JSON/大日志 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r58-electron-attach-race\`（脚本/console/evidence/work隔离data/home/seed/userdata；work保留以证明隔离userdata；当前无进程） |

## 2. UX caveat / 未验（如实）

- **失败态展示不完整（非崩溃/非卡死）**：overlay默认运行页未直显`附加失败：进程PID19684已不存在`，仅`运行时翻译：尚未就绪`；失败明示位于**日志tab**与**H主hostlog WARN**两处；overlay标题/关闭确认沿用通用adopt模板（“显式附加已运行 Electron·CDP注入”、“游戏会继续运行”），与实际失败/游戏已退不符；overlay不自动关闭，需用户点日志/关闭工具栏/×。功能安全无问题，可真实关闭；是否列产品 UX issue由lead/chona判定。
- 未验：B可选“连接前页面关闭但进程仍在”未测；未人工逐像素目视overlay/关闭框；未测多次重复/其它Electron样本；只读CDP未参与本竞态（H按预期未连接，因为目标已退）。
- 脚本历史说明：首两轮脚本自身`overlayOkay`条件误用关闭后为null的`$ovAfter`导致单项False，已修正并重跑最终clean轮全部7项True；无产品异常；最终证据为clean轮；早期轮summary被同tag覆盖。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\electron-attach-race-2026-12-24.md`；外部audit同副本`...\r58-electron-attach-race\electron-attach-race-2026-12-24.md` |
| 轻证据（repo，12文件/20,553B） | `tools\compat-open-attach\evidence\library-r58\Sunmeadow-r58-race\`+根`run-r58-race-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r58-electron-attach-race\` |
| 脚本（repo副本） | `tools\compat-open-attach\run-r58-race.ps1`（依赖外部`r43-repeat-tests\chona\v2-helpers.ps1`） |
| 相关前序 | `docs\evidence\electron-attach-edge-2026-12-24.md`（R57 A/B安全边界，C竞态未验本轮补齐）；R54/R55/R56 Electron报告 |
| H版本 | FileVersion1.87.65.0；ProductVersion1.87.65+9a20ca025fd0e6893e41fce5813388fdf72f22d4；SHA25659EBD45185A2A0B7460EDC1D803782603BB7E905BBD7176D357BD9402023C7D2 |
