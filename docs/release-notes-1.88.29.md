# GTBox 1.88.29 更新说明（Round198；本地构建，未 push/未 Release）

## G7：`godotscript --fallback-all` 原字体 fallback 注入
- 新开关 `--fallback-all`：给白名单控件（Label/Button 等）现有 Font 追加系统 CJK/ExtB/emoji fallback 链（保留原字体/原文，不替换节点；按字体实例去重；日志 `font_fallback_patched=N`）。
- 真机：4.6.3 温柔妹妹 `font_fallback_patched=1`、标题中文 OCR 正常；4.4.1 GoingFlat `font_fallback_patched=6→7`、年龄门 OCR 不变；Barlow 对照探针无 fallback 时 OCR 仅 `1fallback`，追加 fallback 后读到 `中文吉`，SystemFont 对照正常（latin_before fallbacks=0→latin_after fallbacks=1）。
- 修复 autoload 转换误删 `_append_fallback` 内 `return false` 的问题（只移除 `_process` 末尾行）；自动断言/旧扫描条件更新；Debug selftest 1726/1726；H门禁/安装见补记。
- 边界：仅白名单控件现有字体；不含 RichTextLabel/位图字/i18n；不是完整主题/原生 hook；缺字修复在合成探针验证、真实原缺字游戏文本未验收；仅单机离线；新提交未 push/未 Release/未签名。证据：docs/evidence/round198-godot-fallback-all-2026-12-28.md。

## 最终门禁/安装补记
- 从干净HEAD a5ff55c8重建publish+setup成功；H安装`1.88.29+a5ff55c83db7b0549826960ba79f356b17b6efb2`；H release selftest **1725/1725 PASS**（含fallback-all断言；日志r198-godot-fallback-all\h-selftest\logs\selftest-20261228-065621.log）；Debug selftest **1726/1726**；Debug真机4.6.3 fallback-all（font_fallback_patched=1/标题OCR正常）、4.4.1 GoingFlat fallback-all（patched6→7/年龄门OCR不变）、Barlow对照探针（无fallback仅1fallback→有fallback中文吉）通过；安装版H 4.6.3 fallback-all复验通过（PID35328：font_fallback_patched=1/OCR标题中文/override已删/无残留）；本地镜像/dist同步1.88.29；GitHub保持45d74f8f（新提交未push）；未Release/签名。
