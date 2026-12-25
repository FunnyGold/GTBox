# GTBox 1.87.85 更新说明（Round118；ponytail；Electron覆盖补齐：技能/物品/任务短模板+运行时递归捕获/复合翻译）

Electron 覆盖补齐目标 `goal-5f3ba324-a457-4f99-b2b0-f82cc97f4f66` 首轮。**本地构建安装验证；未 push / 未 Release。**

## 问题/基线
- 用户试玩反馈 Sunmeadow 任务目标/技能/物品/人物对话仍有部分英文。
- 源码/工程对照证实主要是**提取规则偏保守**：
  - 技能 `${r.name} — Lv ${i}${i>=qc?` MAX`:``}`（嵌套+短骨架）、`Now: ${r.perk(i)}`、`At Lv ${i+1}: ${r.perk(i+1)}`未入工程；
  - 物品`pi(e)`短句`eat: +${t.energy} stamina`、`cooking ingredient`、`cook, gift or sell`、`dress it at the butcher's table`、`cook it · keep it in the cold cellar`、`gone off: not for eating or cooking`缺失；
  - 任务收集类别`Forage/Minerals/Crops`缺词典（模板已译，捕获词保留英文）；
  - 技能`Now/At Lv`捕获值`r.perk(i)`是动态英文串（如`Tools −0% stamina · double harvest 2%`），原运行时只查整句/单词，不递归模板；
  - 物品描述由多段` · `拼成，原模板整句锚定无法覆盖复合串。
- 真实H1.87.84面板基线（隔离副本，triage因524中断但已留存证据）：技能实见`Farming — Lv 1`/`Now: Tools ...`/`At Lv 2: ...`，任务实见`收集:Forage 0/16`、`收集:Minerals 0/10`、`收集:Crops 0/16`；详见 `sunmeadow-panels-baseline-r118-2026-12-26.md`+`r118-panels/`。

## M1 提取规则增强（JsTemplateExtractor）
- 新增玩家可见上下文许可（`title:/text:/note:/label:/objective:/goals:[{text:`、`.push(` 玩家短语上下文等；非玩家/诊断/大写入/上下文外短代码仍拒绝）；放宽短骨架/嵌套外层，保留嵌套表达式为⟦n⟧。
- 纯 static 顶层玩家短语新`Kind="static-template"`（runner新数组）；旧404候选全部保留。
- runner自测 **21/21 PASS**（旧16+新5：技能标题MAX/Now/At Lv、eat:+stamina、小写pi静态短语、Go to、上下文外短代码拒绝）。
- 真实Sunmeadow 68JS：dynamic **338→368（+30）**、staticTemplate **7**、staticFolded **16→17（+1）**、nestedStatic 50不变、rejectedNested **138→132**。
- 新增38条全部RanchSystem且逐条审：37条可译玩家文案（30动态+7静态）100%无CSS/GLSL/代码噪声；第38条static-folded`Ethan fell asleep...`旧静态提取已含，不重复翻。
- 找回目标：`⟦0⟧ — Lv ⟦1⟧⟦2⟧`、`Now: ⟦0⟧`、`At Lv ⟦0⟧: ⟦1⟧`、`eat: +⟦0⟧ stamina`、`cooking ingredient`、`cook, gift or sell`、`dress it at the butcher's table`、`cook it · keep it in the cold cellar`、`gone off: not for eating or cooking`、`fed/petted the animals`，另收20+条晨报/动物/天气/农事journal句；`Go to ⟦0⟧.`旧工程已有并锁定。报告 `coverage-extractor-r118-2026-12-26.md` +证据`r118-extractor/`。

## 运行时递归捕获/复合翻译（RuntimeInjection）
- 新增 `translateDirectOrTemplate(text,depth)`：模板占位回填对捕获值按 普通整句/弱词典→尾部标点/单词→有界嵌套模板（深度≤3、活动栈防自循环、独立缓存、不触发DOM/Canvas/fragments、不重复计templateHits）；失败保留原捕获。
- 实测夹具：`Now: Tools −0% stamina · double harvest 2%`→`现在：工具 −0% 体力 · 双倍收获 2%`；`At Lv 2: ...`→`在 2 级：...`；`Now: MAX`→`现在：最大`；模板自匹配不爆栈；外层templateHits只+1。
- 新增保守复合分段`translateCompositeSegments`：仅精确` · `切分2..8段、≤1200；每段直接整句/弱词典/单词/有界模板（不DOM/fragments）；所有含字母实质段都须译出，未知段整句放弃；保留分隔符/▶；`stats.compositeHits`+缓存500。实测`eat: +20 stamina · cooking ingredient · cook, gift or sell`→`吃：+20 体力 · 烹饪食材 · 可烹饪、赠送或出售`，未知`mystery phrase`保持原样。
- Node vm **32→36/36 PASS**（旧32+R118新增4组）；Core/App编译0错。报告`coverage-runtime-captures-r118-2026-12-26.md`+证据`r118-runtime-captures/`。

## ElectronAdapter接入与真实工程
- `ElectronAdapter`已接入 `Kind="static-template"`→普通runtime词典（Id `el-js-tpl-static-…`、Locator `js-tpl-static:Start:Length`），与nested-static同用IsSafeNestedStatic并共享seen去重；30新动态走现有runtime-template分支。
- 只读Extract探针（R118增强+新工程）：提取runtime-template **289**（工程290；缺1旧模板Evening,Ethan保留）、staticTemplate **7**、nestedStatic **43**；新增模板0/新增静态0，全部新增目标可被ElectronAdapter提取；字典rules **290**、rejected **0**、dict **4986**。
- 37条新增玩家候选交2个DeepSeek子代理翻译；校验全覆盖、占位符每编号恰出现一次/集合一致；人工/自动补4个运行时类别词：`Forage→采集物`、`Minerals→矿物`、`Crops→作物`、`MAX→满级`。
- 备份旧工程（Rev7 SHA51d1d2ec…）后合并：新增 **30 dynamic模板 +7 static短语 +4类别词 =41段** →真实Sunmeadow工程 **16,829 / 16,829 全译**（message12957/runtime3582/runtime-template290），Revision8，9,985,856B，SHA256 **e5cc66288352334cbaf0979b2aaff21b8117d97d5212ffdb70f76f5ec4403855**；原`.gtboxpatch`保留，旧工程备份audit。

## 门禁/边界
- R118局部：extractor21/21、Node36/36、Core/App0错；H1.87.85安装版selftest/UIA/真实面板验证见补记；未签名未推送。
- 已知边界：物品非空详情/后续章节技能MAX/更多人物对话尚未真机到达（新档背包为空；实机验证将优先技能/任务收集；物品靠源码+R118运行时夹具/后续有物品再验）；递归捕获深度≤3/复合仅` · `，其它分隔符/未知段回退原兜底；新提取器仍是上下文启发式，不是完整AST；仍132嵌套外层跳过；其它引擎未回归。

> 后续：1.87.85 真机发现相邻占位/大写详情2个运行时小bug，已在1.87.86修复并用H1.87.86重测技能/任务全中文；1.87.85为本地中间构建，未发布。
