# GTBox 1.88.27 更新说明（Round196；本地构建，未 push/未 Release）

## G2.3：Godot 4.6.x override.cfg 安全收尾
- `LaunchAutoload` 现在区分已有 override.cfg：仅识别 GTBox 自己固定格式（两行 `[autoload]` + `GTBoxBoot="*非空路径"`）为遗留并替换；任何非 GTBox 的 override.cfg 一律拒绝启动（exit1）且不改动文件（提示备份/移除）。成功消息注明检测到并替换了遗留 GTBox override。
- 新增 `IsOwnOverrideCfg` 及自测断言（空格路径/CRLF true；其它 autoload/application/多section/空值/null false）；Debug selftest 1725/1725；H门禁/安装见补记。
- 真机：外来 override → exit1 原样不变；遗留 GTBox override（指向不存在脚本）→ 替换/启动/PID6560/OCR `GTBox 4.6.3 stale修复：中文吉`/override 运行中已删/无残留/游戏目录恢复。
- 仅 Godot 4.6.3 实测；仅单机离线自有游戏；未 push 新提交/未 Release/未签名。证据：docs/evidence/round196-godot463-override-safety-2026-12-28.md。
