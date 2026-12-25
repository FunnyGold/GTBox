# R118 Sunmeadow 游戏内面板漏译基线（真实 H1.87.84，隔离副本；triage 部分证据由 lead 恢复归档）

> library-coverage-triage 在运行中因服务 524 中断，未完成正式报告；以下仅为它已落盘的真实H1.87.84面板证据摘要（audit `r118-panels-triage\evidence`），不夸大覆盖。

## 环境/到达
- 隔离副本 world（从 r110-sunmeadow-english 复制到 r118-panels-triage\work）；安装 H1.87.84、真实 Sunmeadow 运行方式附加；通过真实 CDP 输入到达 HUD、打开背包/日志/技能/物品页。
- 到达页面：HUD、背包/日志窗口、技能extra tab（`Skills`）、物品tab（新档空背包）、任务日志（主线/支线列表+欢迎回家目标）。尚未到达：非空物品详情（需要先获得物品/旧存档）、对话推进中的动态句、后续章节技能等级>1/MAX。

## 真实可见残留英文（基线）
- 技能页（`10-bag-I-body.txt`）：
  - `Farming — Lv 1`、`Ranching — Lv 1`、`Foraging — Lv 1`、`Fishing — Lv 1`、`Mining — Lv 1`、`Hunting — Lv 1`
  - `Now: Tools −0% stamina · double harvest 2%`
  - `At Lv 2: Tools −3% stamina · double harvest 4%`
  - 静态技能说明已是中文（除草/翻地…），`下一级:0%`已有模板但空格/标点可优化；`Skills`→技能、`Farming`名称等单独译名已在词典。
  - stats topMisses 实读到 `Farming — Lv 1`等（来源 canvas-measure/dom-text）。
- 任务日志（`12-quests-body.txt`）：
  - 主线/支线标题大多中文；收集类任务：`收集:钓鱼 0/16`、`收集:Forage 0/16`、`收集:Minerals 0/10`、`收集:Crops 0/16` → 模板`Collection: ⟦0⟧ ⟦1⟧/⟦2⟧`已译，但捕获词Forage/Minerals/Crops缺词典；Fish已有→钓鱼。
  - `委托板——0/3`已中；`欢迎回家`描述/目标已中。
- 物品tab（`11-items-body.txt`）：新档空背包显示中文空状态；未取得非空物品描述实测，源码`pi(e)`确认存在短短语拼接（eat:+stamina/cooking ingredient/cook, gift or sell/butcher/cold cellar/gone off等）且旧工程缺失，交由源码对照+R118提取补齐、真机留待有物品时再验。
- 人物对话：静态整句已在工程；动态短句/分支仍需后续游戏中触发验证。

## 与后续修复对应
- 技能标题/Now/At Lv由R118提取器上下文放宽恢复（30新动态模板）；`Now/At Lv`捕获的`r.perk(i)`串用R118运行时**有界递归模板捕获**翻译；`MAX`→满级、`Forage`→采集物、`Minerals`→矿物、`Crops`→作物补入运行时词典。
- 物品短句：`eat: +⟦0⟧ stamina`动态模板+7条static-template；组合描述由R118运行时**保守` · `复合分段翻译**拼接；4条短句旧工程已有（Claire loves home cooking等）。
- 任务/日志：30动态中的收获/晨报/天气/收支等新增；收集类别词补词典；`Go to ⟦0⟧.`确认旧工程已有并锁定。
- 基线H1.87.84 stats：bag页 hits213 missTotal198 topMisses23；items页 hits221 missTotal210；详见JSON（含英文按键名/aria时间等策略项）。
