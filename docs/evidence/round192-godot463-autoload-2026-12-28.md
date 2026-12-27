# Godot 4.6.3 替代注入：外部 override.cfg [autoload] 绝对路径脚本 —— 产品化与全功能真机验证（2026-12-28，Round192–195）

- 起点 H1.88.25/d32513e0；本轮产品推进到 **1.88.26**（本地构建；随后本地 commit；按用户 05:11 指令先推送过一次 GitHub `45d74f8f`，本次及之后新提交是否推送需用户再次明确授权）。
- 未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离开 audit `r191..r195`；按 PID 结束无残留；所有临时 override.cfg 均删除（Python finally/产品 CLI finally 双重保障）；温柔妹妹目录/存档测试后未见新增文件（仅原有 save/gtbproj/apk/修复说明/exe）。

## 1. 背景：4.6.3 忽略 --script
- Round179 实测 4.6.3 release 模板忽略 `--script`（最小 SceneTree 脚本也不执行；`--help` Run options 无 `--script` 条目）。因此需要替代注入机制。

## 2. 机制探索（r191-godot463-override）
- **(a) 外部 override.cfg [application] run/main_scene**：
  - 写 `override.cfg`：`[application]\nrun/main_scene="user://gtbox_main.tscn"`，user:// 下放置 tscn+gd。
  - 结果：游戏启动即报错退出：
    `ERROR: Cannot open file 'res://user:/gtbox_main.tscn'.` / `Failed loading scene: res://user:/gtbox_main.tscn.`
  - 说明 **4.6.3 确实读取外部 override.cfg 的 [application] 段**，但 main_scene 被按 res:// 路径归一化，不能直接指向 user://（也未尝试改 PCK）。
- **(b) 外部 override.cfg [autoload] 指向 `user://` 脚本**：
  - `override.cfg`：`[autoload]\nGTBoxBoot="*user://gtbox_boot.gd"`；脚本 `extends Node`，`_ready()` 写 `user://gtbox_autoload_probe.log` 并添加 CanvasLayer(250)+Label。
  - 结果：游戏窗口 1286x749 正常出现；隔离 APPDATA 生成 `gtbox_autoload_probe.log` = `autoload_ready`；截图 OCR：
    `温柔妹妹的调教拍摄记录 / V1.0.6 / GTBOX_AUTOLOAD_OK中文 / 温柔妹妹的 / 调教拍摄记录 / 剧情模式 / 读取存档`
    → **autoload 注入成功**。
- **(c) 外部 override.cfg [autoload] 指向绝对路径脚本**：
  - `override.cfg`：`[autoload]\nGTBoxBoot="*H:/File/.../abs_boot.gd"`（绝对路径、正斜杠）。
  - 结果：同样成功；日志 `autoload_ready`；OCR：`GTBOX_ABS_OK中文吉巴` + 标题画面；→ **无需知道/写入 user:// 目录，脚本可放 GTBox 数据目录**。
- 机制结论：Godot 4.6.3 支持外部 override.cfg `[autoload]` 指向绝对路径的 Node 脚本；游戏主场景/游戏自身 autoload 照常运行；脚本 `_ready` 在原游戏启动流程早期执行。这是与 4.4.x `--script` 不同但等价的运行时桥入口。

## 3. 产品改动（1.88.26）
- 版本/模式：
  - `IsScriptSupported(4,4)=true`（4.4.x → `--script`）；`IsAutoloadSupported(4,6)=true`（4.6.x → override autoload）；`IsSupportedVersion` 为并集；`GetLaunchMode` 返回 `script`/`autoload`/null；未知/4.5/3.x 默认拒绝，`--force` 仅按 `script` 尝试。
  - `--check` 显示对应支持状态/启动方式（4.4.x/4.6.x/未支持）与运行时差异。
- `BuildBootScript/Generate` 新增 `autoloadMode`、`markerPath`：
  - 新常量 `BOOT_MARKER_PATH`；脚本 `_initialize/_ready` 中在日志后写 marker 文件（`booted`）。
  - `ToAutoloadScript` 把 SceneTree 模板转换为 Node 版：`extends Node`；新增 `var _root: Window`、`var current_scene: Node = null`；`_initialize`→`_ready`（先 `_root = get_tree().root`）；`root.*`→`_root.*`；移除 `change_scene_to_file` 主场景加载块（游戏自行加载），改为每帧 `current_scene = get_tree().current_scene`；去掉 `_process` 的 `return false`；`scene` 求值目标由 `self` 改为 `get_tree()`（保持 4.4 表达式习惯如 `root.get_child_count()` 可用）；其余 overlay/text-map/dump/eval/cheat-panel/rules/hotkeys 逻辑原样复用。
  - 4.4 模式 marker 为空不写；仍用 `--script`。
- `LaunchAutoload`（4.6.x）：
  - 拒绝覆盖已存在的游戏目录 `override.cfg`（提示先备份/移除）。
  - 临时写 `override.cfg`：`[autoload]\nGTBoxBoot="*<脚本绝对路径>"`；`CreateProcessW` 正常启动 exe（无参数、bInheritHandles=false）；等待脚本 marker（最多60秒或进程退出）；**marker 出现后（或超时/失败）在 finally 中删除 override.cfg**；返回 PID 与是否成功 marker；失败/超时如实提示。
  - CLI 输出生成脚本路径、4.6.x override 内容说明、启动 PID、marker/override 清理结果；`--main-scene` 在 autoload 模式忽略并提示。
- 层显示修复：
  - 4.6.3 游戏根有 CanvasLayer：`DialogManager(200)`、`TooltipManager(210)`、`FadeTransition(1000)`，Title 场景 `Title_Button(1)`；产品原 overlay layer=200 且在 autoload `_ready` 立即 `root.add_child`，被游戏层/顺序压住（日志 overlay_added 但截图像素无标签）。
  - 修复：overlay 层 200→250；overlay 与 cheat panel 均改为 `root.add_child.call_deferred(...)`（探针用 deferred+layer250 可见，验证有效）；4.6.3 产品 overlay OCR 可见。
- `SelfTest.GodotScriptBridge.cs`：版本门断言更新（4.4→script、4.6→autoload、4.5/3.5/未知拒绝、GetLaunchMode 断言）；新增 autoload 脚本转换断言（extends Node/_root/current_scene/_ready/marker/无 change_scene/无 return false/scene→get_tree）。Debug selftest **1724/1724 PASS**（日志 `r192-godot463-autoload-product\selftest-debug\logs\selftest-20261228-053919.log`）。

## 4. 真机 E2E（Debug CLI，隔离环境）
### 4.1 产品 autoload 启动（r192）
- 命令：`godotscript --game "<温柔妹妹>" --launch --overlay-text "GTBox 4.6.3：中文𠮷𠀀𪚥😀🎮✔★"`
- CLI exit0（约7.6s，等 marker 后返回）；PID=30204；`override_exists_after_cli=False`、`override_final=False`；窗口 1286x749。
- 日志 `gtbox_runtime.log`：`initialize / font built fallbacks=2 / overlay_added text_len=21 / frames=90 current_scene=Title:<Node2D#...>`。
- 截图 OCR：`温柔妹妹的调教拍摄记录 / GTBoX 4.6.3：中文吉 / 温柔妹妹的 / 调教拍摄记录 / 剧情模式 / 读取存档` → **overlay 与 4.6.3 标题画面同屏**。
- 生成脚本 `extends Node`（12677B）；marker `booted`；APPDATA 隔离；按 PID 清理无残留。

### 4.2 4.6.3 组合功能（r193）
- 命令：`godotscript --game "<温柔妹妹>" --launch --no-overlay --dump-labels labels.json --cheat-panel --cheat-rules rules-hotkey.json --eval-target engine --eval-gd "get('time_scale')"`
- CLI exit0；PID=8568；override_after_cli=False、final=False。
- F8 后 OCR：`GTBox 工具 (F8) / 时间速度×1 / 暂停游戏 / 三倍速 / 主场景类 / 结果：就绪`（与标题画面同屏）；F9 后 OCR `结果:<null>`。
- `labels.json`：5 条 `v1.0.0 / 剧情模式 / 自由模式 / 试玩版 / 读取存档`；**PANEL_LEAKS []**。
- 日志：`initialize / font built fallbacks=2 / cheat_panel_built speeds=5 buttons=2 rules=2 initial_scale=1.0 / labels_dumped=5 / eval_start target=engine code_len=17 / eval_result=1.0 / eval_execute_error= / eval_time_scale=1.0 / frames=90 current_scene=Title:<Node2D#...> / cheat_panel_visible=true / cheat_rule_hotkey=F9 label=三倍速 / cheat_rule_start label=三倍速 target=engine / cheat_rule_result=<null> / cheat_rule_error= / cheat_rule_time_scale=3.0`。

### 4.3 4.6.3 text-map（r194）
- 映射：`剧情模式→故事模式`、`读取存档→读取进度`、`自由模式→自由游玩`、`试玩版→体验版`；命令 `--launch --no-overlay --text-map map.json`。
- OCR：`温柔妹妹的调教拍摄记录 / V1.0.6 / Ci-en / 温柔妹妹的 / 调教拍摄记录 / 故事模式 / 读取进度`。
- 日志：`initialize / font built fallbacks=2 / text_map_replaced=4 / frames=90 current_scene=Title:<Node2D#...>`；override final False；无残留。

### 4.4 4.4.1 回归（r195）
- GoingFlat `--launch --overlay-text "GTBox回归：中文𠮷😀✔★"`：OCR `Going Flat / GTBox回归: / 中文吉( / BEFORE WE START / Are you 18 or older? / ...`；日志 `initialize / font built fallbacks=2 / overlay_added text_len=14 / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:`；无残留。→ layer 250 + deferred 改动未破坏 4.4.1。

## 5. 边界与风险
- 4.6.x 模式会**临时写游戏目录 override.cfg**（与 4.4.x 完全不写游戏目录不同）；若用户/游戏已有 override.cfg，产品拒绝覆盖；游戏运行期间 CLI 等 marker 后立即删除（通常启动数秒内）；若脚本加载失败/超时，产品在 60s 内删除并如实报告；若 CLI 被强杀在等待窗口内，finally 通常仍删（未做断电级保证）。
- 仅验证 Godot 4.6.3（温柔妹妹）；4.6.x 其它版本未测（按 4.6.x 接受）；4.4.x 仍 `--script`；4.5/其它默认拒绝；`--force` 仅按 `--script`，不保证。
- 4.6 模式主场景由游戏自身加载，`--main-scene` 被忽略；autoload 名称固定 `GTBoxBoot`，若游戏本身有同名 autoload 可能冲突；未处理游戏自身注入保护/反作弊（仅单机离线自有游戏）。
- 4.6.3 中 `frames=90` 时 current_scene 已更新；低帧率/切换场景瞬间 `current_scene` 可能短暂为空（每帧刷新）；未做特殊场景切换钩子。
- 其他所有边界（仅单机离线、Expression 无沙箱、仅白名单控件、不处理 RichTextLabel/自绘/布局/自动翻译、最多8条规则、F8保留、系统字体运行时加载不打包等）继续适用。
- 测试期间未改 PCK/EXE/存档/真实 H/APPDATA；未测魔女；未 push（本轮新提交未推送；此前 05:11 推送的 GitHub 为 45d74f8f）。
