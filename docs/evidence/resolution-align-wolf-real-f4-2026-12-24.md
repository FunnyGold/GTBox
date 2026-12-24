# Round61 WOLF真实F4 Change Display谨慎尝试（H1.87.66安装版）：已真实keybd_event VK_F4一次、观察4.15s无client/outer/style变化→不适用；正常关闭残0；如实记录Game.ini mtime被写（长度156B不变）

## 0. 结论（F4真实发送一次但未改几何/样式，任务规定“无变化如实记未改client/不适用”，不判产品失败；无黑屏/全屏/弹框/卡死；正常关闭残0；游戏目录仅Game.ini mtime变化已如实报告）

- 被测 **H1.87.66**：FileVersion **1.87.66.0**，ProductVersion **1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088**，mtime 2026-12-24 10:02:18，SHA256 `30849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实WOLF `Game.exe`；不改源码/不提交；无副本/无备份；隔离GTBox data/home（`r61-wolf-real-f4\work\R61-WOLF-F4\{data,home}`）；只操作H自启自有WOLF/Game；**F4只用一次，未Alt+F4，未再次按F4**；最终GTBox=0/Game=0。
- **开测前只读快照**：WOLF游戏目录`E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12`顶层文件6个（名称/长度/mtimeUtc存`gamefiles-before.txt`）：`Config.exe|299008|2018-05-30T15:54:30Z`；`Game.exe|6365184|2018-06-22T11:38:50Z`；**`Game.ini|156|2026-12-24T02:20:56.9434083Z`**；`GuruguruSMF4.dll|147456|2011-08-09T12:55:54Z`；`ManualTransFile.json|1434500|2026-08-28T10:23:59.9103338Z`；`読んで.txt|4168|2026-08-12T13:34:17Z`。
- **H1.87.66 normal自启WOLF/上屏/default follow**：H PID?（见summary/events）；host ready t+**8716ms**，host`0x50B90`，嵌入自有WOLF子窗`0x6D099E` pid**13648** cls（WOLF启动窗口title乱码内含`F4:Change Display / F8:Change Info`）。默认follow pre：**GetClientRect=960×540 / outer=960×540 at480,281 / GWL_STYLE=0x56000000 / exStyle=0x0 / responding=True / gameCount=1**；MeasureState before：**host1280×860 / area1264×822 / gameClient960×540**；overlay已展开。截图外部`S-desktop-before-F4.png`、`S-host-before-F4.png`。
- **焦点确认**：先`ShowWindow(host,SW_RESTORE=9)`并真实`ActivateWindow(host 0x50B90)`，等450ms+；记录 `foreground=0x50B90`、`foregroundIsHost=True`、childHwnd=0x6D099E；H主窗/overlay正常。
- **真实VK_F4一次**：`[Win32]keybd_event(0x73,VK_F4,down)`→55ms→`keybd_event(0x73,VK_F4,keyup)`，**无Alt**（未按Alt+F4/未点H结束断开）；发送时刻10:33:22.639，`foregroundAtSend=0x50B90=host`。
- **≤4s观察（实际等待观察至约4.64s）**：客户端/外框/样式自始至终未变：
  - after：**client=960×540、outer=960×540 at480,281、style=0x56000000、exStyle=0x0、changed=False、firstChangeAtMs=-1**；
  - **game responding=True / gameProcessCount=1 / game进程存活，无黑屏/全屏/无响应**；`dialogsSeen=[]`（无弹框）；**overlay仍存在**；HAlive=True、appAliveTrue；foreground仍0x50B90；
  - 4s内仅1个签名快照（`f4-observation.txt`：81ms后该状态持续至结束，无变化事件）；
  - 主hostlog读取：**自改日志行`[]`（无“检测到游戏自行改变分辨率”）**；截图`S-desktop-after-F4.png`、`S-host-after-F4.png`（与before同尺寸/大小43653B，外部audit保留）。
- **判读**：F4已真实发送一次但**WOLF未改变嵌入窗口client/outer/style**，也无全屏/弹框/异常；按任务规定如实记 **“F4未改client/几何不适用”**，不判产品失败；因无新client，未执行“对齐/幂等”（没有可跟随的新尺寸，不冒充已验对齐）。
  - 限制：真实键盘事件发送到foreground host（`foregroundIsHost=True`），无法进一步区分WOLF是忽略F4/只切内部渲染或显示设备、还是嵌入子窗焦点未收到该键；按任务只发一次不重试，未改焦点/输入方式再试。
- **正常关闭（未再按F4）**：真实WM_CLOSE宿主→**sent=True、gameGoneMs=1055、hostGoneMs=1055、mainForegroundMs=1055、appAliveTrue、residualPids=[]**；清理后GTBox=0/Game=0，无孤儿。
- **结束后只读比较游戏目录顶层文件（重要如实）**：after仍6文件；`gamefiles-diff.txt`只有同一文件新旧时间各一行：**`Game.ini` 长度156B不变，mtimeUtc由`2026-12-24T02:20:56.9434083Z`变为`2026-12-24T02:33:28.7778024Z`（本地10:20:56.943→10:33:28.778）**；其余5个顶层文件mtime/长度不变。Game.ini变更时间紧邻本次会话收尾（F4在10:33:22.639，主机关闭/游戏退出约10:33:28.7）；**本代理未读取、编辑、删除或还原Game.ini**，不能确定该次mtime写入是F4改变内部显示设置的落盘还是游戏正常退出例行写ini；只如实报告持久修改时间（长度未变）。若需确认具体改动键值需另获授权读文件内容/与基线比较，本轮遵守不读/不改存档内容。
- 脚本checks全7项True（真实发送/无Alt、观察/响应/Halive/无对话框、无变化记录不适用、正常关闭残0、目录前后快照透明）；summary由复用R50脚本输出，`verifier=r50-dynamic-resolution`字段为旧模板字符串（非独立证据名），报告以实际R61输出/events为准。无产品回归/异常/自有残留。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.66.0 / prod1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088 / SHA30849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277 |
| 样本/隔离 | 真实WOLF `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；H1.87.66 normal自启，`GTBOX_DATA_DIR`/APPDATA等隔离到`r61-wolf-real-f4\work\R61-WOLF-F4\{data,home}`；无副本/备份/未改产品源码/未用Steam；仅操作H自启自有WOLF/Game |
| 脚本 | 外部`r61-wolf-real-f4\run-r61-f4.ps1`+`r61-common.ps1`（复用R50 WOLF normal自启/测量基础，移除Win32代理resize；新增游戏目录顶层文件before/after只读快照、Win32 keybd_event VK_F4一次、host激活/foreground记录、4.15s逐段几何/style/Responding/overlay/对话框观察、截图/日志、无变化即不对齐、正常WM_CLOSE关闭、finally仅兜底自有H/Game）；repo副本`tools\compat-resolution-align\run-r61-f4.ps1`、`r61-common.ps1` |
| 轻证据（repo，12文件/33,598B，无PNG/work） | `tools\compat-resolution-align\evidence\library-r61\R61-WOLF-F4\`：summary.txt、checks.txt、events.log、f4-observation.txt、gamefiles-before.txt、gamefiles-after.txt、gamefiles-diff.txt、hostlog.txt、uia-host-before.json、uia-overlay-before-open.json、uia-overlay-open-open.json；根`run-r61-f4-console.txt`；PNG仅在外部audit（S-desktop-before/after-F4、S-host-before/after-F4、S-desktop-before-resize等） |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r61-wolf-real-f4\`（脚本/console/evidence含PNG/work隔离data/home；当前无进程） |

## 2. 未验/限制（如实）

- F4仅一次；未再按第二次，未用其它输入路径重试；未证实WOLF是否收到并处理该键（仅证实foreground=host、keybd_event真实发送一次、4s内无任何几何/样式变化/无新日志/无异常）；未测其它WOLF版本或真实用户手动按键效果。
- 未做对齐/幂等（F4未改client，无新目标可对齐）；WOLF动态分辨率由R50/R51代理验证；F4不适用如实。
- **Game.ini mtime变化如实记录**（长度156B未变；未读内容/未改/未还原），原因无法确定；其它顶层文件未变；未检查子目录/存档（任务要求顶层mtime/长度，不读取上传存档内容）。
- 未人工逐像素查看PNG（截图外部保留；文件大小与几何/Responding作客观证据）；无产品异常/无自有残留/当前GTBox=0/Game=0。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\resolution-align-wolf-real-f4-2026-12-24.md`；外部audit同副本`...\r61-wolf-real-f4\resolution-align-wolf-real-f4-2026-12-24.md` |
| 轻证据（repo，12文件/33,598B） | `tools\compat-resolution-align\evidence\library-r61\R61-WOLF-F4\` + 根`run-r61-f4-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r61-wolf-real-f4\` |
| 脚本（repo副本） | `tools\compat-resolution-align\run-r61-f4.ps1`、`r61-common.ps1`（依赖外部`r42-follow-persist\v2-helpers.ps1`） |
| 相关前序 | `docs\evidence\resolution-align-dynamic-library-2026-12-24.md`（R50 WOLF代理固定尺寸拒绝/UTW动态）；`docs\evidence\resolution-align-dynamic-edge-2026-12-24.md`（R51）；`docs\evidence\h18766-cross-feature-regression-2026-12-24.md`（R60 WOLF normal回归） |
| H版本 | FileVersion1.87.66.0；ProductVersion1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088；SHA25630849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277 |
