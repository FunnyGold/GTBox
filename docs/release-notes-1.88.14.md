# GTBox 1.88.14 更新说明（Round177；本地构建，未 push/未 Release）

## G2.3/G7：Godot 4 外部脚本启动桥 `godotscript`
- 新命令：`godotscript --game <dir|exe> [--check] [--generate] [--launch] [--overlay-text <文本>] [--no-overlay] [--main-scene <res://...>] [--force]`。
- 不写游戏目录、不改 PCK/EXE：在 GTBox data `godot-script\<id>\gtbox_boot.gd` 生成外部 SceneTree 脚本，以 `exe --script <绝对路径>` 启动（CreateProcessW 不继承句柄、CREATE_NEW_PROCESS_GROUP）。
- 运行时：Godot 先加载游戏 autoload；脚本第2帧 `change_scene_to_file` 加载 `application/run/main_scene`，并在最上层 CanvasLayer 叠加中文/ExtB/emoji fallback 诊断标签（SystemFont 微软雅黑 + 系统 Segoe UI Emoji + SimSun-ExtB）。日志在游戏 `user://gtbox_runtime.log`。
- 仅 Godot 4（读 PCK 头检测；实测 4.4.1）；Godot 3/未知拒绝，`--force` 才尝试。
- 实测 GoingFlat：autoload 正常、`current_scene=AltMain:Control`；截图 OCR 同屏读到 `GTBox运行中：中文吉` 与 `Are you 18 or older?`；顶部 emoji 彩色像素 3401；CLI 0.3s 返回。
- 新增 1 断言（脚本生成/转义/开关/参数），Debug selftest 1712/1712；H门禁/安装见补记。
- 边界：仅启动参数级脚本桥+诊断覆盖层，不是内存注入/热挂；尚无逐游戏翻译/作弊/主题批量字体覆盖；未测其它 Godot 版本/游戏。证据：docs/evidence/round177-godot-script-launch-2026-12-28.md。未push/未签名。
