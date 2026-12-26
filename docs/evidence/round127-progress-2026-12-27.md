# Round127 第一波进展（2026-12-27；用户已说“开始”）

## 1. 产品修复：CLI 独立命令看不到游戏根新 `.gtbproj` 工程（G2.1/G2.2 共同阻塞）
- 现象（暂停前 Unity 试点实测）：H1.87.88 CLI `extract` 把新工程写到游戏根 `*.gtbproj`；但 `xunity --check`/`xunity --export auto`/`renpyoverlay --check` 仍用 `ProjectStore.Load(gameId)` 而没先注册/绑定 ResolveActive 路由，于是显示“项目：还没提取/先跑extract”。
- 修复（5文件）：
  - `src/GTBox.Core/CommandLine/Cli.cs`：把 `Resolve` 的 Round106 路由提取为公共 `ProjectCliAccess.TryBindProject(GameEntry, targetLang)`：RegisterGame + SetActiveGame + ResolveActive(AutoUse/Remembered/External→SetActiveProjectPath；NeedsChoice/Corrupt→拒绝并打印；legacy→UnregisterGameRoot+警告)；`Resolve` 改用它。
  - `RenpyOverlayCommand.cs`、`XUnityCommand.cs`、`XunityServeCommand.cs`：构造 game 后先 `TryBindProject(game, --to?)`，再做 check/export/import/serve。
  - `src/GTBox.App/SelfTest.ProjectFiles.cs`：新增断言“CLI新gbproj路由：独立命令绑定后能从游戏根读回译文（不再误报还没提取）”。
- 验证：
  - `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug`：0 errors（33 warnings）。
  - Debug selftest：**1616/1616 PASS**（原1614+新增1条；Debug多出1条既有测试；H release门禁仍待新构建）。
  - 真实隔离副本 Bastion（已有`r127-unity\copies\bastion-run`，Unity/BepInEx/XUnity已装）：Debug CLI `xunity --check` 由“没提取”变为 **项目：0/226 条已译**；写入1条测试译文后 `xunity --export auto` **exit0，导出1条**到副本`BepInEx\Translation\zh\Text\GTBox.txt`。
  - Ren'Py隔离副本（BrokenSky audit copy）：`renpyoverlay --check` 读回 **项目：21841/21841 条已译**、覆盖层已安装。
- 边界：未改真实H数据/原游戏；测试用已有audit副本（用户新备份规则之前生成；没有新建备份到H/audit）。实际 Unity 菜单中文/Godot/MZ端到端仍待后续；`GodotOverlayCommand`/`InjectCommand`/`OverlayCommand`/`OcrCommand` 等仍待统一走 TryBindProject（下一轮）。

## 2. G2.2 MZ 原 exe → CDP 启动注入试点（证据 `tools/compat-other-games-r127`，报告 `g22-mz-cdp-pilot-2026-12-27.md`）
- Kingdom of Collars、Going To The Caves NTR 均为 NW.js 0.48.4 / Chromium85 / Node14；`Game.exe` 带 `--remote-debugging-port`（仅127.0.0.1）直接启动成功，CDP `/json/version` `/json/list` 成功，页面 target `chrome-extension://…/index.html`，`SceneManager/Graphics/nw/require/process` 可读。
- `Runtime.evaluate` 可写全局/DOM/`SceneManager._scene`；GTBox同款 `Page.addScriptToEvaluateOnNewDocument`+`Page.reload` 在新文档成功出现预加载 marker；截图绿/紫像素复核命中，注入前为0；测试后自有 Game 进程全部清理、两副本全量哈希 changed=0/missing=0。
- 边界：只验证原型JS可注入/preload有效；未实测GTBox真实RuntimeInjection翻译脚本/词典命中/MZ Canvas中文显示/真实端到端翻译。下一步：把 MZ CDP 注入做成产品模式（先原型小词典验证 Chromium85兼容RuntimeInjection/CSS/Canvas字体/翻译显示），旧NW处理见目标。
- 原件安全：本轮试点未对原件启动/写入；用户新规则已记录（后续可直接改原文件，确需备份仅游戏文件夹内）。

## 3. G7 字体基线
- 见 `docs/evidence/g7-font-baseline-2026-12-27.md` + `tools/compat-font-r127`：当前Ren'Py字体实际为运行时复制的Windows SimHei；BrokenSky覆盖层字符2970中缺失0（1空白）；通用测试串SimHei缺274/1347（生僻/emoji/半角假名/部分符号）；Noto Sans CJK/SourceHan覆盖更广但不含emoji/部分生僻；FontGroup只覆盖14样式且范围有限，未覆盖U+2000–206F/扩展B/emoji；需产品化字体fallback/缺字探针（尚未改产品）。

## 4. 暂停前/恢复后的代理产出
- 已落盘报告：`g22-mz-cdp-pilot-2026-12-27.md`；轻证据 `tools/compat-other-games-r127/`（约2.94MB）。
- `tools/compat-font-r127/`（探针+证据+README）；Unity/Bastion已有隔离副本与CLI日志在audit `r127-unity`；G1原生底座审计尚未落报告（下轮继续或改由Lead）。
- 未 push/未 Release；未改真实H数据；共享任务待收尾检查。


## 5. 续：MZ 真实 RuntimeInjection 载荷验证成功（G2.2关键证明）
- `docs/evidence/g22-mz-runtime-payload-2026-12-27.md` + `tools/compat-other-games-r127/evidence/kingdom-real-*` / `caves-real-*`：用H1.87.89的GTBox.Core.dll生成真实载荷（`MvMzInjector.BuildScript`，3条合成词典 New Game→新游戏/Continue→继续/Options→选项，60,984B SHA c90a431d…）；CDP `Page.addScriptToEvaluateOnNewDocument`+`reload`注入Kingdom/Caves原exe。
- 结果两样本：`__gtboxStats` installed=true enabled=true scriptVersion=p0-3 enginePatchRequested=true; enginePatched/windowBasePatched/bitmapPatched/messageWrapped均true；`engineHits=3`；Scene_Title。OCR实际识别 Kingdom：`Kingdom/of/Collars/新游戏/继续/选项/TL:BlueLatex`；Caves：`RTR/Going/Caves/新游戏/继续/选项`。自有Game PID清理/残留0；audit副本源文件未写、原件未写。
- 边界：仅标题菜单3条小词典；未验证全量翻译/Canvas缺字/动态文本/多周目/不同NW构建；下一步将MZ CDP产品化为可选运行路径（默认仍保留现有WebView，失败回退；127.0.0.1/页面校验/进程归属/取消清理）。
- 续修CLI其它命令统一新gbproj路由：`GodotOverlayCommand`、`InjectCommand`、`OverlayCommand`也调用`ProjectCliAccess.TryBindProject`；Debug CLI实测BrokenSky audit副本`overlay --build`读回并生成15847条外挂包；`inject`在无项目Kingdom副本正确提示“还没有项目”。（待下一版构建安装）
