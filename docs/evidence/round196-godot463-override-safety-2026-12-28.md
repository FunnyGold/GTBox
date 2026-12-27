# Godot 4.6.x override.cfg 安全收尾：识别/替换遗留 GTBox override，拒绝外来 override（2026-12-28，Round196）

- 起点 H1.88.26/b1d6c79b；本轮产品推进到 **1.88.27**（本地，未 push/Release/签名；05:11 已按用户指令推送 GitHub 一次至 45d74f8f，之后新提交均未再次 push）。
- 未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离开 audit `r196-godot463-override-safety`；按 PID 结束无残留；临时 override.cfg 均清理（含测试自己写入的外来/遗留文件）。

## 1. 动机
- 1.88.26 的 4.6.x autoload 启动若遇已有 override.cfg 直接拒绝；但若 CLI 上次被强杀/异常，可能留下 GTBox 自己的 override.cfg，导致下次永远拒绝。需要区分“GTBox 遗留”与“用户/游戏自己的 override.cfg”：前者可安全替换，后者绝不覆盖。

## 2. 产品改动（1.88.27）
- `GodotScriptBridge.IsOwnOverrideCfg(string? text)`：
  - 归一化 CRLF/CR/LF、Trim 行尾空白；必须恰好两行：`[autoload]` 与 `GTBoxBoot="*<非空路径>"`；不允许多余 section/键/行；空/null/`GTBoxBoot="*"` 均 false。
- `LaunchAutoload`：
  - 若游戏目录 `override.cfg` 存在：读取内容；`IsOwnOverrideCfg` 为 true → 删除该遗留文件并标记 `staleOwn=true` 继续；否则返回 `游戏目录已有非 GTBox 的 override.cfg，为避免覆盖未写入；请先备份/移除后重试：<路径>`，**不写/不改该文件**。
  - 成功消息在 `staleOwn` 时追加 `（检测到并替换了遗留的 GTBox override.cfg）`。
- `SelfTest.GodotScriptBridge.cs` 新增第 12 条断言（`BuildOverrideCfg` 含空格路径 true、CRLF true；`[application]`/其它 autoload/多section/空值/空/null false）。Debug selftest **1725/1725 PASS**（日志 `r196-godot463-override-safety\selftest-debug\logs\selftest-20261228-060153.log`）。
- 使用文档/README/release notes 更新（4.6.x override 处理：GTBox 遗留替换，非 GTBox 拒绝）。

## 3. 真机验证（Debug CLI，隔离环境，温柔妹妹 4.6.3）
### 3.1 外来 override.cfg：拒绝且不改动
- 在游戏目录写入 `[application]\nconfig/name="DONT_TOUCH"\n`；运行 `godotscript --game "<温柔妹妹>" --launch --no-overlay`。
- CLI **exit1**，输出 `游戏目录已有非 GTBox 的 override.cfg，为避免覆盖未写入；请先备份/移除后重试：<游戏目录>\override.cfg`。
- 结果：`override_exists True`、`unchanged True`（文件内容与写入前完全一致）；未启动游戏、无残留。测试后由测试脚本删除该外来文件。

### 3.2 遗留 GTBox override：识别替换并启动
- 写入遗留 `[autoload]\nGTBoxBoot="*H:/File/DeepSeek/gtbox-audit-20261224/nonexistent/stale.gd"\n`。
- 运行 `godotscript --game "<温柔妹妹>" --launch --overlay-text "GTBox 4.6.3 stale修复：中文𠮷😀"`。
- CLI **exit0**，消息：`... 临时 override.cfg 已删除（检测到并替换了遗留的 GTBox override.cfg）`；PID6560。
- 窗口 1286x749；`override_after_cli False`、`override_final False`；截图 OCR：
  `温柔妹妹的调教拍摄记录 / GTBox 4.6.3 stale修复：中文吉 / 温柔妹妹的 / 调教拍摄记录 / 剧情模式 / 读取存档`。
- 日志 `f-appdata\...\gtbox_runtime.log`：`initialize / font built fallbacks=2 / overlay_added text_len=24 / frames=90 current_scene=Title:<Node2D#...>`。
- 按 PID 清理无残留；游戏目录恢复（仅原有 save/gtbproj/apk/修复说明/exe）。

## 4. 边界与风险
- `IsOwnOverrideCfg` 仅按我们生成的固定两行格式识别；若用户手工修改过 GTBox override.cfg 增加注释/额外键，将被视作非 GTBox 文件而拒绝（安全优先）；此时需手动检查/删除。游戏自己若有同名 `GTBoxBoot` 且恰为两行同格式，会被当作遗留替换——极低概率，但存在；可改为更严格 magic 注释（后续）。
- 外来 override.cfg 拒绝时不修改其内容；不会启动游戏；不提供自动备份（用户规则：备份只可在游戏文件夹内一份；产品不自动备份，提示手动处理）。
- 其它边界同 1.88.26（4.6.3 实测、autoload 名固定、临时 override、marker 后删、--main-scene 忽略、仅单机离线、Expression 无沙箱等）。
- 未测魔女；未改真实 H/APPDATA；未 push（仅此前 45d74f8f 一次）/未 Release/未签名。
