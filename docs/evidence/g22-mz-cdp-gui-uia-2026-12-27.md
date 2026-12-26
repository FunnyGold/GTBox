# G2.2 MZ CDP 真实 GUI/UIA 验收（H1.87.91，2026-12-27）

- 方法：真实启动 H 安装版 `H:\Game\Other\GTBox\GTBox.exe`（版本1.87.91+5abef4d2），GTBOX_DATA_DIR 指向隔离 `r129-gui-mz\data`（library.json 只有一个游戏：Kingdom of Collars 已有审计副本 `r127-mz-cdp\copies\kingdom`，Id f848ca…；未复制/未改原件/未用真实H数据）；用户规则合规（无新备份到H/audit）。Home/APPDATA/LOCALAPPDATA/TEMP隔离。UIA/真实点击脚本在 audit `r129-gui-mz\scripts\lead-gui*.ps1`；日志/截图在 audit `r129-gui-mz\logs|evidence`，轻证据复制到 `tools/compat-other-games-r127/evidence/mz-gui-*`。
- 前置：CLI extract 到该审计副本（生成 `kingdom.zh-CN.gtbproj` 3/18262条已译），仅写入 `New Game→新游戏`、`Continue→继续`、`Options→选项` 三条（真实位置 data/System.json terms.commands[18/19/11]）。

## 实测步骤/结果
1) **真实运行方式弹窗**：启动 GTBox → 主窗口「GTBox — 游戏翻译工作台」→ 真实点击 `RunModeButton`（name=运行，rect733,589,42x36）→ 打开 `运行 · kingdom`（hwnd0x2607D4，840x730）。UIA 实读：
   - `RunModeEmbedButton` 启用（嵌入模式，默认项；FirstEnabled=Embed 由 selftest 保证；脚本未读取 IsSelected 属性）；
   - `RunModeLaunchAttachButton` **启用**，说明实读含「实验路径（MZ）：由 GTBox 启动原 exe 并附带本机回环 CDP 端口…独立浏览器配置…不改游戏文件…旧版 NW.js 不支持这些端口参数会明确失败，可改用嵌入模式或仅打开游戏」；
   - `RunModeLaunchOnlyButton` 启用；`RunModeAttachExistingButton` **禁用**，DisabledReason：`该引擎（RPG Maker MZ）不支持显式附加已打开的游戏窗口；请选择嵌入模式或仅打开游戏`；`RunModeCancelButton`/`RunModeConfirmButton` 可见启用。
2) **选择 LaunchAttach→确认**（真实点击 `RunModeLaunchAttachButton` + `RunModeConfirmButton`）：约5.3s 找到 Game.exe（主进程 pid 1768/另一轮12220；exact路径`r127-mz-cdp\copies\kingdom\Game.exe`），命令行实读：
   `Game.exe --remote-debugging-port=64425 --remote-debugging-address=127.0.0.1 --user-data-dir="H:\...\r129-gui-mz\data\nw-cdp\f848ca69225ab8a170a551a7309e07ea"`（**无 --no-sandbox**；无固定端口复用；配置目录在隔离GTB数据`nw-cdp\<id>`，不在游戏目录）。初始进程采样含该端口同路径的renderer子进程。
3) **中文实际显示**：等待约12s，找到游戏独立窗口title=`Kingdom of Collars` hwnd0x1609AC rect=544,208,832x663，窗口截图 `mz-gui-kingdom-window.png` RapidOCR 实读：`Kingdom of Collars / GT / Kingdom / of / Collars / 新游戏 / 继续 / 选项 / TL: BlueLatex`（另有自己 GT 悬浮按钮）。真实产品 GUI 注入成功，不是仅Core harness。
4) **GT悬浮工具栏真实文案**：真实点击覆盖层 GT按钮（`GTBox 覆盖层` 64x44→430x560）→ UIA实读：
   - 标题 `GTBOX · 运行覆盖层`，游戏 `kingdom`
   - **`MV/MZ 原窗口 · CDP 注入（实验）`**
   - 显示 `运行时翻译：开（点击关闭）`、`运行时统计`、`截图`、`结束游戏`、`关闭工具栏`；未出现Electron；能力/详情不谎称作弊/实时地图。
   - UIA json：`mz-gui-overlay-uia.json`；屏幕截图 `mz-gui-runmode-screen.png`/audit `after-gtclick-screen.png`。
5) **关闭工具栏语义**：真实点击 `关闭工具栏` → 弹出对话框 `GTBox`（hwnd0x1D09B6，455x195，UIA Pane name=是(Y)/否(N)），提示实读「关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。确定关闭悬浮工具栏吗？」→ 真实点击 `是(Y)` → 2s后检查：**Game根PID19644仍存活（rootAlive=True，进程列表有19644:Kingdom of Collars）**；`GTBox 覆盖层` 窗口数0（已关闭）；GTBox主进程存活。→ 关闭工具栏只断开工具层，游戏继续，未误杀。
   - 说明：第一次stage3脚本用 `Get-Process -Id $gamePids` 集合检查打印空 `gameAlivePids=`，经stage3d补充直接 root PID检查+全部Game列表harness确认是检查写法问题（rootAlive=True）；最终结论以stage3d为准。Stage3d结束后脚本按exact PID清理了本次自有Game/GTBox（不影响其他代理的Game实例）。
6) **清理**：各阶段只清本次own GTBox PID树与 exact path Kingdom Game树；最终自有残留0。未动真实H数据/原件；audit副本仅多了extract生成.gtbproj/可能日志，记录检查。未复制游戏。
- 轻证据：`mz-gui-runmode-uia.json`、`mz-gui-overlay-uia.json`、`mz-gui-kingdom-window.png`、`mz-gui-kingdom-window-ocr.json`、`mz-gui-close-dialog-uia.json`、`mz-gui-stage1/2/3-close-log.txt`；audit完整 `r129-gui-mz`。
- **边界**：单样本 Kingdom、3条标题级词典；未做完整流程翻译、存档/设置改变、多轮冷/暖稳定性、失败超时回退、Caves的真实GUI（其Core产品会话另见`g22-mz-cdp-product-sessions-2026-12-27.md`）；MV仍不开放。未改产品源码/未push。
