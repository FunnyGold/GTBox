# tools/compat-godot — Godot 真实游戏兼容复现工具（2026-12-21）

配合 `docs/evidence/godot-real-compat-2026-12-21.md` 与 `src/GTBox.Core/Engines/GodotRunCopy.cs`。
所有脚本只操作隔离目录；不要把 `OutDir/AppData` 指向原始游戏或 H 数据。

| 文件 | 用途 |
|---|---|
| `launch-capture.ps1` | 启动真实 Godot exe，按时刻 `PrintWindow` 截本次 PID 的窗口，记录窗口几何/退出码/stdout/stderr（`-Exe -Arguments -AppData -OutDir -AtSeconds -KillAfterSeconds`）。 |
| `launch-interact.ps1` | 同上并支持步骤脚本：`-Steps @('7:grab:base','8:click:170,565','9:shot:after')`；op=`click/move/drag/key/grab/shot/wait`。`grab` 用 CopyFromScreen（窗口需在前台）。 |
| `patch_project.py` | 给隔离的 `*.project.json` 填确定性中文测试译文：`patch_project.py <project.json> json-only|all [marker]`；`json-only` 只写 `pck|json/*`、其余排除，`all` 连二进制条目一起填（用于验证安全模式跳过二进制）。 |
| `ascii_view.py` / `crop_ocr_prep.py` / `raw_search.py` | 无视觉模型时：截图转 ASCII 布局、裁剪放大供 Windows OCR、在解包目录按原始字节搜引用。 |
| `GodotProbe/` | 小型只读探测工具（引用 GTBox.Core）：`info <pck>`、`dump-gdc <gdc> <out>`、`wrap-gdc`、`extract-entry`、`replace-entry`、`strings`。构建：`dotnet build -c Release -p:NuGetAudit=false`（产物 bin/obj 不入库）。 |

## OCR

复用仓库已有 Windows OCR CLI（不新增依赖）：

```
tools\ui-lifecycle-regression\ocr-read\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe <png> [en-US|zh-Hans-CN|ja]
```

## 真实 pone 复跑最短步骤（隔离）

```powershell
$root='E:\Downloads\DeepSeek\gtbox-compat-20261221\godot'
$env:GTBOX_DATA_DIR="$root\data-runcopy"; $env:APPDATA="$root\runtime\appdata-runcopy"; $env:LOCALAPPDATA="$root\runtime\localappdata-runcopy"
$cli='<刚构建的 gtbox-cli.exe>'          # H 安装版 1.87.20 也可做 extract/apply 对照
$game="$root\work\pone-pristine\pone.exe"  # 原始 exe+pck 的副本
& $cli extract --game $game --from en
python patch_project.py (Get-ChildItem "$root\data-runcopy\projects\*.project.json") json-only
& $cli godotoverlay --game $game --run-copy          # 生成 data\godot-run\<id>\
& $cli godotoverlay --game $game --check             # 显示安全运行副本状态
& $cli godotoverlay --game $game --remove-run-copy   # 一键卸载副本
```

## 已知边界

- `--run-copy` 只写 `.json/.csv/.txt/.tsv/.po/.pot` + i18n；`.gdc/.scn/.res` 整组跳过（安全文本模式）。
- 只复制 exe + 同目录 `.pck`；依赖旁置非 pck 数据文件的游戏需要扩展复制清单。
- 真实 pone 已取得「副本生成/启动存活/二进制零改动/原游戏不改」证据；**实际对话中文画面 OCR 尚未取得**（自动化未能点开对话，详见报告 §0/§4）。
