# GTBox 1.88.34 更新说明（Round203；本地构建，未 push/未 Release）

## G2.3/G7：Godot 桥审查修复（输入控件隐私/幂等/override 安全）
- 重启版审查（task-257，`godot-bridge-review2`）结论：未发现高危；7 项中低风险；报告入库 `docs/evidence/round203-godot-review2-2026-12-28.md`。
- `--dump-labels`：`LineEdit secret=true` 不采集；正在编辑（has_focus）的输入控件不采集；输入控件文本 >512 字符不采集；`--text-map` 同用时仍跳过译文值。
- `--text-map`：编辑态输入控件跳过替换（失焦后可再替换）；`TEXT_MAP[s] == s` 自映射忽略；节点元数据 `gtbox_mapped_to` 记录已写译文，防 `A→B→C` 链式/每 300ms 重复写与日志刷屏；RichTextLabel 只覆盖 `normal_font/bold_font/italics_font/bold_italics_font`，`mono_font` 保留原等宽字体并追加 fallback；`placeholder_text`/secret 掩码仍不处理（帮助已说明）。
- `_append_fallback`：防循环 guard 保持在 append 前；仅在真实追加成功或已有 fallback 时写 `_patched_fonts`。
- `--theme-font`：日志拆分 `theme_font_applied default_theme=... project_theme=... dt_slots=N pt_slots=N`；4.6.3 实测 `dt_slots=3 pt_slots=0`（3 个 RichTextLabel 显式槽来自默认主题，项目主题无这些槽）；`ThemeDB.fallback_font` 为兜底且可能覆盖游戏原值（帮助注明）。
- 4.6 override 安全：`IsOwnOverrideCfg` 拒绝内嵌引号/尾随内容；`LaunchAutoload` 拒绝引号/换行脚本路径；`wrote=true` 提前到写前，异常时 finally 清理半写 override。
- 自测：Debug **1735/1735 PASS**（+2 断言：autoload+themeFont 在 `_ready` 调用+三开关组合；输入控件安全/幂等/mono 保留；另补 override 负例与 guard 顺序断言）。
- 真机（Debug CLI，隔离 env）：
  - 4.4.1 GoingFlat `--theme-font --fallback-all --dump-labels`：`theme_font_applied ... dt_slots=3 pt_slots=0`、`font_fallback_patched=6→7`、`labels_dumped=4→9`、无错误、OCR 正常、无残留。
  - 4.6.3 温柔妹妹组合 `--theme-font --fallback-all --text-map --dump-labels --overlay-text`：`theme_font_applied ... dt_slots=3 pt_slots=0`、`text_map_replaced=4`、`font_fallback_patched=1`、`labels_dumped=5`、无 Cyclic/ERROR、OCR overlay 中文+`故事模式/读取进度`、override 已删、目录一致、无残留。
- 边界：密码/编辑态/大文本保护为静态+自测断言验证（两个真实样本无输入控件节点）；项目主题非空时 `set_default_font` 的效果未独立像素对照（仅日志 `pt_slots=0` 与无错误运行）；`fallback_font` 仍可能覆盖游戏原值；仅单机离线；未测魔女；未改真实 H/APPDATA；新提交未 push/未 Release/未签名。证据：`docs/evidence/round203-godot-review-fixes-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD f0da41f3重建publish+setup成功；H安装`1.88.34+f0da41f334addaa822b799f7a4705a0395b0d6da`；H release selftest **1734/1734 PASS**（含新安全/组合断言；日志r203-godot-review-fixes\h-selftest\logs\selftest-20261228-123515.log）；Debug selftest **1735/1735**；安装版H 1.88.34 4.6.3组合复测通过（dt_slots=3/pt_slots=0、font_fallback_patched=1、无Cyclic/ERROR、OCR overlay+故事模式/读取进度、override已删、目录哈希一致、无残留）；本地镜像/dist同步1.88.34；GitHub保持45d74f8f（新提交未push）；未Release/签名。
