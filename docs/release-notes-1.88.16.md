# GTBox 1.88.16 更新说明（Round179；本地构建，未 push/未 Release）

## G2.3/G7：`godotscript` 版本门修复（4.6.3 实测 `--script` 不生效）
- Godot 4.6.3（温柔妹妹 release export template）实测忽略 `--script`：最小 SceneTree 脚本/正常外部脚本均不执行（无 gtbox_runtime.log/无覆盖层），原游戏正常启动；`--help` 的 Run options 无 `--script` 条目。不是脚本语法或路径问题。
- 修复产品误报：`godotscript` 默认仅允许已实测的 Godot 4.4.x（4.4.1）；4.6.3/Godot3/未知版本 `--check` 明确显示“未支持/未验证”，`--generate/--launch` 默认 exit1 并说明原因；`--force` 才尝试并警告（不保证生效）。
- 多页面动态替换验证（GoingFlat，`--no-overlay --text-map` 25条）：自动点击走完年龄门→CONTENT NOTE→主菜单，OCR 分别读到 `开始之前/你已满18岁了吗？/Going Flat 含成人内容，请确认。/是的，我已满 18岁`、`内容提示/成人主题/本故事含不忠…/我明白了`、`手机故事/实验功能/本次更新/动态片段/片段声音/可随时在设置中更改。/继续/桌面模式/退出`；日志连续 `text_map_replaced=5/4/8/7`，换页后新 Label 持续替换，点击仍有效。
- 新增版本门断言；Debug selftest 1714/1714；H门禁/安装见补记。
- 边界：`godotscript` 只在 4.4.1 验证成功，4.6.3 不支持；其它 4.x 未测；仍仅精确替换 Label/Button 等文本，无自动翻译/布局适配/作弊。证据：docs/evidence/round179-godot-multipage-463-2026-12-28.md。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 840d6681重建publish+setup成功；H安装`1.88.16+840d66817c9ff7cfa2cb9b67ec41a527a9d628ba`；H release selftest **1713/1713 PASS**（含版本门断言；日志r180-godot-463\h-selftest\logs\selftest-20261228-012623.log）；Debug selftest **1714/1714**；安装版验证：4.6.3温柔妹妹`--check` exit0显示未支持/未验证、`--generate` exit1拒绝（日志/退出码见r180-godot-463\h-wr-*.txt），GoingFlat`--check` exit0显示已实测支持（4.4.1）；H1.88.16回归`godotscript --launch --no-overlay --text-map goingflat-zh.json`：PID23868、OCR年龄门中文`开始之前/你已满18岁了吗？/Going Flat含成人内容，请确认。/是的，我已满18岁`、日志font built fallbacks=2/text_map_replaced=5/current_scene=AltMain、按PID清理无残留；H/镜像dist同步为1.88.16；未push/Release/签名。
