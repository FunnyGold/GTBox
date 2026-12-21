# compat-mz-recheck — 1.87.24 MZ 复核（task-100）

配套报告：`docs/evidence/mz-recheck-1.87.24-2026-12-21.md`。

## 内容

- `run-multi.ps1`：真实 GTBox 主窗 UIA「注入运行」→ 按 `-ShotTimesCsv` 在宿主出现后多个秒点截图（每帧存 PNG、几何 JSON、zh/en OCR、像素统计）→ UIA 关闭宿主 → 主窗回前/残留检查。`-AppExe` 可指向 H 安装版或隔离 Debug；游戏副本只读，数据/日志/证据写在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\mzrecheck`（不写仓库/原件/H 数据）。`-AllowOtherGtbox` 仅用于桌面另有他人 GTBox 进程时并发观察，此时截图可能被别的置顶窗口短暂遮挡，须检查 OCR 是否混入无关窗口文字。
- `analyze-mogitate.py`：对 `mz-mogitate-h18724` 多帧 `03-tNN.png` 量客户区(1264×822)内画布列/行边界、居中、侧栏亮度，并生成菜单裁剪 `tNN_menu_native.png`/`tNN_menu_2x.png` 等供 OCR。
- `evidence/`：`mogitate-h18724/`（H1.87.24 在 30/45/60/75s 四帧）、`ntrhunter-h18724/`、`mogitate-18722-baseline/`（1.87.22 隔离 Debug 标题帧）、`mogitate-18723-before/`（1.87.23 隔离 Debug 整窗 OCR 空帧）、`mogitate-18723-analysis/`（对该帧的裁剪/放大）、`mogitate-ocr-matrix.txt`；其余样本见各目录。

## 复跑示例

```powershell
# H1.87.24（版本 1.87.24+6de8e2ea…；sha256 1EB823F1…635CDE），Mogitate 四帧
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz-recheck\run-multi.ps1 `
  -Key mz-mogitate -Tag h18724 -ShotTimesCsv '30,45,60,75' -WaitSec 88 -AppExe 'H:\Game\Other\GTBox\GTBox.exe'
# 画布几何 + 菜单裁剪
& 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe' `
  tools\compat-mz-recheck\analyze-mogitate.py <triage\mzrecheck\evidence\mz-mogitate-h18724> <analysis-out>
# 对裁剪图调用 OcrRead.exe <png> zh-Hans-CN
```

隔离游戏副本：`triage\games\mz-mogitate|mv-nursery|twine-ashfall`（原有）；本轮将 NTR Hunter、连公主、PokeBreeder 从 `E:\Other\Game\...` 只读复制到 `triage\games\ntrhunter|princess|pokebreeder`，均在仓库外，不修改原件。
