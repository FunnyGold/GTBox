# Godot 4 外部 `--script` 启动桥：autoload 正常 + 主场景手动加载 + 中文 fallback 覆盖层（2026-12-28，Round177）

- 起点 H1.88.13/81eb7591；本轮产品推进到 **1.88.14**（本地，未 push/Release/签名）。未测魔女；未改 GoingFlat EXE/PCK/存档/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/data 均隔离 audit `r177-godot-script-inject`；无新游戏副本；临时进程均按 PID 结束（final 无残留）。
- 对象：GoingFlat.exe（Godot 4.4.1.stable.official.49a5bc7b6；主场景设置 `res://ui_alt/main.tscn`）。全部在 audit 外部 `.gd` 探针 + 产品生成的脚本上进行，游戏目录未写入任何文件。

## 1. 关键发现：外部 `--script` 直接启动时 autoload 正常，但主场景不自动加载
- Round175 已证明 `--script <绝对路径.gd>` 可运行明文 SceneTree GDScript；本轮用 `GoingFlat.exe --script <audit>\gtbox_inject_probe.gd`（不带 `--main-pack`，使用内嵌 PCK）：
  - 隔离 APPDATA 生成 `gtbox_script_inject.log`：`initialize`、`overlay_added cjk=true emoji=true extb_err=0`；
  - 第60帧记录 `root_children=["Loc:Node", "Game:Node", "Save:Node", "Assets:Node", "Story:Node", "@CanvasLayer@4:CanvasLayer"]` → **游戏 autoload 全部已加载**；
  - `current_scene=<Object#null>`，`main_scene_setting=res://ui_alt/main.tscn` → 主场景未自动实例化。
- 在 `_process` 第2帧调用 `change_scene_to_file(main_scene)` 后：
  - 日志 `change_scene_to_file res://ui_alt/main.tscn => 0`、`frames=90 current_scene=AltMain:<Control#...>`；
  - 窗口 563x1011；截图/OCR 同时出现游戏年龄门 `Going Flat / BEFORE WE START / Are you i8 or older? / ... / Yes,I'm18orolder / No` 与覆盖层标签 `GTBox注入测试：中文吉己`；顶部黄色像素 913。
- 说明：**无需修改 PCK/EXE，外部 GDScript 脚本即可在游戏 autoload 运行环境中加载原主场景并叠加 CanvasLayer**；这是 Godot 4 运行时桥（A2 替代路线）的真机实证，但它是启动参数级脚本桥，不是内存注入/热挂。

## 2. 字体 fallback 真机对照（系统字体 vs 游戏内置字体）
- 探针2用游戏 PCK 自带 NotoSansSC + NotoColorEmoji + 系统 SimSun-ExtB（`Font.fallbacks=[NotoColorEmoji, SimSun-ExtB]`）→ OCR 同屏（见上）。 
- 探针3只用系统字体：`SystemFont.font_names=["Microsoft YaHei","SimHei","Noto Sans CJK SC","Source Han Sans CN"]`（`allow_system_fallback=false`）+ `seguiemj.ttf`+`simsunb.ttf` 作为 fallbacks：
  - 日志 `overlay_added system=MSYaHei emoji_err=0 extb_err=0 fallbacks=2`；
  - OCR：`Going Flat / 系统字体测试：口 / 中文吉己 / BEFORE WESTART / Are you i8 or older? / Going Flatisan adult storywith explicit / content. / Yes,I'm18orolder / No`；
  - 顶部黄色像素 2031、顶部饱和彩色像素 3797 → 常用中文、ExtB 近似“吉”、emoji 彩色均实际绘制。
- 结论：系统字体组合可独立于游戏内置字体在覆盖层渲染；ExtB/emoji 由显式 fallbacks 补齐（与 Round175 一致）。

## 3. 产品改动（1.88.14）
- 新增 `src/GTBox.Core/Engines/GodotScriptBridge.cs`：
  - `ScriptPath(game)`：`<GTBox data>\godot-script\<游戏ID>\gtbox_boot.gd`（不写游戏目录）。
  - `BuildBootScript(overlayText, overlay, mainSceneOverride)`：生成 Godot 4 SceneTree 脚本；
    - `_initialize` 打开 `user://gtbox_runtime.log`；`_add_overlay` 建 `CanvasLayer(layer=200)` + 深色条 + Label（默认文本 `GTBox运行中：中文𠮷𠀀𪚥😀🎮✔★`，可 `--overlay-text` / `--no-overlay`）；
    - 字体：`SystemFont`（Microsoft YaHei/SimHei/Noto Sans CJK SC/Source Han Sans CN）fallbacks = 系统 `seguiemj.ttf` + `simsunb.ttf`（`FontFile.load_dynamic_font`，失败则跳过）；均 `allow_system_fallback=false`；
    - `_process` 第 2 帧用 `change_scene_to_file` 加载 `--main-scene` 或 `ProjectSettings.get_setting("application/run/main_scene")`；第 90 帧记录 `current_scene`；
    - `--force` 仅覆盖版本拒绝；脚本对文本做 GDScript 字符串转义。
  - `Generate`：UTF-8 无 BOM 写脚本；`Launch`：**CreateProcessW**(`bInheritHandles=false`, `CREATE_NEW_PROCESS_GROUP`，参数 `--script "<脚本绝对路径>"`，工作目录=游戏根，继承环境，关闭进程/线程句柄)；返回 PID。
- 新增 `src/GTBox.Core/CommandLine/GodotScriptCommand.cs` 与 `Cli.cs` 分发/帮助项：
  `godotscript --game <dir|exe> [--check] [--generate] [--launch] [--overlay-text <文本>] [--no-overlay] [--main-scene <res://...>] [--force]`。
  - 通过 `EngineDetector` 只接受 Godot；读内嵌/同级 PCK 头检测 Godot 版本：仅 Godot 4 默认允许（实测 4.4.1），Godot 3/未知拒绝（`--force` 才尝试）。
  - `--check` 打印版本/脚本路径/启动与运行时说明；`--generate` 只生成；`--launch` 生成并启动。
- 新增 `SelfTest.GodotScriptBridge.cs`（+1 断言）：验证脚本生成（字符串转义、主场景覆盖、SystemFont/系统字体路径、fallback 赋值、`change_scene_to_file`、overlay 开关）及 `LaunchArguments` 参数。Debug selftest **1712/1712 PASS**（日志 `r177-godot-script-inject\selftest-debug2\logs\selftest-20261228-002436.log`）。

## 4. 调试中遇到并修复的真实问题
- 第一次 `godotscript --launch` 用 `Process.Start(UseShellExecute=false)`：Godot 继承了 CLI 的 stdout 管道，Python `subprocess.run(capture_output=True)` 等 EOF 被卡住（CLI 已退出但子进程持写端）；`UseShellExecute=true` 又因 exe 带 Mark-of-the-Web 弹出 Windows“打开文件-安全警告”，不可接受。
- 最终用 `CreateProcessW(..., bInheritHandles=false, CREATE_NEW_PROCESS_GROUP, ...)` 启动：CLI **0.3s 返回**，stdout 正常结束，游戏独立运行；没有再弹安全警告。

## 5. 产品端到端验证（Debug CLI）
- 命令（APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 全隔离 `r177...\product-*`）：
  `gtbox-cli.exe godotscript --game "E:\Other\Game\F95Zon\完结\Going Flat" --launch`
- 结果：exit 0（0.3s）；stdout 打印生成脚本路径 + `已用外部 --script 启动... PID=10248`；生成 `gtbox_boot.gd` 2464B。
- 12秒后窗口枚举：`(3082228, 678,23,1241,1034,'Going Flat','Engine')`，截图 `r177-godot-script-inject\product-launch.png`（563x1011）；OCR 8 行：
  `Going Flat / GTBox运行中：中文吉 / BEFOREWESTART / Are you i8 or older? / Going Flatisan adult storywith explicit / content. / Yes,I'm18orolder / No`；顶部彩色饱和像素 3401（emoji）。
- 隔离 `product-appdata6\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / font built fallbacks=2 / overlay_added text_len=18 / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...>`。
- 原始游戏目录 before/after 6 项一致（licenses/CHANGELOG.md/GoingFlat.exe/gtbox_overlay.pck/README/SAVES.txt），无 override.cfg；无 GoingFlat/gtbox-cli 残留。

## 6. 边界与下一步
- 目前仅验证 GoingFlat（Godot 4.4.1，内嵌 PCK，main_scene 设置为 `res://ui_alt/main.tscn`）；其它 Godot 4 版本（如 4.6.3 温柔妹妹）/外部 PCK/加密 PCK/主场景空或动态设置未测；`--force` 对未知版本只是尝试。
- 这是**启动参数级外部脚本桥**（`exe --script`），不是内存注入/热挂；修改游戏启动参数、使用 Godot 命令行接口，单机离线使用；不改写 PCK/EXE/存档。需要游戏允许附加启动参数（暂未做参数冲突/启动器集成）。
- 当前脚本只做：日志、加载主场景、叠加诊断标签（中文/ExtB/emoji fallback 验证）；尚未实现逐游戏文本替换、主题字体批量覆盖、作弊 F8/CommandBridge、翻译文本注入。它是后续 G2.3/G3.5/G7 运行时桥的底座。
- 系统字体路径/名称依赖 Windows（微软雅黑、Segoe UI Emoji、SimSun-ExtB）；字体可再分发/许可需后续确认（当前只运行时加载，不打包）。
- 未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
