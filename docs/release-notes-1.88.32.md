# GTBox 1.88.32 更新说明（Round201；本地构建，未 push/未 Release）

## G7：Godot opt-in 主题字体 `--theme-font`
- 依据独立子智能体 ThemeDB 合成探针（Godot 4.4.1 GoingFlat 引擎）结论：`ThemeDB.fallback_font` 对普通控件基本无效（只影响直接读取它的代码）；默认主题可写，`ThemeDB.get_default_theme().set_default_font(font)` 一次覆盖所有默认主题字体槽并自动重绘；显式 Latin-only 字体（override/控件 Theme/LabelSettings）仍不受主题影响，必须用 `--fallback-all`。研究原文见 `docs/evidence/round200-themedb-probe-2026-12-28.md`。
- 新开关 `--theme-font`（默认关闭）：启动早期设置 `ThemeDB.fallback_font = _ensure_font()`；`ThemeDB.get_default_theme().set_default_font(fb)`；若 `ThemeDB.get_project_theme()` 非空同样 `set_default_font(fb)`；对默认主题/项目主题中 RichTextLabel 的 `bold_font/italics_font/bold_italics_font` 现有槽用 `_append_fallback` 追加 CJK/ExtB/emoji fallback；日志 `theme_font_applied default_theme=<bool> project_theme=<bool> rt_slots_patched=N`。
- 真机（Debug CLI，隔离 env）：
  - 4.4.1 GoingFlat `--launch --no-overlay --theme-font`：exit0、PID36152、`theme_font_applied default_theme=true project_theme=false rt_slots_patched=3`、无引擎错误、OCR `Going Flat / GODOT / Game engine`、无残留。
  - 4.6.3 温柔妹妹 `--launch --no-overlay --theme-font`：exit0、PID31496、override 已删、`theme_font_applied default_theme=true project_theme=true rt_slots_patched=3`、无 ERROR、标题 OCR 正常、游戏目录哈希一致、无残留。
  - 4.6.3 组合 `--theme-font --fallback-all --text-map --overlay-text`：exit0、PID10736、`theme_font_applied` + `overlay_added` + `text_map_replaced=4` + `font_fallback_patched=1`、无 Cyclic、无 ERROR、OCR overlay 中文 + `故事模式/读取进度`、override 已删、目录一致、无残留。
- Debug selftest **1729/1729 PASS**（新增 theme-font 断言）；H 1.88.32 安装/release selftest/E2E 见补记。
- 边界：`--theme-font` 是全局主题默认字体替换，会改变所有使用默认主题字体的控件字形/度量/布局（含可能影响图标/私有区字形），默认关闭、按游戏灰度；不修复显式控件字体（仍需 `--fallback-all`）；`ThemeDB.fallback_font` 单独使用不可靠；非空项目主题的像素级前后对照、RichTextLabel bold/italic 实际视觉未单独对照（仅日志 rt_slots_patched 与窗口/OCR 正常）；仅单机离线；未测魔女；未改真实 H/APPDATA；新提交未 push/未 Release/未签名。证据：`docs/evidence/round201-godot-theme-font-2026-12-28.md`、`docs/evidence/round200-themedb-probe-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD 77a943b9重建publish+setup成功；H安装`1.88.32+77a943b9644873f3b045065a654bae8ddbe4cf53`；H release selftest **1728/1728 PASS**（含theme-font断言；日志r201-godot-theme-font\h-selftest\logs\selftest-20261228-090937.log）；Debug selftest **1729/1729**；安装版H 1.88.32 4.6.3组合复测（r201-h-18832）：CLI exit0、PID24996、`theme_font_applied default_theme=true project_theme=true rt_slots_patched=3`、`font_fallback_patched=1`、`text_map_replaced=4`、无 Cyclic/无 ERROR、OCR overlay中文+`故事模式/读取进度`、目录哈希一致、override已删、无残留；本地镜像/dist同步1.88.32；GitHub保持45d74f8f（新提交未push）；未Release/签名。
