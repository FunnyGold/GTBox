# Godot RichTextLabel 文本/字体支持（2026-12-28，Round199）

- 起点：H 安装 1.88.29+a5ff55c83db7b0549826960ba79f356b17b6efb2（commit a5ff55c8）；本轮产品推进到 1.88.30（本地，未 push/未 Release/未签名）。
- 目标：G2.3/G7 —— 将文本桥从 Label/Button 等扩展到 `RichTextLabel`，使 `--text-map`/`--dump-labels`/`--fallback-all` 覆盖富文本控件。

## 代码改动
- `src/GTBox.Core/Engines/GodotScriptBridge.cs`
  - `_apply_text_map` 扫描白名单加入 `RichTextLabel`。
  - `FALLBACK_ALL`：`RichTextLabel` 遍历 `["normal_font", "bold_font", "italics_font", "bold_italics_font", "mono_font"]`，对每个 `node.get_theme_font(fk)` 调用 `_append_fallback`（按字体实例去重，保留原字体/原文）；普通控件仍用 `get_theme_font("font")`。
  - `want_map` 替换：`RichTextLabel` 对上述 5 个字体键逐个 `add_theme_font_override(fk, _ensure_font())`；其它控件仍 `"font"`。
- `src/GTBox.App/SelfTest.GodotScriptBridge.cs`：新增 RichTextLabel 断言（白名单、`var rtf = node.get_theme_font(fk)`、5 个字体名列表、`node.add_theme_font_override(fk, _ensure_font())`）。
- 预期/实际：Debug selftest 1726→1727；H release selftest 1725→1726。

## 合成 RichTextLabel 探针（r199-godot-richttl）
- 环境：4.4.1 GoingFlat 引擎 `--script`，隔离 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`；3 个 RichTextLabel（`fit_content`/固定宽度，`normal_font`）：
  1. Barlow Latin 字体（关闭 `allow_system_fallback`，`fallbacks=0`）显示 `1 中文 fallback：中文𠮷😀`；
  2. Barlow 副本追加 CJK+ExtB+emoji fallback（`fallbacks=1`）显示 `2 富文本加fallback：中文𠮷😀`；
  3. `SystemFont`（Microsoft YaHei/SimHei/Noto Sans CJK SC）对照显示 `3 富文本SystemFont：中文𠮷😀`。
- 日志：`latin_before fallbacks=0`、`latin_after fallbacks=1`、`cjk fbs=2`。
- 截图：`r199-godot-richttl\rich-probe.png`（556×999）；OCR（`rich-probe.ocr.json`）：
  - `Going Flat`
  - `园fallback`（行1：无 fallback，中文前缀未正常显示，仅拉丁尾部可读）
  - `2富文本加fallback：`（行2：追加 fallback 后中文前缀已可读；末尾 `中文𠮷😀` 未被 OCR 读出）
  - `3 富文本SystemFon`（行3：SystemFont 对照，中文前缀可读；尾部未读出/截断）
- 结论：RichTextLabel `normal_font` 在追加 fallback 后能渲染中文；方案对 RichTextLabel 生效。

## 边界与诚实声明
- 真实游戏样本 GoingFlat(4.4.1)/温柔妹妹(4.6.3) 目前未发现 RichTextLabel 节点；因此**真实游戏 RichTextLabel 路径未实机验收**，本轮仅代码级+合成探针验证（外加 Debug/H selftest 对生成脚本的静态断言）。
- `--fallback-all` 仅白名单控件（Label/Button/LinkButton/CheckBox/CheckButton/OptionButton/RichTextLabel）的主题字体；不含自定义 `_draw`/位图字、i18n 资源、`TextEdit/LineEdit`、主题级全局 fallback/原生 GDExtension hook。
- 只处理 `normal/bold/italics/bold_italics/mono` 字体 fallback；不处理 BBCode 布局、中文度量/换行/缩字号/裁切。
- 共享字体会全局生效、退出即失，无运行时回滚；后备字体为系统字体（微软雅黑/黑体/Noto、seguiemj、simsunb）仅本机可用。
- 仅单机离线自有游戏；未测「魔女的侵袭」；未改真实 H/APPDATA；未 push/Release/签名。

## 门禁/安装（已收尾）
- Debug selftest **1727/1727 PASS**（r199-godot-richttl\selftest-debug\logs\selftest-20261228-070319.log）。
- 从干净HEAD 9d6ac221 构建 publish+setup 成功；H 安装 `1.88.30+9d6ac2218b330574f721b9587d13becda882b481`；H release selftest **1726/1726 PASS**（r199-godot-richttl\h-selftest\logs\selftest-20261228-071324.log）。
- 安装版 H CLI `godotscript --game 温柔妹妹 --generate` exit0：生成 Node autoload 脚本包含 `or cls == "RichTextLabel"`、五字体键列表、`var rtf = node.get_theme_font(fk)`、`node.add_theme_font_override(fk, _ensure_font())`、`arr.append(_ensure_font())`/`f.fallbacks = arr`；生成过程未写 override；无残留进程。
