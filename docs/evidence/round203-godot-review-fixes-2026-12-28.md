# Godot 桥审查修复（输入控件隐私/幂等/override 安全）（2026-12-28，Round203）

- 起点：H 安装 1.88.33+9cc50bff2f8b4d56e3b9e621e0643fdaa0f8bed3（commit 9cc50bff）；本轮产品推进到 1.88.34（本地，未 push/未 Release/未签名）。
- 旧审查子智能体 `godot-bridge-review` 长时间无报告；按用户指示重启为 `godot-bridge-review2`（task-257，10–15 分钟硬时限），已完成。完整报告入库：`docs/evidence/round203-godot-review2-2026-12-28.md`（原审计目录 `r202-godot-review2\report.md`）。

## 1. 审查结论
- 未发现高危（崩溃/数据破坏/可利用注入）；7 项中低风险：输入控件 dump 隐私/大文本、编辑态误替换与链式/自映射、theme-font 项目主题证据缺口、防循环健壮性、override 非原子写/引号、自测断言不足、CLI 帮助不一致。
- 核对确认：1.88.31 循环修复成立；4.6 autoload 转换后 `_apply_theme_font` 在 `_ready` 且先于 `_add_overlay`；4.6 override 安全未被新参数破坏；输入控件只处理 `font` 键与类 XML 一致。

## 2. 修复内容
- `src/GTBox.Core/Engines/GodotScriptBridge.cs`
  - `_apply_text_map`：`is_input`/`editing_input` 判定；dump 跳过 `LineEdit secret=true`、编辑态输入控件、输入控件 >512 字符文本；mapping 对编辑态输入控件跳过、`tgt == s` 自映射忽略、`gtbox_mapped_to` 元数据防链式/重复；RichTextLabel mapping 仅覆盖 normal/bold/italics/bold_italics 四字体键，`mono_font` 取现有字体 `_append_fallback` 保留等宽并加 CJK fallback。
  - `_append_fallback`：`_patched_fonts[id]` 在真实 append 后或 `arr.has(fb)` 时写入；guard 仍在 append 前。
  - `_apply_theme_font`：分别统计 `dt_slots`/`pt_slots` 并在日志输出。
  - `IsOwnOverrideCfg`：截取 `GTBoxBoot="*...` 内部路径，拒绝内嵌 `"`/CR/LF；`LaunchAutoload` 拒绝脚本路径含 `"`/换行；`wrote=true` 提前至写前，半写可在 finally 清理。
- `src/GTBox.Core/CommandLine/GodotScriptCommand.cs`：帮助更新（4.4/4.6 启动区别、dump 白名单与隐私/长度、输入控件编辑态/映射幂等、theme-font fallback 兜底与 dt/pt 日志、布尔开关按出现即启用）；运行提示同步。
- `src/GTBox.App/SelfTest.GodotScriptBridge.cs`：新增 autoload+themeFont+三开关组合断言与输入控件安全/幂等/mono 断言，另补 `pt.get_font`、guard 顺序、override 内嵌引号/尾随内容负例；旧断言随新条件更新。

## 3. 验证
### 3.1 Debug selftest
- **1735/1735 PASS**（`r203-godot-review-fixes\selftest-debug2\logs\selftest-20261228-122538.log`）；上一版 1733，新增 2 条断言。

### 3.2 4.4.1 GoingFlat（Debug CLI，`r203-godot-review-fixes\run_441.py`）
- 命令：`godotscript --launch --no-overlay --theme-font --fallback-all --dump-labels labels.json`；CLI exit0，PID21700（已清）；无残留。
- `gtbox_runtime.log`：`initialize` / `font built fallbacks=2` / `theme_font_applied default_theme=true project_theme=false dt_slots=3 pt_slots=0` / `change_scene_to_file res://ui_alt/main.tscn => 0` / `font_fallback_patched=6` / `labels_dumped=4` / `frames=90 current_scene=AltMain:<Control#1588349371673>` / `font_fallback_patched=7` / `labels_dumped=9`；`godot.log` 无 ERROR；OCR `Going Flat / GODOT / Game engine`；生成脚本含 `const THEME_FONT = true` 与 `_apply_theme_font()`。

### 3.3 4.6.3 温柔妹妹（Debug CLI，`r203-godot-review-fixes\run_463.py`）
- 命令：`--launch --text-map map.json --overlay-text "GTBox 1.88.34 组合：中文𠮷😀" --theme-font --fallback-all --dump-labels labels.json`；CLI exit0，PID25704；override 测试前不存在/返回时已删/最终不存在；按 PID 清理无残留；目录哈希一致。
- `gtbox_runtime.log`：`theme_font_applied default_theme=true project_theme=true dt_slots=3 pt_slots=0` / `overlay_added text_len=21` / `text_map_replaced=4` / `font_fallback_patched=1` / `labels_dumped=5` / `frames=90 current_scene=Title:<Node2D#129050347360>`。
- `godot.log` 11 行、ERROR 0（仅既有 UID WARNING）；OCR `GTBox 1.88.34组合：中文吉巴` + `故事模式`/`读取进度`。
- 发现：`pt_slots=0` 表明该项目主题没有 RichTextLabel 显式 bold/italics 槽，之前的 `rt_slots_patched=3` 实为默认主题的 3 个槽；项目主题仅 `set_default_font` 被调用（无错误），其像素级效果未独立对照。

## 4. 最终门禁（已收尾）
- 从干净 HEAD f0da41f3 重建 publish+setup 成功；H 安装 `1.88.34+f0da41f334addaa822b799f7a4705a0395b0d6da`；H release selftest **1734/1734 PASS**（`r203-godot-review-fixes\h-selftest\logs\selftest-20261228-123515.log`）；Debug selftest **1735/1735 PASS**。
- 安装版 H 1.88.34 4.6.3 组合复测（`r203-h-18834\run_h_463.py`）：CLI exit0、PID35444、override 测试前不存在/返回时已删/最终不存在；runtime.log `theme_font_applied default_theme=true project_theme=true dt_slots=3 pt_slots=0` / `overlay_added text_len=22` / `text_map_replaced=4` / `font_fallback_patched=1` / `frames=90 current_scene=Title:<Node2D#129050347360>`；`godot.log` 11 行、ERROR 0；OCR `GTBox H1.88.34组合：中文吉` + `故事模式`/`读取进度`；目录哈希一致；按 PID 清理无残留、无 override。
- 本地镜像/dist 同步 1.88.34；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 5. 边界与诚实声明
- 密码/编辑态/大文本保护为静态+自测断言；两个真实样本标题页无输入控件节点，未做真实 `LineEdit/TextEdit` 游戏内运行验收。
- `placeholder_text`/secret 掩码仍不参与映射/采集；`ThemeDB.fallback_font` 仍会赋值（opt-in，可能覆盖游戏原值，帮助已注明）；项目主题非空像素级效果与 RichTextLabel bold/italic 实际视觉未独立对照。
- 仍仅支持单机离线自有游戏；未测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。
