# GTBox 1.88.30 更新说明（Round199；本地构建，未 push/未 Release）

## G2.3/G7：`godotscript` 支持 `RichTextLabel`
- 文本扫描白名单加入 `RichTextLabel`：`--dump-labels` 可采集其 `text`；`--text-map` 精确替换其 `text`。
- 替换时对 RichTextLabel 的 `normal_font/bold_font/italics_font/bold_italics_font/mono_font` 五个字体键统一 `add_theme_font_override(fk, _ensure_font())`，确保中文/ExtB/emoji 可显示；其它白名单控件行为不变（仍 `font`）。
- `--fallback-all`：RichTextLabel 遍历五个 `get_theme_font(fk)` 给现有字体追加 fallback（`_append_fallback` 按字体实例去重，保留原字体/原文）；`font_fallback_patched` 计数包含新增的 RichTextLabel 字体。
- 合成探针（4.4.1 GoingFlat 引擎）：Barlow Latin 的 RichTextLabel 无 fallback 时 OCR `园fallback`（中文前缀缺字），追加 fallback 后 OCR `2富文本加fallback：`（中文前缀可读），SystemFont 对照行 OCR `3 富文本SystemFon`；日志 `latin_before fallbacks=0 → latin_after fallbacks=1`。
- 边界：真实游戏样本 GoingFlat/温柔妹妹未含 RichTextLabel，真实游戏 RichTextLabel 路径未实机验收（仅代码级+合成探针+selftest）；`TextEdit/LineEdit`、位图字/i18n、BBCode 布局/度量、主题级原生 hook 未做；共享字体全局生效无回滚；仅单机离线；新提交未 push/未 Release/未签名。证据：docs/evidence/round199-godot-richttl-2026-12-28.md。

## 最终门禁/安装补记
- 从干净HEAD 9d6ac221重建publish+setup成功；H安装`1.88.30+9d6ac2218b330574f721b9587d13becda882b481`；H release selftest **1726/1726 PASS**（含RichTextLabel断言；日志r199-godot-richttl\h-selftest\logs\selftest-20261228-071324.log）；Debug selftest **1727/1727**；合成RichTextLabel探针Barlow无fallback OCR`园fallback`→追加fallback OCR`2富文本加fallback：`、SystemFont对照`3 富文本SystemFon`，日志fallbacks 0→1；安装版H CLI生成4.6.3 autoload脚本静态核对含RichTextLabel扫描/五字体键/字体override/fallback追加且未写override；本地镜像/dist同步1.88.30；GitHub保持45d74f8f（新提交未push）；未Release/签名。
