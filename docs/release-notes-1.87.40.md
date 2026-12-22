# GTBox 1.87.40 更新说明（新真实库兼容性 Round 24，ponytail；工作根 H:\File\DeepSeek）

本版按用户 2026-12-23 新工作方式：**直接对 `E:\Other\Game` 真实游戏测试/变更，不再复制隔离副本、不做额外备份**；开发/构建在 `H:\File\DeepSeek\GTBox`，工作根仅保留最新1版；镜像 `E:\LinShi\AI\DSH\软件\GTBox` 保留前5版并同步。本版产品修复：**#19关闭清理800ms延迟重扫竞态收紧**（仅PPID==本GTBox子进程，不再误杀explorer快速重启同路径exe）；真实Arrival在H1.87.39上自然自愈成功（真实LocalLow 0字节Settings已备份并重建合法1051B，到标题）；真实E:\Other\Game库盘点（29,253目录/597,708文件/231含exe目录，152个exe目录在旧H库80 RootDir外）及两个未覆盖真实样本直接实测（EroDungeons Godot4.1.4、Maze Cave 2 Unity Mono）;真实Bastion为纯原版无BepInEx/XUnity，TMP POC2未部署（报告缺口）。**原始#19极冷启进程创建卡住残留仍未闭环（r24early复现）**，详见下。未push/Release/签名。

## 1. 产品修复：#19关闭清理 800ms 延迟重扫竞态收紧
报告 `docs\evidence\embed-close-racefix-2026-12-23.md`；工具/日志 `tools\compat-corrupting-close\out-r24early.log`/`out-r24early2.log`/`out-r24warm.log`、`evidence\selftest-r24-1503pass.log`。**产品源码仅2文件**：`NativeEmbedSession.cs`(+42/-18)、`SelfTest.EmbedDisplay.cs`(+11，2条新断言)；未改其它引擎。
- **旧风险（Round23遗留）**：取消catch立即`KillNewLaunchedProcess`后再`Task.Delay(800)`重扫；旧判定=`不在启动前快照+同名+(PPID==本进程 OR 完整路径一致)`。若取消/关闭后约0.8s内用户手工从explorer快速重启同一路径exe（父为explorer但路径一致），延迟任务可能误杀新实例。
- **最小修复**：`KillNewLaunchedProcess(..., bool requireSelfParent=false)`抽出纯归属判定 `ShouldKillPendingLaunch(seenInSnapshot,snapshotFt,currentFt,parentPid,selfPid,pathMatchesExe,requireSelfParent)`：
  - 启动前快照已有同PID且同创建时间、或当前创建时间不可读(0) → 既有/不明，不杀；
  - `selfPid>4 && parentPid==selfPid` → 本次直接子进程，杀（Windows孤儿PPID仍为原父PID，延迟清理仍能命中取消时已创建的子进程）；
  - `requireSelfParent=true`时其余一律跳过；`false`（立即取消清理、45s+迟到超时清理）保留“完整路径==游戏exe”的shell启动兼容归属。
  - **800ms延迟重扫改 `requireSelfParent:true`**，只杀PPID==当前GTBox的新进程；未删除延迟清理、取消覆盖保留；`shortcut:`注明即时清理仍path-match（毫秒窗口为兼容shell启动的取舍）。
- **自检**：新增2断言（延迟重扫跳过父非self的同路径新进程；既有/时间不可读/路径不符一律不杀），连同既有4条关闭清理断言全过。主代理集成Rebuild Debug **1507/1507 PASS**（`H:\File\DeepSeek\gtbox-audit-20261223\round44-selftest-debug\logs\selftest-20261223-064738.log`；Chona fresh隔离跑1503/1503含6关闭断言PASS）。
- **真实游戏直接测试（E:\Other\Game\F95Zon\完结\Corrupting_your_Guild_Demo_0.3.exe；不复制/不接备份；独立GTBox data）**：
  - **r24early2 加载期关闭通过**：真实路径PID11168于t+1.25s出现，约t+1.87s关宿主；`embedded=null`但H已打“嵌入宽高比”，H日志“强制结束进程树 PID=11168”；**gameGone2965ms/actual2953ms、hostGone2965ms、mainFg2965ms、returnedToMain=True、after命名残留0、finally killedGamePids=[]**。
  - **r24warm 暖嵌入后关闭通过**：真实PID9200，嵌入t+7.61s，点击06:40:50.341；**gameGone934ms/actual922ms、hostGone934ms、mainFg934ms、True、命名残留0、finally killed=[]**（礼貌退出）。
  - **r24early 首次真实启动：复现原始冷启“进程创建被卡住”状态，残留仍发生—原P2未闭环！** 关闭时Process对象尚未返回/WMI `ExecutablePath=null`、Parent=GTBox；关闭后立即清理与800ms延迟重扫都命中PID16196并打WARN（证明延迟判定按PPID==self生效），但after快照（关闭+1.6s）PID16196仍存活，最终由runner finally `Stop-Process -Force`清理；host player returned main window earlier（gameGoneMs=363ms是当时未识别到命名进程）。说明在极冷启动/安全扫描卡创建态，`Process.Kill(true)`未及时生效（可能阻塞/异常被吞），800ms重扫虽命中仍未使进程退出。**Round21的原始68s冷启残留问题仍开放，不能宣称修复闭环。**
- **边界**：800ms内explorer手工快速重启仅纯函数断言覆盖，未真机诱发；立即清理仍按路径匹配；Adopted/UserDetached/embedFailed仅合成断言；极冷启卡创建态需下一轮专门处理（如Job Object指派/更强进程终止/超时重试/等待），本轮未修；仅Godot #19真实游戏+自检。

## 2. 真实 Arrival 直接自愈成功：真实 LocalLow 已由 H1.87.39 产品自然修复（不再还原坏状态）
报告 `docs\evidence\arrival-actual-h18739-2026-12-23.md`；工具/日志 `tools\compat-arrival\run-host-arrival-actual.ps1`、`tools\compat-arrival\evidence\actual-h18739\`。
- **真实游戏**：`E:\Other\Game\合集\NTRMAN合集\Arrival of the Goddess v1.05\ArrivaloftheGoddess.exe`（游戏目录文件未改）。
- **GTBox H1.87.39实际安装版**：`H:\Game\Other\GTBox\GTBox.exe`，实际PID28236，SHA256`4C925E0F…C9EA2`；独立GTBoX数据`H:\File\DeepSeek\gtbox-audit-20261223\data\arrival-h18737-actual-h18739`；真实UI「注入运行」→NativeEmbedSession。
- **真实LocalLow自愈**：真实`Settings.json`原0字节；GTBox日志`[06:53:44] [Naninovel自愈] 检测到0字节设置…已可逆备份为…`；实际生成 `Settings.json.gtbox-empty-bak-20261223-065344-300`（0B，保留原0B内容/mtime2026-12-15 05:18:13）；游戏自身重建`Settings.json` **1051B**（mtime06:54:00），无NRE到标题。**测试后未再恢复坏0字节**：当前真实LocalLow已是合法Settings，用户之后可直接启动；自然备份保留在LocalLow。`GlobalSave.nson`2103B SHA256`852E5728131FFD49F4FB36E8FF639270962B42A4829633CBAEC697054D531B8B`原哈希未变。
- **画面/OCR**：子窗UnityWndClass title ArrivaloftheGoddess rect1264×711 winAspect1.7778；t10/t16 luma0.19/std3.53/7色暗过渡；**t24 luma79.25/std42.63/colors628** OCR含Build v1.05/Arrival…Goddess/©2024-2025 NTRMAN；t32 luma80.74/std43.88/colors629；**t38 luma80.43/std43.48/colors674** 子窗OCR `Press or Click anywhere to Start / Arrival Goddesg / Build v1.05 / ©2024-2025 NTRMAN`（OCR把Goddess误识Goddesg属识别误差）。
- **关闭/残留**：gameGone=hostGone=mainForeground **1004ms**、returnedToMain=True、前景ownPid、residualGamePids=[]、未强杀；测试GTBox28236由脚本finally清理，无残留。
- **未验**：未点Start/正文/翻译/存档/缩放；外置默认LaunchGame真机仍未验（当前UI只暴露注入运行/开始翻译）；未测日区。

## 3. 真实 Bastion TMP POC2部署：目标为纯原版无BepInEx/XUnity基础→未改动、仅报告缺口
报告 `docs\evidence\bastion-tmp-actual-2026-12-23.md`；tools README追加。仅只读盘点，真实游戏**0改动**（文件数/字节盘点前后一致，未启动）。
- 实际目录`E:\Other\Game\F95Zon\未玩\Bastion v6d - Win`仅`Bastion_Data`/`MonoBleedingEdge`/`Bastion.exe`/`UnityCrashHandler64.exe`/`UnityPlayer.dll`（254文件/153,423,679B）；**无BepInEx5.4.23.2、无XUnity.AutoTranslator5.6.1、无doorstop_config/winhttp/version注入器、无AutoTranslatorConfig.ini、无旧POC/font-path/译文**；Managed125文件无Harmony/XUnity依赖。按任务约定未擅自装大套依赖、未部署、未启动真实游戏，不宣称真实部署成功。
- **工具侧补齐**：`tools\compat-new-unity-xunity\tmp-font-poc\`原本无预编译DLL（旧隔离副本已删）；从`H:\File\DeepSeek\gtbox-compat-20261221\new-unity-xunity\evidence\tmp-font-hardening\GtboxTmpCjkPoc2.hardened.dll`复制为`GtboxTmpCjkPoc2.dll`（**15360B，SHA256 `9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8`**），仅工具，不自动捆绑/默认启用，未复制字体。
- **后续真实部署前提**：需用户明确授权在真实Bastion安装BepInEx5.4.23.2+XUnity.AutoTranslator5.6.1+译文/后端配置；此后仅新增`BepInEx\plugins\GtboxTmpCjkPoc2\`（硬化DLL+font-path.txt一行系统OFL Noto OTF路径），不改XUnity config；回滚删除该插件目录。POC仍experimental opt-in不接产品默认；本轮未做。

## 4. 真实 E:\Other\Game 库盘点 + 未覆盖真实新样本直接实测（无复制/无备份）
报告 `docs\evidence\library-actual-triage16-2026-12-23.md`（如子任务落盘；原始数据证据`tools\compat-library-triage5\evidence\round16\summary-round16.json`等、`H:\File\DeepSeek\gtbox-audit-20261223\raw-uncovered-exes.txt`）；工具`tools\compat-library-triage5\run-actual-host.ps1`（新，直接指向真实exe；旧run-host-test未动）。H1.87.39实际安装版，真实库直接运行；未改产品/游戏文件；无人工目视。
- **真实库盘点（只读）**：`E:\Other\Game` 6顶层分区；共 **29,253目录 / 597,708文件 / 416个exe|bat|cmd|lnk / 231个含exe目录**；H库80条ExePath/RootDir全部仍存在；**79个exe目录落在H库80 RootDir内，152个在其外**（含工具/loader/依赖/重复版本；已整理未覆盖候选：哥特少女勇闯恶魔城2/SiNiSistar2 V1.2.1 2.871GB Unity IL2CPP、Maze Cave 2 Unity Mono4.694GB、OkazuMaker Unity+MelonLoader3.47GB、EroDungeons Godot4.1.4 0.559GB、COC2 Package Electron4.02GB、IsekaiNTRInn PyInstaller3.788GB、魔法兽娘学院/変態兎頭巾 WolfRPG、ERAGame等）。
- **① EroDungeons（真实`E:\Other\Game\合集\老画风\EroDungeons\PC\EroDungeons.exe`，Godot4.1.4外置PCK0.559GB，H未覆盖）**：
  - **冷启首轮（H PID15240）**：t8–60仅H原生浅色占位页（host luma234.69/46色 OCR仅标题+乱码“原生…准”）；H日志约注入后 **62s** 才出现嵌入宽高比（Godot首次加载慢），关闭时游戏PID27692未响应被强制结束；game/hostGone3241ms、returned主窗ownPid、残留0。未采样到子窗帧。
  - **warm轮（H PID3224）**：t+14.74s嵌入`Engine title='Ero Dungeons' rect328,140,800×600 client784×561 winAspect1.3333`；t8占位/game RespondingFalse；**干净帧t16/t90**（t16 game前台，t90本H前台，均foreignGtbox=[]、own）呈现相同免责声明：子窗恒**luma19.93/std59.14/dark0.8789/64色**，H/子窗OCR稳定 `EroDungeons Disclaimer … continuing to play you are confirming that you are over legal age… All Characters involved are over the age of 18 I understand.`，游戏RespondingTrue CPU11.23→14.05s WS435→437.5MB/私1.0GB。**污染排除**：t24–75出现`foreignGtbox=[其他debug GTBox PID8940(H:\File\DeepSeek\GTBox\src\GTBox.App\bin\Debug\...)]`，该区间不计；t16/t90干净且内容一致。关闭**gameGone=hostGone=mainForeground3048ms**、returnedTrue/ownPid/残留0。→非Unity冻结P0；Godot冷首次加载约62s可正常到免责声明，warm正常显示，无error；未点同意/菜单/正文/翻译。
- **② Maze Cave 2（真实`E:\Other\Game\合集\New\[RJ01432892][Tokyo Dairy]MazeCave II~肛門の逆襲~\RJ01432892\Maze Cave 2\Maze_Cave_2.exe`，Unity Mono4.694GB，H未覆盖）**：H PID10072，游戏PID23408+UnityCrashHandler7260；t8 H占位页；**t+12.23s嵌入`UnityWndClass title='Maze_Cave_2' rect328,195,1264×711 winAspect1.7778`**（启动参数`-screen-fullscreen 0 -screen-width1264 -screen-height711`）；t16–60全部foreignGtbox=[]、own fg（t8前H，t16本游戏，t24–60本H）；子窗 **luma35.41/36.17/35.98/36.09/36.07、colors848/872/860/861/868**（有渲染深色标题/系统菜单，非黑非白）；整窗OCR读到标题`Maze Cave 2`及中文菜单`新遊戲/設定/離開`（含OCR噪声；子窗OCR空）；游戏RespondingTrue CPU持续增长/WS稳定；无error串。关闭 **gameGone=hostGone=mainForeground1510ms**、returnedTrue/ownPid/残留0。→到标题/系统菜单渲染，无黑屏/卡死P0；未点菜单/正文/翻译；菜单日文/英文OCR部分乱序。
- **未验/边界**：两真实样本未点进正文/存档/缩放/H翻译；无人工目视；库盘点不逐一启动152目录（含工具/依赖）；新增真实候选后续可继续triage；仅E:\Other\Game未复制未备份。

## 5. 最终交付记录（2026-12-23 07:28）
- 代码提交 `eef3b2737123237d72d5a81a62398c754d8d3e65`（1.87.40；docs收尾提交后续补记）。**产品源码仅2文件**：NativeEmbedSession.cs(+42/-18)、SelfTest.EmbedDisplay.cs(+11，2断言)；其余为真实Arrival自愈报告/工具、Bastion实际缺口报告/工具DLL、E:\Other\Game实际库triage报告/证据/runner。
- Debug Rebuild 0错误；仓库根+全新数据 **1507/1507 PASS exit0**（`H:\File\DeepSeek\gtbox-audit-20261223\round44-selftest-debug\logs\selftest-20261223-064738.log`）。
- H 安装版（Setup来自干净eef3b273）：GUI/CLI **1.87.40+eef3b2737123237d72d5a81a62398c754d8d3e65**；**H selftest 首次 1506/1506 PASS exit0**（`h18740-selftest\logs\selftest-20261223-072520.log`）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、exit0**（`round44-uia-smoke-H18740`一次通过）。
- 产物：GTBox-1.87.40-Setup.exe **95,801,260B（91.4MB）**；zip **105,021,578B（100MB）**；瘦身排除docs/evidence。**H工作根dist已清旧1.87.39，只留1.87.40（仅1版）**；**镜像 E:\LinShi\AI\DSH\软件\GTBox\dist 保留 1.87.38 / 1.87.39 / 1.87.40 共3版（≤5）**，1.87.40最新包已复制；镜像git随后ff-only到docs收尾提交；未push GitHub/未Release/未签名（公开最新仍v1.87.18）。
- 本轮真实改动：真实Arrival LocalLow已自然自愈为合法Settings1051B+自然0B备份（**真实用户环境已改善，不再还原坏状态**）；真实Bastion未改动（纯原版缺基础）；E:\Other\Game两真实新样本运行后新修改文件数0；无复制/无备份。**原始#19极冷启进程创建卡住残留仍开放**（r24early复现，next优先）；800ms快速重启竞态仅纯函数未真机；H1.87.40最终仅H selftest首次/UIA/版本确认，未用最终H重跑游戏真机（真实游戏验证用H1.87.39）。
