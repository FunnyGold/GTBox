# Godot A2 环境复测 + 明文 GDScript `--script` 运行 + NotoSansSC/fallback 中文字形真机实验（2026-12-27，Round175）

- 起点 H1.88.12/7f5dc6af（本轮只做审计实验与文档，不改产品代码；未 push/Release/签名；未测魔女；未改真实 H/APPDATA/游戏 EXE/存档；未新增游戏副本）。
- 对象：GoingFlat.exe（Godot 4.4.1.stable.official.49a5bc7b6，内嵌主 PCK 11663 条）+ 审计副本 `a2b/a2c/a2d/a2e/a3.pck`（由审计 helper 以原 `gtbox_overlay.pck` 584,895,520B 为基础构建，均在 audit `r175-godot-a2b`，未写游戏原件）。
- 每次临时在原件目录放 `override.cfg` 后都在 finally 删除；目录 before/after 均 6 项（licenses/CHANGELOG.md/GoingFlat.exe/gtbox_overlay.pck/README.txt/SAVES.txt），结束时 override.cfg 不存在、无 GTBox/GoingFlat 残留进程；APPDATA/LOCALAPPDATA 隔离到 r173/r174/r175 audit 子目录。

## 1. 更正此前“GoingFlat --main-pack 无可见窗口”的观察
- 本轮以 13–14 秒等待并枚举目标 PID 的可见窗口，三种启动均得到 563x1011、标题 `Going Flat` 的窗口：
  - 直接 `GoingFlat.exe`（无 override）：窗口正常；stdout `Godot Engine v4.4.1...`/OpenGL 3.3.0 NVIDIA P4；stderr 空。
  - `--main-pack` 绝对路径原 `gtbox_overlay.pck`：窗口正常。
  - `--main-pack` 绝对路径旧 `r144-godot-font-a2\a2-test.pck`：窗口正常。
- 因此 round168/146/147 的“无可见窗口”不能当作稳定/必然现象（可能当时等待/枚举/时机造成）；A2 实验环境本身可出窗口。窗口出现不等于 autoload 成功，仍需探针日志验证。

## 2. 外部 override.cfg 在 --main-pack 模式下的行为（r174）
- 原 `gtbox_overlay.pck`（包内无 override.cfg）+ 外部 override.cfg `[gui]\ntheme/custom_font="res://fonts/ThisFontDoesNotExist/None.ttf"` + `--main-pack` → stderr 明确：
  - `ERROR: No loader found for resource: res://fonts/ThisFontDoesNotExist/None.ttf`
  - `ERROR: Error loading custom project font ... initialize_theme (scene/theme/theme_db.cpp:82)`
  → 外部 override.cfg 在 --main-pack 模式被 Godot 读取并生效。
- 旧 `a2-test.pck`（**包内含** override.cfg `[autoload] GTBoxFont="*res://gtbox_font.gd"`）+ 外部 override.cfg 指向坏字体 → stderr 为空、无 ThemeDB 错误；外部 `[autoload]` 也不产生探针日志。说明包内 override.cfg 优先/遮蔽了 exe 旁外部 override.cfg；具体阴影实现未深挖，但旧 a2-test 不适合与外部 override 组合使用。

## 3. 外部 override.cfg 的 [autoload] 未能注入明文 GDScript（r175）
- 为排除包内 override 干扰，审计 helper 从原 `gtbox_overlay.pck` 构建：
  - `a2b.pck` 584,896,976B：11664 条，新增 `gtbox_font.gd`，**不含 override.cfg**（helper 日志 `removed_override=0 has_override=False has_gd=True`）。
  - 初次脚本由 PowerShell 写入带 UTF-8 BOM；随后 Python 去 BOM，并用 `pck --replace gtbox_font.gd` 生成 `a2c.pck` 584,896,976B（回读校验通过）。脚本内容：`extends Node`，`_ready()` 写 `user://gtbox_a2b_probe.log`、创建 SystemFont、给 ThemeDB.fallback_font.fallbacks 追加并添加中文 Label。
- 外部 override.cfg `[autoload]\nGTBoxFont="*res://gtbox_font.gd"` + `--main-pack a2c.pck`：
  - 窗口 563x1011 正常出现；stdout 正常；stderr 空；隔离 APPDATA 搜索 `*probe*.log` = **0 个**（`gtbox_a2b_probe.log` 未生成）。
- 结论（有限、不夸大）：当前 GoingFlat 4.4.1 release 模板下，经外部 override.cfg `[autoload]` 指向 PCK 内明文 `.gd` 未观察到脚本执行；可能是 override.cfg 的 autoload 段在启动时序上未被采用或该形式仍需 `.gdc`/导入步骤。**A2 autoload 方案仍未验证成功，不产品化。**

## 4. 明文 GDScript 可由 --script 实际加载运行（r175）
- 为区分“release 模板不能加载明文 .gd”与“autoload 注入机制未生效”，写 `extends SceneTree` 的探针 `gtbox_font.gd`，用 `--script`：
  - `GoingFlat.exe --main-pack a2d.pck --script res://gtbox_font.gd`（以及绝对路径版本）均运行；
  - 隔离 APPDATA 生成 `gtbox_tree_probe.log`：`tree_initialize`、`load res://fonts/NotoSansSC/NotoSansSC.ttf => <FontFile#...>`、`load res://.godot/imported/NotoSansSC.ttf-347a...fontdata => <FontFile#...>`、`label added text_len=26 value=中文渲染测试：你好世界！生僻字𠮷𠀀𪚥 emoji 😀`；窗口 563x1011。
  - 截图 `tree-res.png`（556x999 客户区）：黄色文字像素 2,652，OCR 读到 `中文染测试：你好世界！生`（“渲”被OCR误识，右侧因窗口宽度截断）。
- 说明：`--script` 绕过了游戏主场景（替代 MainLoop），**不是游戏内注入**，只证明 release 模板可加载明文 GDScript 并用 FontFile 实际渲染中文；A2 仍需解决 autoload/主场景注入路径。

## 5. 字覆盖与视觉 fallback 对照（r175）
### 覆盖探针（NotoSansSC / NotoColorEmoji / Barlow，均 `allow_system_fallback=false`）
- NotoSansSC（GoingFlat 内置 `res://fonts/NotoSansSC/NotoSansSC.ttf`）：
  - `U+6E32(渲):true`、`U+9F98(龘):true`、`U+9750(靐):true`、`U+9F49(齉):true`、`U+7229(爩):true`
  - `U+20BB7(𠮷):false`、`U+20000(𠀀):false`、`U+2A6A5(𪚥):false`、`U+1F600(😀):false`、`U+1F3AE(🎮):false`、`U+2714(✔):false`
  - → **GoingFlat 自带 NotoSansSC 不含 ExtB 与 emoji/符号**；常用与部分复杂字可显示。
- NotoColorEmoji（`.godot/imported/NotoColorEmoji.ttf-93aa...fontdata`）：`😀/🎮/✔ = true`，其余中文/ExtB/Latin 探针 false。
- BarlowCondensed-Bold（`.godot/imported/BarlowCondensed-Bold.ttf-ec3d...fontdata`）：探针字符全部 false（负向）。
- 系统 `C:/Windows/Fonts/simsunb.ttf` 由 `FontFile.load_dynamic_font` 加载：`extb_load_err=0`，`U+20BB7/U+20000/U+2A6A5` 均 true（运行时使用，不进 repo/包）。

### 截图/OCR（`tree2.png` 为单独字体对照；`tree3.png` 为 fallback 对照）
- `tree2.png`（NotoSansSC 单独显示，system fallback 关闭）：
  - 第一行常用：OCR `第一行常用：中文染测试你好世界`（真字形，宽 27–509，未截断）。
  - 第二行生僻：`第二行生僻：医团团l鑫燃`（`𠮷𠀀𪚥` 因缺字显示为方框/占位形状，OCR 误读为“医团团l”；`龘靐齉爩` 部分可识别）；该行右边缘有 38 亮像素被窗口截断。
  - 第三行 Emoji：OCR `第三行Emoji：圜符号：圖★`（😀🎮 等缺字，显示占位/方框）。
- `tree3.png`（4 行，窗口 556x999 客户区）：
  - 第1行“单独NotoSansSC：中文渲染 𠮷𠀀𪚥 😀”：OCR `单独NotoSansSC：中文渣染匾`（ExtB/emoji 显示方框）；黄带 bright 4093，x29–547。
  - 第2行“组合fallback：中文 𠮷𠀀𪚥 龘 😀”（NotoSansSC 副本的 `fallbacks=[NotoColorEmoji, SimSun-ExtB]`）：OCR `组合fallback：中文吉@　`——**“吉”为 𠮷 的真实字形近似，不再是方框**；青带 bright 2379。
  - 第3行“组合2：emoji😀🎮✔ 符号★”：OCR `组合2：emoji@AV 符号★`；彩色饱和像素 **1437**，`★` 真实显示。
  - 第4行“负向Barlow：中文渲染𠮷😀”：OCR 仅 `Barlow`，中文/生僻/emoji 不能显示；红带 bright 7284（占位框等）。
  - 日志：`extb_load_err=0 extb_has_20BB7=true extb_has_20000=true extb_has_2A6A5=true`、`cjk2_fallbacks=2 extb=true emoji=true`。
- 图像证据：`r175-godot-a2b/tree2.png`、`tree3.png`、`t3_band0..3.png`（2x放大）、对应 `*.ocr.json`；OCR/像素分析脚本输出见本记录上方结论。

## 6. 结论与边界
- **A2 autoload 仍未成功**：外部 override.cfg `[authload]`→plain `.gd` 未产生探针日志；不能产品化。`--main-pack` 能出窗口与外部 `[gui]` override 生效，不能再以“无窗口”作为失败理由。
- **A1 仍只验证到资源加载机制**：GoingFlat 原版界面为纯英文，无中文缺字对照；A1 单字体为 `theme/custom_font` 单资源，无法自动覆盖 ExtB/emoji/符号。
- **Godot 运行时字体 fallback 可行性已实证**：NotoSansSC 缺 ExtB/emoji；显式 `Font.fallbacks=[NotoColorEmoji, SimSun-ExtB]` 能在 Godot 4.4.1 中把 ExtB（OCR 读“吉”）、emoji（彩色像素1437）、✔、★ 补齐；负向 Barlow 缺失。
- 产品后续 G7 Godot 方向：需要让游戏主题/控件真正用上带 fallback 链的字体资源（native/GDExtension、编译 `.gdc`/主场景注入、或替换 PCK 内主题字体资源），不能只靠 A1 单 `custom_font`；且 ExtB 需运行时加载系统 SimSun-ExtB（不打包）或改为可再分发 OFL 扩展字体（需确认覆盖与许可）。
- 本轮未改产品（H 仍 1.88.12/7f5dc6af，H1709/Debug1710 沿用）；未 push/Release/签名。
