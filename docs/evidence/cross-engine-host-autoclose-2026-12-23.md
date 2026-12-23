# Round40 跨引擎真实自动关闭验证：WOLF RPG Editor 2.23 warm（H1.87.55）

## 0. 结论

- **PASS｜未发现新产品 bug/P0/P1。** H1.87.55 安装版真实 UI 注入真实 WOLF2.23 `変態兎頭巾`（warm，真实 `E:\Other\Game` exe 直接运行，无副本/无备份/不编辑存档/独立 data+home）→真实嵌入→**仅向嵌入游戏窗口 PostMessage WM_CLOSE**→游戏自行退出→**宿主顶层窗口自动消失、H 主进程同一 PID 存活、GTBox 原主窗回前且可见/非最小化/前台 ownPid、游戏残留0**；持久主日志 **`宿主自动关闭：游戏进程已退出（exit=0），自动关闭宿主并返回 GTBox 主界面。` 恰好1次**，无 OnClosing 强杀（`未响应关闭请求/强制结束/启动失败` 均0行）。关闭观察：**gameGoneMs=1136、hostGoneMs=1136、mainForegroundMs=1136**（observeMs=2085）。
- 本轮补足 R39 仅 UTW/UE 样本的跨引擎证据：**非UE（WOLF2.23）真实暖启动路径同样满足自动关闭日志恰好一次/exit=0/回原主窗/残0**。未启动 Steam/游戏库其它/网络；与 chona/lead 的其它 H 无并发（启动前后核验，当前 GTBox=0/Game=0）。

## 1. 环境/被测对象

| 项 | 实际值 |
|---|---|
| 工作根/HEAD | `H:\File\DeepSeek\GTBox`，HEAD `9558a0b4`（1.87.55交付） |
| H安装版 | `H:\Game\Other\GTBox\GTBox.exe`；FileVersion **1.87.55.0**；ProductVersion `1.87.55+6264ef1cfaa4e00f12c5e0b40cc01425eea79ac2`；bytes72,151,652；mtime 2026-12-23 20:47:06；SHA256 `ED7B242354051AE3CD0B60BBC9930A381850AF6F8A2D657B55B65BC141BCB1CE`（脚本00-executable/runtime核验实际启动路径/hash一致） |
| 真实游戏 | `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（WOLF RPG Editor ver2.23，6,365,184B）；**直接运行真实exe，未复制/未额外备份/未编辑任何游戏文件或存档** |
| 隔离环境 | H启动环境 `GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261223\data\hentaiusagi-h18741-r40autoclose`、APPDATA/TEMP指向 `...\home\hentaiusagi-h18741-r40autoclose\AppData\{Roaming,Temp}`；临时 library.json 1条指向该真实exe（generic/自定义入口）；不改模板/真实`H:\Game\Other\GTBox\data`/不触其它游戏数据 |
| 脚本/输出 | 外部审计 `H:\File\DeepSeek\gtbox-audit-20261223\r40-autoclose\`：`run-wolf-autoclose.ps1`（由本代理R18历史解包 runner 复制到外部后**仅改关闭段**：由关宿主改为对已嵌入游戏窗口调用 `WinProbe.CloseWindow`→`PostMessage(0x0010)`；另将其`repoRoot`固定指仓库以加载只读WinProbe/WinAspect；未改产品/原runner/未写repo脚本）；`run-console.txt`；`light-evidence\`；完整截图/work外部`evidence\hentaiusagi-h18741-r40autoclose\`、`data\...\`、`home\...`（仓库不复制图片/work） |
| 启动前空档 | 运行前确认GTBox=0/目标Game=0；21:29:43 free；`preexistingGtbox=[]`；运行中 `foreignGtbox` 无外来H（仅本人H24916）。结束后当前GTBox=0/Game=0 |

## 2. 真实时序与嵌入/自关结果（均来自 result.json/timeline/日志原文）

- 21:29:47–48 验收 H1.87.55并启动自有H **PID24916**（主窗hwnd `0x14D0DFC`，title`GTBox — 游戏翻译工作台`，rect320,110,1280×860）；21:29:53.632 主窗按钮含 `注入运行`。
- **21:29:54.427 真实UIA点击「注入运行」=True**；21:29:55.093 宿主顶层窗口出现 `hwnd=0xF20EB2` title`GTBox · 変態兎頭巾`；21:29:55.968 覆盖层`GTBox 覆盖层`；**21:29:56.552（t+1.67s）真实游戏进程出现 PID36900**，path=`E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（parent=H24916，非预存进程）。
- 21:29:57.249 游戏初始顶层 WOLF 窗口 `hwnd=0x5F0EEA`（cls为Shift-JIS乱码`怴婯僎乕儉 System Start-up…`；title`Starting up, initializing system`；rect464,219,976×579/client960×540）。
- **21:29:59.748（t+4.22s）已嵌入宿主内**：`SUB hwnd=0x5F0EEA pid=36900 parent=0x430F7C rootOwner=0xF20EB2 top=False depth=2 rect=480,281,960×540 client=960×540 winAspect=1.7778`；宿主内部Static为`0x430F7C rect328,140,1264×822`（游戏在Static内居中，相对Static约152,141，四边留白152/141/152/141）。H主日志对应：`[21:29:56] 嵌入宽高比：客户区1.778，窗口1.686，启动1.778 → 按设计比例等比处理`；`[21:29:59] 嵌入尺寸回退：请求800×600未被采纳（实际960×540，固定尺寸窗口）→按原生尺寸在宿主内居中(152,141)，仅SWP_NOSIZE定位（结果=True）`；同秒请求1264×711亦回退相同。t8/t16标题已变为`F4:Change Display / F8:Change Info`；子窗luma51.05/std70.83/dark0.4506/colors974；H/Game `Responding=True`；H CPU5.23→5.36s WS253.7→253.1MB；Game CPU9.73s WS229.3→228MB（warm，CPU不再上涨符合等待输入）；t8/t16 foregroundAtStage依次为Game#36900 / H#24916；无其它GTBox污染。
- **21:30:16.391（t+~26s）自动关闭触发（脚本close段唯一主动动作）**：对**已嵌入游戏窗口** `hwnd=0x5F0EEA`（pid36900, rect480,281,960×540）执行 `[CompatTriage.WinProbe]::CloseWindow(gameHwnd)`；其实现为 `PostMessage(hwnd,0x0010,0,0)`（WM_CLOSE）。`result.close.action='game-WM_CLOSE 0x5F0EEA sent=True'`、`sent=True`。**未向宿主发送UIA关闭/未给宿主WM_CLOSE/未给Alt+F4/未Kill/未Stop-Process游戏或宿主**；关闭前游戏PID列表[36900]，H app活着。
- **自动关闭观察（发送后）**：
  - `gameGoneMs=1136`（自有游戏进程从观察循环起首次0个，Game PID36900退出）；
  - `hostGoneMs=1136`（宿主顶层窗口0xF20EB2不再有效，Static/子窗随宿主消失；`after.oldHostWindowsAlive=[]`）；
  - `mainForegroundMs=1136`（GTBox主窗`0x14D0DFC`回到前台；`mainAfter.visible=True, iconic=False, enabled=True, isForeground=True, rect320,110,1280×860`）；
  - `observeMs=2085`；`returnedToMain=True`；`foregroundAfter=hwnd0x14D0DFC pid24916 GTBox title'GTBox — 游戏翻译工作台'`，`foregroundAfterIsOwnPid=True`。
- **最终状态（观察完成后）**：`after.appAlive=True, appPid=24916`（同一H主进程存活）；`after.hostVisibleTitles=[]`；`after.residualGameProcesses=[]`；`finalResidual=[]`；主日志拷贝`gtbox-final.log`已持久。
- **finally（仅在观察与证据写盘后）**：`killedGamePids=[]`、`killedAppPid=24916`（只清理本次自有H；无残留游戏进程需清理）；脚本未杀/未触碰其它GTBox；最终系统GTBox=0/目标Game=0。

## 3. 持久主日志取证（核心断言）

隔离数据持久主日志：`...\data\hentaiusagi-h18741-r40autoclose\logs\gtbox-20261223.log`（916B，SHA256前缀 `79f56252ed86d1dc`；evidence拷贝`gtbox-final.log`同916B同SHA256）；**整份日志只有6行**：

```
[21:29:54] INFO  [接管检查] 扫描 283 个进程，可读路径 266，同名 0，未命中 Game.exe
[21:29:55] INFO  [启动器追踪] 启动前快照：可见进程 283 个，其中位于游戏根目录 0 个（PID+创建时间已记录，既有进程不作为本次候选）
[21:29:56] INFO  嵌入宽高比：客户区 1.778，窗口 1.686，启动 1.778 → 按设计比例等比处理
[21:29:59] INFO  嵌入尺寸回退：请求 800×600 未被采纳（实际 960×540，固定尺寸窗口）→ 按原生尺寸在宿主内居中 (152,141)，仅 SWP_NOSIZE 定位（结果=True）
[21:29:59] INFO  嵌入尺寸回退：请求 1264×711 未被采纳（实际 960×540，固定尺寸窗口）→ 按原生尺寸在宿主内居中 (152,141)，仅 SWP_NOSIZE 定位（结果=True）
[21:30:16] INFO  宿主自动关闭：游戏进程已退出（exit=0），自动关闭宿主并返回 GTBox 主界面。
```

- `宿主自动关闭：` 出现次数 **1**；`游戏进程已退出` 行数 **1**；**exit=0**；
- `未响应关闭请求` / `强制结束` / `启动失败` / OnClosing 强杀行数 **0**（脚本对整份日志匹配0）；也无其它 `宿主自动关闭` 行；
- 该日志位于**持久data**而非仅内存/控制台；证据目录`gtbox-final.log`与数据主日志字节哈希相同；进程全部退出后仍可读。
- 与 R39 证据相符：R39 UTW自动关闭当时落主日志新增行；本轮 WOLF warm 独立复验该路径在非UE引擎同样生效。

## 4. 证据索引（轻量在外部，供lead收repo）

| 项目 | 路径 |
|---|---|
| 外部审计根（脚本/大输出/work/截图） | `H:\File\DeepSeek\gtbox-audit-20261223\r40-autoclose\`；完整运行证据 `...\evidence\hentaiusagi-h18741-r40autoclose\`（result.json 108,623B、timeline.txt、gtbox-final.log、03-*/04-*/05-* 截图/几何均在外部，不入repo）；隔离data/home `...\data\hentaiusagi-h18741-r40autoclose`、`...\home\hentaiusagi-h18741-r40autoclose` |
| 轻量证据（外部，lead可复制） | `...\r40-autoclose\light-evidence\{result.json(108.6KB),timeline.txt(6.6KB),gtbox-final.log(916B),03-processes.json,04-before-close.processes.json,run-console.txt(12.5KB),run-wolf-autoclose.ps1(50.5KB)}` |
| 新脚本（外部；未写repo脚本） | `...\r40-autoclose\run-wolf-autoclose.ps1`（PS5语法0错；只改外部副本关闭段，原repo generic17/wolf-robust/H产品均未动） |
| 本报告 | 外部 `...\r40-autoclose\cross-engine-host-autoclose-2026-12-23.md`；并已复制到 `H:\File\DeepSeek\GTBox\docs\evidence\cross-engine-host-autoclose-2026-12-23.md` 供收尾（按任务报告路径） |
| 历史参考 | `docs\evidence\host-post-exit-guards-2026-12-23.md`（R39 UTW UE exit=0单次日志）、`docs\evidence\wolf-embed-robust-2026-12-23.md`、`tools\compat-wolf-embed\README.md` |

## 5. 未验/限制（如实）

- 本轮仅 **WOLF2.23 変態兎頭巾 warm 一次**；未在本轮重复 UTW/UE、Electron、RGSS 等其它引擎自动关闭（UTW R39已由lead/chona真机取证；本轮目标为非UE补足）；未测 WOLF cold 首次超慢启动/取消启动/深色/最大化等状态下的自动关闭；
- 关闭时游戏还停在WOLF startup/F4 F8提示画面（t8/t16 luma/OCR子窗只读到`F4:Change Display / F8:Change Info`/少量OCR噪声，无自动进入正文）；仅验证到嵌入画面+自行退出→宿主自动关闭，不影响“仅关游戏窗口”的结论；未点击游戏任何按钮/未进正文/未编辑存档；WOLF自身在home/真实目录的配置/缓存写入属其正常运行，本代理未备份/未回滚/未编辑。
- 关闭后仅观察主窗回到前台并确认同一PID/残0，持续约2.1s；未继续在回原主窗后再次注入/长稳测试；未验证退出码非0/多次事件竞争场景（仅本轮exit=0单次计数真机）。
- 自动化说明：历史runner在观察后finally会 `Stop-Process -Force` 自有H PID将回原主窗的主界面保留（脚本清理会结束验收H，因此证据读自进程清理前的result/日志；finally记录`killedAppPid=24916`, `killedGamePids=[]`，非H自动关闭强杀，也无游戏残留）；脚本运行期间有 libpng warning（游戏/图像库噪声，非H错误）。
