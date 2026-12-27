# G7：`godotscript --fallback-all` 给原有字体追加 fallback 链 + Barlow 缺字对照（2026-12-28，Round198）

- 起点 H1.88.28/9a5716cb；本轮产品推进到 **1.88.29**（本地；05:11 已按用户指令推送 GitHub 一次至 45d74f8f，此后新提交未再次 push；未 Release/签名）。
- 未测魔女；未改原件/真实 H/APPDATA；测试隔离 audit `r198-godot-fallback-all`；按 PID 清理无残留；临时 override.cfg 全删；未点击游戏剧情/存档；温柔妹妹目录仅原有文件。

## 1. 产品改动（1.88.29）
- `--fallback-all` 开关（BuildBootScript/Generate/CLI）：
  - 生成 `const FALLBACK_ALL = true/false`、`var _patched_fonts = {}`、`var _patched_font_count = 0`。
  - `_append_fallback(f)`：按 `f.get_instance_id()` 去重；取 `f.fallbacks` 数组 append `_ensure_font()`（SystemFont 微软雅黑 + 系统 seguiemj/simsunb fallbacks）后写回 `f.fallbacks`；返回是否新补。
  - `_apply_text_map`（扫描白名单 Label/Button/LinkButton/CheckBox/CheckButton/OptionButton）中若 `FALLBACK_ALL`：`node.get_theme_font("font")` → `_append_fallback(tf)`，累计 `_patched_font_count`；有新增则日志 `font_fallback_patched=N`。
  - 扫描周期条件扩展为 `(TEXT_MAP.size() > 0 or LABEL_DUMP_PATH != "" or FALLBACK_ALL)`；`_apply_text_map` 仍只扫描 `current_scene` 的白名单控件。
  - 保留原字体/原文本（不替换节点，不强行加 `font` override）；给现有字体资源追加 fallback，让原字体缺的字由系统 CJK/ExtB/emoji 字体补。
- 同时修复（测试暴露）：
  - `ToAutoloadScript` 之前用全局 `Replace("    return false\n","")`，误删 `_append_fallback` 内的 `return false` 并破坏缩进 → 4.6 autoload 脚本解析失败、无 marker/CLI 60s exit1；改为按行删除唯一的 4 空格 `return false`（`_process` 末尾），`_append_fallback` 的 8 空格 return 保留。
  - 自测旧断言中两处 `_process` 扫描条件补上 `or FALLBACK_ALL`；autoload 断言改按行检查 exact `    return false`。
  - Debug selftest **1726/1726 PASS**（日志 `r198-godot-fallback-all\selftest-debug2\logs\selftest-20261228-064859.log`）。

## 2. 真机验证
### 2.1 4.6.3 温柔妹妹 `--fallback-all`
- 命令：`godotscript --game "<温柔妹妹>" --launch --no-overlay --fallback-all`（Debug CLI，隔離開 env）。
- CLI exit0；PID36684；override_after/final False；窗口 1286x749；OCR 标题：`温柔妹妹的调教拍摄记录 / .0.0 / Ci-en / 温柔妹妹的 / 调教拍摄记录 / 剧情模式 / 读取存档`（中文正常、无回归）。
- 日志：`initialize / font built fallbacks=2 / font_fallback_patched=1 / frames=90 current_scene=Title:<Node2D#...>`。
  → 标题页多个 Label 共用同一字体资源，仅 patch 1 次；无崩溃/无 marker 问题（autoload 转换修复后正常启动）。
- 按 PID 清理无残留；未点击剧情；游戏目录恢复。

### 2.2 4.4.1 GoingFlat `--fallback-all`
- 命令：`godotscript --game "<GoingFlat>" --launch --no-overlay --fallback-all`。
- CLI exit0；PID20992；OCR 年龄门：`Going Flat / 06:37 / BEFORE WESTART / Are you i8 or older? / ... / Yes,I'm18orolder / No`（原英文文本与字体显示不变/可读）。
- 日志：`initialize / change_scene_to_file res://ui_alt/main.tscn => 0 / font built fallbacks=2 / font_fallback_patched=6 / frames=90 current_scene=AltMain / font_fallback_patched=7`（7 个不同字体资源被补 fallback）。
- 无残留；未改 PCK/EXE/存档。

### 2.3 G7 缺字对照探针（Barlow 拉丁字体，4.4.1 GoingFlat 引擎）
- 探针 `r198-godot-fallback-all\fallback_probe.gd`（外部 `--script`，加载 PCK 内 BarlowCondensed-Bold `.fontdata` 两份、关闭 system fallback；SystemFont+seguiemj+simsunb 作 fallback）：
  - `latin_before` fallbacks=0，显示 `1 无fallback：中文𠮷😀`
  - `latin_after` fallbacks=1（追加 cjk），显示 `2 加fallback：中文𠮷😀`
  - SystemFont 对照显示 `3 SystemFont：中文𠮷😀`
- 截图/OCR（`fallback-probe.png` / `.ocr.json`）：
  - OCR：`Going Flat / 1fallback / 2 加fallback : / 中文吉 / 3 SystemFont: 中`
  - → 无 fallback 的 Barlow 行：中文/ExtB/emoji 不显示（OCR 只读到 `1fallback`；该行黄色像素 12842 多为缺字占位/不可读形状）；追加 fallback 行 OCR 读到 `中文吉`（𠮷 真实字形近似）；SystemFont 对照正常。
  - 日志：`latin_before=<FontFile#...> fallbacks=0 / latin_after=<FontFile#...> fallbacks=1 / cjk=<SystemFont#...> fbs=2`。
- 结论：给已有字体资源追加 fallback 能在 Godot 4.4.1 实际渲染缺失的中文/ExtB/emoji；`--fallback-all` 把该机制应用到游戏白名单控件的现有字体（不替换文本/原字体）。

## 3. 边界与风险
- `--fallback-all` 仅覆盖白名单控件（Label/Button/LinkButton/CheckBox/CheckButton/OptionButton）的 `font` 主题项；不处理 RichTextLabel、自绘/位图字、i18n 资源、TextEdit/LineEdit；不是完整主题/原生 GDExtension hook。
- 只追加 fallback 到现有字体资源；若原字体是只读/非 Font/特殊资源，可能不生效或影响共享用户；按字体实例去重，共享字体会全局生效（本测试标题页 1 次/ GoingFlat 7 个资源）；无回滚/恢复（进程内修改，退出即失）。
- 缺字修复效果在合成 Barlow 探针上验证；尚未在**真实 Godot 游戏原始缺字文本**上验收（GoingFlat 全英文、温柔妹妹原字体已能显示中文）；4.6.3 标题页无缺字故仅验证不回归/日志。
- 4.6 autoload 模式隐式使用临时 override；已有外来 override 仍拒绝；4.4/4.6 其它边界同前（单机离线、Expression 无沙箱、最多8规则、F8保留等）。
- 未测魔女；未改真实 H/APPDATA；新提交未 push；未 Release/签名。
