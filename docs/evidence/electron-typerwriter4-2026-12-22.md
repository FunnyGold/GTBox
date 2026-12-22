# Electron Luminati 说话人名 / 选项 / ask 真机验证（Round10 / task-142，2026-12-22）

**结论：真实进入 Your House、触发并完成了 Claire 首次见面对话；说话人名与选项已被现有 DOM 规则翻成标记中文，并在真实鼠标/按键推进中验证；真实对白的只读字幕 overlay 也在游戏内对话中 OCR 读到整句中文。未实际到达 ask（未继续打开 Claire 菜单→Chat），因此按任务要求不合并任何 ask 扩展、产品源码零改动。**

已重新加载并遵循 `skill ponytail`（full）；H1.87.32/HEAD a33dc0e；本轮所有测试在隔离副本/独立 data/home（fresh Debug `new-electron\app-r10`、`seed-r10.project.json`），未改 H、原件、真实数据、未 commit/push/Release/签名/联网。14:22:54 已关闭全部我方 Sunmeadow/app-r10 GTBox（`left=0`）。

## 1. 进屋路径诊断（Round9 卡点根因）与真实进屋

- **W 在 `(10.08,12.33)` 被挡的原因**：不是按键/朝向错误，是 **屋前高台地形**。只读 `farm.json` heights：`z4..11, x3..19` 为高度字符 `4` 的高台（农舍在其上），外围地面为 `2`；唯一可上高台的楼梯在 **东侧 `x=13..15, z=12..13`（地块 `^` stairs:N，height 梯级 3）**。从 x≈10 正对农舍直线向北是从地面 h2 跨到高台 h4，`tileMap.move` 的台阶高度限制（`_occupy`）挡住；`isWalkable` 单点 true 不代表可跨越。之前看到 `colliders` 无 z≈12.3 box 也吻合（是高度/台阶，不是 box）。
- **真实可复现路线**（`r10_nav.js` waypoints，均为真实 CDP `Input.dispatchKeyEvent` WASD 小步，未改坐标/内存/存档）：
  `(10.08,12.33)` → `(11.8,14.0)` 绕过路灯 → `(14.0,14.15)` 楼梯脚 → 沿 x=14 向北 W 上楼梯 → `(14.0,11.4)` 高台 → `(10.0,10.2)` 屋门前。
  `round10-house` 实测路径：`13.81,14.30 → 13.81,11.42 → 11.09,11.42 → 9.97,10.20`（`routeDone=true`），随后真实按 W 走到 `(9.97,9.56)`；HUD 出现真实交互提示 **`Space 进入`**。
- **真实进屋**：在该位置通过 CDP 发送真实 `Space`（`rawKeyDown/keyUp`）；等待后状态从 Farm 变为 **`region="Your House"`、玩家 `(11,10.7,y=0.5)`、`game.npcs` 中 `claire` present/visible（当时 x≈7.15,z≈4.09）**；并自动弹出首次见面的对话（`_meetClaire`/`_claire` 流程）。这说明 `exit:door_house` 触发键是提示的 **Space 进入**（我们同时备选 Enter；本轮成功是 Space）。

## 2. 已实测的真机证据（真实 DOM + 截图 OCR + 真实点击/按键推进）

### 2.1 说话人名（普通 DOM，现有 `applyNode` 已译出）
`round10-house\r10-attach-result.json`（首次见面，seed-r9）真实捕获：
- `speaker` DOM `textContent`：**`【测试】克莱尔`**（Claire，`.lu-dialog__speaker`）、**`【测试】伊森`**（Ethan）；`speakerHtml` 实证为 `<div class="lu-dialog__speaker g tx fx-soft cjk" …>【测试】克莱尔</div>` / `…>【测试】伊森</div>`（普通文本节点，非逐字 span）。title 普通 DOM 为 `Your wife`（seed-r9 未映射）。
- 逐行真实推进捕获 8 个快照（7 个说话人/文本状态 + 选项），文本包括：`Ethan?! Is that really you? Why didn't you tell me you were coming home?`（Claire）、`I... lost my job, Claire…`、`I'm sorry. I couldn't bring myself to tell you over the phone.`（Ethan）、`Oh, Ethan...`、`You don't have to be ashamed…`、`So... what will you do now?`（Claire）。

`round10-claire\r10-attach-result.json`（seed-r10 映射后，从游戏自己保存的 `met-claire` 屋内存档开始；自动进入首次见面对话的现阶段）真实捕获：
- `speaker` 仍是 **`【测试】克莱尔`** / **`【测试】伊森`**；title DOM 为 **`【GT测试】你的妻子`**（seed-r10 新增 `Your wife→【GT测试】你的妻子`）。
- DOM/`speakerHtml` 证明现有逐节点翻译和 `_layout` 重写后的重翻稳定收敛到中文名。
- **OCR 说明**：`OcrRead zh-Hans-CN` 对金色斜体/描边说话人名没有识别出文字（`attach-speaker-1.ocr.zh.txt` 仅识别到对白与部分标题/地点；我另把对话框左下区域 2x 放大 OCR 亦只读到对白）；人名中文由真实 DOM/`textContent`/`outerHTML` 与 `body.innerText`（`…【测试】克莱尔 【GT测试】你的妻子…`）证明，**不虚报 OCR 识别人名**。

### 2.2 选项（`.lu-choice__label` 普通 DOM，现有规则译出，真实点击成功）
- `round10-house` 首次见面对话结尾出现 choices：`Stay here. With you. | I don't know yet...`（seed-r9 未映射，故英文）。真实 CDP 鼠标点击第一个 choice 中心 `(912.5,614)`（`Input.dispatchMouseEvent` pressed/released），Clarie 回应 `Really? ...Then let's run Sunmeadow together…`，证明点击走原 `.lu-choice` 逻辑正常。
- `round10-claire`（seed-r10 映射 `Stay here. With you.→【GT测试】留在这里。和你在一起。`、`I don't know yet...→【GT测试】我还不知道……`）：真实 `choices` DOM：**`【GT测试】留在这里。和你在一起。 | 【GT测试】我还不知道……`**，`choicesCls="g lu-dialog__choices is-on is-armed"`；`choiceLabelHtml` 为 `<div class="lu-choice__label g tx fx-soft cjk" …>…</div>` 普通节点；**真实 zh OCR**（`round10-claire\attach-choices-1.ocr.zh.txt`）读到：
  - BOX `750,602,325,21`：`〖 测 试 〗 留 在 这 里 。 在 一 起 。`
  - BOX `750,642,227,21`：`〖 测 试 〗 我 还 不 知 道 “ ．`
  （OCR 轻微丢字/标点误读，以 DOM 为准。）
- 真实 CDP 鼠标点击第一个中文 choice 中心 `(912.5,614)`，随即推进到 Claire 下一句 `Really? ...Then let's run Sunmeadow together...`，再继续推进到多句直至首次对话结束，`flags` 出现 `met-claire`（见 `round10-chat2` HUD start flags `["intro","met-claire","helped:1"]`）。

### 2.3 只读字幕 overlay 在真实游戏对话中的回归（额外收获）
seed-r10 为首次见面的多句对白加入标记译文后，现有 task-122 只读 Shadow 覆盖层在真实 `.lu-dialog__text` 逐字 span 上生效，**不改原 span**；OCR 实证：
- `round10-claire\intro-speaker-1.ocr.zh.txt`：`TEXT=〖 GT 测 试 〗 伊 森 ？ ！ 真 的 是 你 吗 ？ 你 怎 么 没 告 诉 我 你 要 回 来 了 ？`（原英语 `Ethan?! Is that really you? Why didn't…` 同时存在于 `text` 字段）；
- `intro-speaker-2.ocr.zh.txt`：`…〖 GT 测 试 〗 我 “ “ “ 丢 了 工 作 ， 克 莱 尔 。 公 司 裁 掉 了 我 们 一 半 的 人 。`；
- `round10-claire` snapshots 记录每句 `overlay=["box:block:【GT测试】…"]`、原 `text` 英文完整保留；`_curtain` 该层随换句更新；line `They…` 未映射时 `overlay=none` 保留英文（如后续多句未入词典的行），与原行为一致。
- 标题/Continue/开局选择回归：`round10-house`/`round10-claire`/`round10-chat` 的 `r9-title` 截图 + OCR（`春春丸开发…0.38.2版/阳光牧场标题/感谢游玩/…由独立开发者制作…`）与 body（标题/选择标记中文）正常；真实点击 `【GT测试】继续游戏`→开局选择→Space→HUD/存档每次成功进入（除最后协调外的误选新旅程，见 §4）。游戏内存档选单显示 `继续游戏 Your House · 0:26:55`（即游戏自己保存了屋内进度）。

### 2.4 关闭/清理
- `round10-house` harness `result.json`：**PASS**（`gameGone=613ms, overlayGone=1140ms, mainForeground=1140ms, residualAfterExtra2s=[]`）。
- `round10-chat2` harness result：**PASS**（`gameGone=608ms, overlayGone=608ms, mainForeground=608ms, residual=[]`）。
- 其余探索轮在 lead 要求/重启时主动结束（部分无 harness result）；14:22:54 确认所有我方 Sunmeadow/app-r10 GTBox 进程已清空 `left=0`。

## 3. 未到达 ask：诚实边界与不合并决定

- **ask `.lu-dialog__ask-text` 仍未在真实游戏中出现/验证**。首次见面对话只有带 choices 的普通对白，没有 `ask` 字段；ask 预计在首次对话结束后再次与 Claire 交互 → `_claireMenu` choices（`Chat`/`Give a present`/`Never mind`，seed 已映射中文）→ 点 `Chat` → `_claireChat` → `Kh()` 的晨间对话（含 `ask` + replies）才出现。本轮**未完成**这一步：
  - 首次见面结束后，`round10-chat2` 试图从屋内入口 `(11,10.7)` 直线走向 Claire `(6.6,3.8)`，被屋内家具/隔断挡住（卡在 `(11.0,8.25)`，直线循环 70 步未达；只读 colliders 显示桌子/炉灶等阻挡），随后我写 `r10_path.mjs` 做只读 `tileMap.isWalkable`（含玩家 radius 0.28 半径检查）BFS 寻路（生成 12 个 waypoints 经 `(11,8.5)→(10.75,8.5)→(9,8.25)→(8.75,5.5)→…→(7,3.5)`），但首次 attach 时游戏尚在标题画面（脚本未先 login），误按 Space 进到新旅程 intro；之后重试 login 时，choice 屏的 3 秒等待/Space 默认选到了 `新的旅程`（疑似鼠标停在 y=602 的区域/选项时序导致），游戏开始新旅程并最终覆盖了隔离副本里的屋内 `met-claire` 存档（**正常游戏 UI/流程保存，不是我们改存档/内存/坐标**）；时间/stop 约定到达后未再重开，ask 没测到。
- 因此 **未修改 `RuntimeInjection.cs` 任何一行、未新增 ask Shadow 盒子、无产品改动**；task-122/124 现有 overlay 与 P1/P2 修复保持原样（本轮验证了现有 overlay 在真实对话上工作）。ask 的此前最小方案仍待后续：同一 `updateTypeOverlay` 增加 `.lu-dialog__ask-text` 目标 + 独立只读 Shadow 盒子 + `rect>0` 守卫 + `pointer-events:none`，不改原 span/点击/推进，真机 `ask` DOM+OCR+继续/关闭验证后再合并。
- toast 仍为 canvas 边界（task-133 结论，本轮无可用的新证据）。

## 4. 限制 / 未验

1. **说话人名 OCR**：zh OCR 未识别金色人名，仅 DOM/HTML 实证其中文；如验收必须有 OCR 文字，可后续改裁剪放大并指定 en/zh 双模型或人工看图，但不能用 OCR 缺字否定 DOM 已中文。
2. **ask 未真机验证/不合入**；Claire 菜单（Chat/Give a present/Never mind）也未点击过（只有首次见面选项点过）。
3. 最后 login 自动化误选 `新的旅程`，导致隔离副本的屋内 save 被新游戏覆盖；真实 H/其他副本/原件未触碰。后续若要重试 ask，需要从头 New Journey 重新走到 house（现在已有完整可复现路径：真实 WASD 经东侧楼梯→door prompt `Space 进入`→自动 first-meet→BFS 至 Claire），或使用独立干净隔离 home 避免污染已有 save；`r10_login.mjs` 还需修正 choice 稳定选择（明确点 `继续游戏` 项目或按 ArrowUp 后 Space，而非默认 Space）。
4. 本轮未重跑完整 intro 7 句/旁白（上轮已过；代码未改），但用首次见面对白的 overlay 中文 OCR 回归了真实对话覆盖层；未跑完整 `--selftest`（本轮无产品代码改动；HEAD a33dc0e 记录 Debug 1476/1476 为既有基线，非本轮实测；当前共享工作树还有并行代理的 `SelfTest.Injection.cs` 未提交改动，不属于本任务）。
5. 真实对话中未入词典的行仍保留英文原文、overlay 正确隐藏（如 `_claire` 后续多句），这是预期 safe fallback；完整7句+此首次见面行都要求词典有整句键。

## 5. 证据/工具索引

- 报告：`docs\evidence\electron-typerwriter4-2026-12-22.md`（本文件）。
- **主证据（进屋+首次见面）** `docs\evidence\electron-sunmeadow\round10-house\`：`r10-attach-result.json`（8 snapshots：`speaker=["【测试】克莱尔/【测试】伊森"]`、前段 `Your wife`、英文首见面 choices 及真实点击）；`attach-speaker-1/2.png/.ocr.zh.txt`、`attach-choices-1.png/.ocr.zh.txt`、`attach-before.*`；`r9-result.json`（含进入小屋前的 `routeDone` / 真实 WASD steps）；`result.json` PASS。
- **映射后中文说话人名/选项+overlay 中文 OCR** `docs\evidence\electron-sunmeadow\round10-claire\`：`r10-attach-result.json`（17 snapshots：`【测试】克莱尔/【测试】伊森`、title `【GT测试】你的妻子`、choices `【GT测试】留在这里…|【GT测试】我还不知道……`、overlay 中文；实际点击 choice 一次成功）；`attach-before.png/.ocr.zh.txt`、`attach-speaker-1/2.png/.ocr.zh.txt`、`attach-choices-1.png/.ocr.zh.txt`、`intro-speaker-1/2.*`、`intro-choices-1.*`、`r9-title.*`、`r9-hud-start.*`、`r9-result.json`、`result.json`。
- 探索/寻路/证据：`round10-discover\`（失败启动记录）、`round10-chat\`、`round10-chat2\`（`flags=["intro","met-claire","helped:1"]`、屋内 `__ranch`/colliders/步行 steps；harness PASS）、`round10-ask*\`（login/寻路调试；未得到 ask；明确不作为 ask 证据）。
- 工具（`tools\compat-electron-sunmeadow\`）：`r10_agent.mjs`（r9 持久 CDP 控制器+waypoints/r10_tail）、`r10_nav.js`/`r10_tail.js`、`r10_attach.mjs`（attach 已开对话+OCR+点击；本轮成功抓首次见面）、`r10_path.mjs`（只读 tileMap BFS 屋内寻路）、`r10_login.mjs`、`r10_probe_house.mjs`、`seed-r10.project.json`（首次见面首选对白/选项/头衔标记中文映射）、`round10-*-node.log`/`round10-*-attach.log`、`build-r10.log`；只读 `work-asar\r9_js\game-DadOw2v6.js`、`work-asar\r8\...farm.json/house.json`、`work-asar\r10_*.py`。
- 源码：本轮唯一对 `src` 的改动为无（`git diff` 中没有本任务对 RuntimeInjection/ElectronAdapter/Electron*/SelfTest* 的编辑；并行代理的 SelfTest.Injection.cs 改动不属于本任务）。H 安装版、原件、真实数据未触碰；未 commit/push/Release/签名/改版本。
