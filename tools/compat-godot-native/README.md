# compat-godot-native（Godot 原生桥 POC 辅助工具）

仅服务于 `experimental/godot_bridge` 的隔离实验与证据复核；不是产品功能，不含商业/GPL 组件。

- `capture_window.ps1`（Windows PowerShell 5.1 + System.Drawing）：按 PID 找 `Engine` 窗口并 `PrintWindow` 截图（早期取证；后期用前台截屏）。
- `drive_window.py`（系统 Python + Pillow）：激活实验游戏窗口、前台键盘/鼠标输入、游戏窗口矩形截屏。只在隔离副本窗口上使用。
- `analyze_capture.py`：解析桥的 `text_captured` JSONL，汇总事件、可读性、非空/唯一文本。
- `verify_bucket.py`：只读校验样本 SHA-256/PE 头/四个入口原始字节是否匹配硬编码版本桶（fail-closed 的依据）；不运行目标。
- `evidence/`：本轮原始证据副本：`milestone1/`（生命周期注入/卸载）、`final-capture/`（182 条捕获回执、摘要、报告与截屏）、`static-anchors.txt`（自研静态分析的反汇编锚点）。

复现（需要已编译 `experimental/godot_bridge/out`；样本副本路径按实际替换）：

```powershell
python tools/compat-godot-native/verify_bucket.py "$env:GTBOX_NATIVE_ROOT\poc-pone\pone.exe"
experimental/godot_bridge/out/gtbox_inject64.exe `
  --exe "$env:GTBOX_NATIVE_ROOT\poc-pone\pone.exe" `
  --dll "$PWD\experimental\godot_bridge\out\gtbox_godot_bridge.dll" `
  --receipt "$env:GTBOX_NATIVE_ROOT\evidence\rerun\receipt.jsonl" `
  --capture "$env:GTBOX_NATIVE_ROOT\evidence\rerun\capture.jsonl" `
  --report "$env:GTBOX_NATIVE_ROOT\evidence\rerun\injection.json" `
  --observe-ms 24000 --early-inject --graceful-unload `
  --args "--windowed --resolution 1024x576" `
  --env "APPDATA=$env:GTBOX_NATIVE_ROOT\appdata" --env "LOCALAPPDATA=$env:GTBOX_NATIVE_ROOT\localappdata"
```

本轮最终捕获是在注入后由 `drive_window.py` 激活窗口，发送 `enter`、`space`、`enter`、点击窗口内坐标约 `(520,340)`、再 `space`、`enter`，从而进入对话/状态界面的；没有修改存档或游戏文件。
