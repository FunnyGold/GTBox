# 真实库新样本 Triage Round17（task-181，H 1.87.40，2026-12-23）

## 0. 结论摘要（先看这里）

- **环境/规则**：工作根 `H:\File\DeepSeek\GTBox`（HEAD `f13db53a`）；安装版 `H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.40.0`，ProductVersion `1.87.40+eef3b2737123237d72d5a81a62398c754d8d3e65`，SHA256 `48D28278289731DDD2E84439C2DB51A29A224D201EA8705E762B4C53A460FF60`。按用户新规则**直接运行 `E:\Other\Game` 真实游戏 exe，不复制隔离副本、不额外备份**；未改产品/版本/未 commit/push/不联网；H data/home/evidence 仅在新 audit `H:\File\DeepSeek\gtbox-audit-20261223\`；未碰其它代理数据，未启动任何 Debug GTBox。
- **本轮实测 1 个新引擎真实样本：COC2 Package（Electron，真实 `E:\Other\Game\合集\老画风\COC2 Package\CoC II.exe`，FileDesc/Product=CoC II，Ver 0.9.7.2692，136,189,440B；目录4.020GB）——发现真实行为：H1.87.40 真实 UIA「注入运行」后宿主窗口从未出现，游戏以独立全屏 `CoC2` Electron 窗口占前台；关闭测试无宿主窗口可关，返回主窗/游戏退出均失败，残4个 CoC II 进程需脚本 finally 清理。**
  - 两轮直接注入均为 `status=not-observed`、`hostWindowsSeen=[]`、`embedded=null`、无任何时点采样/OCR（未取得宿主或游戏画面像素/OCR）；
  - **r1（冷启）**：H PID26420，07:46:04.104 UIA点击；`CoC II.exe` 主进程 PID26820 到 **t+61.82s** 才出现（cmd `... --remote-debugging-port=54488`，parent=H26420），子进程 GPU PID11448(t+63.01s)/utility PID20292(t+63.69s)/renderer PID21264(t+63.69s, `--app-path=...\resources\app --no-sandbox --no-zygote`) 随附；窗口树 `TOP Chrome_WidgetWin_1 pid26820 title='coc2electron'→'CoC2' rect=0,0,1920×1080 client1904×1041` 全屏顶层（Child `Chrome_RenderWidgetHostHWND` + GPU `Intermediate D3D Window`），非H嵌入子窗；H自身主窗仍 visible（GTBox—游戏翻译工作台）但不在前台、无宿主窗口对象；约t+67s关闭测试 `宿主窗口已不存在 sent=False`；`hostGoneMs=304`，**`gameGoneMs=-1 mainForegroundMs=-1 returnedToMain=False foregroundAfterIsOwnPid=False`**，`foregroundAfter={pid26820, process='CoC II', title='CoC2'}`，`residualGameProcesses=[26820,11448,20292,21264]`；finally 清理这四个PID与H26420，`finalResidual=[]`。
  - **r2（warm 长轮150s）**：H PID11564，07:51:34.405 UIA点击；主进程 PID28348 于 **t+1.34s** 出现（`--remote-debugging-port=62361`），GPU PID25792/utility PID25196/renderer PID6888 于t+2.24s出现；**至t+150s仍无宿主窗口/hostWindowsSeen=[]/embedded=null/无OCR**；游戏顶层 `Chrome_WidgetWin_1 title='CoC2' rect0,0,1920×1080 client1904×1041` 全屏前台（title从`coc2electron`变`CoC2`）；t+122.17s 又新增 `CoC II.exe --type=gpu-process ... --disable-gpu-sandbox --use-gl=disabled --gpu-vendor-id=32902 --gpu-device-id=16027` PID20796（Electron GPU进程回退/重启观察，非我们启动）；关闭测试同样 `宿主窗口已不存在 sent=False`；`hostGoneMs=307`、**`gameGoneMs=-1 mainForegroundMs=-1 returnedToMain=False foregroundAfterIsOwnPid=False`**、foregroundAfter=`CoC II` PID28348 title`CoC2`、`residualGameProcesses=[28348,25792,25196,6888]`；finally 清理本轮游戏28348/25792/6888及H11564（25196/20796已自退）；r2 `finalResidual`记录一条刚被kill尚在退出的H11564（ExecutablePath=null），**07:56:36/07:57:38复查系统已无任何GTBox.exe或CoC II.exe残留**，Chona GUI已释放。无H/游戏日志落盘（gtbox-final.log缺失）。
  - **判定/级别**：真实 Electron 新样本在 H1.87.40 真正点击注入后**未嵌入/H宿主窗口缺失/游戏独立全屏占前台/关闭无法回主窗且残4进程**。这与Unity冻结/黑屏Loading不同，**建议作为 Electron 兼容性新 P1 候选（可能P0用户体验：无法在H内使用且关闭H容器失败；根因未定位，未见H错误日志；未取得可读游戏画面OCR，不宣称游戏自身损坏或H翻译失败）**。无P0 Unity冻结类证据。
- **第二样本未测**：原计划优先 COC2 + SiNiSistar2 V1.2.1（Unity IL2CPP）或 GameMaker/WolfRPG 小样本。SiNiSistar2 V1.2.1（2.871GB）静态检查发现随附 `baselib.dll`、`Mod/Localize`、`Mod/Player`、`da7596/ffmpeg.ini/nw.ini/libEGL` 等6字节占位文件及“测试用/转载”免责声明，来源/加载器不明，按任务“不选防盗版可疑样本”**安全跳过未启动**。另两备用 **Magical Monstergirls Academy（GameMaker data.win，0.182GB）**、**変態兎頭巾（WolfRPG Editor ver2.23，0.090GB）** 已静态确认但**未启动**：因 COC2 两轮占用GUI、lead 07:55明确指示立即停止/释放GUI给Chona代理并落报告，本轮不再跑新GUI。故 task 要求的“2个样本”本轮仅完成COC2一个真实样本（结果充分：2轮，1冷1warm）；备用建议下一轮承接，不凑数不伪造第二样本。
- **副作用/数据边界**：无游戏复制/无额外备份；运行后只读扫描 COC2 Package 8,061文件 mtime≥07:45 的**新修改文件数=0**；真实exe/Pck未改；Electron用户数据被APPDATA/LOCALAPPDATA/TEMP重定向到 audit home（`home\coc2-h18740*`内有IndexedDB/Local Storage日志，仅在audit），未触真实用户LocalLow；COC2目录未产生新文件。未终止其它代理进程（r2外来Debug未见到，our runner只kill本轮H/目标游戏树）。收尾系统无GTBox/CoC II进程。

## 1. 选样/静态核查

| 候选 | 路径/大小/引擎线索 | 本轮决策 |
|---|---|---|
| **COC2 Package** | `E:\Other\Game\合集\老画风\COC2 Package\CoC II.exe` 136,189,440B→Electron（内嵌 `Electron`,`FFmpeg`,`v8_context_snapshot`；`resources\app` 目录+Chromium pak/dll）；FileDesc=CoC II,Product=CoC II,Ver=0.9.7.2692；同目录另有 `COC2 CN.exe`57KB / `COC2 CN NoSandbox.exe`4.6KB（未用，选原版CoC II.exe）；`COC2-0.9.7-0.5.0a.rar`、`translator*.rar`（未解压未动） | **已实测两轮**（H1.87.40真实UI注入，无副本） |
| SiNiSistar2 V1.2.1 | `合集\New\[ACT.官中] 哥特少女勇闯恶魔城2 - SiNiSistar2\SiNiSistar2 V1.2.1\SiNiSistar2.exe` 666,624B，FileVer 2022.3.62.7762112，GameAssembly.dll54MB→Unity IL2CPP；但同目录含 `baselib.dll`、`Mod\Localize/Player`、6字节占位文件`da7596/ffmpeg.ini/libEGL/nw.ini`、`免责声明.txt`（“only suitable for testing/Reprinted…”）；父目录有Mod+修改器/存档 | **安全跳过未运行**（随附未知baselib/Mod/占位文件来源不明，不选可疑repack） |
| Magical Monstergirls Academy | `SLG\[SLG.官中] 魔法兽娘学院 - Magical Monstergirls Academy\Ma3.0.2\Magical Monstergirls Academy.exe` 12.3MB，data.win76.98MB+audiogroup*.dat，`GameMaker`字符串；0.182GB | 静态确认安全备用；**未启动**（lead即止/下一轮） |
| 変態兎頭巾 | `SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe` 6.36MB，Product=WOLF RPG Editor ver2.23，Data/Config.exe/GuruguruSMF4.dll；0.090GB | 静态确认安全备用；**未启动** |
| 其它 round16清单 | UTW/ERAGame/Okazu/Isekai等 | 未选未测（见Round16报告 `library-actual-triage16-2026-12-23.md`） |

## 2. 方法

- 复用/扩展 `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-host.ps1`（旧 `run-host-test.ps1` 未改）：标签→h18740；新增绝对真实路径样本 `coc2`（engine='electron'）及备用 `monstergirls`/`hentaiusagi`（未运行）；无游戏复制/备份；`GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261223\data\coc2-h18740[-r2]`，library.json临时1条指向真实exe；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE→audit home。
- 启动前确认零GTBox/零CoC II；使用安装版 `H:\Game\Other\GTBox\GTBox.exe`（H1.87.40 SHA验证通过）；UIA点击主窗「注入运行」；脚本按原逻辑等待宿主窗口/子窗、采样OCR/pixels/procStats/fg/foreign；本轮因宿主窗口从未出现，无常规时点帧（stages仅tree快照），结果记录 `status=not-observed`、窗口树/进程/关闭/残留。无人工目视；结论来自窗口枚举/进程/日志。
- **污染/并发**：r1/r2未见 `foreignGtbox`（因无常规stage），但r1前/期间无它方GTBox（脚本启动时`waitedForFreeSec=0`/preexisting=[]）；r2启动前曾遇它方GTBox PID18656（07:50:06一次尝试被脚本precheck中止未启动），随后等空档07:51:22才启动，脚本preexisting=[]；r2运行期间未记录foreignGtbox（stages只有tree）但无其它GTBox在窗口树中；本轮未启动任何debug GTBox。r2 t+122s的Electron GPU进程PID20796是COC2自己的子进程（cmd parent28348），非它方。

## 3. 逐轮证据

### 3.1 COC2 r1（冷启）
- 外部：`H:\File\DeepSeek\gtbox-audit-20261223\logs\r17-host-coc2.log`、`...\evidence\coc2-h18740\`（result.json/timeline.txt/00-main.png/03-processes.json/04-*/05-after-close*）；仓库轻量：`evidence\round17\summary-round17.json`、`coc2-r1-key-lines.log`、`coc2-r1-timeline.txt`。
- H启动PID26420 07:45:58.7；H验收SHA通过；UIA点击07:46:04.104=True；H主窗 visible=True hwnd0xB3024A rect320,110,1280×860；hostWindowsSeen=[]；hiddenTopWindows仅GTBox覆盖层(64×44)；clickedInjectRun=True。
- 07:47:06.240（t+61.82s）`CoC II.exe` PID26820出现（cmd `CoC II.exe --remote-debugging-port=54488`，parent26420，真实路径）；07:47:07.455 GPU子PID11448；07:47:07.674窗口树变化 TOP `Chrome_WidgetWin_1 pid26820 title='coc2electron' rect0,0,1920,1080 client1904×1041`；07:47:08.09 utility PID20292/renderer PID21264（renderer cmd `--app-path=...\resources\app --no-sandbox --no-zygote`）；player stderr出现`DevTools listening on ws://127.0.0.1:54488/devtools/browser/...`（Electron正常stderr，被PS记为NativeCommandError，不是H崩溃日志）。
- 07:47:11.243关闭测试：`宿主窗口已不存在`；`无宿主窗口可关 sent=False；隔离游戏进程=26820,11448,20292,21264`；关闭观察结束：`gameGoneMs=-1 hostGoneMs=304 mainForegroundMs=-1 returnedToMain=False foregroundAfterIsOwnPid=False foregroundAfter={pid26820,CoC II,title CoC2} residualGamePids=[26820,11448,20292,21264] mainAfter.visible=True mainFg=False`；finally killedGamePids=[26820,11448,20292,21264], killedAppPid=26420，finalResidual=[]。

### 3.2 COC2 r2（warm 150s）
- 外部：`...\logs\r17-host-coc2-r2.log`、`...\evidence\coc2-h18740-r2\`；仓库轻量：`summary-round17.json`、`coc2-r2-key-lines.log`、`coc2-r2-timeline.txt`。
- H启动PID11564 07:51:22（precheck空档）；UIA点击07:51:34.405=True；t+1.34s主PID28348出现（port62361）；t+2.24s GPU25792/utility25196/renderer6888；窗口树 TOP `Chrome_WidgetWin_1 pid28348 title='CoC2' rect0,0,1920×1080 client1904×1041` + Chrome_RenderWidgetHostHWND + Intermediate D3D Window；H主窗visible=True hwnd0x590B1A rect320,110,1280×860；hostWindowsSeen=[]；**t+10/20/30/45/60/70/80/90/105/120/140均无宿主窗口/无采样帧（stages仅tree-ed346a/tree-cf0a09）**；t+122.17s新增GPU子PID20796（`--disable-gpu-sandbox --use-gl=disabled --gpu-vendor-id=32902 --gpu-device-id=16027`；Electron自起，非本轮其它代理）；07:54:05.166关闭测试：`宿主窗口已不存在`；`sent=False；隔离游戏进程=28348,25792,25196,6888`；result close: `gameGoneMs=-1 hostGoneMs=307 mainForegroundMs=-1 returnedToMain=False foregroundAfterIsOwnPid=False foregroundAfter={pid28348,CoC II,title CoC2}`；after.residual四PID；finally killedGamePids=[28348,25792,6888] killedAppPid=11564；finalResidual一条刚kill尚退出H11564(ExecutablePath null)；07:56:36/07:57:38复查系统无GTBox/CoC II残留。
- r1/r2均无H日志文件（`gtbox-final.log`不存在），无OCR/像素采样；无法确认CoC2内部是否已到标题/菜单（不宣称其可玩/损坏/翻译失败）。不重跑（lead 07:55指示即止释放GUI给Chona）。

## 4. 观察与归类

1. **H未创建/未保留Electron宿主窗口**：两轮H1.87.40对真实CoC II Electron的注入点击后，`hostWindowsSeen=[]`、无嵌入子窗、无采样帧；H主窗仍alive但无宿主容器，关闭测试找不到宿主窗口。与Sunmeadow等已支持Electron样本不同（未作对照，不推断根因）。
2. **游戏独立全屏显示且前台占据**：Electron `CoC2` `Chrome_WidgetWin_1` 1920×1080全屏顶层；H主窗不在前台；用户看到游戏而不是H宿主；无OCR证据无法审画面内容。
3. **关闭/残留**：关闭测试`sent=False`（无宿主窗口）；`returnedToMain=False`、`foregroundAfterIsOwnPid=False`、`residualGameProcesses=4`；脚本finally强清本轮游戏树与H后无残留；说明正常宿主关闭/清理路径没有覆盖该分支，属于用户关闭时可能遗留游戏进程的兼容性风险（P1候选；非血本环境出厂默认真实库条目，本样本是库外新候选）。
4. **r1冷启61.82s才起进程 vs r2 warm 1.34s**：Electron首次启动/缓存初始化很慢；非嵌入后冻结，未跑裸启对照，不能区分H启动前耗时/Electron自身。r2 122s GPU进程重启值得关注（可能GPU/渲染问题，未取到窗口内容无法判断黑屏与否）。
5. **无新Unity冻结P0**；未测试Unity IL2CPP（SiNiSistar2安全跳过）与GameMaker/WolfRPG（lead即止未跑）。

## 5. 未验与限制

- 仅1个样本COC2两轮；第二样本未测（原因见§0/§2）；备用GameMaker/WolfRPG/其它候选未测。
- COC2无H宿主/游戏OCR/pixel采样：不能判断CoC2内部画面是否可读/有无黑屏/是否需网络/是否可玩；只确认H1.87.40真实注入后宿主窗口缺失、Electron全屏窗口在前台、关闭失败残4进程；根因未定位（无H错误日志/未抓Electron CDP/未做裸启对照）；未点游戏菜单。
- 无人工目视（模型不支持图像输入、modlens无provider）；未改产品/版本、未commit/push、未联网；真实COC2目录新修改0；未复制/未备份；未触碰其它代理数据；07:56后无残留进程，GUI已释放给Chona。

## 6. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage17-2026-12-23.md` |
| 工具 | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-host.ps1`（h18740标签；新增coc2及未跑备用monstergirls/hentaiusagi；旧run-host-test.ps1未改） |
| 仓库轻量证据（54,884B纯文本/5文件） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\evidence\round17\{summary-round17.json, coc2-r1-key-lines.log, coc2-r1-timeline.txt, coc2-r2-key-lines.log, coc2-r2-timeline.txt}`（无图片/缓存/副本） |
| 外部完整证据/运行目录 | `H:\File\DeepSeek\gtbox-audit-20261223\logs\r17-host-coc2*.log`、`...\evidence\{coc2-h18740,coc2-h18740-r2}\`、隔离data/home `...\{data,home}\coc2-h18740*` |
| 真实exe | `E:\Other\Game\合集\老画风\COC2 Package\CoC II.exe`（未改/未复制；同目录rar未动） |
| 前轮 | `docs\evidence\library-actual-triage16-2026-12-23.md`、`...15`等；Round16同根 |
