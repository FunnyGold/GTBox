# GTBox 1.88.25 更新说明（Round189；本地构建，未 push/未 Release）

## G7/G2.3：`--dump-labels` + `--text-map` 译文去噪（TEXT_MAP_VALUES）
- `--text-map` 同时生成 `const TEXT_MAP_VALUES = {"译文": true, ...}`；`--dump-labels` 采集跳过译文值，只保留原文模板；修复 Round188 发现的 14 条（9原文+5译文）噪声。
- 真机 GoingFlat 组合回归：中文年龄门 OCR 正常（开始之前/你已满18岁了吗？/含成人内容/是的我已满18岁）；`labels.json` **9 条仅英文原文**，无译文、无 cheat 面板文本；日志 `labels_dumped=4→9`、`text_map_replaced=5`、`eval_result=1.0`；按 PID 清理无残留、游戏目录 6 项不变。
- 新增1断言（并更新旧 dump 断言）；Debug selftest 1723/1723；H门禁/安装见补记。
- 边界：原文恰好等于其他映射译文值会被跳过采集；仅单机离线自有游戏；仅 Godot 4.4.1。证据：docs/evidence/round189-godot-dump-map-fix-2026-12-28.md。未 push/未签名。
