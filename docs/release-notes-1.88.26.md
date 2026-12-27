# GTBox 1.88.26 更新说明（Round192；本地构建，未 push/未 Release）

## G2.3：Godot 4.6.x 支持——外部 override.cfg [autoload] 绝对路径脚本
- 新机制（4.6.3 真机验证）：临时写游戏目录 `override.cfg` `[autoload] GTBoxBoot="*<脚本绝对路径>"`，正常启动 exe；脚本为 Node 版（extends Node，_ready 取 get_tree().root，每帧 current_scene），复用全部 overlay/text-map/dump-labels/eval-gd/cheat-panel/cheat-rules/热键逻辑；脚本写 marker 后 CLI 自动删除 override.cfg；已有 override.cfg 时拒绝覆盖；不改 PCK/EXE。
- 4.4.x 继续 `--script`；4.6.x 自动用 override autoload；4.5/其它默认拒绝（--force 仅按 --script 尝试）；`--check` 显示模式。
- 修复 4.6.3 overlay 被游戏高层 CanvasLayer 压住：overlay layer 250 + overlay/cheat 面板 call_deferred 添加（4.4.1 GoingFlat overlay 回归通过）。
- 真机 4.6.3 温柔妹妹：overlay OCR `GTBoX 4.6.3：中文吉` 与标题画面同屏；F8 面板/F9→time_scale=3.0/结果:<null>；dump 5 条 Title Label 无面板泄漏；eval_result=1.0；text-map 4 条 OCR `故事模式/读取进度`（text_map_replaced=4）；override.cfg 运行期间已删、无残留。
- 版本门/autoload脚本转换断言更新+新增；Debug selftest 1724/1724；H门禁/安装见补记。
- 边界：4.6 模式启动时临时写游戏目录 override.cfg（marker 后自动删）；仅4.6.3实测；4.6其它版本未测；--main-scene 忽略；autoload名固定 GTBoxBoot；仅单机离线。证据：docs/evidence/round192-godot463-autoload-2026-12-28.md。未 push/未签名。
