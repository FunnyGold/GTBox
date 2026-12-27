# GTBox 1.88.23 更新说明（Round187；本地构建，未 push/未 Release）

## G3.5：`godotscript --cheat-rules` 规则热键 F1..F12
- 每条规则可选 `"key":"F1".."F12"`（仅 F1..F12；非法 key exit1；可选重复）；无需打开 F8 面板即可按下沿触发一次，日志 `cheat_rule_hotkey=<键> label=<规则>` 后走同一 `_on_cheat_rule`（目标解析/Expression/cheat_rule_result/error/time_scale/状态 Label），松开复位防连发。
- 真机 GoingFlat：`三倍速` 规则带 F9，年龄门时不开面板按 F9 → 日志 `cheat_rule_hotkey=F9 label=三倍速 / cheat_rule_result=<null> / cheat_rule_error= / cheat_rule_time_scale=3.0`；按 F8 后面板 OCR `结果:<null>`；按 PID 清理无残留、游戏目录 6 项不变。
- 新增1断言；Debug selftest 1721/1721；H门禁/安装见补记。
- 仅单机离线自有游戏；F8 保留为面板开关；无修饰键组合/无内置规则/无回滚；仅 Godot 4.4.1。证据：docs/evidence/round187-godot-hotkeys-2026-12-28.md。未 push/未签名。
