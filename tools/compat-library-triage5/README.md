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

Round8b（task-136，H1.87.30）：tenants 延长至t145→t25已到菜单(luma38.5/422色)+裸启同参数t≈20到同菜单→慢加载，P0撤回；adelaide r3 无并发干净轮到中文菜单(luma115.8~116.7/约1570色)，关闭980ms，r1/r2污染作废；unholy 对已存截图逐行亮度分析确认顶56+底55纯黑边、实际画布1264×711=1.7778与原生16:9一致→P1撤回。详见 `docs\evidence\library-coverage-triage8b-2026-12-22.md`；`coverage.md` 更新为已测56/部分8/未测16。

Round8（task-132，H1.87.30 `h18730`）：`run-host-test.ps1` 版本标签改 `h18730`，新增样本 `unholy/ntragent/adelaide/tenants`；`bare-launch.ps1` 本轮用于 ntragent（证据目录名沿用 `bare-<key>-h18728`）。结果：unholy 到主菜单（容器1264×822 vs 原生1280×720，比例P1候选）；ntragent 确认P0（H内置MV宿主黑窗+JS `gameTitle` null，裸启正常）；tenants 干净轮至t24仍近黑（P0待验）；adelaide 两次污染作废（部分/待验）。详见 `docs\evidence\library-coverage-triage8-2026-12-22.md`；`coverage.md` 更新为已测55/部分9/未测16。
