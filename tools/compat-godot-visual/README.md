# tools/compat-godot-visual — Godot 安全副本画面/输入/OCR 验证辅助（2026-12-21）

配合 `docs/evidence/godot-safe-copy-visual-2026-12-21.md`（task-79）。仅用于**隔离副本**与离线样本；不要指向 H 真实数据或正在编辑的副本。脚本不修改游戏样本（除显式 `--run-copy` 生成的副本外）与产品源码。

| 文件 | 用途 |
|---|---|
| `drive_scan.py` | 启动指定隔离副本 exe → 等窗口 → 用真实 Windows 系统鼠标/键盘发送 `click/dclick/move/key/drag/wait` 或点网格 → 逐帧抓该 pid 的 Engine 窗口 → `capture-log.jsonl` + stdout/stderr。APPDATA/LOCALAPPDATA 指向 `--appdata`。`--points "x,y;..."` 或 `--actions "key:enter;click:520,340;wait:1"`。 |
| `analyze_shots.py` | 对 `drive_scan.py` 输出逐帧与 base/上一帧做像素差（阈值>12，bbox）、调用 Windows OCR（默认 zh-Hans-CN + en-US；从 `E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe`，可用 `--ocr-exe` 改用仓库 OCR）→ `analysis.json` + `ocr/*.txt`。 |
| `native_observe.py` | **只读诊断**：用既有 `experimental/godot_bridge/out/gtbox_inject64.exe` 对安全副本 exe 捕获 `Label::set_text` 文本并保存截图（按原生记录序列发真实输入）。不是安全副本自身机制，**不能当画面证据**；仅用于判断游戏是否把中文送入 Label。若 `out/` 未构建会失败。 |
| `collect_samples.ps1` | 批量 `extract → patch_project.py all → godotoverlay --run-copy` 的草稿脚本，使用独立 `GTBOX_DATA_DIR=<VisualRoot>\data-ext`。**已知限制：多项目并存时按“最新文件”推断所属项目的逻辑不可靠，本次 Interdimensional/Zombie 首轮曾选错项目，随后人工按项目 ID 重跑；复现请按 `samples-summary.json` 的项目 ID 手工指定，或改进后再用。** |

## 本次实际复现命令（安全副本 pone 画面）

```powershell
$v='E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-visual'
# 直接步进/截图（更多步骤见 drive_scan.py --help）
python tools\compat-godot-visual\drive_scan.py --exe "$v\work\pone-runcopy\pone.exe" `
  --appdata "$v\runtime\appdata-scan1" --out "$v\out\scan1-leftpanel" `
  --points "30,480;58,480;86,480;114,480;140,480;30,502;..." --startup 5.5 --step-wait 0.55
python tools\compat-godot-visual\analyze_shots.py "$v\out\scan1-leftpanel" --ocr-changed 3000
# 只读 Label 观测诊断（约 42 秒）
python tools\compat-godot-visual\native_observe.py --exe "$v\work\pone-runcopy\pone.exe" `
  --appdata "$v\runtime\appdata-obs" --out "$v\out\native-obs1" --observe-ms 40000
```

独立 CLI 数据目录与 APPDATA/LOCALAPPDATA 由调用方设置；`gtbox-cli.exe` 为 `src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe`（1.87.21 附近本地构建，未重新构建/改版本）。摘要与原始证据：`docs\evidence\godot-safe-copy-visual-2026-12-21.md`。所有 OCR 结果均需对照截图/人工复核；本工具不把误识别当结论。
