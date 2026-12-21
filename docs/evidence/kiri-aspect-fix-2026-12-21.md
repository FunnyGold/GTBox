# Kirikiri（对魔忍雪风）嵌入比例缺陷修复证据（2026-12-21）

> 任务：task-84。工作副本 `E:\Downloads\DeepSeek\GTBox`（main 21a1875 上工作树未提交改动；本次只改
> `src\GTBox.Core\Runtime\NativeEmbedSession.cs`，保留 task82 launcher、MZ/Unity/Godot 等他人改动）。
> 未改版本号、未 commit/push/签名/Release、未联网、未碰 H 安装/真实数据/原游戏。所有运行均在自有隔离区
> `E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\`（独立 games 副本、独立 `GTBOX_DATA_DIR`、独立
> APPDATA/LOCALAPPDATA/TEMP）与自有源码快照 `tools\compat-aspect\build\src-snapshot\`（不覆盖共用 bin/obj）。

## 0. 结论摘要

| 项 | 修复前（baseline） | 修复后（fix2） |
|---|---|---|
| 被 GTBox `SetParent` 的游戏窗口 | `TApplication`（VCL 0×0 应用壳，`Process.MainWindowHandle` 指向它） | `TTVPWindowForm`（真正承载画面的顶层窗口，owner 原为 `TApplication`） |
| 游戏窗口几何 | 壳被 `MoveWindow` 成 `1264×711`（容器 1264×822 内按 16:9 fit），并随宿主最大化→`1852×1042`、缩小→`1084×610` | 宿主默认容器 `1264×822`：窗口 `1028×772` 居中，边距 L/R `118`、T/B `25`；客户区 `1028×772` = **1.3316（原生 4:3）** |
| 真正画面窗 `TTVPWindowForm` | **从未被嵌入**：始终顶层 `parent=0x0`、`rect=443,123,1034×834`、`client=1028×772`，最大化/还原/缩小/还原全程不变；只是漂浮在宿主区域上方，被宿主截图 `CopyFromScreen` 截进去，看起来“嵌入了” | 在宿主子树内（`SetParent` 到 HostArea `Static`），`TScrollBox` 客户区 `1024×768` 原样保留 |
| 拉伸/裁切 | 不是 TApplication 里的画面被横向拉伸 33.5%，而是“选错壳 + 真画面独立浮窗”；`TApplication` 被铺成 16:9 放大了 33.5% 的面积比例 | 不拉伸：OCR 框尺寸/相对坐标与裸启动逐项一致（`PLEASE SELECT A LANGUAGE` 恒为 `303×15`，`ALWAYS AS K` `103×12`）；窗口缩放/最大化后仍 4:3 居中 |
| 日志 | 无「嵌入宽高比」行（对 0×0 壳 `aspect=0`，未进入 `if (aspect>0)` 分支，不是异常） | `Kirikiri 原生客户区 1028×772：保持画面 1:1 像素并在宿主内居中（不放大、不裁切）` + `嵌入宽高比：客户区 1.332，窗口 1.240，启动 1.778 → 按原生比例等比` |
| 关闭 | WM_CLOSE 发给壳不生效，关宿主时强杀进程树（triage 原结论） | 默认嵌入态关宿主：`Stop(true)` 发 WM_CLOSE 给真窗 → 2.6–2.8s 强杀 → 宿主自动关 → 主窗回前台，无残留 |

**关键发现（与 triage 原推测不同）**：`TApplication` 是 Delphi/VCL 的 Application 壳，`WS_VISIBLE` 且带标题、
`rect=960,540,0,0`、`client=0×0`；`TTVPWindowForm`（owner=`TApplication`）才是真窗。GTBox 的严格枚举
（`allowOwned:false`）排除了带 owner 的 `TTVPWindowForm`，`MainWindowHandle` 回退选中 0×0 的 `TApplication`，
于是“嵌入”了一个没有画面的空壳，并按 `DesignAspect=launchW/launchH=16:9` 把壳铺成 `1264×711`。

修复分两处，都在 `NativeEmbedSession.cs`（`EmbedDisplay.cs` 未改，`NativeHostWindow.xaml.cs` 未改）：
1. **选对窗口**：严格枚举为空时放宽 owner（仍要求可见顶层、非工具窗、面积 >10000 像素²，与 task82 launcher 子进程同口径）；
   `MainWindowHandle` 回落前做同样的可用性校验（`IsUsableTopLevelGameWindow`），`StartAsync` 等待、接管已运行实例、`TryRecoverGameWindow` 全部走该逻辑。
2. **保持原生 4:3 居中**：嵌入前记下 `TTVPWindowForm` 的原生客户区（本作 `1028×772`）。实测该引擎内部 `1024×768`
   画面**不随窗口尺寸缩放**（fix1 用 FitAspect 放大窗口到 `1095×822` 后，画面仍 1:1 绘在左上，文字框尺寸与相对坐标不变），
   所以最终版在 `Resize`（`stretch=false`，默认 `EmbedAspect=fit`）时对 `EngineId=kirikiri && class=TTVPWindowForm`
   固定为原生客户区尺寸并在容器内居中；其他引擎仍走原 `FitAspect(lockedAspect)` 等比放大路径。

## 1. 环境与构建

- 隔离游戏副本：`E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\games\{kiri-taimanin,kiri-hero4,vxace-sayoko,vxace-lonarpg,mv-nursery}`（从 triage 副本 robocopy 复制；未读写 `triage\` 与原件）。
- 数据/环境：`aspect-fix\runtime\data\<key>-<tag>`、`aspect-fix\runtime\home\<key>-<tag>`；最小离线 settings（ProviderId=echo、无更新、embed：`EmbedLaunchMode=follow`、`EmbedDesignAspect=auto`、`EmbedAspect=fit`、`EmbedAutoRelayout=true`）。
- 自有源码快照：`tools\compat-aspect\build\src-snapshot\`（复制当时 App/Core/third_party/tests/native/dist，不带 bin/obj）。
  最终版 `GTBox.Core.dll` 时间 `2026-12-21 10:21` 左右构建（Debug `net10.0-windows10.0.19041.0`），**0 错误**。
- 最终 `NativeEmbedSession.cs` SHA-256：`3A7D23DDD67797FAB02F60109B1D343B0F5C11005667DF1B4092222BADC747DE`
  （工作树 `EmbedDisplay.cs` 未改，SHA-256 `3AFC974AC3F4CA7225162782900C98165C9CF69C98343CA7EF83662A4B977C52`）。
- 本文中证据路径相对仓库：`tools\compat-aspect\evidence\...`。
  修复前源码存 `evidence\baseline-NativeEmbedSession.cs.txt` / `baseline-EmbedDisplay.cs.txt`；本次增量 diff 存 `evidence\NativeEmbedSession.fix.diff`。

## 2. 裸启动实测：TTVPWindowForm / TApplication 双窗关系（probe-direct.ps1）

命令：`powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\probe-direct.ps1 -ExePath <隔离副本>\Taimanin_Yukikaze.exe -OutDir <证据> -ObserveSec 11`
（无参数裸启动；每 ~120ms 枚举该 PID 的 top-level + 全部后代窗；证据 `evidence\direct-before\`）。

| 相对时间 | 窗口事实（`windows.log` / `timeline.txt`） |
|---|---|
| t+0.06s | `TApplication` hwnd 0x5D0866，`owner=0x0`，初始不可见，`rect=960,540,0,0 client=0×0 style=0x84CA0000`；`IME Default IME` 子属 |
| t+0.27s | `TTVPMainForm`（title `Control` 乱码），`rect=182,182,137×51`，不可见，`owner=TApplication`；两个 `TPUtilWindow`（toolwindow） |
| t+0.48s | 一个临时 `TTVPWindowForm` 0x4B0B4E（title 空，`rect=26,26,323×227`，不可见，owner=TApplication，子 `TScrollBox` 307×155）——稍后被销毁/替换，不是最终游戏窗 |
| t+0.79s | 最终 `TTVPWindowForm` hwnd 0x4C0B4E：`owner=0x5D0866(TApplication)`、`parent=0x0`、顶层、`rect=26,26,1034×834`、**`client=1028×772`（4:3=1.3316）**、`style=0x06CA0000`，尚不可见；子 `TScrollBox` hwnd 0x230BCE，`rect=29,85,1028×772`、**`client=1024×768`（4:3）** |
| t+1.14s | `TTVPWindowForm` 变为可见（`style=0x16CA0000`），`rect=443,123,1034×834`，`TScrollBox` screen 446,182，`client=1024×768`；同时 `TApplication` 的 `WS_VISIBLE` 被置上（但仍是 `rect=960,540,0,0 client=0×0`） |
| t+1.47s | `TApplication` title 改为“对魔忍雪风”；t+2.50s `TTVPWindowForm` title 改为“对魔忍雪风”，此后稳定 |
| t+11.2s 截图 | `window.png`（1034×834）OCR：`PLEASE SELECT A LANGUAGE` 等语言选择屏；`BOX 366 388 303 15 PLEASE SELECT A LANGUAGE`、`BOX 484 528 103 12 ALWAYS AS K`、`BOX 734 457 48 16 繁 體 中` |

结论：**实际画面在 `TTVPWindowForm` 的 `TScrollBox` 内（1024×768）**；`TApplication` 是 0×0 的 VCL 应用壳且为
`TTVPWindowForm` 的 owner；`TTVPMainForm` 是不可见辅助窗；`TPUtilWindow`/`IME`/`GroupyListen*` 均不可见或工具窗。
裸启动的 `1034×834/客户 1028×772` 来自游戏自身设定（`1024×768` 内容 + 2px 边框 + 标题栏/边框），不是 GTBox 给的。

## 3. GTBox 修复前基线（tag `kiri-taimanin-baseline`，当前源码未改 NativeEmbedSession 时自建快照）

证据 `evidence\real\kiri-taimanin-baseline\`（result.json / timeline.txt / gtbox-full.log / 03-*.png|ocr|json）。

- 10:06:38 GTBox 启动游戏 PID 28072（直接 CreateProcess，无 launcher）。**`[接管检查]` 未命中→直接启动**；日志仅 3 行：
  `[接管检查]`、`[启动器追踪] 启动前快照`、`强制结束进程树 PID=28072`；**没有任何「嵌入宽高比」/「父窗口」/游戏比例日志**。
- t+3.09s 宿主（GTBox · 对魔忍雪风，顶层 320,110,1280×860）“嵌入”子窗：
  `0x2C0B90 cls=TApplication pid=28072 rect=328,195,1264,711 client=1264×711 parent=0x230C42(宿主 Static)`。
- 同一时刻真画面窗：`0xF0C2E cls=TTVPWindowForm pid=28072 top=True parent=0x0 owner=0x2C0B90(TApplication) style=0x16CA0000 ex=0x00010110 rect=443,123,1034×834 client=1028×772`；
  子 `TScrollBox` 0x2A0B7E `rect=446,182,1028×772 client=1024×768`。**它是顶层独立窗口，不在宿主子树**。
- 四个阶段（`03-maximized/restored/shrunk/regrown.json`）真窗 `TTVPWindowForm` 始终 `rect=443,123,1034×834 client=1028×772`，**一次也没被 MoveWindow**；
  随宿主变化的只有 `TApplication`：restored `328,195,1264×711 client 1264×711`（+33.5% 宽高比）、maximized `34,30,1852×1042`、shrunk `328,196,1084×610`。
- 宿主截图 `03-host.png` OCR 读到语言选择（`PLEASE SELECT A LANGUAGE` BOX `489 401 303 15`），但其中文字大小 `303×15` 与裸启动完全相同，
  且屏幕位置 = 真窗屏幕坐标 + 原生客户区偏移（(443+3+363, 123+59+329)=(809,511) → host 截图坐标 `(489,401)`）——是浮在上面的真窗被 `CopyFromScreen` 截入，不是嵌进 TApplication 的画面。
- `03-real-top-F0C2E.png` 单独截取该顶层真窗仍为语言选择屏，进一步证明它独立存在。

### 3.1 GTBox 哪一步把 1028×772 变成 1264×711

1. `StartAsync` 等窗循环：`PickGameWindow(root)` → `PickVisibleMainWindowByPid(pid, allowOwned:false)`。
   该函数跳过 `GetWindow(h, GW_OWNER) != 0` 的窗口 → `TTVPWindowForm`（owner=TApplication）被排除；
   `TApplication` 虽 `IsWindowVisible=true`、无 owner，但面积 0，`bestArea > 10000` 不成立 → 返回 0。
2. 回落 `gameHwnd = root.MainWindowHandle` → .NET 的 MainWindowHandle 选中带标题且 WS_VISIBLE 的 `TApplication`（0×0）。
3. `Embed(TApplication)`：`GetClientRect`=0×0 → `haveClient=false`、`windowAspect=0`、`aspect=0` → `if (aspect > 0)` 为假 →
   `GameAspect` 保持 0，**不写「嵌入宽高比」日志**（所以 triage 看到的“没有该行”是 aspect=0 的自然结果，不是异常吞掉；本次顺手给 catch 加了 Warn 日志）。
4. `NativeHostWindow` 默认 `EmbedDesignAspect=auto` → `DetectDesignAspect(kirikiri)=0` → 回退 16:9，`launchW×launchH=FitAspect(16/9, 1264×822)=1264×711`；
   `NativeEmbedSession.StartAsync` 又把会话 `DesignAspect=launchSize=1264/711=1.7778`。
5. `Resize(width=1264,height=822,stretch=false)`：`GameAspect=0` → `lockedAspect=DesignAspect=1.7778` →
   `FitAspect(1.7778,1264,822)` = `1264×711`，居中 `(0,55)` → `MoveWindow(TApplication, 0,55,1264,711)` → 屏幕 `328,195,1264×711`。即 **TApplication 被按 16:9 铺满**；真窗未动。

## 4. 修复内容（仅 `src\GTBox.Core\Runtime\NativeEmbedSession.cs`）

增量 diff：`tools\compat-aspect\evidence\NativeEmbedSession.fix.diff`（相对修复前快照，172 行）。
行号对应最终文件：

| 位置 | 修改 |
|---|---|
| L103-111 接管已在运行的实例 | 先用 `PickGameWindow(adopted)`，再 `UsableMainWindowHandle(adopted)`，最后才保留原 `adopted.MainWindowHandle` 兜底 |
| L233 `StartAsync` 等窗循环 | `root.MainWindowHandle` 前改用 `UsableMainWindowHandle(root)`（只接受可见、非 toolwindow、面积>10000 的顶层窗口） |
| L444-460 `Embed()` | 在改样式/`SetParent` 前、已有 `haveClient` 基础上：若 `Game.EngineId=="kirikiri"` 且窗口类为 `TTVPWindowForm`，记录 `_keepNativeClientSize=true`、`_nativeClientWidth/Height = cr.Right-Left, cr.Bottom-Top`，并 `Log.Info("Kirikiri 原生客户区 … 保持画面 1:1 像素并在宿主内居中")` |
| L474 `Embed()` catch | `catch { }` → `catch (Exception ex) { Log.Warn("嵌入宽高比探测失败：" + ex.Message); }` |
| L494-504 `Embed()` 首次摆放 | 若 `_keepNativeClientSize`：读宿主子窗客户区，直接把 `_lastWidth/_lastHeight` 定为原生客户区尺寸、`_lastX/_lastY=(hostClient - native)/2`，再 `MoveWindow`（避免先 800×600 再还原） |
| L512-525 字段/助手 | `_keepNativeClientSize`、`_nativeClientWidth/Height`；`IsWindowClass(hwnd,"TTVPWindowForm")`（`GetClassNameW`，L1473 新增 P/Invoke） |
| L672-685 `Resize()` | 在 `lockedAspect`/FitAspect 分支前新增：`if (!stretch && _keepNativeClientSize && native>0) box = ((width-nativeW)/2, (height-nativeH)/2, nativeW, nativeH);` 之后仍走 `ApplyCalibration`、记录 `_last*`、`MoveWindow`。`stretch=true` 或非 Kirikiri/TTVPWindowForm 时行为完全不变 |
| L1331-1367 窗口挑选 | `PickGameWindowByPid`：先 `allowOwned:false` 严格枚举，为空再 `allowOwned:true` 放宽 owner（仍要求 `IsWindowVisible`、非 `WS_EX_TOOLWINDOW`、`area>10000`）；新增 `IsUsableTopLevelGameWindow`、`UsableMainWindowHandle`；`PickCandidateWindowByPid` 保持不变 |
| L1415 `TryRecoverGameWindow` | 重找窗口同样 `PickGameWindow → UsableMainWindowHandle → MainWindowHandle` |

设计取舍：
- 放宽 owner 只在**严格枚举为空**时启用，已有可见无 owner 主窗的游戏（Unity/Godot/VX Ace 等）选窗行为不变；`BuildLauncherPicks` 原本对启动器子进程走 `PickGameWindowByPid`→`PickCandidateWindowByPid`，现在第一步即能拿到 `TTVPWindowForm`，仍保留第二步兜底，task82 launcher 逻辑未删改。
- 不靠修改 `EmbedDisplay.IsTrustworthyAspect`/`DetectDesignAspect` 或默认 16:9 来“修”：对魔忍风雪根因在选窗；选对后 `GameAspect=客户区 1.3316` 本身可信，`FitAspect` 对普通引擎仍正确。
- **为什么最终不放大小画面**：fix1（仅选窗）把真窗按 `FitAspect(1.3316)` 放大到 `1095×822`；实测文字框仍 `303×15` 且相对窗口坐标 `(363,329)` 不变（原生亦为 `(363,329)`），即 TTVPWindowForm 的 `1024×768` 内容不随窗口尺寸缩放，只是 1:1 画在左上，右/下留白 71/54px、不居中。因此最终版固定为原生客户区 `1028×772` 并居中，换任何窗口尺寸都不拉伸、不裁右下。
- 未改 `NativeHostWindow.xaml.cs`（lead 曾批准必要时改）：现有 App 的启动尺寸/Fit 调用无需变动；`Resize(panelW,panelH,stretch)` 的 width/height 即 HostArea 容器 `1264×822`。未改 `EmbedDisplay.cs`。未动版本/其它文件。

## 5. 修复后验收（fix2，最终源码自建快照）

### 5.1 对魔忍风雪：嵌入 + 缩放/最大化 + OCR + 关闭（`run-real.ps1 -Key kiri-taimanin -Tag fix2 -WaitSec 32 -ObserveSec 8 -StressResize -CloseMode game`）

证据：`evidence\real\kiri-taimanin-fix2\`（`result.json` verdict=**PASS**、`timeline.txt`、`gtbox-full.log`、`03-host.png/.ocr.txt`、`03-maximized/restored/shrunk/regrown.png/.ocr.txt/.json`、`03-window-tree.txt`、`03-running-snapshot.json`、`04-before-close.processes.json`、`05-after-close.png`）。

日志：
```
[10:22:45] INFO  Kirikiri 原生客户区 1028×772：保持画面 1:1 像素并在宿主内居中（不放大、不裁切）
[10:22:45] INFO  嵌入宽高比：客户区 1.332，窗口 1.240，启动 1.778 → 按原生比例等比
[10:23:25] INFO  会话进程未响应关闭请求，强制结束进程树 PID=10764
```

宿主窗口（GTBox · 对魔忍雪风，`HwndWrapper[GTBox]`）子树（`03-running-snapshot.json` / `03-window-tree.txt`）：
`Static 0xC80606`（HostArea 容器，`style=0x56000000 ex=0x0`）→ `TTVPWindowForm 0x6B08D6`（pid 10764，`style=0x56000000 ex=0x00010010`，`owner=0x300AFC TApplication`）→ `TScrollBox 0x32094A`（`ex=0x00010200`）；`TApplication` 仅在进程顶层列表中、`rect=960,540,0×0`，不再被嵌入。

几何（Win32 `GetWindowRect`/`GetClientRect`，屏幕物理像素）：

| 阶段 | 宿主顶层 rect | HostArea Static rect | TTVPWindowForm rect | 其客户区 | 容器内边距 L/T/R/B | 客户区比例 |
|---|---|---|---|---|---|---|
| 默认嵌入（restored） | 320,110,1280×860 | 328,140,1264×822 | **446,165,1028×772** | **1028×772** | 118 / 25 / 118 / 25（对称居中） | **1.3316** |
| 最大化（ShowWindow SW_MAXIMIZE） | 0,0,1920×1080 | 8,30,1904×1042 | 446,165,1028×772 | 1028×772 | 438 / 135 / 438 / 135（对称居中） | 1.3316 |
| 还原（SW_RESTORE） | 320,110,1280×860 | 328,140,1264×822 | 446,165,1028×772 | 1028×772 | 118 / 25 / 118 / 25 | 1.3316 |
| 缩小宿主到 1100×760 | 320,110,1100×760 | 328,140,1084×722 | 356,115,1028×772 | 1028×772 | 28 / **-25** / 28 / **-25**（水平居中；容器高 722<772 时上下各居中裁 25px，不拉伸） | 1.3316 |
| 恢复原宿主大小（regrown） | 320,110,1280×860 | 328,140,1264×822 | 446,165,1028×772 | 1028×772 | 118 / 25 / 118 / 25 | 1.3316 |

`TScrollBox` 客户区：默认/最大/缩小全程 `1024×768`（原生 4:3 画面），窗口 rect 与其父 TTVPWindowForm 同步；`TTVPWindowForm` clientOrigin = 窗口原点（已去边框/标题栏，`style=0x56000000`、`ex=0x00010010`、`parent=HostArea Static`、`owner=0x300AFC TApplication`）。
（1100×760 是脚本 `MoveWindow` 强压的极端小尺寸；正常最小化/最大化/还原及默认 1280×860 宿主下均完整容纳 1028×772。宿主 WPF `MinWidth=940 MinHeight=600`，容器更小时同样居中裁剪，不拉伸。）

截图 OCR（`03-host.ocr.txt` 等，与裸启动对比）：

| 文本 | 裸启动 `direct-before/window.png`（外框 1034×834） | fix2 默认 `03-host.png`（1280×860 整宿主截图） | fix2 最大化 | fix2 缩小 |
|---|---|---|---|---|
| `PLEASE SELECT A LANGUAGE` | `BOX 366 388 303 15` | `BOX 489 384 303 15` | `BOX 809 494 303 15` | `BOX 399 334 303 15` |
| `ALWAYS AS K` | `484 528 103 12` | `607 524 103 12` | `927 634 103 12` | `517 474 103 12` |
| `繁 體 中` | `734 457 48 16` | `875 454 47 16` | `1177 563 48 16` | `767 403 48 16` |

- 文本内容保留：默认/最大化/还原/regrown 都读到 `PLEASE SELECT A LANGUAGE`、`ENG 凵 SH`(NG SH)、`体 中`、`繁 體 中`、`ALWAYS AS K` 等语言选择项；
  宿主 UIA 按钮 `最小化 | 最大化 | 关闭`，文本 `GT | 对魔忍雪风 | 已嵌入（父窗口 0x…）`；宿主截图 `meanLuma=68.28 std=100.85 darkRatio=0.5244 colors=99`（有画面，非黑屏）。
- 证明不拉伸/不缩放：每个阶段的 OCR 框宽高与裸启动**完全相同**（303×15 / 103×12 / 48×16），且框相对 `TTVPWindowForm` 原点的坐标恒为 `(363,329)`。换算：宿主截图坐标 = 游戏窗口屏幕原点 − 宿主窗口屏幕原点 + `(363,329)`；默认/还原 `(446-320+363, 165-110+329)=(489,384)`；最大化 `(446-0+363, 165-0+329)=(809,494)`；缩小 `(356-320+363, 115-110+329)=(399,334)`。即画面保持原生 1024×768 **1:1 像素**、无任何缩放变形，仅窗口在容器内居中移动。
- 视觉未做人工目视（子代理模型无图像输入、modlens 未配置视觉 provider）；以上为真实 Win32 几何 + 像素统计 + Windows.Media.Ocr 坐标/文本证据。

关闭测试（`fix2` 与 `fix2close2`，`evidence\real\kiri-taimanin-fix2close2\`）：
- 向嵌入的 `TTVPWindowForm`（`0x3B0A60`，title 对魔忍雪风）发 WM_CLOSE `sent=True`。**第一轮 12s 内游戏未退出**（`aliveGamePids=29684`、`hostAlive=True`、`mainFg=False`）；脚本的退出确认框检测本轮 `exitDialogs=0`（未捕获到对话框，未实际点“是/否”；triage 裸启动证据显示裸启动 WM_CLOSE 会弹游戏自带“确认” 206×113 对话框，嵌入态该确认流程本环境未走通验证）。
- 第二轮通过宿主 UIA「关闭」：`Stop(true)` 对游戏窗发 WM_CLOSE，2.5s 后 `Kill(true)` 清理本次会话进程树；观察 `gameGoneMs=2790 / hostGoneMs=2790 / mainForegroundMs=2790`，`aliveGamePidsAfter=[]`、`hostStillAlive=false`、`returnedToMain=true`（前台 `GTBox — 游戏翻译工作台`，pid 20668，主窗按钮数 18）。**关宿主→清理→回主窗无残留 PASS**。
- `fix1` 运行同样因脚本当时把 WM_CLOSE 发给 `TScrollBox` 而第二轮关宿主成功（旧脚本局限，已改为优先 `TTVPWindowForm`）。

### 5.2 回归：kiri-hero4 launcher（tag `kiri-hero4-fix2`，`CloseMode=host`，最终源码构建）

证据 `evidence\real\kiri-hero4-fix2\`，`result.json` verdict=**PASS**（hostSeen=true embeddedSeen=true aliveAfter=[] returnedToMain=true）。
- launcher 子进程接管仍生效（日志）：`启动器 PID=26700 已退出（exit=0）→ 发现同根子进程 PID=26076 → 已有可见窗口 HWND=0x3D0A60 → 接管为会话真正的游戏进程`；无“重试启动已发出”。
- 新日志：`Kirikiri 原生客户区 1024×768：保持画面 1:1 像素并在宿主内居中（不放大、不裁切）` + `嵌入宽高比：客户区 1.333，窗口 1.292，启动 1.778 → 按原生比例等比`。
- 宿主子树：`Static rect=328,140,1264×822` → `TTVPWindowForm rect=448,167,1024×768 client=1024×768` → `TScrollBox rect=448,167,1024×768 client=1024×768`（水平/垂直均居中：`8+(1264-1024)/2=448`、`30+(822-768)/2=167`）。
- 截图 OCR（`03-host.ocr.txt`）：读到了标题与主菜单 `START / OPTION / … / GAME END / EXTRA` 等（`meanLuma=123.18 darkRatio=0.1619 colors=3000`），画面正常。
- 关宿主：`gameGoneMs=2694 / hostGoneMs=2885 / mainForegroundMs=2726`，`aliveGamePidsAfter=[]`、`returnedToMain=true`。

### 5.3 回归：sayoko（VX Ace，tag `vxace-sayoko-fix2`，`CloseMode=game`，最终源码构建）

证据 `evidence\real\vxace-sayoko-fix2\`，`result.json` verdict=**PASS**（first round：gameGoneMs=317 / hostGoneMs=321 / mainForegroundMs=324；returnedToMain=true）。
- 非 Kirikiri 未进入 `_keepNativeClientSize` 分支：`RGSS Player` 子窗 `rect=422,140,1075×822 client=1075×822`，日志 `嵌入宽高比：客户区 1.308，窗口 1.236，启动 1.778 → 按原生比例等比`，与原行为一致（FitAspect 等比放大到容器 `1264×822` 内的最大 1.308 尺寸 1075×822，居中黑边）。
- 关游戏第一轮即退出（`host-UIA-关闭` 走的是 VX Ace 的关闭路径/或游戏自身退出），无残留。

### 5.4 自测（隔离数据、最终源码快照 Debug）

`GTBox.exe --selftest`（`GTBOX_DATA_DIR=tools\compat-aspect\build\selftest-data`，exe 在快照输出目录）：
`结果：通过 1401 / 1401  ✔ 全部通过`（`evidence\selftest.log`，日志 `selftest-20261221-103456.log`）。
注：脚本 `WaitForExit` 因 stdout 重定向管道写满而超时后，子进程已自行退出（检查 `Get-CimInstance` 无本次 selftest 残留进程），结果行取自 `selftest.log` 末尾。

### 5.5 未在本子代理实测的项（如实列出）

- **LonaRPG（VX Ace）、MV（mv-nursery）、Twine（ashfall）**：未跑。原因：按 lead 10:28/10:36 “立即收尾、不再扩测试”。代码层：`Resize` 的 Kirikiri 分支要求 `EngineId=="kirikiri" && 类名 TTVPWindowForm`，VX Ace 的 `RGSS Player` 与 MV/Twine 的 WebView2 路径不进入该分支；NativeEmbedSession 的选窗逻辑仅对严格枚举为空的进程才放宽 owner。建议 lead/主批次补跑：`run-real.ps1 -Key vxace-lonarpg -Tag fix2 -CloseMode game -WaitSec 70 -ObserveSec 6`、`-Key mv-nursery -Tag fix2 -CloseMode host -WaitSec 45 -ObserveSec 12`；Twine 无 exe，`run-real.ps1` 不适用（Web 内置路径）。
- **嵌入态游戏退出确认框的“是”按钮点击**：未验证成功（见 5.1）；仅验证关宿主清理路径。
- 人工目视观感：未做（见 5.1 说明）；验证手段为 Win32 几何、OCR 文本框、像素亮度/颜色统计。
- 未跑主分支共用 `bin` 的构建/发布/1.87.22 打包：由 lead 集成。

## 6. 证据文件索引（tools\compat-aspect\）

| 路径 | 内容 |
|---|---|
| `WinAspect.cs` | 窗口树探针（top-level + 全部后代，含 owner/parent/style/exstyle/rect/client/clientOrigin/zoomed） |
| `probe-direct.ps1` | 裸启动时间线探针（输出 windows-*.txt/windows.log/timeline.txt/window.png+ocr/result.json） |
| `run-real.ps1` | 真实 GTBox UIA→嵌入→窗口树/几何/OCR→`-StressResize`（最大化/还原/缩到1100×760/恢复）→退出确认框记录→关游戏/关宿主→回主窗；隔离数据在 `aspect-fix\runtime` |
| `evidence\direct-before\` | 裸启动 11s 全部窗口树变化、window.png、ocr、timeline |
| `evidence\real\kiri-taimanin-baseline\` | 修复前 GTBox 基线（TApplication 1264×711；TTVPWindowForm 独立浮窗；各阶段 json/png/ocr；日志） |
| `evidence\real\kiri-taimanin-fix1\` | 只修选窗后（TTVPWindowForm 1095×822 等比窗口，但内容 1:1 左上不居中 → 引出最终版） |
| `evidence\real\kiri-taimanin-fix2\` | 最终版对魔忍：语言选择 OCR、四阶段几何/OCR、PASS |
| `evidence\real\kiri-taimanin-fix2close2\` | 最终版对魔忍：WM_CLOSE 真窗 + 关宿主清理回主窗 PASS（exitDialogs=0 如实记录） |
| `evidence\real\kiri-hero4-fix2\` | kiri-hero4 launcher 回归 PASS（日志/几何/OCR/关闭） |
| `evidence\real\vxace-sayoko-fix2\` | sayoko 回归 PASS |
| `evidence\selftest.log` | 1401/1401 自测日志 |
| `evidence\baseline-*.txt`、`NativeEmbedSession.fix.diff` | 修改前源码与本次增量 diff |
| `build\src-snapshot\` | 自有隔离源码快照 + Debug 输出（非仓库真源；真源是 `src\`） |

## 7. 复跑命令

```powershell
# 把 src\ 同步到自有快照（仅拷贝需改的源码文件）并构建
$snap = 'E:\Downloads\DeepSeek\GTBox\tools\compat-aspect\build\src-snapshot'
Copy-Item 'E:\Downloads\DeepSeek\GTBox\src\GTBox.Core\Runtime\NativeEmbedSession.cs' "$snap\src\GTBox.Core\Runtime\NativeEmbedSession.cs" -Force
dotnet build "$snap\src\GTBox.App\GTBox.App.csproj" -c Debug --nologo

# 裸启动探针
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\probe-direct.ps1 `
  -ExePath 'E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\games\kiri-taimanin\Taimanin_Yukikaze.exe' `
  -OutDir 'E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\evidence\direct-recheck' -ObserveSec 11

# 真实 GUI + 缩放/最大化 + OCR + 关闭
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\run-real.ps1 `
  -Key kiri-taimanin -Tag fix2 -WaitSec 32 -ObserveSec 8 -StressResize -CloseMode game
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\run-real.ps1 -Key kiri-hero4 -Tag fix2 -WaitSec 50 -ObserveSec 8 -CloseMode host
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\run-real.ps1 -Key vxace-sayoko -Tag fix2 -WaitSec 65 -ObserveSec 6 -CloseMode game
```

## 8. 风险与后续

- Kirikiri/TTVPWindowForm 类游戏现在按原生客户区 1:1 居中显示，不会放大到填满更大的宿主：这是该引擎“窗口改变不重排/不缩放内容”的保守正确做法；要放大画面需引擎内建缩放/全屏（不在本次最小修复范围）。
- 仅当 `Game.EngineId=="kirikiri"` 且主窗类名 `TTVPWindowForm` 才固定原生客户区；其它 Kirikiri 窗口类维持 FitAspect。
- 用户显式 `EmbedAspect=stretch` 时不走固定原生尺寸（仍铺满，用户自选拉伸）；默认 `fit` 走新逻辑。
- 宿主窗口被压到比原生客户区更小（如 1100×760）时画面居中裁剪（上下各 25px 条件性裁掉，水平完整），仍不拉伸；如需保证任何尺寸完整显示可在后续为 Kirikiri 增加宿主最小尺寸或允许缩放窗口（本次未做）。
- 嵌入态退出确认框的自动点击未验；主窗在关宿主后回前台、游戏进程清理已验证。
