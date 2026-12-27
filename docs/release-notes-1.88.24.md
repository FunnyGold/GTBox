# GTBox 1.88.24 更新说明（Round188；本地构建，未 push/未 Release）

## G3.5：规则热键保留 F8 + 全功能组合回归
- `--cheat-rules` 的 key 仅允许 F1..F7/F9..F12（F8 保留为面板开关）；`key=F8` 明确报错 exit1；重复热键打印提示（多规则同时触发，仍允许）。
- 全功能组合真机回归（Debug，GoingFlat）：`--no-overlay --text-map --dump-labels --cheat-rules(F9) --eval-gd engine` 同跑：中文年龄门 OCR 正常（开始之前/你已满18岁了吗？/含成人内容/是的我已满18岁）；dump 14条（9英文+5中文译文）且**无 cheat 面板文本泄漏**；`eval_result=1.0`；`text_map_replaced=5`；F9→`time_scale=3.0`；F8 面板与中文年龄门同屏、状态`结果:<null>`；日志顺序全部正常；按PID清理无残留、游戏目录6项不变。
- 新增1断言（F1..F7/F9..F12允许，F8/F0/F13/G1/空/null拒绝）；Debug selftest 1722/1722；H门禁/安装见补记。
- 边界：`--dump-labels`+`--text-map` 同时用时采集含原文与译文；重复键同时触发；仅单机离线自有游戏；仅 Godot 4.4.1。证据：docs/evidence/round188-godot-integration-2026-12-28.md。未 push/未签名。
