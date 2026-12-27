# GTBox 1.88.21 更新说明（Round185；本地构建，未 push/未 Release）

## G3.5：`godotscript --cheat-rules` F8 自定义规则按钮
- 新选项 `--cheat-rules <JSON>`（最多8条，`[{"label":"按钮名","target":"engine|scene|current_scene|autoload:Name|node:Path","expr":"GDScript表达式"}]`，label≤32字符，expr非空；自动启用F8面板）；非法/空/超限明确报错 exit1。
- 面板在时间速度/暂停按钮后为每条规则建按钮；点击对 target 执行一次 Expression，写日志 `cheat_rule_start/cheat_rule_result/cheat_rule_error/cheat_rule_time_scale`；目标为空/解析错只记日志不崩；面板高度 136+n×40。
- 真机 GoingFlat（3条规则）：F8 后 OCR `GTBox 工具 (F8)/时间速度×1/暂停游戏/三倍速/引擎类/主场景类`；点击日志 `主场景类→Control`、`三倍速→time_scale=3.0`、`引擎类→Engine`；无错误、按PID清理无残留、游戏目录6项不变。
- 新增1断言（并更新eval旧断言）；Debug selftest 1719/1719；H门禁/安装见补记。
- 仅单机离线自有游戏；用户表达式无沙箱/无内置游戏规则/无回滚/按钮不显示结果；仅 Godot 4.4.1。证据：docs/evidence/round185-godot-cheat-rules-2026-12-28.md。未 push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 230d851f重建publish+setup成功；H安装`1.88.21+230d851f048631e453063e7654f6f44437b559c8`；H release selftest **1718/1718 PASS**（含cheat-rules断言；日志r185-godot-cheat-rules\h-selftest\logs\selftest-20261228-030335.log）；Debug selftest **1719/1719**；安装版`godotscript --launch --no-overlay --cheat-rules rules.json`端到端成功（PID6404：F8后OCR面板含`GTBoX工具 (F8)/时间速度×1/暂停游戏/三倍速/引擎类/主场景类`；点击日志主场景类→Control、三倍速→time_scale=3.0、引擎类→Engine，error均空；清理无残留、游戏目录6项不变）；H/镜像dist同步为1.88.21；未push/Release/签名。
