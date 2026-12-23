# Round44 准备：需求②首版「显式附加运行中游戏」独立回归计划（H1.87.59+，尚未安装；当前不启动GUI）

## 状态
- 当前H仍1.87.58（mtime02:22:04），HEAD7913995c仅Round43文档；源码未出现附加运行/断开附加字样；等lead构建安装1.87.59通知后执行。
- 不启动GUI/不改产品/不碰真实库、模板、真实H data、游戏存档；无副本/无额外备份/无Steam。脚本/证据在外部 `H:\File\DeepSeek\gtbox-audit-20261224\r44-explicit-attach\`；最终轻报告/证据交lead收repo。

## 真实回归矩阵（安装H1.87.59后）
1. **显式附加（Native Embed）WOLF×2轮 + UTW×2轮**（每轮独立data/home）：
   - 预先直接启动真实WOLF2.23/UTW库洛到可见主窗，记录PID/hwnd/rect/client；不复制/不改存档。
   - 启动真实H，找主窗显式附加入口（UIA Name/Aid含`附加运行`/`AttachRunningButton`/`打开后附加`；如藏`更多操作`自动展开寻找）。第1轮先点附加→读**能力确认**ThemedDialog：须含①仅接管/只接管现有窗口②不保证运行时译文/不重写③不结束/不杀原游戏/取消不影响原游戏；点**取消**→原Game仍alive顶层可见、无host/无新Game；再次点附加→同提示→点**确定**。
   - 确认接管：全程同PID/同HWND，无新Game；host出现/嵌入；悬浮GT可见/展开；**按钮含`断开附加`（或断开附加并关闭宿主），不含`结束游戏`**；对齐`对齐游戏分辨率`→WOLF host976×578/area960×540/game960×540；UTW host1536×863/area1520×825/game1520×825，1:1。
   - **host去重**：实际嵌入后再次点主窗附加入口→已有host保持仅1个（同hwnd/同game child），不创建第二host/不重复嵌入；如出现已附加Info/Toast读取并关闭。
   - **断开附加**：点悬浮`断开附加`→如出现确认读文案（只解除嵌入不会结束原游戏）点确定→观察原Game PID仍alive、恢复顶层可见窗口（非隐藏孤儿）、host消失、H回主窗、无新Game；记录hostGoneMs/mainFgMs/原Game存活/顶层rect。完成后仅清自有预启动Game/H，最终GTBox/Game=0。
2. **无运行游戏点附加**（WOLF/UTW各1如时间）：H独立data、不预启动；点附加→信息弹窗须含`未检测到`/`没有检测到`/`运行中`及不启动说明；无确认弹窗；点知道了→等3-5s确认无新Game进程/无host；关闭回主窗残0。
3. **不支持引擎**（MV或Twine/Electron实库条目在独立data副本）：如MV `A Nursery Tale Story` / Twine `Ashfall RPG v0.6.4`；点附加→提示不支持/请用注入运行或写回，**不弹确认框**、不启动进程（3s无新Game/目标exe）、无host；点知道了关闭残0。（可选Electron同。）
4. **取消不杀原游戏**：合并在第1项第1轮执行并单独记录。
5. **回归现有`注入运行`**（WOLF，如时间UTW）：fresh data无预启动→H点注入运行→确实新起自有Game→嵌入→对齐1:1→悬浮按钮含`结束游戏`（正常自启）→关闭宿主（或正常结束）→自有Game结束/gameGone≥0、回主窗、残0；确认附加改造未破坏现有自启动。

## 采集/证据
每轮轻证据：`summary.json`（H版本/hash、preGame PID/hwnd/rect/client、确认/取消/无候选/不支持弹窗原文+按钮、attach同PID/hwnd/无新PID快照、host/overlay按钮names、对齐前后几何/DIP/同rect、去重host数量、断开后原Game PID/alive/顶层rect/visible、关闭毫秒、残0、checks）、`events.log`、关键UIA快照与host日志；大输出/console外部audit，work轮末清理；最终轻报告/证据交lead收repo。脚本先只静态解析，不运行直到安装H1.87.59通知且空档确认（一次一个H，不抢chona）。
