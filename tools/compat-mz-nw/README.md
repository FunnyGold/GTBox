# compat-mz-nw — task-91 MZ NW 垫片 / 等比适配回归

配套报告：`docs/evidence/mz-nw-compat-2026-12-21.md`。

## 文件

- `run-gui.ps1`：从 task-86 triage 脚本复制的真实主窗 UIA 回归（点「注入运行」→ 宿主截图/OCR/几何 → UIA 关闭 → 主窗回前与残留检查）；输出根改为独立 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\mznw-finish`，用 `-AppExe` 指向隔离 Debug 构建。不改 H 安装版/游戏原件/真实数据。
- `measure-geometry.py`：对整窗截图客户区（x=8..1271,y=30..851）做亮度阈值行/列占比测量，输出主画面带的宽高与位置。
- `collect-evidence.ps1`：把本轮 7 组回归证据与 selftest/build 日志从隔离 runner 复制到 `evidence/`。
- `evidence/`：本轮归档（截图、OCR、result.json、timeline.txt、MZ 组 hosttrace.live/geometry、build-debug.log、selftest-1411-of-1413.log）。

## 复跑示例

```powershell
$w='E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\work-mz-nw-finish'
dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --artifacts-path "$w\artifacts"
$exe="$w\artifacts\bin\GTBox.App\debug\GTBox.exe"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz-nw\run-gui.ps1 -Key ntrhunter -Tag f-mznwfinish -ObserveAfterHostSec 57 -WaitSec 72 -AppExe $exe
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz-nw\run-gui.ps1 -Key princess -Tag f-mznwfinish -ObserveAfterHostSec 41 -WaitSec 52 -AppExe $exe
# PokeBreeder/Abyssal 同理；Mogitate/MV/Twine 用 tools\compat-mz\run-gui.ps1 -Key mz-mogitate|mv-nursery|twine-ashfall -CloseMode host -AppExe $exe
```

selftest 使用隔离 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP`，并在 `--artifacts-path` 隔离输出目录的 `GTBox.App\debug\tests` 建指向仓库 `tests` 的 junction（夹具定位需要），再 `Start-Process $exe -ArgumentList '--selftest' -Wait -PassThru`。本次结果 1411/1413（2 项 Ren'Py 失败，详见报告）。
