# compat-godot-native（Godot 原生桥 POC 辅助工具）

仅服务于 `experimental/godot_bridge` 的隔离实验与证据复核；不是产品功能，不含商业/GPL 组件。

- `capture_window.ps1`（Windows PowerShell 5.1 + System.Drawing）：按 PID 找 `Engine` 窗口并 `PrintWindow` 截图（早期取证；后期用前台截屏）。
- `drive_window.py`（系统 Python + Pillow）：激活实验游戏窗口、前台键盘/鼠标输入、游戏窗口矩形截屏。只在隔离副本窗口上使用。
- `analyze_capture.py`：解析桥的 `text_captured` JSONL，汇总事件、可读性、非空/唯一文本。
- `verify_bucket.py`：只读校验样本哈希/PE头/入口原始字节；**M9四桶**：`godot_4_6_0_x64`（4入口）、`godot_4_7_2_mobhent_x64`（1入口）、`godot_4_4_1_goingflat_x64`（Label1+RichText3入口）、`godot_4_7_0_justan_x64`（JustanNPC_0.2.exe，Label `0x188d1c0` 搬14B），fail-closed；不运行目标。
- `sample_window.py`：M3 前台连续截帧取证（隔离实验窗口）；配合本地离线 OCR 做回填前后画面比对。
- `examples/`：映射文件示例 `m4-460-auto-zh.map`、`m4-472-clock-zh.map`、`m5-441-onboard-zh.map`、`m9-justan-menu-zh.map`（UTF-8 `原文=>译文`；`--map-file`运行中改文件会热重载）。
- `evidence/`：原始证据副本：M2–M11目录；**M12 `m12/`**：map容量64共享头version3、64/65合成map与合成Justan/Mobhent项目映射、真实Mobhent20条applied58/OCR、真实Justan35条applied47/OCR、20条热重载、Justan ready超时失败、25项自检/四桶verify/65条注入器exit64证据（其余目录保留历史）。

复现（需要已编译 `experimental/godot_bridge/out`；样本副本路径按实际替换）：

```powershell
python tools/compat-godot-native/verify_bucket.py "$env:GTBOX_NATIVE_ROOT\poc-pone\pone.exe"
experimental/godot_bridge/out/gtbox_inject64.exe `
  --exe "$env:GTBOX_NATIVE_ROOT\poc-pone\pone.exe" `
  --dll "$PWD\experimental\godot_bridge\out\gtbox_godot_bridge.dll" `
  --receipt "$env:GTBOX_NATIVE_ROOT\evidence\rerun\receipt.jsonl" `
  --capture "$env:GTBOX_NATIVE_ROOT\evidence\rerun\capture.jsonl" `
  --report "$env:GTBOX_NATIVE_ROOT\evidence\rerun\injection.json" `
  --observe-ms 15000 --suspended-inject --graceful-unload --map "Auto=>自动档" `
  # 或 --map-file "$PWD\tools\compat-godot-native\examples\m4-460-auto-zh.map"
  --args "--windowed --resolution 1024x576" `
  --env "APPDATA=$env:GTBOX_NATIVE_ROOT\appdata" --env "LOCALAPPDATA=$env:GTBOX_NATIVE_ROOT\localappdata"
```

M3 回填证明使用 `--map "Auto=>自动档"`（不带 `--map` 即回退原文）；30s 浸泡用 `drive_window.py` 连续点击右上设置按钮。M3 报告：`docs/evidence/godot-native-bridge-m3-2026-12-21.md`。
