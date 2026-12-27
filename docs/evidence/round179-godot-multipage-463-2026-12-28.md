# Godot 多页面动态文本替换验证 + Godot 4.6.3 `--script` 不生效与版本门修复（2026-12-28，Round179）

- 起点 H1.88.15/f779e18b；本轮产品推进到 **1.88.16**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r179-godot-textmap-pages`、`r180-godot-463`；按 PID 结束（final 无残留）；GoingFlat 目录 6 项、温柔妹妹目录/存档快照 before/after 均未变（无新文件/无修改）。

## 1. GoingFlat 多页面动态文本替换 E2E（r179）
### 1.1 三页 Label 原文（watch_labels.gd 每700ms dump current_scene 变化）
- 加载/标题页（elapsed≈4.3s）：`ON THE RIG`、`WAITING ON THE PHONE`、`GOING\nFLAT`、`Six months. One phone.`
- 年龄门（≈5.7s）：`BEFORE WE START`、`Are you 18 or older?`、`Going Flat is an adult story with explicit content.`、`Yes, I'm 18 or older`、`No`
- CONTENT NOTE（点击 Yes 后 ≈12.7s）：`CONTENT NOTE`、`Adult themes`、`This story contains infidelity, sexual content and strong language. Every character is an adult. Nothing here is real.`、`I understand`
- 主菜单（点击 I understand 后 ≈16.9s，21个Label）：`A PHONE STORY`、`GOING\nFLAT`、`New game`、`Saves`、`Load a save or replay any day`、`Settings`、`Language`、`Desk mode`、`Quit`、`Support on Patreon`、`Continue`、`Experimental`、`New in this update`、`Animated clips`、`Clip sound`、`100%`、`You can change both any time in Settings.`、`Short animated clips, with sound, now play in chats, posts and calls. They are still experimental.`、`v0.4.0 · Patreon`、`WHEN ON THE PHONE/ON THE RIG` 等持久节点。
- 截图/日志：`r179-godot-textmap-pages\appdata\...\gtbox_labels_watch.log`、`pages-menu.png`。

### 1.2 扩展映射与自动点击
- 新建 `r179-godot-textmap-pages\goingflat-zh-pages.json`（25条，覆盖三页）。
- 命令（Debug CLI，隔离 env）：`gtbox-cli.exe godotscript --game "<GoingFlat>" --launch --no-overlay --text-map goingflat-zh-pages.json`
- 由 Python 枚举窗口 → 截图 OCR → **按 OCR 框中心自动点击**：年龄门点 `是的`（rel 282,849）→ CONTENT NOTE 点 `我明白了`（rel 280,932）。
- 隔离日志 `pages-appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...> / font built fallbacks=2 / text_map_replaced=5 / text_map_replaced=4 / text_map_replaced=8 / text_map_replaced=7`
  → 多次换页后持续扫描并替换新出现 Label；无脚本错误/无崩溃。

### 1.3 三页 OCR（`--no-overlay`，看到的是游戏内 Label 实渲染）
- 年龄门（`p1-age.png`）：
  `Going Flat / 01:04 / 开始之前 / 你已满18岁了吗？ / Going Flat 含成人内容，请确认。 / 是的，我已满 18岁`
- CONTENT NOTE（`p2-content.png`）：
  `Going Flat / 01:04 / 内容提示 / 成人主题 / 本故事含不忠、性内容与强烈语言。所有角色均为 / 成年人，内容纯属虚构。 / 我明白了`
- 主菜单（`p3-menu.png`）：
  `Going Flat / 01:04 / 手机故事 / GOING / 实验功能 / 本次更新 / 带声音的短动画现在会在聊天、帖子和通话中播放 / ，仍属实验功能。 / 动态片段 / 片段声音 / 100% / 可随时在设置中更改。 / 继续 / 桌面模式 / 退出 / Support on Patreon / v0.4.0 ·Patreon`
  （部分菜单项如 New game/Saves/Settings/Language 可能位于滚动区/OCR未逐个识别；日志显示多批替换持续发生）
- 中文字体由 SystemFont（微软雅黑）+ 系统 Segoe UI Emoji/SimSun-ExtB fallback 渲染；未改 PCK/EXE/override.cfg；点击按钮替换文本后仍可正常命中（说明 Label 替换未破坏父控件点击）。

## 2. Godot 4.6.3（温柔妹妹）`--script` 不生效（r180）
- 样本：`E:\Other\Game\F95Zon\GoDot\[RPG.官中] 温柔妹妹的调教拍摄记录\優しい妹の調教撮影記録.exe`（403,324,464B；PCK v3/Godot 4.6.3；已有 `.zh-CN.gtbproj`/APK/修复说明/save 目录）。
- H1.88.15 `godotscript --check`：`Godot 版本：4.6.3`；`--version` 输出 `4.6.3.stable.official.7d41c59c4`；`--help` 标明 `release export template`，Run options 中**没有 `--script` 条目**（仅 --headless 描述提到 with --script）。
- 产品 `--launch --overlay-text "GTBox 4.6.3测试：..."`（PowerShell 直跑，隔离 APPDATA/LOCALAPPDATA/data2）：CLI exit 0（0.5s）打印启动成功 PID=32308；窗口 1286x749 标题 `温柔妹妹的调教拍摄记录`；截图 OCR：`温柔妹妹的调教拍摄记录 / V1.0.6 / Ci-en / 温柔妹妹的 / 调教拍摄记录 / 剧情模式 / 读取存档`——**看不到 GTBox 覆盖层**；隔离 APPDATA 无 `gtbox_runtime.log`；游戏自身 `godot.log` 为 Godot 4.6.3；游戏目录/存档 before/after 完全一致（`dir_changed False`）。
- 最小脚本对照（`r180-godot-463\min_probe.gd`，`extends SceneTree`，`_initialize` 写 `user://gtbox_463_probe.log`）：直接 `exe --script <abs/正斜杠路径>` 启动并捕获 stdout/stderr → 游戏正常运行（poll None），stderr 仅游戏自身 UID 警告、无 GDScript 解析错误；**隔离 APPDATA 无 `gtbox_463_probe.log`**。
- 结论：**Godot 4.6.3 该 release export template 忽略 `--script`**（不是脚本语法/路径问题；换正斜杠/最小脚本结果相同）；原游戏正常启动但脚本/覆盖层不注入。`--main-pack`/其它注入路径未在本轮探索；4.6.3 当前不支持 `godotscript`。
- 说明：首次用 Python `subprocess.run(capture_output)` 启动温柔妹妹时 20s 超时并留下半初始化进程（1线程/2MB/CPU0、无窗口），按 PID 清理后 PowerShell 直跑 0.5s 返回并正常启动；疑似 403MB 冷启动映射慢，不据此宣称产品阻塞（GoingFlat 多次 capture 均正常）。

## 3. 产品修复（1.88.16）
- `GodotScriptBridge.IsSupportedVersion(major,minor)`：仅 `major==4 && minor==4` 返回 true（已实测 4.4.1）；`ShouldRefuseVersion(major,minor,force)`：非 4.4.x 且未 `--force` 时拒绝。
- `GodotScriptCommand`：
  - `--check` 不再谎称 4.6.3 支持：输出 `支持状态：已实测支持（4.4.1）` 或 `未支持/未验证（4.6.3 release 模板实测忽略 --script，脚本不会执行）`；`--check` 单独仍返回 0 供查看。
  - `--generate`/`--launch` 在 4.6.3/Godot3/未知版本默认 exit 1，并提示“仅 Godot 4.4.x 实测通过；4.6.3 release 模板实测忽略 --script，默认拒绝，确需尝试可加 --force”。`--force` 才生成/启动并打印警告。
  - 用法补充：仅默认支持已实测 Godot 4.4.x；4.6.3 实测忽略 --script；不修改 PCK/EXE、不写游戏目录。
- `SelfTest.GodotScriptBridge.cs` 新增版本门断言（4.4允许、4.6拒绝、force覆盖、3.5/未知拒绝）→ Debug selftest **1714/1714 PASS**（日志 `r180-godot-463\selftest-debug\logs\selftest-20261228-011800.log`）。
- Debug CLI 验证：4.6.3 `--check` 输出未支持/exit0；4.6.3 `--generate` exit1 提示；GoingFlat `--check` 输出已实测支持（4.4.1）。H 门禁/安装见 release notes 补记。

## 4. 边界
- 多页面替换仍仅精确匹配可见 Label/Button 等 text；不处理 RichTextLabel、自绘/位图字、i18n 资源、TextEdit/LineEdit；未做自动翻译、布局缩字号/换行/裁切检测；OCR 对主菜单部分小字/滚动区未全识别（日志确认多批替换）。
- `godotscript` 目前只在 Godot 4.4.1（GoingFlat）验证成功；Godot 4.6.3 实测 `--script` 不生效；其它 4.x 版本未测；`--force` 仅尝试不保证生效。4.6.3 的 Godot 注入需另找机制（PCK/override/原生桥等）。
- 温柔妹妹仅启动主画面、未点击/未进入剧情；存档/目录未变；未复制整游戏到 audit；APPDATA 全部隔离并保留在 audit 供检查。
- 未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
