# GTBox 1.88.15 更新说明（Round178；本地构建，未 push/未 Release）

## G2.3/G7：`godotscript --text-map` 运行时文本替换 + fallback 字体注入
- 新选项：`--text-map <JSON>`，格式 `{"原文":"译文"}`（UTF-8 对象，非空字符串）。坏 JSON/空映射 exit1。
- 外部启动脚本生成 `TEXT_MAP`，每 300ms 遍历场景（最多6000节点），仅精确替换 `Label/Button/LinkButton/CheckBox/CheckButton/OptionButton` 的 `text`，并仅给被替换节点加 fallback 字体（微软雅黑+Segoe UI Emoji+SimSun-ExtB）；日志 `text_map_replaced=N`。
- `--no-overlay` 可关闭诊断条，只留游戏内文本替换；`--overlay-text/--main-scene/--force` 沿用。
- 真机 GoingFlat 年龄门 5 条映射：OCR 读到 `开始之前 / 你已满18岁了吗？ / Going Flat 含成人内容，请确认。 / 是的，我已满18岁`；日志 `font built fallbacks=2 / text_map_replaced=5`；不改 PCK/EXE、无 override.cfg、游戏目录不变。
- 新增 1 断言（TEXT_MAP 生成/转义/扫描/节点替换/字体注入脚本），Debug selftest 1713/1713；H门禁/安装见补记。
- 边界：仅精确匹配可见 Label/Button 文本；不处理 RichTextLabel/自绘字/布局裁切/自动翻译；未测其它 Godot 版本/游戏。证据：docs/evidence/round178-godot-textmap-2026-12-28.md。未 push/未签名。

## 最终门禁/安装补记
- 从干净HEAD f779e18b重建publish+setup成功；H安装`1.88.15+f779e18b8654d201c252a30517d4bf898535b6ca`；H release selftest **1712/1712 PASS**（含text-map断言；日志r178-godot-node-probe\h-selftest\logs\selftest-20261228-005649.log）；Debug selftest **1713/1713**；安装版`godotscript --launch --no-overlay --text-map goingflat-zh.json`端到端成功（PID29984，22s截图OCR同屏游戏中文年龄门：`开始之前/你已满。18岁了吗？/Going Flat 含成人内容，请确认。/是的，我已满 18岁`；日志initialize/change_scene_to_file=0/current_scene=AltMain/font built fallbacks=2/text_map_replaced=5；按PID清理无残留，游戏目录6项不变）；H/镜像dist同步为1.88.15；未push/Release/签名。
