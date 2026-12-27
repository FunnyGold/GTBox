# GTBox 1.88.28 更新说明（Round197；本地构建，未 push/未 Release）

## G2.3：4.6.x autoload 失败语义 + overlay/F8/暂停/text-map/eval 组合稳健性
- 4.6.x autoload 启动若 60 秒未见脚本 marker，CLI 现返回失败（exit1）并如实提示，不再 exit0 误报成功（override 已在 finally 删除；游戏可能仍在运行）。
- 4.6.3 安全组合真机（温柔妹妹标题页，不点击游戏剧情）：overlay + F8 面板 + 暂停/继续 + text-map + F9 规则 + eval(current_scene) 同跑成功——OCR 同屏 `GTBox 4.6.3同屏：中文吉`、`GTBox工具 (F8)`、`故事模式`、`读取进度`；暂停→`继续游戏`/日志 `cheat_paused=true time_scale=0.0`；继续→`暂停游戏`/`cheat_paused=false time_scale=1.0`；`eval_result=Node2D`；`text_map_replaced=4`；override 已删、无残留、游戏目录未变。
- 无新增断言（Debug 1725/1725、H 1724/1724 保持）；H门禁/安装见补记。
- 边界：marker超时路径未真机触发；4.6仅标题页安全操作、多页动态未验；仅单机离线。证据：docs/evidence/round197-godot463-f8-overlay-2026-12-28.md。新提交未 push/未签名。
