# Round129（目标第7轮）：MZ CDP真实GUI/UIA验收 + Caves产品会话 + G3.2不写plugins.js作弊试点 + 移速持久化修复

- 日期：2026-12-27；起点H1.87.91/commit8a4cd5f5；本地、不push/Release/签名；不测魔女；未改真实原件/真实H数据；只用已有审计副本，无新游戏副本到H/audit。
- 输出：产品修复1.87.92（移速持久化顺序）；全部文档/证据commit由最终git日志确认；未改MZ CDP/字体行为。

## A. G2.2 MZ CDP真实GUI/UIA验收（H1.87.91安装版，Kingdom已有审计副本）
报告：`docs/evidence/g22-mz-cdp-gui-uia-2026-12-27.md`；证据 `tools/compat-other-games-r127/evidence/mz-gui-*`；audit `r129-gui-mz`。
- 隔离数据`r129-gui-mz\data`（library只有Kingdom审计副本；CLI extract生成`kingdom.zh-CN.gtbproj`并写3条菜单测试译文，3/18262）。
- 真实启动H1.87.91 GTBox → 主窗真实点击`RunModeButton` → `运行 · kingdom`弹窗UIA实读：`RunModeLaunchAttachButton`启用，说明含“实验路径（MZ）/本机回环CDP/独立浏览器配置/不改文件/旧版NW.js不支持会明确失败可改用嵌入或仅打开”；`RunModeAttachExistingButton`禁用（MZ不支持显式附加）；嵌入/仅打开启用。
- 真实点击LaunchAttach+Confirm → 约5.3s启动Game.exe，命令行实读`--remote-debugging-port=64425 --remote-debugging-address=127.0.0.1 --user-data-dir="<r129-gui-mz数据>\nw-cdp\f848ca…"`，无no-sandbox，配置目录不在游戏目录；启动pid与renderer等。
- 等待12s：独立游戏窗`Kingdom of Collars` 832x663，窗口截图RapidOCR实读 `Kingdom of Collars / GT / Kingdom / of / Collars / 新游戏 / 继续 / 选项 / TL: BlueLatex`；**真实产品GUI弹出中文菜单**。
- 真实点击悬浮`GT`按钮：覆盖层64x44→430x560，UIA实读标题 `GTBOX · 运行覆盖层`、游戏kingdom、**`MV/MZ 原窗口 · CDP 注入（实验）`**、`运行时翻译：开（点击关闭）`、运行时统计/截图/结束游戏/关闭工具栏；不出现Electron、不谎称已接修改器/实时地图。
- 真实点击`关闭工具栏` → 对话框提示「关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。确定关闭悬浮工具栏吗？」→ 真实点击`是(Y)` → 2s后 **Game根PID19644仍存活(rootAlive=True，进程列表19644:Kingdom of Collars)**、`GTBox 覆盖层`窗口0、GTBox主进程存活 → 只断开工具层，未误杀游戏。
  - 插曲：初版stage3脚本用 `Get-Process -Id $gamePids` 集合检查失败打印空，stage3d改用直接root PID检查+全部Game列表确认真实存活；不是产品误杀。脚本按exact PID/路径清理本次自有Game/GTBox；不影响其它代理Game进程。
- 边界：Kingdom单样本/3条标题词典级；未验全量翻译、Caves的真实GUI（其Core产品会话另见下）、MV、失败超时回退、多轮冷/暖。

## B. G2.2 Caves产品会话（第二样本）
报告：`docs/evidence/g22-mz-cdp-product-sessions-2026-12-27.md`；轻证据 `caves-product-session-after.png/.json`；audit `r128-build/mz-session-harness/out-caves`。
- 在已有旧审计副本`r123-newgames\nw-rpg\copies\cavesntr`（不复用正被GUI/作弊测试的r127副本，也无新复制）调用Debug产品`ElectronRuntimeSession.StartAsync/InjectAsync/StatsAsync/StopAsync/DisposeAsync`，隔离环境。
- StartAsync port50939 1.585s，pid22292，PageUrl chrome-extension…/index.html；注入3词典10s：installed/enabled/enginePatchRequested=true,p0-3；enginePatched/windowBasePatched/bitmapPatched/messageWrapped=true；engineHits=3；Scene_Title；截图RapidOCR `RTR / Going / Caves / 新游戏 / 继续 / 选项`；StopAsync(false)后pid22292 alive=True；Dispose后alive=False无残留。
- 至此Kingdom+Caves两样本产品Core会话均通过；真实GUI UIA目前仅Kingdom。

## C. G3.2 试点：不写plugins.js，MZ原exe CDP注入现有作弊脚本（Caves已有审计副本）
报告：`docs/evidence/g32-mz-cheat-cdp-pilot-2026-12-27.md`；证据`tools/compat-other-games-r127/evidence/mz-cheat-*`；audit `r129-mz-cheat`。
- 真实脚本：audit-only harness引用Release GTBox.Core（1.87.91+5abef4d2）调用 `MvMzCheats.BuildInlineScript(CheatOptions{God...=true,Speed=2,InGamePanel=true,Hotkey=F8})`，17,560B/SHA d32e7380…；原exe rootPID4732、回环端口51575、`--user-data-dir=r129-mz-cheat\nw-profile`，未用no-sandbox；隔离env；未写副本/原件`plugins.js`/`GTBoxCheats.js`（前后sha一致/不存在）。
- **分支A NewDocument预加载+reload：仅面板，被动作弊无效**：F8面板“GTBox 修改器”出现、复选框/移速显示；但5个被动hook全未安装（console warning：Game_Battler/Game_Player/Game_CharacterBase未定义被脚本safe()吞掉）；不能算功能通过。
- **分支B reload后分块Runtime.evaluate（MvMzInjector现有做法）：通过**：同一exact脚本6块≤3000字符累积eval（临时变量置null）；五项hook源码检测true；`__gtboxCheatInstalled=true`；真实F8打开/关闭/重开面板（DOM rect 1584,18,302x482，标题/四项复选框/移速2；截图像素复核header色命中F8前0→后10021px，无OCR可用如实记录）。
- 对真实已patch函数在合成对象上点击/变更面板探针：无敌HP100→关闭50→恢复100；穿墙isCollided false→关闭true→恢复；不遇敌计数100→100开/关后→90；始终冲刺/distancePerFrame0.125→×1 0.0625→恢复0.125；localStorage恢复四项true/speed2；初始与结束MZ实际状态相同（标题级，未开始游戏/未移动/未战斗/未读写存档，不是完整游戏功能验收）。
- 发现并修复产品bug：`MvMzCheats.cs`移速onchange原来先`persist()`再更新`live.speed`，切回×1时localStorage仍写旧×2，重开面板会回滚；已改为先更新live.speed再persist，`SelfTest.Cheat.cs`新增回归断言（脚本块顺序检查），Debug selftest **1623/1623**（原1622+1）。
- 产品化建议：沿用“等待页面就绪→分块Runtime.evaluate”路径，勿把现版脚本直接当新文档预加载；增加hook安装状态诊断/就绪检查；尽快做真实地图/战斗/遇敌隔离副本验收（需另行测试，单机离线）。

## D. 边界/下轮
- 1.87.92仅修复作弊脚本移速持久化顺序+新增断言；不改变已通过的 MZ CDP/字体行为。H1.87.92安装/selftest/镜像见release notes/提交。
- 下轮：作弊脚本挂接进MZ CDP产品路径（就绪检查/诊断）、真实地图/战斗验收边界；Unity Mono运行验证；G7 Unity TMP/Godot/MV-MZ/Electron字体fallback；G1合成桥；G5新游戏回归。
