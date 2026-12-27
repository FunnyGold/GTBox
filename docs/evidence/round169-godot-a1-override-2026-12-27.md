# Godot A1外部override.cfg真机机制验证：ThemeDB读取并加载GoingFlat内NotoSansSC（2026-12-27，Round169）

- 起点H1.88.11/3a05ad01（仅验证，不改产品；H仍1.88.11）；未push/Release/签名；未测魔女；未改真实H/APPDATA；原GoingFlat仅临时外部override.cfg，测后删除、目录6项恢复。
- 发现/前置：round168发现GoingFlat普通直接启动（不带--main-pack）实际有可见窗口563x1011标题`Going Flat`；带着原/测试`gtbox_overlay.pck`反而无可见窗口（该旧overlay路径的问题，未继续）。
- 基线：APPDATA/LOCALAPPDATA隔离audit`r168-godot-a1`，启动`GoingFlat.exe`（原件无修改）→可见窗口(682,29,1245,1040)；截图`a1-window-shown.png`、OCR`a1-window-shown.ocr.json`：`Going Flat / 22:34 / BEFOREWESTART / Are you i8 or older? / Going Flatisan adult storywith explicit / content. / Yes,I'm18orolder / No`（英文年龄门；未进入游戏）。
- 有效override：临时在原件目录写`override.cfg`：`[gui]\ntheme/custom_font="res://fonts/NotoSansSC/NotoSansSC.ttf"\n`（该路径/资源由round166 `pck --filter`证实存在）；隔离APPDATA启动PID36788→可见窗口同563x1011；截图`a1-override.png`、OCR`a1-override.ocr.json`同样8行英文年龄门；stderr复查无错误（PID35284重跑，stdout Godot4.4.1/OpenGL3.3.0，stderr空）。→**外部override.cfg被Godot4.4.1读取，ThemeDB成功加载`res://fonts/NotoSansSC/NotoSansSC.ttf`（或remap到内置.fontdata），无资源加载错误**。
- 负向对照：临时override指向`res://fonts/ThisFontDoesNotExist/None.ttf`启动→stderr明确`ERROR: No loader found for resource: ... (expected type: )`、`ERROR: Error loading custom project font 'res://fonts/ThisFontDoesNotExist/None.ttf' at: initialize_theme (scene/theme/theme_db.cpp:82)`；证明报错确由覆盖字体加载路径产生，不能把“无错误”当默认。
- 像素/OCR说明：基线vs有效override截图同尺寸563x1011，OCR文字完全相同（年龄门为英文；NotoSansSC同样含Latin），像素差6152（mean0.613）可能包含游戏背景动画/时间数字(22:34→22:35)/抗锯齿或字体变化，**不能单凭像素差断言字体已替换/中文已修复**；未在可见中文场景验证A1的缺字恢复。A1适用仅无任何可用自定义字体的默认控件；游戏显式Theme/控件字体不会自动修（需要A2/GDExtension/native字体hook）。
- 清理：每次测试结束删除临时`override.cfg`并打印before/after均为6项（licenses/CHANGELOG/GoingFlat.exe/gtbox_overlay.pck/README/SAVES）；无GoingFlat残留；未改EXE/PCK/存档；`appdata/appdata2/appdata3`均在audit隔离。
- 结论：**A1第一步（外部override.cfg + `[gui] theme/custom_font` + GoingFlat内置NotoSansSC资源）在Godot4.4.1真机机制验证成功（资源被ThemeDB加载/负向可报错）；中文缺字显示效果仍未验证**。下一步：让GoingFlat显示中文（可用文本overlay/翻译或测试场景，而不是失败的原overlay）后对照A1；或最小Godot项目；产品/TMP/Ren'Py不受影响；未push。


## 追加（2026-12-27 22:46，Round171）：GoingFlat基线进入主菜单，界面英文无中文对照文本
- 普通启动原GoingFlat（隔离APPDATA=r168-godot-a1\appdata4，无override.cfg）后按截图OCR框点击 Yes,I'm18orolder→CONTENT NOTE页点击I understand→进入主菜单；OCR 18行：`Going Flat / A PHONE STORY / GOING / Experimental / Shortanimated clips,with sound,now playin / chats,posts and calls... / Animatedclips / Clip sound / 100% / Youcanchangebothanytimein Settings. / Continue / Deskmode / Quit / SupportonPatreon / vO.4.0 ·Patreon`。
- 结论：GoingFlat**中文版? 否：原版英语界面**；主菜单没有中文文本，无法在本游戏原始画面中对照“缺字→NotoSansSC修复”的显示效果；A1机制仍以round169的正向无错误/负向资源不存在报错的ThemeDB证据为准，不能说A1已修复GoingFlat中文（本游戏没有可供测试的中文字段；需文本overlay/中文项目后复验）。
- 清理：每次启动结束按精确PID结束，无GoingFlat残留；APPDATA隔离；未改原件/override.cfg不存在；audit截图`r168-godot-a1\a1-after-yes.png`(CONTENT NOTE)、`a1-after-contentnote.png`(English主菜单)及OCR JSON；产品未改（H1.88.11+3a05ad01）；未push。
