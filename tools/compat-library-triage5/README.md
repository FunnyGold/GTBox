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

Round6（task-120，H1.87.28 `h18728`）更新：脚本版本标签改为 `h18728`，新增严格启动前零 `GTBox.exe` 等待、逐时点 `procStats/foreignGtbox/foregroundAtStage`、`close.foregroundAfterIsOwnPid`；`bare-launch.ps1` 新增 `-ChildArgs` 与 `-Tag`、GTBox 预检；样本键新增 `phereon-nodoorstop`（仅外部隔离副本 `enabled=false`，原配置备份 `.task120-orig`）。结果：Phereon 正常副本 t10~110 与禁 Doorstop 副本 r2 均通过，Mother's Lessons r6 与 Lust Voyage r2 干净轮通过；详见 `docs\evidence\library-coverage-triage6-2026-12-22.md`。`coverage.md` 更新为已测52/部分8/未测20。
