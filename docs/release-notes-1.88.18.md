# GTBox 1.88.18 更新说明（Round182；本地构建，未 push/未 Release）

## G3.5/G2.3：`godotscript --eval-gd` 运行时代码执行桥（Expression）
- 新选项：`--eval-gd <GDScript表达式>` + `--eval-target <scene|engine|current_scene|autoload:Name|node:Path>`；启动约2秒后对目标对象用 Godot `Expression` 执行一次（current_scene/node 等主场景加载，最多至8秒）；结果/错误/time_scale 写入 `user://gtbox_runtime.log`（`eval_start/eval_result/eval_execute_error/eval_time_scale/eval_parse_error/eval_target_null`）；解析/执行失败只记日志不崩。
- 真机 GoingFlat（Debug CLI，隔离环境）：`engine set('time_scale',2.0)`→`eval_time_scale=2.0`；`autoload:Game get_class()`→`eval_result=Node`；`current_scene get_class()`→先 `change_scene_to_file=>0` 后 `eval_result=Control`；均按PID清理无残留。
- 新增1断言；Debug selftest 1716/1716；H门禁/安装见补记。
- 边界：仅单机离线自有游戏；Expression 仅单表达式，无沙箱/多语句/回滚/F8 UI/CheatBridge IPC/内置作弊规则；仅 Godot 4.4.1；未 push/未签名。证据：docs/evidence/round182-godot-eval-2026-12-28.md。
