# Godot A2 外部 override.cfg 复试（2026-12-27，Round145；仍无探针log，明文GDScript路径未通过）

- 目的：区分上一轮PCK内override.cfg是否不被读取 vs 明文GDScript在release模板不可加载。
- 方法：沿用audit `r144-godot-font-a2\a2-test.pck`（GoingFlat4.4.1原PCK+新增`override.cfg`+`gtbox_font.gd`）；临时在**原游戏目录**写`override.cfg`（内容`[autoload]\nGTBoxFont="*res://gtbox_font.gd"\n`；用户允许直接改原件；小文本，测完立即删除）；APPDATA/LOCALAPPDATA仍隔离到audit`r144-godot-font-a2\appdata/localappdata`；启动`GoingFlat.exe --main-pack <audit a2-test.pck>` PID13728，18s后按精确PID树结束。原目录before/after均为6项（licenses/CHANGELOG/GoingFlat.exe/gtbox_overlay.pck/README/SAVES），override.cfg已删除；未改EXE/PCK/存档；无GoingFlat残留；未测魔女；未push。
- 结果：stdout Godot4.4.1/OpenGL3.3.0；进程持续运行；隔离appdata`logs\godot.log`与`godot2026-12-27T19.26.38.log`均0B；**未找到`gtbox_a2_probe.log`**（脚本`_ready`未观察到执行）。无traceback可见。
- 解读（不夸大）：PCK内/外override.cfg两种都没得到探针log；更可能是（a）release导出模板不加载未编译的明文`res://gtbox_font.gd`（正常导出为`.gdc`/导入脚本），或（b）autoload追加未在4.4.1生效/未到初始化点（游戏写出alt_ui但未看到窗口）。仅据此不能断言A2路线彻底无效，但**纯文本GDScript+override.cfg方案在GoingFlat4.4.1未验证成功，默认不能产品化**；需要匹配版本Godot4.4.1编辑器编译`.gdc`或用GDExtension/native桥B（当前版本桶未含GoingFlat4.4.1字体hook）。
- 下一步：尝试用本机是否有Godot4.4.1编辑器/或从现有游戏提取已有.gdc?不可行；更现实是验证A1 `[gui] theme/custom_font` 指向PCK内已有CJK资源（GoingFlat可能没有CJK字体）；对没有CJK字体的英文游戏，仅靠override.cfg无法提供新字体文件，需native/重编译；或转回其它引擎/已实测G7项目。未新增产品代码；H仍1.88.3+d97c85a1；仅证据归档。
