# GTBox 1.87.87 更新说明（Round119；ponytail；运行弹窗改名+全窗口低对比修复；Electron背包逐字/列表/嵌套剩余恢复）

承接R118覆盖补齐；用户睡前反馈：“运行方式弹窗内部分字仍看不清，排查其它窗口；运行方式改名成运行；自己测试其它游戏”。**本地构建安装验证；未 push / 未 Release。**

## 一、UI：运行方式改名“运行” + 实际白字根因修复
- 用户可见卡片按钮/可访问名 `运行方式…`→`运行`；弹窗标题/UIA根名 `运行 · 游戏名`；kicker `RUN · 运行`；ToolTip改“选择运行…”；`MainViewModel.Pipeline.cs` ToolTip残留修复；错误提示“运行失败：”。保留所有 `RunMode*` AutomationId/功能；release-ui-smoke规则同步“运行”。
- **真机根因**（实测）：不是按钮，而是 `Theme.xaml` 隐式 TextBlock 前景 `#E9EDF5` 覆盖 RadioButton 内容 → 三选项标题落在纸底仅 **1.12:1**；圆点禁用1.59/未选3.29。
- 修：RunModeDialog显式纸底黑边 RadioButton ControlTemplate/Style（未选/选中/禁用/悬停/按下/键盘焦点实色；启用字#17140F、禁用#453E32+“不可用”徽标；禁用确认按钮纸底深字）；前后对比度：选项1 **1.12→8.68**、选项2 **1.12→16.66**、选项3 **1.12→17.50**，禁用圆点1.59→6.14；15/15 UIA Text ≥4.5（最低kicker 4.87）；OCR修前漏选项2/3，修后清晰识别；↓/空格/↑/Tab/Esc 键盘与悬停正常；可见UIA名称“运行方式”0命中。报告`runmode-rename-contrast-r119-2026-12-26.md`+证据`r119-runmode/`。

## 二、其它窗口低对比审计（只读）+高优先级修复
- 审计报告 `window-contrast-audit-r119-2026-12-26.md`+证据`r119-window-contrast/`：
  - **P0实测 旧翻译工程迁移确认 LegacyMigrationDialog**：按钮 `立即迁移/暂不迁移` #E9EDF5/#DDDDDD=**1.16:1**（与RunMode同根因：ProjectDialogUi用Application.TryFindResource取不到Window级Constructivist→Style=null+隐式白字）；共享`TranslationProjectChoiceDialog`静态高风险。
  - **P0静态 剪贴板翻译浮窗**：FlatButton ContentPresenter未绑定Foreground→纸底✕/关闭会被隐式白字覆盖；复制/重翻禁用Opacity0.4低对比。
  - 设置/翻译/数据/工具箱/主库/命令面板等：设置数据页0条<4.5；工具箱仅禁用按钮4.48边缘；命令面板占位3.33（未修记录）；加载窗不算P0；主线页面其它未全量实测。
- 修 **ProjectFileDialogs.cs**：ProjectDialogUi本地合并Constructivist、本地TryFindResource、显式实色+禁用重算+style空兜底；真实隔离旧工程fixture验证按钮96×36、`立即迁移`白/红5.62、`暂不迁移`14.82（悬停11.61），点击暂不保留旧工程/点击立即迁移落盘校验+重启主窗正常；TranslationProjectChoice共用已修路径但未真机到达。
- 修 **ClipboardTranslateWindow.xaml**：FlatButton显式Foreground/Font绑定；禁用改实纸底深棕字（8.30:1）不再整件0.4；✕/关闭15.91、复制18.37、重翻5.62静态OCR/结构8/8通过；未按全局热键真实开窗（避免桌面干扰）。
- 报告 `window-contrast-fix-r119b-2026-12-26.md`+证据`r119b-window-contrast/`；Debug全隔离selftest1610/1610；未重跑完整release-ui-smoke在旧H？最终版本uia见补记。

## 三、Electron：背包逐字多行/列表 + R119剩余模板
- 真实存档验证（`sunmeadow-items-dialogue-r119-2026-12-26.md`）：
  - 真实已游玩档0:07:22无物品（bag=[] seeds6/4）；隔离受控state注入6物品后真实载入/真实鼠标/键盘测试：**芜菁/鹿肉/变质的肉/面粉/煎蛋**描述全中文（`食用:体力 +5`、`可烹饪、赠送或出售`、`21小时后变质`、`变质：不可食用或烹饪`、`烹饪食材`、`克莱尔爱家常菜`）；复合hits 0→2→4；**残英文 Egg**（裸名缺词典）。真实业务存档前后SHA一致未改。
  - 真实快速背包`_bag()`通过`_say`多行逐字`.lu-dialog__text`显示`Bag ...`/`Seeds: Turnip ×6, Potato ×4`/`Your bag is empty.`，旧overlay只整段dict查导致全英文（正常walker只见单字符span）；`templateHits`/`typewriterHits=0`，不是旧工程/缓存。
- RuntimeInjection R119：`updateTypeOverlay`改统一翻译链——单行走translateText；多行先整段，未中按原换行逐行translateText（全部实质行需命中且实际变化）；保留▶/换行/不改lu-c spans；hits不双计（overlay成功仅hits++/typewriterHits++一次）；禁用隐藏/重开恢复/重注入清host；缓存。新增**严格`名称 ×数量`逗号列表捕获翻译**（Turnip×6,Potato×4→芜菁×6, 土豆×4；未知名整值保留；普通非列表不改）；Node **37→41/41 PASS**；报告`coverage-runtime-captures-r118`§6+证据`node-vm-r119.txt`。真实H1.87.86尚未带此运行时，最终1.87.87真机重测见补记。
- 提取R119剩余：新增14玩家动态模板（`No ⟦0⟧.`、新任务/升级/怀疑/供奉/蛋孵化/Collected等，全部RanchSystem）→DeepSeek14译占位全一致；工程合并后 **16,843**；随后补 `Seeds: ⟦0⟧→种子：⟦0⟧`与`Egg→鸡蛋`→**16,845/16,845全译**（message12957/runtime3583/runtime-template305），Revision10，9,995,172B，SHA256 b6eec032c60b2f0e5811b4c7daaf97557da69be9d489595d2a65e9f64401b6af（Rev8 SHAe5cc6628备份在audit r119-nested-remnants/project-before-r119.gtbproj；原patch保留）。extractor 23/23 PASS（旧21+R119两条）；旧442候选全保留。
- 已知边界：`.lu-dialog__text`快捷键提示/人物选项ask原文不在overlay范围；HUD截断`…`完整锚定模板仍不匹配；132→130嵌套外层跳过、17条受控P1候选（Water HUD/Buy/Missing/种子行/Cooked等）未自动恢复；人物动态对白特定NPC仍未真机到达；真实物品测试为隔离受控state，不是正常游玩获得；其他引擎/其他游戏未测（用户允许目标后继续试）。
- 报告/证据：`sunmeadow-items-dialogue-r119-2026-12-26.md`、`window-contrast-audit-r119-2026-12-26.md`、`runmode-rename-contrast-r119-2026-12-26.md`、`window-contrast-fix-r119b-2026-12-26.md`、`coverage-nested-remnants-r119-2026-12-26.md`；证据`r119-items-dialogue/`、`r119-window-contrast/`、`r119-runmode/`、`r119b-window-contrast/`、`r119-nested-remnants/`。
- 最终H1.87.87 selftest/UIA/RunMode/背包真机结果见补记；未签名未push。


## 最终真机验收补记（H1.87.87+6bffec5cf079ab6ff58e78d70e1e9af55239f3d0；本地构建安装，未push/Release）
- selftest1613/1613、全页UIA97/97 6/6（规则已改“运行”）、CLI info16845/16845全译；extractor23/23、Node41/41、Core/App0错。
- 真实H1.87.87附加Sunmeadow（隔离真实存档副本，CDP60386）：RunMode按钮UIA名=运行、弹窗标题=运行 · Sunmeadow；6个Aid全在；晨报多行逐字`_say` Shadow overlay实读中文4行（早上好/Tue·Spring2、畜产品、下雨提示、明日预报），stats hits87 templateHits6 typewriterHits1；按I快速背包有6物品实读`鸡蛋 ×1 · 售价5G 可烹饪、赠送或出售`中文（Egg词典生效）；真实项目16845/16845。空背包三行overlay由Node41验证（H存档已非空未真机重测）。详见r119b-ui-runtime-verify-2026-12-26.md。
- UI审计/修复详情：runmode-rename-contrast-r119、window-contrast-audit-r119、window-contrast-fix-r119b；LegacyMigration真机fixture修复前后1.16→5.62/14.82；Clipboard静态8/8≥4.5未热键开窗；TranslationProjectChoice共用修但未真机到达。
- 工程：R119新增14模板+Seeds模板+Egg=16项→16845/16845（message12957/runtime3583/runtime-template305），Rev10 9,995,172B SHA256 b6eec032c60b2f0e5811b4c7daaf97557da69be9d489595d2a65e9f64401b6af；Rev8/Rev9备份在audit；原patch保留。
- 仍未闭环：HUD截断…、人物当面对话ask/NPC特定分支、R119受控17条P1、130嵌套跳过、其它游戏/引擎未全量；镜像82?实际去重后83–87中85删除；H dist仅1.87.87；未签名未推送（需新授权）。其它游戏实测待用户目标后续继续。
