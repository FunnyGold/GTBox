# Electron Luminati ask / 说话人名 / 选项真机验证（Round9 / task-140，2026-12-22）

**结论先行：本轮没有合并任何产品代码（`src` 零改动，task-122 字幕层与 task-124 修复保持原样）；未取得说话人名、choice、ask 的实际游戏内 DOM/OCR/推进证据。** 已重新加载并遵循 `skill ponytail`（full）；按 lead 10:35 约定在最后一次尝试后立即停止，关闭全部我方 Sunmeadow / app-r7 GTBox 进程（10:36:28 实测 `left=0`）。本报告如实记录：已打通的可靠导航/等待、实际只读运行时数据、发现的关键原因（Claire 在屋内，农场 `claire_farm` NPC `present=false`）、未跨过的障碍（农场→屋内 door 入口 W 被挡在 z≈12.30），以及可复用的 Node CDP 控制器。

## 1. 本轮最重要的事实：为什么“走到 Claire 旁边”不能触发对话

任务前假设 Claire 在农场 `(10,10.8)` 屋外；**真实运行时数据否定了这一点**（只读 `window.__ranch`，`round9-claire` 时玩家已在 `(10.0839,12.329)`）：

- 玩家：`position=(10.0839,12.329,y=1)`，`facing≈[0,0,-1]`（朝北、正对 Claire/房屋），`radius=0.3`；`game._target = {kind:"", npc:null, it:null}`（没有可交互目标，所以按 Space 不会开对话；并非朝向/距离计算错）。
- 农场 NPC 列表（`game.npcs`，只读）：
  - `claire_farm` (Claire, x=10,z=10.8, interactPoint=(10,10.8), talkRadius=1.6) → **`present=false`, `sprite.visible=false`**；
  - `vagrant` (12.8,10.6)、`mayor__farm` (10,10.4)、`sammy__farm` (15,9.3)、`jack__courier` (22.5,36) 也全部 `present=false`；
  - `r.wife = null`（此时农场没有 wife 实体）；`r.helper` 存在（键 `npc, door, mode, here, reidle, queue, pause`）。
- 因此 `_findInteractable()`（`game-DadOw2v6.js` @137505）虽然逻辑是“NPC 需 present、距离 ≤ `talkRadius`(默认1.6)、面向点积≥0.25（近≤0.55例外）”，但 farm 的 Claire 根本不在场；我们最后实测 `pos=(10.084,12.329)` 距理论坐标 1.531、面向≈1，`_target` 仍为空 → 不是姿势问题。
- 任务阶段/目标：`state.flags=["intro"]`（未 `met-claire`），`state.day=1,hour=8,gold=100,stamina=100`，`game.region="Sunmeadow Ranch"`，`playerName="Ethan"`，`game.mode="play",busy=false`；HUD 目标 `Go inside the house and meet Claire`。**Claire 在 house 内**（只读 `house.json`：claire NPC x=7.4,z=3.9；`farm.json` 的 claire_farm 是 helper/屋外占位，当前 present=false）。
- 正确入口：农场 `world.interactables` 近屋处列表（只读）：
  - **`exit:door_house` kind=`exit`, label=`Enter`, position=(10,9.1), radius=1.381665382639197, disabled=false**；
  - `ranch:toolBarrel` (7,9.9,r=1.3) disabled=true；
  - 其它农场 spots 均不在屋前交互范围。
  即需要走到 `(10,9.1)` 半径≈1.38 内，面向它按 Space（真实按键）触发 `to:"house"` 传送进屋，再在屋内找可见 Claire；**未能在本轮到达该半径**（障碍见 §2）。

## 2. 导航可靠性改进与最后卡点

- 新写 **Node 24 持久 CDP WebSocket 控制器** `tools\compat-electron-sunmeadow\r9_agent.mjs`（Node v24.22.3 内置 WebSocket/fetch）：
  - 单条持久连接 + id 关联响应，单次 `Runtime.evaluate` 毫秒级，不再有此前每命令新建 WS、短超时丢失回复/焦点竞争问题；
  - 真实输入：`Input.dispatchMouseEvent` 点击欢迎页 `【GT测试】继续游戏`（CDP trusted click）；`Input.dispatchKeyEvent` 发送真实 `Space`/`WASD`（`code/key/windowsVirtualKeyCode`，`rawKeyDown`/`keyUp`，真实 hold 时保持按下），不依赖 OS 前台焦点；
  - 只读 `window.__ranch.game.player.position` 分小步导航，每步写 `r9-result.json`（`steps[]`: key/ms/from/to/dist）；不写游戏存档/不改内部状态/不调游戏方法作弊（仅读位置/交互目标/NPC 列表；输入全部经 CDP Input）；
  - 标题/Continue/choice 前等待：轮询 body + `state.ready`，世界加载最多 ~60s；实际本轮加载很快（~1.3–1.8s，`state.ready=true` 后 body 含 HUD/WASD）；
  - 校准：真实按住 W/A/S/D 各 300ms 读位移；若某方向**起点正好被挡**（W 校准=0，而 S/A/D 有位移）则用对向键向量补齐（`W = -S`），避免该方向永远不被选用；错误日志 `calibFinal W:0,-0.85(opposite-S)...`。
- 成功走过的路径（`round9-discover`）：HUD 起始 (22.5,27.525) → 真实 WASD 小步（最多 430ms/步）到 `(10.14,12.33)`（约 24 步；中间无穿墙/无对话/无存档编辑）。后续轮因游戏自己 autosave 了真实行走后的位置，HUD 起始在 Claire 附近 `(10.138,12.329)`（这是游戏正常保存，不是我们写存档）。
- **卡点：从 z≈12.30 向北（W）移动恒为 0**：
  - 最终轮 `round9-claire`：HUD `(10.138,12.329)`；校准 W `dx=0,dz=0`、S `+0.906`、A `-1.014`、D `+0.96`；用补齐的 W 向量走到 `(10.084,12.329)`，`distClaire=1.531`、面向朝北；再连续按 W 220ms×3，`_target` 始终空；按 Space 数次仍无对话；flags 保持 `["intro"]`。
  - `round9-house`：目标改成 door `(10,10.1)`；W 在 `z≈12.30` 仍 moved=0.00，sidestep 只在 x≈10.1–12.2 横向移动；78 步后停在 `(11.79,12.30)`，仍未进门；`insideState.npcs=[]`（仍在农场）。
  - 只读地图探针（`r9_probe_grid.mjs`/`r9_probe3.mjs`）：`world.interactables` 有 `exit:door_house` (10,9.1,r=1.3817,disabled:false)；`tileMap.isWalkable(x,z)` 在 x=7..13、z=10.0–12.6 全部返回 true；`tileMap.colliders` 在屋前附近只有房屋大 box `x7.4–12.6,z4.55–8.25`、门两侧小 box `x7.6–8.8 / 11.2–12.4, z8.48–8.82`、圆 `x7,z9.1,r.44`、`x12.4,z12.9,r.26`、`x12.8,z9.2,r.6` 等，**未看到位于 z≈12.3 的碰撞体**。按 `isWalkable` 看似可走但没有到达；具体是玩家移动/台阶碰撞、还是别的 world 阻挡，本轮未能查明；按照 lead 指示不再重试，直接关闭进程报告。
- 因此：**没有进入 house、没有触发 `_meetClaire`、没有真实说话人名/选项/ask 对话现场**。`r9_agent.mjs` 里已写好后续对话循环（读取 `.lu-dialog__speaker/.lu-dialog__text/.lu-dialog__ask-text/.lu-choice__label`，截图+OCR，真实点击 choice，Space 推进；并在 `r9_tail.js` 中留有“农场→door→屋内 Claire”两阶段逻辑）；等在屋内可达后可直接复用/调整。

## 3. 实际已验证的 UI 回归（仅标题/选择/存档 HUD）

- 6 轮真实运行（`round9-discover`、`discover2`、`discover3`、`discover4`、`claire`、`house`；隔离 Debug `app-r7`，独立 Tag data/home；`seed-r9.project.json` = seed-r8 + `Chat→【GT测试】聊天`、`Give a present→【GT测试】送个礼物`、`Never mind→【GT测试】算了`）：
  - 欢迎页真实 CDP 鼠标点击 `【GT测试】继续游戏`：均成功到开局选择（`choiceReady=true`）；body 中文标记（`【GT测试】阳光牧场标题/回到农场，回到她的身边/继续游戏/新的旅程/选择/Space/开始/【GT测试】开发者工具/【GT测试】画面设置` 等）。
  - 截图（CDP `Page.captureScreenshot`）+ zh-Hans OCR：`r9-title.png/.ocr.zh.txt`（如 `round9-claire` 识别 `春春丸开发·0.38.2版/阳光牧场标题/感谢游玩/…由独立开发者制作…Patreon/硬件…` 等标记中文；部分轮截到“准备就绪”加载画面，不冒充完整标题）；`r9-choice.png/.ocr.zh.txt` 识别 `SUNMEADOW RANCH / 画面设 / 开发者工具`（OCR 对按钮/标题混合字样有误差，以 DOM body 为准）。
  - 真实 CDP Space 从 choice 加载已有保存 → HUD `flags=["intro"]`、`pos` 随真实行走保存；HUD 中文标记/操作提示与 `操作/WASD` 可见。`round9-claire` 的 `result.json`: **PASS**（`gameGone=1280ms, overlayGone=1708ms, mainForeground=1280ms, residualAfterExtra2s=[]`）；`round9-discover` OBSERVED（gameGone=1478, residual=[]）；其余轮因 lead 要求停止时被手动结束或未落 harness result（无残留进程）。
  - 未测试到对话，因此 task-122 的只读字幕层本轮**未在对话中复跑**（代码未改、上一轮 7 句/关闭证据仍有效；本轮标题/选择/HUD 回归正常）。未跑 selftest（**本轮无产品代码改动**；HEAD 408030f 的上次记录为 1476/1476，非本轮实测）。

## 4. 对 task-133 边界表的更新（仍未实现/验证）

| 类别 | 真实状态（本轮） |
|---|---|
| 说话人名 `.lu-dialog__speaker` / `.lu-dialog__title` | 只读源码仍判断为普通 `textContent`（task-133 结论）；**本轮没有对话现场，未实测中文 DOM/OCR**。 |
| 选项 `.lu-choice__label` | 只读源码普通 textContent；seed 已准备 `Chat/Give a present/Never mind` 中文映射，但**未到达菜单/未点击**，未实测。 |
| ask `.lu-dialog__ask-text` | 仍为逐字 `span.lu-c` 的未覆盖结构；**未真实出现 ask**，按任务约定**不合并任何 overlay 试验代码**。未改 `RuntimeInjection.cs`。 |
| toast `.lu-toast` | 仍为 canvas 绘制（task-133 只读结论），不合并 DOM 方案。 |
| 产品源码 / selftest | 本轮 `git diff -- src/...` 为空（未改 RuntimeInjection/ElectronAdapter/Electron*/SelfTest*）；未新增/修改测试；未 commit/push/Release/签名/改版本/动 H 数据。 |

## 5. 下一步建议（给后续轮，不超过本轮已验证范围）

1. 解决农场→屋内的实际移动/入口：从 `(10.14,12.33)` 不能继续往北，`tileMap.isWalkable` 却为 true 且未见 z≈12.3 碰撞体；需要只读探查 `player` 移动更新/更细碰撞查询（含 player radius 0.3、`_move`/`tileMap` 内部空间或 porch/steps 的阻挡逻辑），尝试沿屋两侧绕行找到可走入 `exit:door_house` 半径(1.38)的路径，或确认是否需要更精确的 `go inside` 入口/朝向；不要用改存档/内部状态绕过。
2. 进入 house 后：只读 `game.npcs` 找 `present=true` 的 `claire` 实际 `position/interactPoint`，走到约 1.2 内（屋内无农场台阶阻挡时），面向她 + 真实 Space；若自动 `_meetClaire` 开了对话，直接采集：先验证 `.lu-dialog__speaker`/`.lu-choice__label` 是否被现有 `applyNode` 中文（seed 已映射 Ethan→【测试】伊森、Claire→【测试】克莱尔、菜单选项中文），并真实点击 Chat。
3. 只有当实际对话出现 `.lu-dialog__ask-text` 非空且 rect>0 时，才按 task-133 报告的最小方案做第二个只读 Shadow 盒子/扩展（不改原 span、不挡点击、可随关闭/开关隐藏），再用真实 DOM+OCR+Space/点击推进验证；未到前不合入。

## 6. 工具与证据索引

- 报告：`docs\evidence\electron-typerwriter3-2026-12-22.md`（本文件）。
- 控制器/脚本（均在 `tools\compat-electron-sunmeadow\`）：`r9_agent.mjs`（主控制器，含两阶段 tail）、`r9_tail.js`、`seed-r9.project.json`、`r9_attach_now.mjs`（准备但游戏已关闭未执行）、`r9_probe_live.mjs` / `r9_probe2.mjs` / `r9_probe3.mjs` / `r9_probe_grid.mjs`（只读运行时探针）、`round9-*-node.log`、`last-round9-*.log`。
- 证据目录 `docs\evidence\electron-sunmeadow\round9-discover{,-2,-3,-4}\`、`round9-claire\`、`round9-house\`：各含 `r9-result.json`（steps/snapshots/logs/calib）、`r9-agent.log`、标题/选择/HUD/无对话截图与 OCR（`.png` + `.ocr.zh.txt`）；`round9-claire` 有 harness `result.json` PASS（gameGone=1280ms/residual=[]）。
- 只读源码/数据：`new-electron\work-asar\r9_js\game-DadOw2v6.js`（`_findInteractable` NPC 条件 @137505、`_interact` @138657、talkRadius 1.6 等）、`r9_js`/`r8\...levels\farm.json`/`house.json`（Claire 在 house (7.4,3.9)，farm claire_farm 占位）、`work-asar\r9_*.py`。
- 无我方残留：10:36:28 实测 `Sunmeadow Ranch.exe=0`、`new-electron app-r7/app-r8 GTBox.exe=0`；本轮未触碰 H 安装版/真实数据/原件。
