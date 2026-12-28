# Godot opt-in 主题字体 `--theme-font`（2026-12-28，Round201）

- 起点：H 安装 1.88.31+5243afd4be2bcde1652208a39c4ca82ea4f52457（commit 5243afd4）；本轮产品推进到 1.88.32（本地，未 push/未 Release/未签名）。
- 目标：G7 —— 依据 ThemeDB 合成探针结论，为 Godot 默认主题控件提供 opt-in 的主题字体替换能力，作为 `--fallback-all` 的补充。

## 1. 研究依据（子智能体 `godot-theme-probe`，4.4.1 GoingFlat 合成）
- 完整报告已复制入库：`docs/evidence/round200-themedb-probe-2026-12-28.md`（审计目录 `H:\File\DeepSeek\gtbox-audit-20261224\r200-themedb-probe\report.md`）。
- 关键结论：
  1. `ThemeDB.fallback_font` 可赋值但基本无效：普通 Label/Button/RichTextLabel、自绘 `get_theme_font()` 都解析到默认主题 `default_font`（OpenSans + 系统 fallback），不读 `fallback_font`；仅直接影响直接读取它的代码，且需手动重绘。
  2. 默认主题可写（非只读、无报错）：`set_font("font","Label",f)` 只影响对应槽；`set_default_font(f)` 一次影响所有默认主题字体槽并自动重绘；RichTextLabel 的 `bold_font/italics_font/bold_italics_font` 是显式 FontVariation 槽，不随 `set_default_font` 替换。
  3. 显式 Latin-only 字体（override、控件级 Theme、LabelSettings.font）在 fallback_font/default_font/set_font 全开时逐行像素 diff 均为 0，仍需 `--fallback-all` 逐字体追加。
  4. 非白名单控件不受 `fallback_font` 影响，但受 `default_font` 替换影响。
  5. 4.6.3 全部列为待后续验证；本轮由 lead 在真机上补测。
- 子智能体完成时已释放 GoingFlat（无残留进程）。

## 2. 代码改动
- `src/GTBox.Core/Engines/GodotScriptBridge.cs`
  - `BuildBootScript`/`Generate` 增加 `themeFont`（默认 false）；模板增加 `const THEME_FONT = __THEME_FONT__`。
  - 新增 `_apply_theme_font()`：`ThemeDB.fallback_font = fb`；`ThemeDB.get_default_theme().set_default_font(fb)`；对默认主题 RichTextLabel 的 `bold_font/italics_font/bold_italics_font` 现有槽 `_append_fallback`；若 `ThemeDB.get_project_theme()` 非空则同样 `set_default_font(fb)` 并对三槽追加 fallback；`_log_line("theme_font_applied default_theme=... project_theme=... rt_slots_patched=...")`。
  - `_initialize()`（autoload 转换后为 `_ready()`）在 `_add_overlay()` 前按 `THEME_FONT` 调用。
- `src/GTBox.Core/CommandLine/GodotScriptCommand.cs`：解析 `--theme-font`、传参、打印提示与帮助。
- `src/GTBox.App/SelfTest.GodotScriptBridge.cs`：新增 `--theme-font` 脚本/开关断言（Debug 1728→1729）。
- 复用 `_append_fallback` 的 1.88.31 自引用/重复保护；`--theme-font` + `--fallback-all` 组合不重复/不循环。

## 3. 真机验证（Debug CLI，隔离 env，标题页，按精确 PID 清理）
### 3.1 Godot 4.4.1 GoingFlat（`r201-godot-theme-font\run_441.py`）
- 命令：`godotscript --game <GoingFlat目录> --launch --no-overlay --theme-font`；CLI exit0，PID36152（已清）。
- `gtbox_runtime.log`：`initialize` / `font built fallbacks=2` / **`theme_font_applied default_theme=true project_theme=false rt_slots_patched=3`** / `change_scene_to_file res://ui_alt/main.tscn => 0` / `frames=90 current_scene=AltMain:<Control#...>`。
- 截图/OCR（`goingflat-theme-font.png` / `goingflat.ocr.json`）：`Going Flat / GODOT / Game engine`；`godot.log` 无 ERROR；无残留进程。
- 生成脚本确认 `const THEME_FONT = true` 与 `_apply_theme_font()` 存在。

### 3.2 Godot 4.6.3 温柔妹妹（`r201-godot-theme-font\run_463.py`）
- 命令：`godotscript --game <温柔妹妹目录> --launch --no-overlay --theme-font`；CLI exit0，PID31496；override 测试前不存在/CLI 返回时已删/最终不存在；按 PID 清理无残留；游戏目录前后哈希一致。
- `gtbox_runtime.log`：`initialize` / `font built fallbacks=2` / **`theme_font_applied default_theme=true project_theme=true rt_slots_patched=3`** / `frames=90 current_scene=Title:<Node2D#129050347360>`。
- `godot.log` 11 行：ERROR 0，仅 1 条既有 UID WARNING；OCR 标题页正常（`温柔妹妹的调教拍摄记录 / V1.0.6 / ... / 剧情模式 / 读取存档`）。

### 3.3 4.6.3 组合（`run_463_combo.py`）
- 命令：`--launch --text-map map.json --overlay-text "GTBox theme-font 组合：中文𠮷😀" --theme-font --fallback-all`；CLI exit0，PID10736，override 已删/最终不存在，目录哈希一致，无残留。
- runtime.log：`theme_font_applied default_theme=true project_theme=true rt_slots_patched=3` / `overlay_added text_len=24` / `text_map_replaced=4` / `font_fallback_patched=1` / `frames=90 current_scene=Title:...`；`godot.log` ERROR 0、`Cyclic font fallback` 0；OCR `GTBox theme-font 组合：中文吉θ` + `故事模式`/`读取进度`（OCR 对 𠮷/emoji 有误读）。
- Debug selftest **1729/1729 PASS**（`r201-godot-theme-font\selftest-debug\logs\selftest-20261228-085739.log`）。

## 4. 最终门禁（已收尾）
- 从干净 HEAD 77a943b9 重建 publish+setup 成功；H 安装 `1.88.32+77a943b9644873f3b045065a654bae8ddbe4cf53`；H release selftest **1728/1728 PASS**（`r201-godot-theme-font\h-selftest\logs\selftest-20261228-090937.log`）；Debug selftest **1729/1729 PASS**。
- 安装版 H 1.88.32 4.6.3 组合复测（`r201-h-18832\run_h_463.py`，overlay 文本 `GTBox H1.88.32 theme-font 组合：中文𠮷😀`）：CLI exit0、PID24996、override 测试前不存在/CLI 返回已删/最终不存在；runtime.log 含 `theme_font_applied default_theme=true project_theme=true rt_slots_patched=3`、`overlay_added text_len=33`、`text_map_replaced=4`、`font_fallback_patched=1`、`frames=90 current_scene=Title:<Node2D#129050347360>`；`godot.log` 11 行、ERROR 0、仅 1 条既有 UID WARNING；OCR `GTBox H1.88.32 theme-font 组合：中文吉 ` + `故事模式`/`读取进度`；游戏目录哈希一致；按 PID 清理、无残留、无 override。
- 本地镜像/dist 同步 1.88.32；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 5. 边界与诚实声明
- `--theme-font` 仅替换默认主题/项目主题的默认字体槽，会全局改变所有未显式指定字体控件的字形/度量/布局，可能影响图标/私有区字形；默认关闭，按游戏/版本灰度，不建议默认全开。
- 显式控件字体（theme override、控件级 Theme、LabelSettings.font）不修复，仍需 `--fallback-all`；两者可组合。
- 项目主题非空的像素级前后对照未做（4.6.3 温柔妹妹 `project_theme=true` 仅验证无 ERROR、窗口/OCR 正常）；RichTextLabel bold/italic 追加 fallback 的实际视觉未单独对照（仅 `rt_slots_patched=3` 日志）。
- ThemeDB 合成结论仅在 4.4.1 做控制变量验证；4.6.3 仅真实标题页冒烟。
- 仍不含自定义 `_draw`/位图字/i18n、原生 GDExtension hook；共享字体全局生效、无运行时回滚。
- 仅单机离线自有游戏；未测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。
