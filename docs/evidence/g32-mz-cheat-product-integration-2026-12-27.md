# G3.2 MZ CDP 产品集成：作弊面板自动注入 + F8 真实验证（2026-12-27，Round130）

- 起点：H1.87.92/commit5bb940ce；代码修改 `src/GTBox.Core/Runtime/ElectronRuntimeSession.cs`、`src/GTBox.App/ElectronHostController.cs`；本地版本1.87.93（未push/Release/签名）。
- 依据：`g32-mz-cheat-cdp-pilot-2026-12-27.md`证明NewDocument预加载只有面板/被动hook未装；reload后分块`Runtime.evaluate`（≤3000字符）是现有`MvMzInjector`产品路径；本次把同一做法接到MZ原exe CDP产品实验路径，不写`plugins.js`/游戏文件。
- 实现：
  1) `ElectronRuntimeSession.InjectCheatAsync(readyTimeoutMs=12000)`：仅MV/MZ；轮询页面 `Game_Battler/Game_Player/SceneManager._scene` 就绪（最多12s）；`MvMzCheats.BuildInlineScript()`（默认InGamePanel=true/F8，各项作弊默认关闭，用户按F8自行切换）分块≤3000字符写入`window.__gtboxCheatSrc`再eval；最后核对`window.__gtboxCheatInstalled===true`；失败返回原因不影响翻译；不写任何游戏文件。
  2) `ElectronHostController`：MZ在翻译注入后调用`InjectCheatAsync()`；记录`_cheatInstalled/_cheatStatus`/日志；OverlayDetails能力行MZ显示 `作弊面板 ✓（F8）`或`—`+作弊面板状态；OverlayCheatText对MZ改为说明F8面板（运行时注入不写plugins.js，仅限单机离线自有游戏，效果随游戏/版本而异）或未注入原因；Electron原“未接入修改器/实时地图”文案不变。
- 实测（audit-only harness `r130-build/mz-cheat-session-harness` 引用最新Debug GTBox.Core.dll；已有 `r127-mz-cdp\copies\cavesntr` 审计副本，隔离环境；不复制游戏/不改原件）：
  - StartAsync成功 pid27028 port57952 page chrome-extension://…/index.html；注入3条译文；`InjectCheatAsync`返回 `ok=True 作弊面板已注入（17168 字符）；F8 打开/关闭`。
  - F8前：`__gtboxCheatInstalled=true`, `__gtboxCheatPanelOpen=false`, panel存在 display:none。
  - CDP真实Input.dispatchKeyEvent rawKeyDown/keyUp F8后：`open=true`, display:block；面板文字实读含 `GTBox 修改器`、`金钱/设置/+1000/全员恢复/补满HP/MP/物品/道具/武器/防具/…`（真实现有作弊面板，不是假DOM）。
  - stats：installed/enabled/enginePatchRequested=true/p0-3、enginePatched/windowBasePatched/bitmapPatched/messageWrapped=true、engineHits=3、hits=1、**cheatInstalled=true, cheatPanelOpened=true**。
  - 截图 `r130-build/mz-cheat-session-harness/out/cheat-session-after-f8.png`；`StopAsync(false)`后 game alive=True（只断开）；`DisposeAsync`后进程不存在（验收清理），无Game残留。
- 边界：仍为标题画面；只验证产品Core会话自动注入+F8面板开关及真实DOM/统计；**真实GUI工具栏（ElectronHostController OverlayDetails/Cheat文案）本轮未做UIA复测**；未验证真实地图/战斗/遇敌/存档或每项作弊实际游戏效果（合成对象探针见试点报告）；面板默认关闭须用户F8手动开启；不把作弊试用于联机/竞技/反作弊/DRM；未改原件/真实H数据/APPDATA；未新复制游戏；未push。
