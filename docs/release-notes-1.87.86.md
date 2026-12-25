# GTBox 1.87.86 更新说明（Round118b；ponytail；Electron覆盖补齐：技能标题占位/大写与真实面板修复）

承接1.87.85（Round118）首轮Electron覆盖补齐；**本地构建安装验证；未 push / 未 Release。**

## 本次修复
真实H1.87.85打开Sunmeadow技能/任务页发现：
- 技能列表标题输出`耕种 — 级1`（应为`耕种 — 1 级`）：模板相邻占位`⟦1⟧⟦2⟧`（等级+可选MAX）全部非贪婪`(.{0,120}?)`导致前一捕获为空、后一捕获吃"1"。修复：模板编译时若当前占位后**紧邻下一占位且中间literal为空**，前一占位用`(.{1,120}?)`，最后/普通/后有literal仍`(.{0,120}?)`；`Farming — Lv 1`→`耕种 — 1 级`；`Farming — Lv 5 MAX`→`耕种 — 5 级满级`；HUD `Feed 6 Bag 3/10`尾部可选空捕获仍正确。
- 技能详情标题被游戏转大写显示为`FARMING — LV 1`，模板literal不匹配且捕获`FARMING`查不到词典；修复：模板正则加`i`大小写不敏感；捕获直接查词增加 caseForms（规整/小写/首字母大写/全大写/每词TitleCase）逐一查dict/weakDict再lookupWord；未知捕获保留原大小写原文。`FARMING — LV 1`→`耕种 — 1 级`；`FARMING — LV 5 MAX`→`耕种 — 5 级满级`；`UNKNOWN — LV 1`→`UNKNOWN — 1 级`无marker残留。
- Node vm **36→37/37 PASS**（旧36+R118b1组）；Core/App编译0错；其余1.87.85功能/提取/工程不变。
- 真实H1.87.85面板观察（已修前）：技能列表`耕种 — 级1`、`当前:工具体力消耗−0% · 双倍收获2%`、`达到 2 级时:...`、任务收集`钓鱼/采集物/矿物/作物`已全中文，`templateHits`38；详情`FARMING — LV 1`残留由本次修复覆盖。详见 `docs/evidence/coverage-runtime-captures-r118-2026-12-26.md` §5、`sunmeadow-panels-baseline-r118-2026-12-26.md`。
- 真实工程16,829全译（runtime-template290/runtime3582/message12957，Rev8，SHA e5cc6628…03855）不变；原patch保留。H1.87.86安装版重测结果见补记；未签名未push。


## 最终真机验收补记（H1.87.86+8aac7262c70084a7e9e85d35fb3026373a2b4108；本地构建安装，未push/Release）
- Node37/37、extractor21/21、Core/App0错；H selftest1613/1613、UIA97/97 6/6；CLI info真实工程16829/16829全译。
- 真实H1.87.86 Sunmeadow隔离运行（CDP52400）→HUD→L日志→真实点击技能tab：任务收集`收集:钓鱼 0/16`/`收集:采集物 0/16`/`收集:矿物 0/10`/`收集:作物 0/16`全中文；技能列表`耕种 — 1 级`/`畜牧 — 1 级`/`采集 — 1 级`/`钓鱼 — 1 级`/`采矿 — 1 级`/`狩猎 — 1 级`、详情`耕种 — 1 级`、`当前:工具体力消耗−0% · 双倍收获2%`、`达到 2 级时:工具体力消耗−3% · 双倍收获4%`全中文；检查旧英文`FARMING — LV 1`/`级1`不存在；stats hits213 templateHits39 missTotal136，topMisses仅剩按键名/aria时间/EN/Hold/工具attr-title等策略项与未验证项。证据`docs/evidence/sunmeadow-panels-after-r118-2026-12-26.md`。
- 非空物品详情与人物动态对白/满级MAX未真机到达；物品模板+复合翻译仅Node37合成验证；当前目标仍active继续补验证/边界。
- Setup96,267,006B / zip105,764,066B；H安装1.87.86；H dist将同步仅1.87.86；镜像82–86五版；未签名未推送（需新授权）。
