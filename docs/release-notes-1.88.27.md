# GTBox 1.88.27 更新说明（Round196；本地构建，未 push/未 Release）

## G2.3：Godot 4.6.x override.cfg 安全收尾
- `LaunchAutoload` 现在区分已有 override.cfg：仅识别 GTBox 自己固定格式（两行 `[autoload]` + `GTBoxBoot="*非空路径"`）为遗留并替换；任何非 GTBox 的 override.cfg 一律拒绝启动（exit1）且不改动文件（提示备份/移除）。成功消息注明检测到并替换了遗留 GTBox override。
- 新增 `IsOwnOverrideCfg` 及自测断言（空格路径/CRLF true；其它 autoload/application/多section/空值/null false）；Debug selftest 1725/1725；H门禁/安装见补记。
- 真机：外来 override → exit1 原样不变；遗留 GTBox override（指向不存在脚本）→ 替换/启动/PID6560/OCR `GTBox 4.6.3 stale修复：中文吉`/override 运行中已删/无残留/游戏目录恢复。
- 仅 Godot 4.6.3 实测；仅单机离线自有游戏；未 push 新提交/未 Release/未签名。证据：docs/evidence/round196-godot463-override-safety-2026-12-28.md。

## 最终门禁/安装补记
- 从干净HEAD e9bea696重建publish+setup成功；H安装`1.88.27+e9bea696b49f6e8de3c5d44c94cf6ea77dd716f8`；H release selftest **1724/1724 PASS**（含override安全断言；日志r196-godot463-override-safety\h-selftest\logs\selftest-20261228-060913.log）；Debug selftest **1725/1725**；Debug真机A/B通过（外来override exit1不变；遗留stale替换/overlay OCR中文吉/override已删/无残留）；安装版H快速复验：外来override exit1 refused/unchanged True，遗留stale exit0/消息含替换遗留/override_after False/final False，PID15248窗口正常（该次参数含--no-overlay故OCR无overlay，日志initialize/frames=90 current_scene=Title，无异常）；清理无残留、游戏目录恢复仅原有文件；本地镜像/dist同步1.88.27；GitHub仅此前推送一次45d74f8f，本轮及后续新提交未push；未Release/签名。
