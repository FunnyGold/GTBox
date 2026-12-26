# G3.2 试点：MZ 原 exe → CDP 注入 GTBox 现有作弊脚本（不写 plugins.js）

- 日期：2026-12-27（Asia/Shanghai）；实施约 04:52–05:10；原 exe 启动 05:01:52，CDP 实测 05:06:39–05:06:53，精确清理 05:08:26。
- 测试者：`g3-mz-cheat-cdp-pilot`（subagent）；回报对象：lead。
- 仓库：`H:\File\DeepSeek\GTBox`，开始时及报告前 HEAD 均为 `8a4cd5f5`。开始时工作区已有其他代理未跟踪的两份 g22/产品会话证据；本轮未改产品源码、未 commit/push。
- 样本：只使用已有审计副本 `H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp\copies\cavesntr`（Going To The Caves NTR，MZ/NW.js 0.48.4），未用 kingdom、未新复制游戏。
- 授权边界：仅 audit-only harness/CDP；未写副本 `plugins.js` 或安装 `GTBoxCheats.js`；未写真实 H 数据/APPDATA/原件；未测魔女；未 push/Release/签名；未开始新游戏、未读档/存档、未操纵实际角色移动或战斗。

## 结论（先看）

1. **真实 GTBox 现有脚本可以不写 `plugins.js` 经 CDP 装进原 exe 页面，但“新文档预加载”与“加载后运行时注入”结果不同，不能混为一谈。**
   - `Page.addScriptToEvaluateOnNewDocument(source=BuildInlineScript(...))` + reload：`__gtboxCheatInstalled=true`、面板 DOM 已建立、真实 F8 可显示“GTBox 修改器”；但 **5 个被动 hook 全未安装**，5 条 `ReferenceError` 被脚本自己的 `safe()` 捕获成 console warning。此时四个复选框虽显示已勾选，无敌/穿墙/不遇敌/始终冲刺/移速实际都不会生效。
   - 按产品 `MvMzInjector` 既有做法：reload 到游戏页面后分块 `Runtime.evaluate` 注入同一份 exact script → **5 个被动 hook 全安装**；真实 CDP F8 可打开/关闭/重开面板；对面板复选框的实际点击能切换闭包内 `live`，合成对象级探针验证五项行为均由开到关再恢复。**这是本轮可用的产品路径。**
2. **脚本接口不是 `window.__gtboxCheat.enabled`。** 实际只设 `window.__gtboxCheatInstalled=true`、`window.__gtboxCheatPanelOpen`，面板配置/`live` 都在 IIFE 闭包，没有全局 `enabled`/`live` 对象。注入器临时使用 `window.__gtboxCheatSrc`，eval 后置 `null`。因此本轮用元数据确认 cfg、DOM 复选框/移速值、`localStorage['gtbox-cheats']`、hook 函数源与合成探针交叉验证，未伪称存在 `enabled` 全局。
3. **严格区分证据等级：**本轮已验证脚本来源真实、安装/F8/面板显示/闭包开关联动，以及标题画面下对真实 monkeypatch 函数的合成探针；**没有验证实际地图行走穿墙、实际战斗承伤无敌、实际随机遇敌、实际移动速度/冲刺手感、存档或中局稳定性**。未把这些探针写成“完整游戏功能已玩测通过”。
4. **清理与完整性通过：**自有 `Game.exe` 9 个进程执行快照，按精确 exe 路径且启动时间不早于本次启动-5s 清理 4 个存活进程，最终自有残留 0、系统 `Game.exe` 0、51575 无监听/TCP 连接失败。副本及原件 `js/plugins.js` 前后 Hash 与 mtime 相同，两侧 `js/plugins/GTBoxCheats.js` 前后都不存在。

## 1. 真实脚本生成（audit-only C# harness）

- 源码核对：`src/GTBox.Core/Engines/MvMzCheats.cs` 的 `CheatOptions` 与 `public static string BuildInlineScript(CheatOptions? o = null)`；无参默认 `InGamePanel=true, Hotkey=F8` 且各作弊项默认 false（只用面板、用户再勾选）；本试点按 lead 建议显式传全开配置。
- 产品调用核对：`src/GTBox.Core/Runtime/MvMzInjector.cs:302-329` 为 `Page.addScriptToEvaluateOnNewDocument`（真实译文）→ `Page.reload` → `Task.Delay(3000)` → 将 `MvMzCheats.BuildInlineScript()` 按 3000 字符切块写入 `window.__gtboxCheatSrc` → `eval(...)` → `window.__gtboxCheatSrc=null`。`RuntimeHostWindow.xaml.cs:784` 的 WebView2 宿主通道也调用同一 API。**故预加载全部作弊项并非现有产品做法；本轮先测它是兼容性反证，再复现真实运行时路径。**
- harness：`H:\File\DeepSeek\gtbox-audit-20261224\r129-mz-cheat\harness\GtboxMzCheatPayloadHarness.csproj` 与 `Program.cs`，引用已构建 Release，不重编产品源码。实际加载 `GTBox.Core.dll` 来自 `src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\win-x64`：
  - AssemblyVersion / FileVersion `1.87.91.0`；InformationalVersion `1.87.91+5abef4d2d1fdd5b3c748dcc3a82bf189ef00c12c`；
  - `GTBox.Core.dll` SHA-256 `7da9c4bd5bb073575abfb2c7868d121793ff6ffa0aca4afa26a2b360e1fb52e0`。
  - 注：`src\GTBox.App\bin\Debug` 当时是旧的 `1.87.90+ccf488e7…`，未误用；也未自行重编 Core。
- 传入 `CheatOptions`：`GodMode=true, Noclip=true, NoEncounter=true, AlwaysDash=true, SpeedMultiplier=2, InGamePanel=true, Hotkey="F8"`。
- 生成的 exact script：`payload\mz-cheat-inline.js`（轻量镜像 `tools/compat-other-games-r127/evidence/mz-cheat-inline.js`），**17,560 bytes UTF-8 / 17,084 chars，SHA-256 `d32e73806c1ec9584deaf5ca7c3d1068ffeef7adbeff83f6c964fdb172869920`，无 BOM**。嵌入 cfg 精确为 `{ god: true, noclip: true, noEncounter: true, alwaysDash: true, speed: 2, panel: true, hotkey: 'F8' }`。元数据见 `evidence\mz-cheat-payload-meta.json`。未手写替代作弊实现。

## 2. 启动、隔离与 CDP 版本

- 随机回环端口 `51575`；audit `launch.ps1` 启动原 exe root PID **4732**（记录见 `r129-mz-cheat\logs\cavesntr-launch.json`）。参数含 `--remote-debugging-port=51575 --remote-debugging-address=127.0.0.1 --user-data-dir=H:\File\DeepSeek\gtbox-audit-20261224\r129-mz-cheat\nw-profile --no-first-run --no-default-browser-check --enable-logging=stderr --log-file=…`；**未加 `--no-sandbox`**。
- `USERPROFILE/HOME/APPDATA/LOCALAPPDATA/TEMP/TMP/GTBOX_DATA_DIR` 指向 `r129-mz-cheat\env` 隔离子目录，移除 `ELECTRON_RUN_AS_NODE/NW_JS_AS_NODE/CHROME_CRASHPAD_PIPE_NAME`。NW 用户数据落在 **audit `r129-mz-cheat\nw-profile`**（117 文件），未用默认 APPDATA/H 数据。
- `/json/version`：Chrome/85.0.4183.121、Protocol 1.3、V8 8.5.210.26；页面内 `process.versions`：NW 0.48.4 / Chromium 85.0.4183.121 / Node 14.12.0 / V8 8.5.210.26。CDP page 为 rmmz-game（NW 映射的 chrome-extension URL）；页面 `nw.App.manifest.main` 明指 `r127-mz-cdp\copies\cavesntr\index.html`，确认选的是本次 audit 副本。
- 初始状态：`Scene_Title`、title `Going in the caves NTR`、`readyState=complete`、Graphics 1920×1080；初始无 GTBox 标记/面板、5 hook 均未打补丁。初始实际 MZ 对象读回：`$gameParty.members().length=3, gold()=0`；`$gamePlayer` x=0,y=0,_through=false,_encounterCount=0；$gameMap.mapId()=0；$gameSystem.isEncounterEnabled()=true。
- CDP 脚本 `r129-mz-cheat\cdp-cheat.mjs` 仅 Node 内置 `fetch/WebSocket`、只连回环端口；完整状态/截图/警告在 `evidence\mz-cheat-cdp-result.json`。

## 3. CDP 实测 A：新文档预加载（反证：只有面板，被动 hook 未安装）

1. `Page.enable`、`Runtime.enable`；`Page.addScriptToEvaluateOnNewDocument({source: exact script})` 返回 identifier；`Page.reload`。
2. 等待到 `Scene_Title` 且 installed；读回 `window.__gtboxCheatInstalled=true`、`__gtboxCheatPanelOpen=false`；`#gtb-panel` 存在、`display:none`、header `GTBox 修改器`；四复选框均 `checked=true`，`#gtb-speed value=2`。注意此时 localStorage 尚无 `gtbox-cheats`（build 后 refresh 只读 cfg），更说明“显示勾选”来自 cfg 而不足证明 hook 生效。
3. **hook 源检测：** `gainHpGod=false, isCollidedNoclip=false, updateEncounterCountNoEncounter=false, isDashButtonPressedAlwaysDash=false, distancePerFrameSpeed=false`。
4. **错误证据：** `runtimeExceptions=0, consoleErrors=0`，但捕获 **5 条 `GTBoxCheats` warning**：`ReferenceError: Game_Battler is not defined` ×1、`Game_Player is not defined` ×3、`Game_CharacterBase is not defined` ×1，栈均在脚本 `safe(...)` 内。原因：新文档脚本在任何 MZ 脚本定义类之前立即访问 `Game_Battler.prototype` 等，`safe()` 吞错且之后只 `boot()` 面板，不重试 patch。文本完整保存于结果 JSON `evidence.preload.warningsDuringPreload`。
5. **真实 F8：** CDP `Input.dispatchKeyEvent` 发 `rawKeyDown F8`（key/code F8，VK 119）+ `keyUp F8`，读回 `__gtboxCheatPanelOpen=true`、`#gtb-panel display:block`；截图为 `mz-cheat-03-preload-f8-open.png`（963,841 B）。**结论：preload 分支仅面板可用；不得把其复选框 checked 当作“作弊功能已生效”，本分支不满足 G3.2 功能目标。**

## 4. CDP 实测 B：产品既有的运行时分块注入（通过）

1. `Page.removeScriptToEvaluateOnNewDocument(identifier)` 移除预加载；再次 `Page.reload` 清洁页。读回 `installed` 不存在（null）、面板不存在、window 无 gtboxCheat* key、5 hook 均未 patch，证明后续结果不是上次脚本/DOM 残留。
2. 完全复现 `MvMzInjector` 的传输：`Runtime.evaluate("window.__gtboxCheatSrc = ''; 'ok'")` → 将同一 payload 按 **6 块 ×≤3000 字符**追加 → `Runtime.evaluate("try { eval(window.__gtboxCheatSrc); window.__gtboxCheatSrc = null; 'ok' } ...")` 得 `ok`，`accumulatedChars=17084`，`srcResidualIsNull=true`。CDP 未出现 Aborted/超时。
3. **安装/配置：** `__gtboxCheatInstalled=true`、`__gtboxCheatPanelOpen=false`、面板 `display:none`；`__gtboxCheatEnabled`/`__gtboxCheatLive` 本就不存在；`window.__gtboxCheat` 也非脚本接口。五 hook 源检测全部 `true`。`localStorage['gtbox-cheats'] = {"god":true,"noclip":true,"noEncounter":true,"alwaysDash":true,"speed":2}`，复选框四项 checked=true、移速 value=2。
4. **真实 F8（主证据）：** CDP `rawKeyDown F8` + `keyUp F8` 后 `__gtboxCheatPanelOpen=true`、`#gtb-panel display:block`、rect `{x:1584,y:18,width:302,height:482}`（截图视口 1904×1041）、`header.innerText="GTBox 修改器"`、四个可见标签 `["无敌","穿墙","不遇敌","始终冲刺"]`，四复选框 true、移速 `2`、坐标栏 `当前：地图 0 X 0 Y 0`。截图 `mz-cheat-06-runtime-f8-open.png`（963,839 B，SHA-256 `fbf38a0fbe69c9acd5237fd3f9cd196b253f9557920b1f0bd50a27d6ecace003`）。再次 F8 → panelOpen=false、display none；第三次 F8 → true、block。`runtimeF8.newWarnings=[]`，CDP 全程 `runtimeExceptions=0, consoleErrors=0, consoleWarnings=5`（5 全来自前一分支 preload），`loadEvents=2`。
5. **截图独立复核（非 OCR）：** 无可用视觉模型（`read_image` 不支持本模型输入，`modlens` 报未配 provider）；bundled Python 无 `rapidocr_onnxruntime`，未取得 OCR 文本，也未伪称 OCR。改用已装 Pillow 解码实际截图：不透明 header 色 `#1d2636`（RGB 29,38,54）±6 在面板 header 区域（x1580–1891,y15–54）于 F8 后命中 **10,021 px**，bbox 含边界 `[1585,19]–[1884,54]`，与 CSS/DOM rect 位置一致；同一区域注入后未按 F8 的 `mz-cheat-04-runtime-before.png` 命中 **0 px**。详见 `mz-cheat-pixel-check.json`。故面板可见性由截图颜色像素、DOM 几何、innerText 三路互证，不依赖 OCR。

## 5. 功能状态证据：闭包开关真实切换 + 标题级合成探针

脚本 `live` 在闭包中，无直接全局读取；对真实 `#gtb-*` 复选框/下拉用 DOM `.click()`/`change` 触发脚本自身 `onchange`，再调用页面内**真实的已 monkeypatch 原型函数**，用全新普通 JS dummy 对象做无副作用探针（不调用真实玩家/队伍/地图状态）。结果存 `evidence.behaviorProbes`：

| 项 | 真实 hook / 勾选 | 开启时探针 | 经面板关闭后探针 | 再恢复 | 判定 |
|---|---|---|---|---|---|
| 无敌 `god` | `Game_Battler.prototype.gainHp` 含 `live.god`；`gtb-god` true→false→true | dummy hp100，`gainHp(-50)` 后 **100** | dummy hp100 → **50** | checked=true；storage god=true | 函数级减伤拦截有效；未测真实战斗 |
| 穿墙 `noclip` | `Game_Player.prototype.isCollided` 含 `live.noclip`；`gtb-noclip` true→false→true | dummy `isThrough=false,pos=true`，`isCollided(1,1)` → **false**（绕过基类） | 同一 dummy → **true**（基类返回） | checked=true；storage noclip=true | 碰撞绕过 hook 有效；未实际行走 |
| 不遇敌 `noEncounter` | `Game_Player.prototype.updateEncounterCount` 含 `live.noEncounter`；`gtb-noEncounter` true→false→true | dummy `_encounterCount=100`，update 后 **100**（不扣） | → **90**（基类扣10） | checked=true；storage noEncounter=true | 遇敌计数更新短路有效；未实际遇敌 |
| 始终冲刺 `alwaysDash` | `Game_Player.prototype.isDashButtonPressed` 含 `live.alwaysDash`；`gtb-alwaysDash` true→false→true | dummy `{}` → **true** | 基类当前实际输入/配置结果 → **false** | checked=true；storage alwaysDash=true | hook 有效；未实际移动/测手感 |
| 移速×2 `speed` | `Game_CharacterBase.prototype.distancePerFrame` 含 `live.speed`；`gtb-speed` 2→1→2（派发 change） | dummy `realMoveSpeed()=4` → **0.125**（基值0.0625×2） | 切×1 → **0.0625** | 切回×2 → **0.125**；select=2；storage最终 speed=2 | 距离倍率 hook 生效；未实际移动测速 |

- 探针结束后四项复选框 checked=true、storage 为 `{"god":true,"noclip":true,"noEncounter":true,"alwaysDash":true,"speed":2}`；第二轮 F8 的 `toggle()` 也实际调用 `persist()`。
- **真实游戏对象前后对比：**初始与全部探针结束后 `liveGameState` 完全相同：party members=3/gold=0；player `_through=false,_encounterCount=0,x=0,y=0`；mapId=0；encounterEnabled=true。证明合成 dummy 未冒充实机状态，也未在本次页面真正启用玩家穿墙/改其计数/让其受伤。标题画面尚未进地图，不能把 dummy 结果外推为战斗/地图已验证。
- **顺带观察（不阻塞本试点）：** `MvMzCheats.cs:469-473` 的移速 `onchange` 先 `persist()` 再赋值 `live.speed`；探针切到×1后立刻读 storage 仍是旧值 `speed:2`，之后正常切换复选框才刷成当前 live。若产品化，建议先更新 live 再 persist（及/或显式保存），否则玩家改移速后马上退出可能丢最后一次移速选择。本轮最终 storage 已通过正常 UI toggle 刷回正确 speed=2。

## 6. 清理、隔离写入与完整性

- `r129-mz-cheat\evidence\mz-cheat-processes-before-cleanup.json` 记录清理前自有可执行路径 `…\r127-mz-cdp\copies\cavesntr\Game.exe` 的进程 9 个（其他代理的 `Game.exe` 仅按精确路径排除，不做按名误杀）。`cleanup.ps1` 仅匹配 `ExecutablePath == 本副本 exe` 且 `StartTime >= launchedAt-5s`；清理 root4732、20408、1124、23776 共4个当时仍存活进程，`remainingOwnPids=[]`。
- 清理后复核：自有残留 **0**、系统 `Game.exe` 总数 **0**；`127.0.0.1:51575` listeners=0 且 TcpClient 连接超时/关闭，无端口残留。记录 `logs\cavesntr-cleanup.json`。
- 隔离写入：`r129-mz-cheat\nw-profile` 有 117 个 NW 用户数据文件，`env` 2 个文件；均在 audit r129 内；副本/原件游戏目录不是启动 user-data-dir。未启动真实 H GUI、未调用 GTBox 产品窗口。
- 前后哈希/mtime/存在性（`evidence\mz-cheat-files-before.json`、`…after.json`、`…integrity-check.json`）：

| 文件 | 副本前/后 SHA-256 | 原件前/后 SHA-256 | mtime | 结论 |
|---|---|---|---|---|
| `js/plugins.js` | `519d37373dcf82b16917d648b419910e05bdefb3efd41d6a8ddc547a886644fc` 相同 | 同左哈希、相同 | 前后相同 | 未改 |
| `js/plugins/GTBoxCheats.js` | 前后均不存在 | 前后均不存在 | — | 未安装、未写 |
| `package.json` | `be4640102cf27f59377fd414274e8b7b6d4811722385c010f0ae9d67818880b6` 相同 | 同左、相同 | 前后相同 | 未改 |
| `Game.exe` | `b2fe0f8cd0adb1d221d662e5f33b36b8245413178d8986b0d6dd3c42fc6d78de` 相同 | 同左、相同 | 前后相同 | 未启动原件/未改 |

- 边界：完整性核对范围为上述关键文件及 GTBox 插件存在性；**没有对 4,726 个文件的 r127 副本或原件做全量重哈希**，不宣称此项。本轮未向 r127 目录写入（只用其既有副本路径/启动它，浏览器用户数据重定向到 r129 `nw-profile`）。`r129-mz-cheat` 仅新建 harness/输出/env/日志/证据；未新建第二个游戏目录或复制任何游戏。

## 7. 下一步产品化建议

1. **沿用已验证路径，不把 exact 脚本直接塞进 NewDocument 预加载当产品方案。** 现有 `MvMzInjector` reload 后分块 eval 已在本轮通过；若未来需要首屏预注入，应修改脚本为“等 MZ 类就绪后打补丁并可重试/报告失败”，而不是靠 `safe()` 静默吞错。仅预加载会导致“面板 checked=true 但所有被动作弊无效”的误导状态。
2. **产品化 MZ 原 exe CDP 作弊通道时加入就绪门与可见状态：** 注入前确认 `Scene_Title`/必要原型已定义；记录 `hookInstalled`（五项），失败应提示而非宣称生效。当前 `RuntimeInjection` 只报 `cheatInstalled/cheatPanelOpened`，不等于 hook 已成功；建议新增明确诊断字段/面板文案，保留真实 F8 监听（本次 CDP rawKeyDown/keyUp 有效）。
3. **修复/核对移速持久化顺序**（先 live.speed 后 persist，或显式传值），并考虑增加面板可见的“未生效/仅面板”状态，避免用户误判。
4. **进入下一阶段前补实机（仍用隔离副本及另行授权的临时存档）验证：**战斗真实扣血、撞墙/穿墙位移、地图遇敌计数归零/不扣、冲刺和实际移动速度。本轮只到标题画面与函数级合成探针，不能替代这些验收；同样未测不同 NW/MZ 版本、中局注入、加载/存档、热键冲突、长期稳定性或反作弊/联网场景（本试点仅本地单机离线自有游戏）。

## 8. 证据清单与复现入口

- 完整 audit：`H:\File\DeepSeek\gtbox-audit-20261224\r129-mz-cheat`
  - `harness\{Program.cs,GtboxMzCheatPayloadHarness.csproj,out\}`（构建日志 `logs\harness-build.log`；运行 `logs\harness-run.log`）
  - `payload\mz-cheat-inline.js`；`evidence\mz-cheat-payload-meta.json`；`evidence\mz-cheat-cdp-result.json`
  - `evidence\mz-cheat-0{1..6}-*.png` 全部审计截图；`evidence\mz-cheat-pixel-check.json`；before/after/integrity/process 快照；`launch.ps1`、`cleanup.ps1`、`cdp-cheat.mjs`；`logs\` 启动/清理/CDP 输出。
- 轻证据镜像 `tools/compat-other-games-r127/evidence/mz-cheat-*`（6 文件，2,001,241 B ≈ 1.909 MiB）：

| 文件 | 大小 B | SHA-256 |
|---|---:|---|
| `mz-cheat-inline.js` | 17,560 | `d32e73806c1ec9584deaf5ca7c3d1068ffeef7adbeff83f6c964fdb172869920` |
| `mz-cheat-payload-meta.json` | 1,488 | `20f2af1ee99c535c2c535563d3dfcaf403950845df09098f309c3ac7935e2f73` |
| `mz-cheat-cdp-result.json` | 51,071 | `c25c9e4514d07c746196efd1066143d44c0ac9ec9d4a09c5cf51158ea6bb7c96` |
| `mz-cheat-06-runtime-f8-open.png` | 963,839 | `fbf38a0fbe69c9acd5237fd3f9cd196b253f9557920b1f0bd50a27d6ecace003` |
| `mz-cheat-03-preload-f8-open.png` | 963,841 | `8964d09618a99f1b07ee50b9376c624837f2cf78ba013da828e25a471129336c` |
| `mz-cheat-pixel-check.json` | 3,442 | `26abc5d931a1d9d5528d7de42cfbbcb7783bb0fc2f8dd6d372e54d2cef42ec8d` |

- 复现骨架（**仅在另获授权、确认无残留的测试窗口**；端口重新随机化）：audit `harness\out\GtboxMzCheatPayloadHarness.exe <out.js> <meta.json>` → `launch.ps1 -Port <free>` → `node cdp-cheat.mjs --port <free> --audit <r129路径> --payload <out.js> --outDir <证据目录>` → `cleanup.ps1`。本轮已清理，不再重跑。
