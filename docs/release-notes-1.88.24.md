# GTBox 1.88.24 更新说明（Round188；本地构建，未 push/未 Release）

## G3.5：规则热键保留 F8 + 全功能组合回归
- `--cheat-rules` 的 key 仅允许 F1..F7/F9..F12（F8 保留为面板开关）；`key=F8` 明确报错 exit1；重复热键打印提示（多规则同时触发，仍允许）。
- 全功能组合真机回归（Debug，GoingFlat）：`--no-overlay --text-map --dump-labels --cheat-rules(F9) --eval-gd engine` 同跑：中文年龄门 OCR 正常（开始之前/你已满18岁了吗？/含成人内容/是的我已满18岁）；dump 14条（9英文+5中文译文）且**无 cheat 面板文本泄漏**；`eval_result=1.0`；`text_map_replaced=5`；F9→`time_scale=3.0`；F8 面板与中文年龄门同屏、状态`结果:<null>`；日志顺序全部正常；按PID清理无残留、游戏目录6项不变。
- 新增1断言（F1..F7/F9..F12允许，F8/F0/F13/G1/空/null拒绝）；Debug selftest 1722/1722；H门禁/安装见补记。
- 边界：`--dump-labels`+`--text-map` 同时用时采集含原文与译文；重复键同时触发；仅单机离线自有游戏；仅 Godot 4.4.1。证据：docs/evidence/round188-godot-integration-2026-12-28.md。未 push/未签名。

## 最终门禁/安装补记
- 从干净HEAD a889dd5d重建publish+setup成功；H安装`1.88.24+a889dd5dc7ce4ccb8a17cf89a2e61f953148799c`；H release selftest **1721/1721 PASS**（含F8保留键断言；日志r188-godot-integration\h-selftest\logs\selftest-20261228-040009.log）；Debug selftest **1722/1722**；安装版CLI验证：`--cheat-rules rules-f8.json --generate` exit1（F8保留面板开关提示）、`rules-dup.json --generate` exit0并输出F9重复提示；Debug全功能组合回归（text-map中文年龄门+dump14条无面板泄漏+eval_result=1.0+F9→time_scale=3.0+F8面板结果:<null>同屏）已通过；H/镜像dist同步为1.88.24；未push/Release/签名。
