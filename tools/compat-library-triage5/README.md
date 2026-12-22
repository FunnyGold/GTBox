Round15（task-173）：#14 Arrival 按既有 H1.87.37 实际复验证据（arrival-h18737-verify）部分→已测，注记仅H1.87.37复验/0字节Naninovel Settings可逆自愈/旧备份留存/真实LocalLow已还原0B/外置LaunchGame真机入口未验/未点Start正文翻译。**#29 Project Hadal** 原件V0.3141副本H1.87.38真实注入一轮：t8~24重型加载+它方debug污染不作数；t32~60 foreign0/own fg嵌入Engine 800×600稳定luma45.02/std38.73/dark0.25/220色、OCR空、Responding=True、关闭1523ms回原ownPid/残留0；部分→已测（仅嵌入渲染/关闭证据，未确认菜单可玩；如严口径可回退部分）。轻量证据 `evidence\round15\`（39KB文本）；详见 `docs\evidence\library-coverage-triage15-2026-12-23.md`；`coverage.md` **已测75/部分5/未测0**（严格通过口径可74/6/0）。

Round14（task-170，H1.87.37 `h18737`）：部分样本升级复测，新增样本 `tane/sachiko`。**#6 种付勇者传2** 部分→已测：无并发内置WebView2宿主到Select Language屏(JP/EN/ZH-TW)，t8~32 luma4.51~4.57/dark0.9405/57~58色、foreign0/own H，关闭380/382/382ms/ownPid/残留0。**#31 Sachiko** 部分→已测：Godot 4.7.0单exe，t+5.64s嵌入Engine 幸子の幸福論 1264×711/1.7778；t8启动图luma111.64/20色 Honey Jam→t16~60菜单luma38.02/35色 OCR英文标题+日文菜单乱序，foreign0/own fg，关闭917/917/917ms/ownPid/残留0。轻量证据 `evidence\round14\`（64.6KB文本）；详见 `docs\evidence\library-coverage-triage14-2026-12-22.md`；`coverage.md` **已测73/部分7/未测0**。

Round13（task-165，H1.87.36 `h18736`）：新增样本 `corrupting/ivav`。**#19 Corrupting_your_Guild_Demo_0.3** 实为单exe Godot4.7.2约1.35GB（库RootDir合集口径14.4GB不采用）；只复制单exe；warm长轮嵌入Engine 1264×696，t10~120整窗OCR成人18+门禁稳定（干净子窗luma30/std24.31/120色），关闭1415ms/ownPid/残留0；冷启首轮~68s才触发嵌入，关闭遗留PID368由finally清理（P2冷启/加载期关闭提示）。**#7 IVAV** 12.062GB完整复制；H干净轮嵌入UnityWndClass IVAV2 1264×711：t8/16白亮启动/成人警告luma249/168色→t24~60语言选择屏luma5.59/dark0.9594/43色 OCR日本語/English，关闭861ms/ownPid/残留0。轻量证据 `evidence\round13\`（196KB文本）；详见 `docs\evidence\library-coverage-triage13-2026-12-22.md`；`coverage.md` **已测71/部分9/未测0**。

Round12（task-155，H1.87.34 `h18734`）：新增样本 `rh2/arrival`；**RH2(#30) 无并发干净轮通过到英文主菜单**（t24/32 luma71.45/71.35、colors514/520，OCR Start/Continue/Gallery/Config/Credits/Quit/©2021 NTRMAN；关闭1069ms/ownPid/残留0）。**Arrival(#14) 部分/未验**：H干净轮r3 t10~80恒暗luma7.16/8色、CPU1.55→3.58s缓升；同副本裸启同参数t10~108亦恒暗luma9.42/23色、OCR仅标题→双方均未到菜单，非H独有，不判H P0；r1/r2受Electron污染作废；H关闭999ms/ownPid/残留0。轻量证据 `evidence\round12\`（165KB文本）；详见 `docs\evidence\library-coverage-triage12-2026-12-22.md`；`coverage.md` **已测69/部分9/未测2**（未测仅#7 IVAV12GB、#19 CKGuild14GB超大）。

Round11（task-153，H1.87.33 `h18733`）：新增样本 `muichi/campmom/christa/queen`；campmom干净通过到英文菜单(luma88.1/755色,关闭1066ms)、queen r2干净通过到中文菜单(luma147.44/1177色,关闭1018ms)、muichi内置MV宿主到标题线索(luma55/约1870色,OCR乱码,关闭430ms)；**christa确认P0：H嵌入黑屏停滞≥约92s(luma0.19/7色,CPU3.84s冻结)而裸启同参数约14s到英文菜单(luma78.56/443色)**，关闭1123ms/ownPid/残留0。轻量证据 `evidence\round11\`（246KB文本）；详见 `docs\evidence\library-coverage-triage11-2026-12-22.md`；`coverage.md` 已测68/部分8/未测4。

# compat-library-triage5：H 库 80 条覆盖盘点 + 未测游戏隔离 triage

对应报告：`docs\evidence\library-coverage-triage5-2026-12-22.md`。只读 H `library.json`/原件；运行副本、data、home、evidence、logs 全在外部 `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\`，不写仓库/H 数据。

- `coverage.py`：只读 H 库 → 同目录 `coverage.md`；可选 `--json <外部根>\coverage.json`。断言 80 条全部有状态。
- `inventory.py [--out <外部>\inventory.json]`：只读列出 80 条引擎/路径/存在性/大小/文件数。
- `run-host-test.ps1 -Key <genes|immortal|phereon|mother|lustvoyage> [-SampleOffsets '8,16,24'] [-WaitSec 32] [-Tag clean] [-WaitFreeSec 150]`：真实 H 1.87.27 GUI UIA「注入运行」+ 截图/OCR/关闭回主窗。只等待 H 安装版自身（按 ExecutablePath），不杀其它子任务 GTBox；运行期无互斥锁，并发调度须串行 H 轮次；关闭后请核对 `close.foregroundAfter.pid == result.appPid`。需 Windows PowerShell 5.1（文件 UTF-8 BOM）。
- `bare-launch.ps1 -Key <key> -ExeRel '<exe>' [-WaitSec 30] [-ShotTimes '6,14,24']`：隔离副本裸启动对照。

```powershell
python -X utf8 tools\compat-library-triage5\coverage.py --json E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\coverage.json
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-library-triage5\bare-launch.ps1 -Key phereon -ExeRel PortalsOfPhereon.exe -WaitSec 30 -ShotTimes '6,14,24'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-library-triage5\run-host-test.ps1 -Key phereon -SampleOffsets '8,16,24' -WaitSec 32 -Tag long
```

已知限制（task-114）：`phereon` H1.87.27 嵌入近黑静止为 P0 候选；`mother` 首轮被并发 H 覆盖污染作废；`lustvoyage` H 未执行（仅裸启）。

Round10（task-143，H1.87.32 `h18732`）：新增样本 `hc3/chona/ruralhome/seedwife`；4轮有效结论：hc3(MV内置宿主 t10~45干净，仅标题OCR luma43.5/约1280色，关闭481ms)、ruralhome(Unity+Naninovel t8~32，英文菜单luma38.9~39.0/425~434色，关闭2192ms)、seedwife(Unity Mono r3暗色菜单luma8.72/59色 OCR START/Seed/EXTRA/CONFIG/CREDITS/QUIT，关闭1134ms；r1/r2受Sunmeadow污染作废)、**chona(Unity Mono)确认P0：H嵌入卡Loading≥90s(luma0.28/15色,CPU/WS冻结)而裸启同参数约20s到标题屏luma113/728色 OCR Click Anywhere to Start**；chona关闭1010ms/ownPid/残留0；四轮均ownPid/残留0。轻量证据 `evidence\round10\`（244KB文本）；详见 `docs\evidence\library-coverage-triage10-2026-12-22.md`；`coverage.md` 已测64/部分8/未测8。

Round9（task-139，H1.87.31）：新增样本 `sana/sakura/seasons/adelaideinn` 四轮无并发有效；Sana(MV内置宿主 t8~24干净)到英文主菜单 luma67.3/627色、关闭345~346ms；Sakura(MZ内置宿主 t8~32干净)到标题画面 luma108/约1930色 OCR仅标题、关闭370/372ms；Seasons(Unity Mono)慢加载约30–45s到英文菜单 luma25.7/428色、关闭866ms；Adelaide_Inn(Unity Mono+Naninovel)到英文菜单 luma77.6~80.6/约500色、关闭1538ms；4/4 ownPid/残留0，无P0。详见 `docs\evidence\library-coverage-triage9-2026-12-22.md`；轻量证据 `tools\compat-library-triage5\evidence\round9\`（116KB文本）；`coverage.md` 已测60/部分8/未测12。

Round8b（task-136，H1.87.30）：tenants 延长至t145→t25已到菜单(luma38.5/422色)+裸启同参数t≈20到同菜单→慢加载，P0撤回；adelaide r3 无并发干净轮到中文菜单(luma115.8~116.7/约1570色)，关闭980ms，r1/r2污染作废；unholy 对已存截图逐行亮度分析确认顶56+底55纯黑边、实际画布1264×711=1.7778与原生16:9一致→P1撤回。详见 `docs\evidence\library-coverage-triage8b-2026-12-22.md`；`coverage.md` 更新为已测56/部分8/未测16。

Round8（task-132，H1.87.30 `h18730`）：`run-host-test.ps1` 版本标签改 `h18730`，新增样本 `unholy/ntragent/adelaide/tenants`；`bare-launch.ps1` 本轮用于 ntragent（证据目录名沿用 `bare-<key>-h18728`）。结果：unholy 到主菜单（容器1264×822 vs 原生1280×720，比例P1候选）；ntragent 确认P0（H内置MV宿主黑窗+JS `gameTitle` null，裸启正常）；tenants 干净轮至t24仍近黑（P0待验）；adelaide 两次污染作废（部分/待验）。详见 `docs\evidence\library-coverage-triage8-2026-12-22.md`；`coverage.md` 更新为已测55/部分9/未测16。
