# GTBox 1.88.17 更新说明（Round181；本地构建，未 push/未 Release）

## G2.3/G7：`godotscript --dump-labels` 标签采集/翻译工作流闭环
- 新选项：`--dump-labels <文件>`（绝对路径/自动建父目录）：运行时每300ms扫描 `Label/Button/LinkButton/CheckBox/CheckButton/OptionButton` 的 `text`，跨扫描/换页累积去重、按key排序，写 UTF-8 JSON 模板 `{"原文":"原文"}` 到指定文件；日志 `labels_dumped=N`。
- 可与 `--text-map` 同时用：先按映射替换（译文不再计入原文），再采集剩余/全部原文；`--no-overlay` 可纯采集/纯替换。
- 真机 GoingFlat 22秒：`labels_dumped=4 → 9`；`labels.json` 含加载页4条 + 年龄门5条（`BEFORE WE START`、`Are you 18 or older?`、`Yes, I'm 18 or older` 等）；翻译 value 后可直接作为 `--text-map`。
- 新增1断言（dump 路径/排序/JSON模板/扫描条件）；更新旧扫描条件断言；Debug selftest 1715/1715；H门禁/安装见补记。
- 边界：仅白名单控件text；不含RichTextLabel/自绘字/i18n/瞬时<300ms文本；不自动翻译/不处理布局；仅4.4.1验证。证据：docs/evidence/round181-godot-dump-labels-2026-12-28.md。未push/未签名。
