# GTBox 1.88.25 更新说明（Round189；本地构建，未 push/未 Release）

## G7/G2.3：`--dump-labels` + `--text-map` 译文去噪（TEXT_MAP_VALUES）
- `--text-map` 同时生成 `const TEXT_MAP_VALUES = {"译文": true, ...}`；`--dump-labels` 采集跳过译文值，只保留原文模板；修复 Round188 发现的 14 条（9原文+5译文）噪声。
- 真机 GoingFlat 组合回归：中文年龄门 OCR 正常（开始之前/你已满18岁了吗？/含成人内容/是的我已满18岁）；`labels.json` **9 条仅英文原文**，无译文、无 cheat 面板文本；日志 `labels_dumped=4→9`、`text_map_replaced=5`、`eval_result=1.0`；按 PID 清理无残留、游戏目录 6 项不变。
- 新增1断言（并更新旧 dump 断言）；Debug selftest 1723/1723；H门禁/安装见补记。
- 边界：原文恰好等于其他映射译文值会被跳过采集；仅单机离线自有游戏；仅 Godot 4.4.1。证据：docs/evidence/round189-godot-dump-map-fix-2026-12-28.md。未 push/未签名。

## 最终门禁/安装补记
- 从干净HEAD d32513e0重建publish+setup成功；H安装`1.88.25+d32513e0495e95cbfc063ab91e576f9dae1f001c`；H release selftest **1722/1722 PASS**（含dump+map去噪断言；日志r189-godot-dump-map-fix\h-selftest\logs\selftest-20261228-041944.log）；Debug selftest **1723/1723**；Debug组合回归通过（中文年龄门OCR、labels.json9条仅原文无译文/无cheat面板、labels_dumped=4→9、text_map_replaced=5、eval_result=1.0）；安装版`godotscript --launch --no-overlay --text-map goingflat-zh.json --dump-labels h-labels.json`复验成功（OCR中文年龄门6行，h-labels.json 9条仅原文UNEXPECTED[]，日志labels_dumped=4→9/text_map_replaced=5；清理无残留、游戏目录6项不变）；H/镜像dist同步为1.88.25；未push/Release/签名。
