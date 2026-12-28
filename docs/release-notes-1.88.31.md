# GTBox 1.88.31 更新说明（Round200；本地构建，未 push/未 Release）

## G2.3/G7：`LineEdit`/`TextEdit`/`CodeEdit` 支持 + fallback 循环修复
- `godotscript` 的 `--text-map`/`--dump-labels`/`--fallback-all` 白名单新增 `LineEdit`、`TextEdit`、`CodeEdit`（处理 `text` 属性；按 `get_class()` 纳入 CodeEdit）。
- 三者与普通控件同样按 `font` 主题键处理：`--fallback-all` 给现有 `get_theme_font("font")` 追加 fallback；`--text-map` 替换后 override `font` 为 fallback 字体。Godot 4.4/4.6 的 `TextEdit.xml` 均仅声明 `font` 主题字体键，`LineEdit` 亦为 `font`。
- 修复 1.88.30 安装版独立验收发现的组合缺陷：`--text-map` 将映射节点字体换成共享 `_cjk` 后，下一轮 `--fallback-all` 把 `_cjk` 追加为自身 fallback，触发 `ERROR: Cyclic font fallback.` 并多计一次 patch。`_append_fallback` 现先检查 `f == fb or fb.fallbacks.has(f)` 与 `arr.has(fb)`，只对真实追加计数。
- 4.6.3 温柔妹妹标题页（Debug，隔离 env）修复后组合复测：CLI exit0、`font_fallback_patched=1`、`godot.log` 中 `Cyclic font fallback` 0 次、无 ERROR；OCR `GTBox Debug循环修复：中文吉e` + `故事模式`/`读取进度`；`labels.json` 5 条；override 已删、目录哈希一致、无残留。
- 合成探针（4.4.1 GoingFlat 引擎，Barlow Latin）：`LineEdit` 无 fallback OCR `圖fallback圖`；追加 fallback 后 OCR `LineEdit 加fallback: 中`、`TextEdit 加fallback: 中`、`CodeEdit加fallback:中`；日志 fallbacks 0→1。
- Debug selftest **1728/1728 PASS**。H 1.88.31 安装/release selftest/E2E 见补记。
- 边界：输入控件仅处理 `text`（不含 `placeholder_text`、secret 显示、IME 组合）；编辑态替换可能干扰输入；TextEdit/CodeEdit 大文本 dump 无长度上限；真实游戏输入控件节点未实机验收（合成+静态）；自定义绘制/位图字/i18n/主题级原生 hook 未做；仅单机离线；新提交未 push/未 Release/未签名。证据：docs/evidence/round200-godot-input-and-fallback-cycle-2026-12-28.md。

## 最终门禁/安装补记
- 从干净HEAD 5243afd4重建publish+setup成功；H安装`1.88.31+5243afd4be2bcde1652208a39c4ca82ea4f52457`；H release selftest **1727/1727 PASS**（含LineEdit/TextEdit/CodeEdit与fallback保护断言；日志r200-cycle-fix\h-selftest\logs\selftest-20261228-081238.log）；Debug selftest **1728/1728**；安装版H 1.88.31 4.6.3组合复测（r200-h-18831-e2e）：CLI exit0、`font_fallback_patched=1`、`Cyclic font fallback` 0、ERROR 0、OCR `GTBox H1.88.31复测：中文吉`+`故事模式/读取进度`、labels 5条、目录哈希一致、override已删、无残留；合成输入控件探针通过；本地镜像/dist同步1.88.31；GitHub保持45d74f8f（新提交未push）；未Release/签名。
