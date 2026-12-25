# GTBox 1.87.86 更新说明（Round118b；ponytail；Electron覆盖补齐：技能标题占位/大写与真实面板修复）

承接1.87.85（Round118）首轮Electron覆盖补齐；**本地构建安装验证；未 push / 未 Release。**

## 本次修复
真实H1.87.85打开Sunmeadow技能/任务页发现：
- 技能列表标题输出`耕种 — 级1`（应为`耕种 — 1 级`）：模板相邻占位`⟦1⟧⟦2⟧`（等级+可选MAX）全部非贪婪`(.{0,120}?)`导致前一捕获为空、后一捕获吃"1"。修复：模板编译时若当前占位后**紧邻下一占位且中间literal为空**，前一占位用`(.{1,120}?)`，最后/普通/后有literal仍`(.{0,120}?)`；`Farming — Lv 1`→`耕种 — 1 级`；`Farming — Lv 5 MAX`→`耕种 — 5 级满级`；HUD `Feed 6 Bag 3/10`尾部可选空捕获仍正确。
- 技能详情标题被游戏转大写显示为`FARMING — LV 1`，模板literal不匹配且捕获`FARMING`查不到词典；修复：模板正则加`i`大小写不敏感；捕获直接查词增加 caseForms（规整/小写/首字母大写/全大写/每词TitleCase）逐一查dict/weakDict再lookupWord；未知捕获保留原大小写原文。`FARMING — LV 1`→`耕种 — 1 级`；`FARMING — LV 5 MAX`→`耕种 — 5 级满级`；`UNKNOWN — LV 1`→`UNKNOWN — 1 级`无marker残留。
- Node vm **36→37/37 PASS**（旧36+R118b1组）；Core/App编译0错；其余1.87.85功能/提取/工程不变。
- 真实H1.87.85面板观察（已修前）：技能列表`耕种 — 级1`、`当前:工具体力消耗−0% · 双倍收获2%`、`达到 2 级时:...`、任务收集`钓鱼/采集物/矿物/作物`已全中文，`templateHits`38；详情`FARMING — LV 1`残留由本次修复覆盖。详见 `docs/evidence/coverage-runtime-captures-r118-2026-12-26.md` §5、`sunmeadow-panels-baseline-r118-2026-12-26.md`。
- 真实工程16,829全译（runtime-template290/runtime3582/message12957，Rev8，SHA e5cc6628…03855）不变；原patch保留。H1.87.86安装版重测结果见补记；未签名未push。
