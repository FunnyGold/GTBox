# GTBox 1.88.22 更新说明（Round186；本地构建，未 push/未 Release）

## G3.5：F8 规则结果状态 Label
- `--cheat-rules` 面板底部新增状态 Label（仅规则>0时，面板高度 `136+n×40+34`）：初始 `结果: 就绪`；规则执行成功显示 `结果: <值>`；目标为空/解析失败显示 `错误: 目标为空`/`错误: 解析失败`；日志 `cheat_rule_*` 保持。
- 修复测试中发现的 GDScript 语法问题：生成脚本误用 C 风格三元 `? :`（GDScript 需 `if ... else`），导致脚本解析失败无窗口/无日志；已改正并更新断言。
- 真机 GoingFlat（3条规则）：F8 后 OCR `GTBox 工具 (F8)/时间速度×1/暂停游戏/三倍速/引擎类/主场景类/结果：就绪`；点击主场景类→`结果：Control`；点击引擎类→`结果：Engine`；日志一致；按PID清理无残留、游戏目录6项不变。
- 新增1断言；Debug selftest 1720/1720；H门禁/安装见补记。
- 仅单机离线自有游戏；无沙箱/仅单表达式/无内置规则/无回滚；仅 Godot 4.4.1。证据：docs/evidence/round186-godot-rule-status-2026-12-28.md。未 push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 1df70f28重建publish+setup成功；H安装`1.88.22+1df70f28851906b5bab2cbcafd720a46d71f7ee4`；H release selftest **1719/1719 PASS**（含规则状态Label断言；日志r186-godot-rule-status\h-selftest\logs\selftest-20261228-032351.log）；Debug selftest **1720/1720**；安装版`godotscript --launch --no-overlay --cheat-rules rules.json`端到端成功（PID30596：F8面板OCR`结果：就绪`→点主场景类`结果：Control`→点引擎类`结果：Engine`；日志cheat_panel_built rules=3/cheat_rule_result=Control与Engine/error空；清理无残留、游戏目录6项不变）；H/镜像dist同步为1.88.22；未push/Release/签名。
