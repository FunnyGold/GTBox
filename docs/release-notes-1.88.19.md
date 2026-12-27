# GTBox 1.88.19 更新说明（Round183；本地构建，未 push/未 Release）

## G3.5：`godotscript --cheat-panel` F8 工具面板（时间速度）
- 新开关 `--cheat-panel`：F8 显示/隐藏最上层工具面板（CanvasLayer 260，不参与 `--text-map`/`--dump-labels`）；面板含“时间速度”按钮循环设置 `Engine.time_scale` ×1→×2→×4→×8→×0.5，日志 `cheat_panel_built/cheat_panel_visible/cheat_time_scale`。
- 真机 GoingFlat：F8 前仅年龄门；按 F8 后 OCR `GTBox 工具 (F8) / 时间速度 ×1`；点击按钮后 OCR `时间速度 ×2.0`；日志 `cheat_panel_visible=true / cheat_time_scale=2.0`；窗口 563x1011；按 PID 清理无残留，未改 PCK/EXE/存档。
- 新增1断言（F8/面板/循环/日志/跳过文本扫描）；Debug selftest 1717/1717；H门禁/安装见补记。
- 仅单机离线自有游戏；作弊/修改风险自担；仅时间速度按钮，无游戏专属规则/内存修改/回滚；仅 Godot 4.4.1 实测。证据：docs/evidence/round183-godot-cheat-panel-2026-12-28.md。未 push/未签名。

## 最终门禁/安装补记
- 从干净HEAD fdfb5027重建publish+setup成功；H安装`1.88.19+fdfb502701d4ee11eebb810fa3f120f08625057f`；H release selftest **1716/1716 PASS**（含cheat-panel断言；日志r183-godot-cheat-panel\h-selftest\logs\selftest-20261228-022143.log）；Debug selftest **1717/1717**；安装版`godotscript --launch --no-overlay --cheat-panel`端到端成功（PID32420：F8前仅年龄门；F8后OCR`GTBox 工具 (F8)/时间速度×1`；点击后OCR`时间速度 ×2.0`；日志initialize/font built fallbacks=2/cheat_panel_built speeds=5 initial_scale=1.0/change_scene_to_file=0/current_scene=AltMain/cheat_panel_visible=true/cheat_time_scale=2.0；清理无残留、游戏目录6项不变）；H/镜像dist同步为1.88.19；未push/Release/签名。
