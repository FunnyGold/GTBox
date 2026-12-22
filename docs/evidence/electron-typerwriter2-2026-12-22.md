# Luminati 说话人名 / ask / 选项 / 按钮 / toast DOM 调查与扩展边界（2026-12-22，task-133 / H1.87.30）

**结论先行：本轮不合并任何试验性产品代码。** 已重新加载并遵循 `skill ponytail`（full）。按任务要求“验证不足/风险大不合并试验代码，只报告边界与建议”：只读 JS 分析已明确各类 DOM 结构与生命周期，且本轮真实跑到保存的 HUD 世界（隔离 Debug `app-r7`，含 task-122 只读字幕层 + P1/P2 修复）；但**未能在本轮真机走到带说话人名/ask/choices 的对话实例**（多次 Continue/开局选择→加载时序与 CDP Eval 超时/焦点竞争，详见 §3），因此：
- 不新增/不修改 `RuntimeInjection.cs`、`ElectronAdapter.cs`、`Electron*.cs`、`SelfTest*`（`git diff` 对这些文件无本轮改动；task-122 的字幕层原样保留）；
- 未跑完整 selftest（无产品代码变化；HEAD e73a322 的共享基线为 **1475/1475**，由提交说明/上轮记录给出，本轮未实测，不冒充实测）；
- 报告后续可安全实施的最小 ask 覆盖方案与必须补的真机验证清单。

## 1. 只读 JS 分析（engine-BEE8ngog.js；隔离 asar 副本 `new-electron\work-asar\r6`）

| 类别 | DOM/生命周期（源码位置与行为） | 现状与判断 |
|---|---|---|
| **说话人名** `.lu-dialog__speaker`（在 `.lu-dialog__name` 内，另有 `.lu-dialog__title`） | `_setSpeaker(e)`：`this._speakerEl.textContent=e||''; this._nameEl.classList.toggle('is-empty',!e)`；`_layout` 中 `d.textContent!==O.shown&&(d.textContent=O.shown)`、`f.textContent=O.title`/`f.hidden=!O.title`。**普通文本节点**，非逐字 span；切换行 `_setLine` 重新设置 textContent。 | **现有 `applyNode`/MutationObserver 已覆盖（结构上）**：只要是普通英文 textContent 且词典含实际渲染的显示名（`O.shown`，可能大小写/头衔与原始名不同），无需新代码。本轮未完成真机 DOM/OCR 对照（见 §3）；Round6 `round6-advance` 真机曾见 body 中显示 `Ethan`，当时测试种子未映射姓名，故仅确认 DOM 存在。 |
| **对话选项** `.lu-choice` → `.lu-choice__label` | `_buildChoices(e)`：清空旧 `.lu-choice`（`remove()`），对每个选项创建 `<li class="g lu-choice"><div class="lu-choice__label">`，`i.textContent=e`；随后 `_layoutChoices()` 定位，`_activateChoices` 加 `is-on`/`is-armed` 类；点击/键盘 `_selectChoice` 仍走原 `.lu-choice` 事件。**普通文本节点**，无逐字 span；每次 `_finishLine` 仅为带 choices 的行重建，切换选项仅切 class。 | **现有 `applyNode`/MutationObserver 已覆盖（结构上）**：新增的 `<li>` 子树的 textNode 会被 `walk(added)` 译；选项 label 是整节点，不是逐字 span。**不应**对选项做 Shadow overlay（会挡住可点击 label；且 `pointer-events:none` 覆盖层虽不拦截点击，但标签文字本身已可译，无需重复）。本轮未到达实际选项，真机点击/键盘选择与译文未验。 |
| **ask 提问文本** `.lu-dialog__ask-text` | `_buildText(e,t)`：`_buildInto(this._textEl,e); _nSpeech=_glyphs.length; _buildInto(this._askEl,t);` —— 与主对话共用 `_buildInto`：每个非空格/非 `{}`/非 ` / ` 字符创建 `span.lu-c`（词包 `.lu-w`、空格为文本节点、` / ` 为 `<br>`），全部 `appendChild` 到 `.lu-dialog__ask-text`；`_revealNext`/`_completeLine` 只加 `is-on`；`_askShown()` 检查 `_glyphs` 中 `_nSpeech` 之后的 glyph 是否存在 `el`（ask 的 span 一经创建就存在）。`_layout` 在 ask 存在时给 `_askEl` 定位，无 ask 时 rect 为 `0,149,0,0`。 | **当前未覆盖**：现有只读 overlay 只选 `.lu-dialog__text`；逐节点 `applyNode` 对 ask 的每个单字符 span 只会逐字查词典（几乎必 miss）。这是**与 task-122 旁白完全同构的安全扩展候选**（只读 Shadow 覆盖 `.lu-dialog__ask-text`）。**本轮未合并**：尚未真机看到实际 ask 渲染与推进，需要先取得至少一个真实 ask 对话现场。 |
| **toast** `.lu-toast` | `toast(e,t,{kind})`：创建 `<div class="lu-toast ...">`，不设文本；`_layoutToasts` 计算尺寸/位置；`_renderToast(e,t,n)` 先 `e.replaceChildren()`，再在元素内创建/绘制 `lu-toast__plate`、`lu-toast__glyph`/`lu-toast__gem`、`lu-toast__text`/`lu-toast__key`（全部是 **canvas**，通过 `Ut`/`U`/`W`/`H` 用 2D 上下文画字）。外层 `.lu-toast` 的 `textContent/innerText` 为空，只有 canvas 像素。 | **DOM 只读方案不可安全覆盖**：`toast(e)` 只把文本存入 `_toastSpecs`（JS Map，闭包私有，不在 DOM/全局），outer HTML 没有原文可查词典；只读 overlay 无法知道该显示什么译文；若读私有内存/改游戏 JS/Canvas 则超出只读边界且回归风险大。**不合并试验代码；如实列边界**。可行方向（未做）：在游戏侧/i18n 层做 toast 文案替换或官方本地化；或用 OCR/图像翻译（成本高、不属于本轮 DOM 方案）。 |
| 按钮 `.lu-dialog__next` / 标题页按钮 | 标题页 `Dev Tools`/`Graphics` 等是普通 `<button>` 文本节点：Round4/5 已真机 DOM+OCR 译出中文（seed-r5/r6/r7 实证）。对话 next 箭头 `.lu-dialog__next` 是 `role=img` 图形/箭头，无文本需译（`aria-label` 由现有 `applyAttr` 处理，词典命中时生效）。选项按钮实际是 `<li class="lu-choice">` + `.lu-choice__label` 普通文本（见上）。 | 标题/菜单按钮无需新规则；对话 next 无文字；选项已由普通 DOM 规则覆盖（结构上）。 |

**引擎内其他相关事实**：
- 名字/头衔、选项 label 均为 `textContent` 普通文本节点，不带每字 `<span class="lu-c">`；`lu-c` 仅出现在 `_buildInto` 构建的 `_textEl`（旁白/对白正文）与 `_askEl`（ask）。
- 侧栏 `Ga`/其他 UI（背包、商店、calendar 等）多为 canvas 绘制（源码有大量 `C(n,...,...)`/`canvas` 文本绘制），不属于 DOM 方案能直接覆盖范围；但标题/菜单等 DOM 按钮仍可正常译。
- 本轮对 `electron-sunmeadow` 的只读提取仍用原有种子 `seed-r8-explore.project.json`（在 seed-r6 基础上加 `Ethan→【测试】伊森`、`Claire→【测试】克莱尔`、`farmer→【测试】农夫`、`Go inside the house — Claire is there.→【GT测试】进屋去吧——克莱尔在里面。`、`Go inside the house and meet Claire.→【GT测试】进屋去见克莱尔。`）；仅用于验证准备，未改任何游戏文件。

## 2. 若后续继续：ask 的最小安全扩展设计（**未合入，仅方案**）

若需扩展（先要真机看到 ask 现场后再实施）：
- 在现有 `updateTypeOverlay()`（`RuntimeInjection.cs`）中，把目标容器从单一 `.lu-dialog__text` 扩展为同一已打开对话内的 `.lu-dialog__text` 与 `.lu-dialog__ask-text`（同一套 `dict[norm(innerText)]` 整句精确查、独立只读 Shadow 盒子、`pointer-events:none`）。
- 因 ask 在无 ask 时 `.lu-dialog__ask-text` rect 为 0 / text 为空，命中条件增加：元素 rect 有正宽高（或至少内有完整文本且可见）才显示，且消失时隐藏；不能改原 span/class/`_glyphs`/`_revealed`/`_askShown`，不能拦截点击或键盘；禁用/重启用/Dispose 与现有 `typeBox` 一致清理。
- 预计需新增 1 个 Shadow 盒子或复用容器（建议独立盒子定位到 ask rect，避免覆盖 speech 文本）；仅在真实 ask/choices 截图与推进验证通过后合并。
- 本轮**没有**实施该扩展，以免把未经过真实 ask 对话 DOM+OCR+推进验证的代码合并；也不对 toast（canvas）或选项（普通 DOM 已覆盖）加无谓规则。

## 3. 本轮真实运行与证据（all isolated Debug `app-r7` / `seed-r8-explore`；独立 data）

- **`round8-live`（成功到达保存的 HUD 世界）**：标题→真实点击 `继续游戏`→开局选择（`新的旅程` 等 body 全中文标记）→真实 Space→HUD。`r8-live-result.json`：`choiceReady=True`；`__ranch.state` flags=`intro`、day=1、hour=8、gold=100、stamina=100；`gamePrim.playerName=Ethan`、`region=Sunmeadow Ranch`、`source=campaigns/sunmeadow-ranch/levels/farm.json`、`mode=play`；HUD body=`【GT测试】阳光牧场 | 【GT测试】你的农场 | 08:00 | 清晨 | 操作 | WASD | 移动 | …`。说明：这是 **intro 之后/前? flags 只有 `intro`、未含 `met-claire`** 的保存点，HUD 目标为 `Go inside the house and meet Claire`；玩家位置（后续只读 query：x≈22.5,z≈27.5，farm spawn 为 22.5,35.2）离 Clarie 较远，需要真实 WASD 走约 21 个单位。
- **`round8-explore`（标题/choice 正常，但不计为世界证据）**：真实点击 Continue 后因脚本等待 choice 过短（600ms）且未确认，18 个采样大多停留开局选择页；OCR/body 仅验证标题/选择界面中文（`试回到农场，回到她的身边/继续游戏/新的旅程/【GT测试】春春丸开发…/画面设置/开发者工具`），**未进入 intro/未捕获说话人名或 toast**，不能用于本轮 UI 结论。harness result PASS 仅指 WM_CLOSE 正常（gameGone=1619ms, residual=[]）。
- **导航尝试均失败/超时（不作为 UI 证据）**：`round8-state`、`round8-nav`、`round8-nav2`、`round8-nav3`、`round8-claire`、`round8-claire2`：主要因 Continue→choice→Space 后世界加载/重负载期间 `Eval` 1500–1800ms 超时返回空（或 `GetPos` 在 `__ranch` 尚未就绪时只取一次），及最后 `round8-claire2` 的 Continue 点击在焦点竞争下未生效（choiceReady=False），自动化未走到 Claire。`round8-claire` harness gameGone=1174ms/residual=[]；`round8-claire2` 结束时无 result.json（进程无残留）。
- **只读关卡 JSON（隔离 asar 提取到 `work-asar\r8\...levels\farm.json` / `house.json`）定位后续路径**：`farm.json` spawn `(22.5,35.2,facing up)`；farmhouse 在 `(10,6.4)`，门出口 `door_house` 区域 `x 9.1–10.9, z 8.5–9.7, to:"house", mode:"use", label:"Enter"`；**Claire 在 farm 的 `claire_farm` NPC `(10,10.8)`（房屋台阶外）**，house 内另有 claire `(7.4,3.9)`。因此后续自动化可目标 `(10,11.4)` 走到 Claire 旁边按 Space（避免走进 z<9.7 的门区），自动触发 `_meetClaire` 对话；对话后 `_claireMenu` 的 choices 包含 `Chat`/`Give a present`/`Never mind`（源码），可用于验证普通选项翻译与 ask。
- 本轮**未取得**：实际说话人名译文 DOM/OCR、实际 ask DOM/OCR、实际 choices DOM/点击、"喊人/Claire 对话推进"验证；这些均由 §1 源码结构推断为现有 DOM/未覆盖，但按任务要求不冒充已验。
- 未改任何生产代码、未 commit/push/Release/签名/改版本、未动 H 安装与真实数据；仅新增 `tools\compat-electron-sunmeadow\round8-*.ps1`、`seed-r8-explore.*` 与 `docs\evidence\electron-sunmeadow\round8-*\` 证据。

## 4. 建议下一步（供 1.87.31+）

1. 先补一个**稳定的真机到 Claire 流程**：加载现有 save HUD 后不要依赖 `Eval` 短超时；用只读 `window.__ranch.game.player.position` 轮询（等 `__ranch` 非空再继续），真实 WASD 校准后按坐标走向 `(10,11.4)`；按 Space 触发 `_meetClaire`，记录 `speaker/name/title` DOM 与 OCR。
2. 确认 `speaker/title` 是普通 textContent 后，只需在测试种子加入实际显示名（例如 `Ethan`/`Claire` 及 title）验证现有 `applyNode` 即可，无需新 overlay；确认 choices label 普通 text 可现有 DOM 译出（需加 `Chat`/`Give a present`/`Never mind` 等种子键），并验证真实鼠标点击/键盘选择后仍正常推进。
3. 若同时捕获到 ask：按 §2 扩展只读 Shadow 盒子并用真实 CDP DOM+PrintWindow OCR+Space/点击推进验证，然后再合并；toast 属 canvas 绘制，保持边界/走游戏本地化或 OCR 方向，不在 DOM 覆盖层里硬做。

## 5. 证据索引

- 报告：`docs\evidence\electron-typerwriter2-2026-12-22.md`（本文件）。
- 只读 JS 分析脚本/结果：`new-electron\work-asar\r8_ui.py`、`r8_ui2.py`、`r8_toast.py`、`r8_ask.py`、`r8_farm.py`（基于 `work-asar\r6\engine-BEE8ngog.js` 隔离只读提取），关卡 JSON 提取在 `new-electron\work-asar\r8\`。
- 真实运行证据：`docs\evidence\electron-sunmeadow\round8-live\`（`r8-live-result.json`、`result.json`）；`round8-explore\`（标题/choice OCR 与无效采样说明）；各导航尝试目录 `round8-nav*\`、`round8-claire*\`（仅时序尝试，不作为 UI 验收）。
- 工具：`tools\compat-electron-sunmeadow\round8-explore.ps1`、`round8-live.ps1`、`round8-state.ps1`、`round8-navigate.ps1`、`round8-claire.ps1`、`round8-claire-attach.ps1`、`seed-r8-explore.project.json`/`.map.json`、`*-out.log`。
- 生产代码：本轮无改动（`git diff -- src/GTBox.Core/Runtime/RuntimeInjection.cs src/GTBox.Core/Engines/ElectronAdapter.cs src/GTBox.Core/Runtime/Electron*.cs src/GTBox.App/SelfTest*.cs` 无本轮内容；task-122/124 已有改动保持原样）。selftest 本轮未运行；共享树 HEAD e73a322 基线 1475/1475（非本轮实测）。
