# R119 Sunmeadow 真实存档隔离验证：非空物品详情与动态文本（H 1.87.86）

- 时间：2026-12-26 04:27–05:10（北京时间）；执行：coverage-items-dialogue-dev
- 约束：只读真实仓库/真实安装/真实游戏目录；不 bump/commit/push；不改产品源码；写作用域仅 audit `r119-items-dialogue`、repo `tools/compat-electron-sunmeadow/evidence/r119-items-dialogue/`、本报告。
- 结论先行：
  1. **真实用户存档副本已加载成功**（存档在 `%APPDATA%\Sunmeadow Ranch\Local Storage\leveldb`，不是游戏目录文件）：`继续游戏 你的住宅 · 0:07:22`，周一·春季1 13:52、100 G、100% 体力、背包 **0/10（bag=[]）**、种子 `turnip×6, potato×4`。真实档未带任何背包物品。
  2. 为验证非空物品 UI，**仅在隔离副本中受控 CDP 注入 6 个物品到 `__ranch.state.bag` 并调用 `R.save()`**，随后走真实游戏 `R._bag()`/真实键盘 `d` 切换 6 个选中项、读取真实 `.lu-ranch-bag` DOM 文本与 H stats。**这是受控 state 注入，不是正常游玩获得物品**；未写真实存档/真实 userdata/游戏目录。
  3. **非空物品详情 6/6 描述均中文**：`可烹饪、赠送或出售`、`食用:体力 +5 · 可烹饪、赠送或出售`、`21小时后变质`、`变质：不可食用或烹饪`、`烹饪食材`、`食用:体力 +15 · 克莱尔爱家常菜`；复合分段（` · `）与动态倒计时均命中。残英文：**物品名 `Egg`**（`Egg ×1 · 售价5G`，实机未译、抽取词典未见裸 `Egg`）；另有中英混排格式小瑕疵 `售价5G`/`食用:体力`。
  4. 真实空背包（project 16829/16829，H 启动时控制台明示）下，快速背包 `_bag()` 的三行动态对话整体英文未译：`Bag (0/10 kinds) · Windmill feed: 5 sacks, 0 bales` / `Seeds: Turnip ×6, Potato ×4` / `Your bag is empty.`；HUD 帆布任务目标显示为截断英文 `▶ Introduce yourself: shopkeepers, the ma…`。原因见第 5 节（不是旧工程/未注入；是整段组合串与逐字 span 的运行时路径 + 截断锚定问题）。
  5. **人物对话本体（NPC/晨报）未在真机到达**，不宣称已验；本报告只给出实际看到的动态 HUD 任务目标 + 背包 `_say` 动态对话 + 物品运行时描述，并列出未验候选/原因。

## 1. 环境、真实来源与隔离

| 项 | 值 |
|---|---|
| 仓库 | `H:\File\DeepSeek\GTBox` HEAD `78de9a86`（未改动产品源码，未 commit/push/bump） |
| H 真实安装 | `H:\Game\Other\GTBox\GTBox.exe` `1.87.86+8aac7262c70084a7e9e85d35fb3026373a2b4108`，SHA256 `2AD9633C57B93D632A7888F444A4E387F3D2D94E3F06D5AB7A0A12B591D07A51`（我是复制 r118 的隔离 GTB_DATA_DIR 启动） |
| 真实游戏 | `E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe`（0.38.2 / Electron 33.4.11，exe 2026-12-21） |
| 真实用户存档位置 | `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch\Local Storage\leveldb`（Chromium LocalStorage；最后写入 2026-12-22 20:25:36）。游戏目录只有 `resources\app.asar`，无散落存档文件 |
| 隔离 audit 根 | `H:\File\DeepSeek\gtbox-audit-20261224\r119-items-dialogue\work\`：`data` 从 r118 的隔离 GTB_DATA_DIR 复制；`home\AppData\Roaming\Sunmeadow Ranch` 是真实 Roaming 目录的整目录复制；`home\AppData\Local`、`home\Temp` 独立 |
| 启动环境 | `GTB_DATA_DIR=…\r119-items-dialogue\work\data`；`APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE` 指向 `…\work\home`；H 界面真实鼠标点选 `Sunmeadow Ranch-win32-x64` → `运行方式…` → `启动游戏后附加运行` → `以所选方式运行`；日志见 `evidence/events.log`、`console-launch*.txt` |
| 真实原件未写 | 启动前/后对真实 `Local Storage\leveldb` 8 个文件逐一 SHA256，**完全一致**（`evidence/real-save-source-before.sha256.txt`；AFTER 核对输出已连同报告留存）。游戏目录 gtbproj 的 mtime 变化由其他翻译代理写入，非我写入 |

### 并发工程版本说明（重要）
- 04:35:24 启动的 H1.87.86（PID 14896，game 18756，port 62581）控制台真实输出：`自动读取：Sunmeadow Ranch-win32-x64.zh-CN.gtbproj · 16829/16829`。空背包对话证据全部来自这一轮。
- 04:58:31 我重新启动的 H1.87.86（PID 5896，game 13184，port 49958）输出：`… · 16843/16843`；同时 `Sunmeadow Ranch-win32-x64.zh-CN.gtbproj` mtime 变为 04:53:52、大小 9,994,100。**16829→16843 由其他同事并发更新**（非我改），物品详情 6 项证据来自 16843 这一轮。两轮 H 都是真实安装的 1.87.86；不把 16843 的修复回算到 16829。
- 两轮 `window.__gtboxStats().scriptVersion` 均 `p0-3`，`installed=true, enabled=true`，`__gtboxDict` 键数 4986。

## 2. 真实存档内容（只读副本，受控注入前）

真实存档 localStorage 键：`luminati.ranch.sunmeadow-ranch`（v3）、`luminati.campaign.sunmeadow-ranch`、`luminati.campaign.sunmeadow-ranch.prev`、`luminati.lang=zh`。

载入菜单真实文本：`继续游戏 / 你的住宅 · 0:07:22 / 新的旅程`。载入后真实 HUD：`你的住宅 / 暖阳草甸牧场 / 13:52 正午 / 周一 · 春季 1 / 晴朗 / 100 G / 体力 100% / 饲料 5/0 背包 0/10 / 水量 0/12`。

`state`（`evidence/08-save-state.json`）：
- `day=1, hour=14.539362226, gold=100, stamina=100, feed=0`
- `bag=[]`
- `seeds={turnip:6, potato:4}`
- `storage=[salt:0, sugar:0, flour:0, oil:0, egg:0, egg:0]`（全部 q=0）；`warehouse` 5× chickenFeed q=0
- `animals`: chicken-1 `Pip` love 2.6 petted；chicken-2 `Daisy` love 2.6 petted
- `flags=["intro","met-claire","helped:1"]`；`wife={love:6.3, talked:true, gifted:false, bedtime:22.5, heard:["h-city"]}`
- `tools.lv` 全 0；`life.owned=[]`
- 结论：这是真实已游玩档（7 小时 22 分），但进度很早、背包空；没有现成带物品的真实档。种子属于独立种子袋 `state.seeds`，不是背包物品。

## 3. 真实到达的界面与实测

### 3.1 第 1 轮（H 14896 / game 18756 / project 16829 / 04:35–04:43）
1. 标题欢迎层 `继续` → 存档菜单（真实鼠标 CDP click），`继续游戏` 载入成功 → 真实游戏 HUD（你的住宅、13:52、背包 0/10）。截图 `evidence/04-bag.png`；快照 `00-first.json`、`01-continue.json`、`02-load-save.json`。
2. 真实 CDP 键盘 `I` 打开空背包：出现真实 `DIV.lu-dialog.lu-stage.is-open` 内的 `DIV.lu-dialog__text`（逐字 `SPAN.lu-c.is-on`）。真实 DOM 正文（`evidence/03-bag-I-body.txt` 末尾 / `04-bag-snap.json` dialogs）：
```
Bag (0/10 kinds) · Windmill feed: 5 sacks, 0 bales
Seeds: Turnip ×6, Potato ×4
Your bag is empty.
```
同时 HUD 静态操作提示已是中文：`操作/WASD/移动/Shift（轻按）/奔跑/Space/交谈／查看/F/进入/选择回答/Q E/旋转镜头/Z X/缩放（或滚轮）/N Tab/世界地图/B 日志/I 背包/O 存档 / 读档/C 日历/K 狩猎图鉴/P 拍照模式/M 音乐/调试面板/H 隐藏操作说明`；HUD 底部任务目标仍英文：`▶ Introduce yourself: shopkeepers, the ma…`。CF（Ctrl 等）按键名 `WASD/Shift/Space/Tab/Esc` 按策略保留，不计缺失。
3. 第一轮 H 自己的 `__gtboxStats()`（04:38，body 打开空背包后，`evidence/03-bag-I.json`）：
```
installed=true enabled=true scriptVersion=p0-3
hits=86 sentenceHits=0 subHits=0 attrHits=2 uiHits=2 decoratedHits=1 fragmentHits=18 compositeHits=0
templateHits=3 templateMisses=2810 looked=2449 misses=2345 missTotal=197 enNodes=165 enHits=25
canvasHits=0 canvasMisses=167 canvasCalls=569 canvasMeasureHits=14 canvasHookInstalled=true
typewriterHits=0 typewriterOverlay=false
```
`topMisses` 相关条目（同文件；key 名除外）：`Space 71, WASD 23, Tab 23, Shift 16, Esc 16, EN 9`；`▶ Introduce yourself: shopkeepers, the ma…` count 3；`▶ Introduce yourself: shopkeepers, the mayor and the doctor…` count 2；`…the mayor and the…` 2；`…the mayor and…` 2；`…the mayor…` 2；`▶ Introduce yourself: shopkeepers, the mayor and the doctor (0/9).…` count 1 及逐级少 1–2 字符的截断变体；`1 · Hoe (not owned)` 等 hotbar `attr-title`。无关的 `Your bag is empty.` 未作为整句出现在 topMisses（因为逐字 span 不产生整句文本节点查询），但真实 DOM 显示英文（见上）。
4. HUD 帆布任务目标实测（同一轮快照）：`▶ Introduce yourself: shopkeepers, the ma…`（canvas-measure 多宽度截断，见 `topMisses`）。

### 3.2 第 2 轮（H 5896 / game 13184 / project 16843 / 04:58–05:10）
- 04:58 启动加载 16843/16843；真实存档副本再次显示 `继续游戏 你的住宅 · 0:07:22`（验证真实档可重复加载）。
- **受控 state 注入**（仅隔离副本、仅此轮）：在 `window.__ranch.state.bag` push 六项 `[{id:'turnip',q:0},{id:'egg',q:0},{id:'flour',q:0},{id:'friedEgg',q:0},{id:'venison',q:0},{id:'spoiledMeat',q:0}]`，并调用 `R.save()`；`evidence/12-inject-result.json` 记录 before=0 after=6，`persistedBag=6`。随后用真实鼠标点击存档槽 `(792,533)` 载入，真实 HUD 显示 `背包 6/10`（证明状态在隔离存档内生效），`其余 HUD 周一春1/100 G/体力100% 正常`。
- 打开方式：真实 CDP `I` 也触发过背包窗口（`19-bag-filled-sel0.json` 中 `.lu-ranch-bag` 已渲染中文 `背包 6/10…Egg ×1 · 售价5G / 可烹饪、赠送或出售…`）；为稳定保持窗口，随后调用游戏自身真实 UI 方法 `window.__ranch._bag()`（真实 `.lu-ranch-bag` 窗口，非伪造 DOM；见 `25-bag-item0.json` `bagwin.isOpen=true`、`dialogs` 中 `DIV.lu-ranch-bag g grp 440×272 canv=18`）。用真实键盘 `d` 事件逐项切换选中项（sel 0→5），每项读取 `.lu-ranch-bag` 的 `innerText`（真实 DOM 文本层，逐项与 H stats 同步），并保存截图 `25..30-bag-item*.png`。

#### 非空物品详情真实 DOM（project 16843，H 5896）
| sel | 注入物品 id | 真实背包文本（标题行 / 描述行） | 判定 | stats 增量（相对上一项） |
|---|---|---|---|---|
| 0 | `egg` | `Egg ×1 · 售价5G` / `可烹饪、赠送或出售` | 描述中文；**物品名 Egg 残英文** | hits 90→94, templateHits 5→7, fragmentHits 20→22, compositeHits 0 |
| 1 | `turnip` | `芜菁 ×1 · 售价6G` / `食用:体力 +5 · 可烹饪、赠送或出售` | 全中文；**两段复合模板**命中 | hits 94→98, templateHits 7→9, fragmentHits 22→24, **compositeHits 0→2** |
| 2 | `venison` | `鹿肉 ×1 · 售价28G` / `21小时后变质` | 全中文；**动态倒计时**（RanchSystem `Rr/zr` 运行时变质提示） | hits 98→102, templateHits 9→13, fragmentHits 24→26, compositeHits 2 |
| 3 | `spoiledMeat` | `变质的肉 ×1 · 售价1G` / `变质：不可食用或烹饪` | 全中文；特殊坏肉描述 | hits 102→106, templateHits 13→15, fragmentHits 26→28 |
| 4 | `flour` | `面粉 ×1 · 售价2G` / `烹饪食材` | 全中文；staple 短语 | hits 106→110, templateHits 15→17, fragmentHits 28→30 |
| 5 | `friedEgg` | `煎蛋 ×1 · 售价12G` / `食用:体力 +15 · 克莱尔爱家常菜` | 全中文；**两段复合模板**命中 | hits 110→114, templateHits 17→19, fragmentHits 30→32, **compositeHits 2→4** |

- 每项共同行：`空格：吃掉 / I：扔掉 / Esc：关闭`（中文）；`背包 6/10`、`100 G`；六个格子的数量 `1` 各一行。
- 第 0 项（`25-bag-item0.json`）完整相关 stats：`hits=94 templateHits=7 templateMisses=3532 uiHits=2 fragmentHits=22 compositeHits=0 looked=2804 misses=2701 missTotal=302 canvasHits=0 canvasMisses=201 canvasCalls=703 canvasMeasureHits=22 typewriterHits=0 typewriterOverlay=false`；第 5 项（`30-bag-item5.json`）：`hits=114 templateHits=19 templateMisses=3610 looked=2871 misses=2748 missTotal=302 uiHits=2 fragmentHits=32 compositeHits=4 canvasHits=0 canvasMisses=206 canvasCalls=758 canvasMeasureHits=42 typewriterHits=0 typewriterOverlay=false`。打开已填充背包初始（`19-bag-filled-sel0.json`）：`hits=90 templateHits=5 templateMisses=3117 looked=2590 misses=2491 missTotal=302 canvasMisses=200 canvasCalls=692 canvasMeasureHits=18`。
- 说明：`.lu-ranch-bag` 是 canvas 帧 + 真实 DOM 文本层（innerText 读取到译好的中文）；`canvasHits=0` 不代表失败（文字走 DOM 文本层/模板翻译，`templateHits` 与 `compositeHits` 真实递增，且每一行文本是实际显示层 innerText）。
- **未命中/未覆盖**：
  - `Egg` 物品名仍英文：`Egg ×1 · 售价5G`。16843 运行时 `__gtboxDict` 抽取到的相关键有 `Egg Nog`/`Egg Incubator`/`Fried Egg`/`Good Egg`/`Golden Egg` 等，**抽取条目中未见裸键 `Egg`**（未导出全量词典逐键穷举；实机现象是该名未译）；物品名走 `Rt()` 的 `D.egg.names[0]='Egg'`，无对应项。是否应译为“鸡蛋”由产品/翻译侧决定；本报告只记录事实。
  - `venison` 选中时显示的是 `21小时后变质`（运行时 `Rr(e,e.bag,id,q)` 非空走 `zr(r)`），**不是** `pi('venison')` 的 `cook it · keep it in the cold cellar`；因此“可烹饪 · 可冷藏在地窖”译文（已存在于 16843 dict）在本轮 UI 未实际到达。同理 `dress it at the butcher's table`（carcass）未在真机到达。
  - ASCII 冒号/无空格小瑕疵：`售价5G`、`食用:体力 +5`、`空格：…`；属文案规范，不影响中文完整性判定。
  - `Egg` 看似也有 16829 词典缺口；`食用:体力 +5` 的 `食用:` 译文在 16843 已存在，是否 16829 已存在未单测（不在本轮结论范围）。

## 4. 动态对话/提示验证范围（如实）

- **到达的真实动态文本**：
  1. 空背包 `_bag()` 的 `_say` 多行对话（DOM `.lu-dialog__text` 逐字 span）：三行全英文，见 3.1。它是系统动态组合串（`Bag (N/10 kinds) · Windmill feed: N sacks, M bales\nSeeds: …\nYour bag is empty.`），不是静态句子。
  2. HUD 帆布任务目标：`▶ Introduce yourself: shopkeepers, the mayor and the doctor (0/9).` 在真实存档下被绘制为不同截断长度 + `…` 的英文（topMisses 见 3.1）；第一轮全程未中文。
  3. 非空物品背包的运行时描述（第 3.2 节）：`食用:体力 +5 · 可烹饪、赠送或出售`、`21小时后变质`、`食用:体力 +15 · 克莱尔爱家常菜` 等复合分段全部中文（16843）。
- **未到达**：任何真实 NPC（Claire/村长/医生/店主等）的当面逐字对话、选项、晨报、`_ask/_claire` 分支。真实档人在自宅，`flags=["intro","met-claire","helped:1"]`、`wife.heard=["h-city"]`；未通过 WASD 走到 NPC/触发对话（时间用于找带物品真实档与稳定采样，且外部多次结束进程）。
- **未验原因**：①真实档背包空、进度早；②人物对话需要实际移动/交互或受控调用 `_claire/_ask`，本轮未做（避免伪造）；③并发进程被外部结束 2 次，最后稳定窗口只够完成物品绘制。**不能**从 H 词典含译句推断对白已全中文。
- **源码/词典候选（未真机验证，仅供后续）**：
  - 普通整句人物台词在 16843 `__gtboxDict` 有中文，例如 `Morning, love... I'm sorry, there's nothing to cook. The pantry's empty.` → `早上好，亲爱的……对不起，没东西可做了。食品储藏柜空了。`；`Hm? Oh, don't mind me. Just asking the turnips how they are getting on.` → `嗯？哦，别管我。我只是在问问芜菁们近来过得怎么样。`；`Don't forget — be home at five today! Jack the courier comes to the stash, and I want to introduce you two.` 等（`evidence/31-dict-16843.txt`）。
  - 动态/长段对白风险：`r18_injection.js`（repo `tools/compat-electron-sunmeadow/`，同套注入实现）第 377–379 行注释写明逐字 `.lu-dialog__text` 的只读字幕覆盖是 shortcut：“只覆盖 Luminati 已打开对话框正文 `.lu-dialog__text` 的整句（不做 ask 文本/选项/动态未收录台词）”；第 412–420 行 `updateTypeOverlay()` 用 `const raw=(el.innerText||el.textContent||'').trim(); const key=norm(raw); const h=key?dict[key]:undefined; if(!h){hideTypeOverlay();return;}`。因此**整段 typewriter 文本只要不是完整一个 dict key（含多行/动态数值/选项）就整段不显示译文**，与空背包 `_bag` 对话实测完全一致。候选高风险：带 `_claire` 动态句、带 `{Stamina +N%}` 的 toast、`_ask` 选项正文、多句合并的晨报/提示（RanchSystem `line 71 col ~67172` 起 breakfast/overtime `_claire([...])` 等）。
  - `r18_injection.js` 为 repo 现有实现，非我从 H1.87.86 二进制提取；仅作机制解释的旁证，实测依据是 stats 的 `typewriterHits=0/typewriterOverlay=false` + 真实 DOM 英文。

## 5. 关键分析：为何 16829 下 `Bag/Your bag is empty.` 英文、而 r118 报空背包中文

1. **确实加载最新工程（不是旧工程/缓存/未注入）**：04:35:24 的 H 控制台 `LibraryTranslationFileStatusText=自动读取：… · 16829/16829`；`work\data\logs\gtbox-20261226.log` 04:35:19 `列表只显示前 3000 条（当前筛选共 16829 条）`。运行时 `__gtboxStats()` `installed=true enabled=true scriptVersion=p0-3 hits` 随交互从 79→81→86 增长；HUD 静态提示已中文。若注入未生效，这些不会出现。`__gtboxDict` 在 16829 时已有 4986 键且确有 `Your bag is empty. → 你的背包是空的。`（实取于 `05-runtime-probe.json`），不是该句没译。16843 后物品详情新词命中，说明注入了更新后的项目。
2. **r118 的中文“空背包”来自另一个界面**：r118 打开的是日志/物品 tab 的静态 DOM（`你的背包是空的。你找到的和获赠的东西，都收在这里。`）；本次打开的是 `I` 的 `_bag()` 快速背包 `_say` 多行动态串，两者不同。r118 的通过不能推出本界面的通过。
3. **`Your bag is empty.` 单独有译文但整段未中**：空背包 `_bag` 绘制三行合一整段（RanchSystem `RanchSystem-DEdHLsp6.js` 一处 `_bag(e='')`，提取源约 line73 col 5988–6100）。`.lu-dialog__text` 是逐字符 `<span class="lu-c is-on">`，普通 DOM walker 只看到单字符；而 H 的逐字对话覆盖层是**整段 innerText 作为一个 key** 去查 dict；三行原文不是任何 dict key → 不创建 overlay（实测 `#gtbox_type_overlay` 不存在、`typewriterOverlay=false`、`typewriterHits=0`）。所以即便最终句单独存在译项也不会被切分应用。
4. **动态头部是新模板缺口**：`Bag (${Kt(t)}/10 kinds) · Windmill feed: ${Xt(t,'chickenFeed')} sacks, ${Xt(t,'cattleFeed')} bales${i?`\nSeeds: ${i}`:''}`；`i = Object.entries(t.seeds).filter(…>0).map(([e,t])=>`${E[e].label} ×${t}`).join(', ')`。真实存档值：`Kt=0, feed chickenFeed=5, cattleFeed=0` → `Bag (0/10 kinds) · Windmill feed: 5 sacks, 0 bales`；`E.turnip.label='Turnip'`, `E.potato.label='Potato'` → `Seeds: Turnip ×6, Potato ×4`。16829 运行时词典只检到单词 `Bag→背包`、`Windmill→风车`、`Sacks→麻袋`、`Grain sacks→粮袋`、`Turnip→芜菁`、`Potato→土豆` 等；**没有 `Windmill feed`、`sacks` 计数模板、`Seeds: ⟦…⟧` 组合、`Bag (⟦0⟧/10 kinds)` 的模板或译文**（probe 采样列表无这些键；`Bag (` 字形只出现在真实 DOM），属于新缺失模板/格式：`Bag (N/10 kinds) · Windmill feed: N sacks, N bales`、`Seeds: Turnip ×N, Potato ×N`、以及三行合并段落。16843 是否已补这些头部行，本轮未在空背包下复测（该轮仅物品非空）。
5. **HUD 任务目标截断锚定失败（新运行时缺口）**：真实 HUD 目标不是完整句，而是按宽度用省略号裁剪的 `▶ Introduce yourself: shopkeepers, the ma…`、`…doctor (0/9).…` 等 20 余个变体，topMisses 全部标记 `canvas-measure`；即便工程为完整句 `Introduce yourself: shopkeepers, the mayor and the doctor (0/9).` 建了模板，锚定也要求完整原文（词典里相关长句只有剧情简介 `Claire wants the village to know…` 完整句；短目标句是否已有模板本轮未直接读到），带 `…` 的前缀/中缀片段无法命中完整锚点 → 应单独作为 canvas HUD 截断匹配缺口记录；同时这些字符串由 canvas 绘制，需要 canvas/DOM 双向捕获（16829 `canvasHits=0`, `canvasMisses=167`, `canvasCalls=569`, `canvasMeasureHits=14`；16843 同为 `canvasHits=0`, `canvasMisses=206`）。

## 6. 未验边界/风险
- 未正常游玩获得物品；6 项物品为隔离副本受控 state 注入，真实用户档里没有这些物品。`R.save()` 只写隔离 `home\…\Local Storage`（内存中 `persistedBag=6`；隔离 leveldb 文件 mtime 未在采样时稳定落盘，清理后其副本保留在 audit 目录，不影响真实档）。
- 未测 `cook it · keep it in the cold cellar` 实机（venison 被动态变质文案取代）；未测 carcass `dress it at the butcher's table`；未测品质星标 `q>0` 名称（Good/Golden）与单价差异；未测其他物品名（如裸 `Egg` 之外是否还有英文名；`Egg` 已确认为英文）。
- 未真机到达 NPC 对话/选项/晨报；仅验证动态空背包 `_say`、HUD 任务目标与物品运行时描述。
- 16829 与 16843 两轮之间工程被并发改动；空背包头部英文在 16843 是否仍存在未验证（16843 仅测非空 6 项）。16843 空背包如再测需新快照。
- 两次游戏进程被外部结束：①game 18756 在 04:43–04:48 间消失（H 14896 仍在，我随后仅停自己的 H 14896）；②H 2348/game 5776 于 04:51:13 启动后数秒内退出（其隔离 `Preferences` mtime 04:51:22，无 Sunmeadow 崩溃 Application 事件）。另一个 GTBox PID 20540（04:41:56 起）非我启动；我未动它。最终轮 H 5896/game 13184 完成全部物品采样。结束只清理我自己的确切 PID。

## 7. 证据清单（均在 audit `r119-items-dialogue`，关键件已复制到 repo `tools/compat-electron-sunmeadow/evidence/r119-items-dialogue/`）
- `evidence/events.log`、`console-launch.txt`、`console-launch-2.txt`、`evidence/cdp-events.log`：H1.87.86 启动/加载工程数/状态。
- `evidence/00-first.json` `01-continue.json` `02-load-save.json` `03-bag-I.json/.body.txt` `04-bag-snap.json` `04-bag.png` `05-runtime-probe.json` `06..10`：第一轮真实档空背包 + H stats + 16829 词典采样。
- `evidence/08-save-state.json`：隔离副本真实存档状态（bag=[]、种子、flags、wife.heard）。
- `evidence/real-save-source-before.sha256.txt`：真实 LocalStorage 8 文件 SHA256（前后未变）。
- `evidence/12-inject-result.json`：受控注入结果（0→6、persistedBag=6、R.save 存在）。
- `evidence/19-bag-filled-sel0.json`：I 键打开已填充背包的真实 HUD `背包 6/10` + bagwin 初始文本；`25..30-bag-item{0..5}.json/.png`：六项非空物品真实 DOM 文本、stats、截图。
- `evidence/31-dict-16843.txt`：16843 运行时词典过滤抽取的 JSON（dictN=4986，含 `Your bag is empty.→你的背包是空的。`、`cooking ingredient→烹饪食材`、`cook, gift or sell→可烹饪、赠送或出售`、`gone off…`、`cook it · keep it in the cold cellar→可烹饪 · 可冷藏在地窖`、`Turnip/芜菁`、`Potato/土豆`、`Fried Egg/煎蛋` 等；抽取条目中无裸 `Egg`）。
- `evidence/32-dialog-selector-probe.json`：dialog DOM 祖先链/`#luminati-ui .lu-dialog.is-open .lu-dialog__text` 存在、overlay 不存在。
- 源码（只读/复制到 audit，用于定位）：`work/game-asar/game/assets/RanchSystem-DEdHLsp6.js`（`pi(e)` 物品描述定义约 line1 col 47900–48250；bagWin `_render/open/update` 约 col 48250–51200；`_bag(e='')` 约 line73 col 5988）；`RanchSystem` 中 `D=Object.freeze({egg:{cat:'animal',name:'Egg',names:[...]},…})` 与 `Ut()` 排序；repo `tools/compat-electron-sunmeadow/r18_injection.js` 第 377–436 行。

（报告结束；未修改任何产品源码、未 bump/commit/push。）
