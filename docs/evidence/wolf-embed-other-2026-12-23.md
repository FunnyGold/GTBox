# WOLF 固定尺寸回退泛化 + 宿主缩小边界 — H 1.87.44 实际安装版（Round29，2026-12-23）

- **状态**：H 1.87.44 实际安装版（`H:\Game\Other\GTBox\GTBox.exe`，`FileVersion 1.87.44.0`、`ProductVersion 1.87.44+347137e83b1d72aee07f5d9621f0b2479dccc8a6`、SHA256 `C3651E6ED93F11B58DC8525B2FDA0AAB365191B578031CAB9FF3E49D53CC1D7B`；工作根 HEAD `c6a67c54`）实测：
  1. **第二个真实 WOLF 游戏 `The Ruins of Mist and a Lone Swordsman`**：回退成功泛化到不同原生尺寸 **804×604 外层 / 800×600 客户区（4:3）**，H 日志请求 1096×822 → 实际 804×604 → 居中 `(230,109)`（宿主 Static 内），子窗 `rect=558,249,804×604` 四边留 `230/109/230/109`；Responding True；关闭残 0；但该样本在 H 下与同 exe 裸启都停在 startup（无日区）/进入近乎全黑 F4/F8 标题（日区），**未取得角色 UI OCR**，详见 §2。
  2. **已测 `変態兎頭巾` 宿主缩小边界**（同一实际 H 1.87.44）：1024×720 → 960×540 完整居中 100% 可见；900×650 / 760×560 → 子窗按 `CenterNativeInHost` 在 Static 924 宽边界居中（相对 Static 负偏移 `-18` 两侧），Responding=True、OCR 仍可读部分角色 UI，无黑屏/冻结；恢复 1280×860 后回 100% 居中；关闭残 0。
- **未改产品/版本/已提交脚本**：仅新增 `tools\compat-wolf-embed\run-wolf-other29.ps1`、`run-wolf-shrink29.ps1`、`tools\compat-wolf-embed\evidence\round29\` 与本报告。未 commit/push/Release/签名/联网；未碰 H 真实库；直接运行真实 `E:\Other\Game` 游戏，无复制/无额外备份；未编辑游戏文件（运行期间 WOLF 自写 `Game.ini`，日区运行由 H own-locale hook 新写 `日本語_受領.txt`，见 §2.4）。

## 1. 只读查找第二个 WOLF 样本

在 `E:\Other\Game` 只读递归搜索 WOLF 专有文件（`CDataBase.dat` / `DataBase.dat` / `Data.wolf`，允许访问错误忽略）：

| pattern | 命中 | 位置 |
|---|---|---|
| `CDataBase.dat` | 2 | `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Data\BasicData\`；`E:\Other\Game\F95Zon\RPG\[RPG] The Ruins of Mist and a Lone Swordsman\Data\BasicData\` |
| `DataBase.dat` | 2 | 同上两个目录 |
| `Data.wolf` | 0 | — |

即唯一第二个候选为 **The Ruins of Mist and a Lone Swordsman**（下称 Ruins）。静态只读检查：
- `Game.exe` 3,702,784B；`Config.exe` 172,032B；`GuruguruSMF4.dll`、`Game.ini`（152B，WOLF 配置 `Start/SoftModeFlag/WindowModeFlag/SEandBGM/...`）；`Data\BasicData\{CDataBase,CommonEvent,DataBase,Game,MapTree,SysDatabase,SysDataBaseBasic,TileSetData}.dat`；`Data` 757MB（4677 文件）；无 DRM 启动器证据，本地单机（`GameUpdate.bat/patch.bat/patch-config.txt` 存在但**未执行**）；避开已测 `変態兎頭巾` 与 OkazuMaker/SiNiSistar2/八星帝等跳过样本。
- 测试脚本 `tools\compat-wolf-embed\run-wolf-other29.ps1`：从 `run-actual-host-debug.ps1` 复制的**新文件**（不改已提交脚本），仅加 `ruins` 样本条目：
  `engine='wolf'`、`engineName='WOLF RPG Editor'`、`title='The Ruins of Mist and a Lone Swordsman'`、`absExe=E:\Other\Game\F95Zon\RPG\[RPG] The Ruins of Mist and a Lone Swordsman\Game.exe`、`observe=24–46`；后为排查日区启动将 library entry `RunInJapanese` 改为 `true` 再测。运行前 `Get-Process GTBox,Game` 为空，使用独立 `GTBOX_DATA_DIR/APPDATA/TEMP`（audit scratch），H 真实库不碰。

## 2. Ruins of Mist：实际 H 1.87.44 真机结果

运行记录：`evidence\round29\run-ruins-H144.log`、`run-ruins-jp-H144.log`、`run-ruins-jp45-H144.log`；证据目录 `evidence\round29\ruins-h144\`、`ruins-jp-h144\`、`ruins-jp45-h144\`；目录快照/差异 `ruins-before.json`、`ruins-dir-diff.json`、`ruins-jp-dir-diff.json`。

### 2.1 非日区（`RunInJapanese=false`，Tag `wolf29-ruins-h`；H PID 16948 / Game PID 26964 / 子窗 `0x1803BA`）

- 实际运行 exe 为 H 1.87.44 安装版（`pathIsHInstall=True`、`hashMatchesH=True`，SHA `C3651E…`）。
- H 日志（`gtbox-final.log`）：
  - `[13:02:44] INFO 嵌入宽高比：客户区 1.333，窗口 1.280，启动 1.778 → 按原生比例等比`
  - **`[13:02:48] INFO 嵌入尺寸回退：请求 1096×822 未被采纳（实际 804×604，固定尺寸窗口）→ 按原生尺寸在宿主内居中 (230,109)，仅 SWP_NOSIZE 定位（结果=True）`**
- 几何：宿主 `320,110,1280×860`；`Static 328,140,1264×822`；子窗 `hwnd=0x1803BA`、`parent=Static`、`style=0x56000000`、**`rect=558,249,804×604`**、`client=800×600`、`winAspect=1.3311`；相对 Static：左 `558-328=230`、上 `249-140=109`、右 `1592-(558+804)=230`、下 `962-(249+604)=109` → **完全在容器内且严格居中**（与 `(1264-804)/2=230`、`(822-604)/2=109` 一致，使用的是实际外层 804×604 而非请求 1096×822）。相对宿主外框 runner 记录 `238/139/238/117`。
- 响应：`[t24] GTBox#16948 responding=True cpu=4.89s ws=252.5MB`；`Game#26964 responding=True cpu=1.55s ws=85MB threads=85`；`foreignGtbox=0`。
- 画面/OCR：Game 窗口标题为 startup Shift-JIS（`起動中です、初期化処理を行っています`）；宿主整窗 OCR en 仅 `The Ruins ot Mist and a Lone Swordsman /Fgszon/F.pg/ [F.pg] The Ruins of Hist and e vordsman/Data/System e`，zh 带乱码 startup 文本；子窗裁切 `meanLuma=9.25, std=30.07, dark=0.8265, nearWhite=0.0063, colors=4` → **未到角色/游戏 UI，不能作角色 OCR 通过**。
- 关闭（runner 正常关闭路径）：`gameGoneMs=2502 / hostGoneMs=2502 / mainForegroundMs=2502`、`returnedToMain=True`、`residualGamePids=[]`、`appAlive=True`、`mainAfter.visible=True/isForeground=True/rect=[320,110,1280,860]`；`finally` 只清理 GTBox app（PID 16948），无残留游戏。

### 2.2 同 exe 裸启对照（不经 H，独立 APPDATA/TEMP/LOCALAPPDATA）

- 直接启动 `Game.exe`（真实路径，无复制），12s 后仍：窗口 `0x21097C rect=550,195,810×633 client=800×600`（外层 810×633 与 H 内 804×604 差 6/29px，因 H 去边框；客户区同为 800×600）、标题 `起動中です、初期化処理を行っています`、`Responding=True`、`CPU=0.92s`、`WS=84.8MB`、`threads=85`；截图 `evidence\round29\bare-ruins-t12.png`（`meanLuma=9.11, std=25.93, dark=0.7826, colors=44`）。`WM_CLOSE` 后退出 rc=0。
- 结论：**非日区下停在 startup/暗屏是样本自身/运行环境现象，不是 H 嵌入或 fallback 导致**（裸启也不到 UI）。H 内子窗仍比裸启外层更贴合容器且居中。
- **未做裸启+日区（RunInJapanese）对照**：本轮裸启只测了本机默认 locale；日区路径仅经 H 的 own-locale hook 测了 H 内嵌入（结果见 §2.3）。因此“裸启日区是否也停在近乎全黑的最终 F4/F8 标题”未验。

### 2.3 日区运行（`RunInJapanese=true`，Tag `wolf29-ruins-jp` t26 / `wolf29-ruins-jp45` t46）

- H 实际 1.87.44 相同；两次 H 日志均为同一回退：请求 `1096×822` 实际 `804×604` → 居中 `(230,109)`；子窗两个轮次均 **`rect=558,249,804×604`**、client 800×600、winAspect 1.3311、相对 Static `230/109/230/109`，几何完全一致。
- t26（H PID 25304/Game 19604）：子窗 title 变为最终 `柖偺堚愓　　F4:夋柺曄峏 / F8:忣曬曄峏`（即 `霧の遺跡 F4:画面変更 / F8:情報変更`）；Game `Responding=True cpu=1.56s ws=229.5MB threads=86`；子窗像素 `meanLuma=2.57 std=20.11 dark=0.9839 white=0 colors=2`，宿主 OCR 仅游戏标题 `The Ruins ot Mist and a Lone Swordsman`（zh 也仅标题+乱码）；关闭 `gameGone=hostGone=mainForeground=1099ms`、残 0、主窗可见前台、appAlive=True。
- t46（H PID 17032/Game 18304，Observe 46s）：仍同标题/同像素（`meanLuma=2.57 std=20.11 dark=.9839 colors=2`），Host OCR en 仅标题；Game `Responding=True cpu=2.14s ws=229.3MB threads=86`；关闭 `gameGone=hostGone=mainForeground=1040ms`、残 0、主窗恢复可见前台。
- 结论：日区 hook 使 WOLF 从 startup 走到最终 F4/F8 标题，但画面近乎全黑（2 色），**仍未取得角色 UI OCR**；该样本数据/补丁/运行时在本机未呈现可读正文界面（裸启非日区已独立停在 startup），不能据此评价角色 UI 翻译/OCR，也没有证据归因于 `CenterNativeInHost` 或 H 布局（几何始终正确）。若要作完整第二样本，需先在裸启环境让 Ruins 进入正常角色 UI（另案，不在本轮改游戏/补丁）。

### 2.4 目录新/改文件数（运行前后全量文件表：相对路径+长度+mtime ticks）

| 运行 | before | after | 新增 | 修改 | 删除 |
|---|---|---|---|---|---|
| 非日区 `wolf29-ruins-h` | 5769 | 5769 | **0** | **1**：`Game.ini`（152→152B，mtime 更新，WOLF 自写配置） | 0 |
| 日区 `wolf29-ruins-jp` | 5769 | 5770 | **1**：`日本語_受領.txt`（H own-locale hook 的日区回执） | **1**：`Game.ini`（152→152B） | 0 |

未创建副本/备份；未手动编辑游戏目录文件（以上均为游戏自身/H 日区 hook 运行时写入，如实报告）。

## 3. 已测 `変態兎頭巾`：宿主缩小/恢复边界（实际 H 1.87.44）

新脚本 `tools\compat-wolf-embed\run-wolf-shrink29.ps1`（不改已提交的 `run-wolf-robust.ps1`；流程：实际 H 1.87.44 → UIA「注入运行」→ initial → `SetWindowPos(host,320,110,W,H,NOZORDER\|NOACTIVATE)` 依次 1024×720 → 900×650 → 760×560 → 恢复 1280×860 → 关闭观察）。日志 `evidence\round29\run-wolf29-shrink-H144.log`，证据 `evidence\round29\shrink-h144\`。H PID 23712 / Game PID 6132 / 子窗 `0x590BF4`；实际 exe SHA `C3651E…`、FileVersion 1.87.44.0。

| 阶段 | 请求/实际宿主 | Static rect | 子窗 rect / client | 相对 Static 左/上/右/下 | inside / centered | Static 内可见 / 宿主∩Static 可见 | H / Game Responding | OCR/像素 |
|---|---|---|---|---|---|---|---|---|
| initial | 默认 `320,110,1280×860` | `328,140,1264×822` | `480,281,960×540` client 960×540 | `152/141/152/141` | True / True | 960×540 (100%) / 100% | True / True（CPU 6.08/10.03s） | Host en `…SAWATARI OKINA 136cm 44k" NGER 20' 100%`、zh `…所持金 1000…OKINA…136Cm…`；game OCR len135 角色 UI |
| **shrink-1024×720** | 请求 1024×720 dispatched=True；实际 `320,110,1024×720` | `328,140,1008×682` | **`352,211,960×540`** client 960×540 | `24/71/24/71` | **True / True** | **960×540 (100%) / 100%** | True / True（CPU 6.59/10.03s） | Host en `…LUCK CH ARM…SAWATARI OKINA 136cm 44k" STR NGER ZER 20 100%`；game OCR len110 含 `SAWATARI OKINA…136Cm…STR NGER ZER` |
| **shrink-900×650** | 请求 900×650 dispatched=True；宿主实际 `320,110,900×650`；**Static 仍 `924×612`（WPF HostArea 最小宽 924 > 宿主宽 900，Static 超出宿主右侧 32px）** | `328,140,924×612` | **`310,176,960×540`**（`(924-960)/2=-18`，`(612-540)/2=36`） | **`-18/36/-18/36`** | **False / True**（两侧各负 18px 被 Static/宿主裁切） | 924×540 (96.2%) / **892×540 (92.9%)** | True / True（CPU 6.86/10.03s） | Host en `LEG-STR 5 % Ffi LUCK CH ARM pussy 20/ 100%`；zh `目的地ä…力器…幸蓮…`；game OCR len54 含 `目的地…力器…幸蓮…`（部分被裁仍可读，无黑屏） |
| **shrink-760×560** | 请求 760×560 dispatched=True；宿主实际 `320,110,760×560`；Static 仍 `924×562`（宽不变、高随宿主） | `328,140,924×562` | **`310,151,960×540`**（`(924-960)/2=-18`，`(562-540)/2=11`） | **`-18/11/-18/11`** | False / True | 924×540 (96.2%) / **752×519 (75.3%)** | True / True（CPU 6.89/10.03s） | Host en `5 % Ffi CH ARM LEG-STR`、zh `目的地…力器…幸蓮…`；game OCR len50 含 `目的地…聞地…`（部分可读；无黑屏/冻结） |
| **restored-size** | 请求 1280×860 → 宿主 `320,110,1280×860` | `328,140,1264×822` | **`480,281,960×540`** | `152/141/152/141` | **True / True** | **960×540 (100%) / 100%** | True / True（CPU 7.05/10.03s） | Host en 同 initial（`…OKINA 136cm 44k"…`）；game OCR len121 角色 UI |
| 关闭 | CloseWindow(host) sent=True | — | — | — | — | — | — | **gameGoneMs=730 / hostGoneMs=889 / mainForegroundMs=903；after.appAlive=True、residualGamePids=[]、mainAfter.visible=True、isForeground=True、rect=320,110,1280,860、foreground=GTBox#23712 `GTBox — 游戏翻译工作台`；finally 任意 GTBox/Game=[]** |

说明：
- `Static 内可见` 是本脚本按 Static 矩形计算（`visibleAreaPct` 字段）；`宿主∩Static 可见` 是报告用双方矩形交集复核值（`max(child∩Static∩host)` 宽×高 / 518400）：900×650 → 892×540（92.9%），760×560 → 752×519（75.3%）。小于 Static 最小宽 924 时 Static 自身已超出 H 窗口（H 旧 WPF 布局最小内容宽），这是 H UI 最小宽度导致的额外裁剪，不是 `CenterNativeInHost` 计算错误。
- 在可用空间 ≥ 960×540 的 1024×720 下子窗仍 100% 居中无裁剪；小于 960 宽时子窗按 `CenterNativeInHost` 在 Static 可用宽度（924）内对称居中（-18/-18），即 Round27 `shortcut:` 所述负偏移居中裁剪边界，符合预期。
- 恢复宿主尺寸后几何/OCR/像素完全回到初始 100% 居中；全程 H/Game `Responding=True`，CPU 稳定 ~10.03s（WOLF 空闲），无冻结/黑屏。
- **评估**：1024×720 通过；<924 宽为**已知小窗口边界**（子窗负偏移对称裁剪 + H Static 最小宽 924 溢出宿主），可读部分角色 UI、不崩溃/不冻结、可恢复；未见需要 1.87.45 修 NativeEmbedSession 的明确 P1/P2 新 bug（如在意最小窗口体验，可另开 UI 布局 min-width/提示项，非本轮 fallback 缺陷）。

## 4. 未验/风险

- Ruins of Mist **未取得角色 UI 画面/OCR**：非日区 H 与裸启均停 startup，日区 H 到最终 F4/F8 标题但近乎全黑（2 色）；只验证了 fallback 对不同原生尺寸/比例的几何泛化、Responding、关闭残 0、目录 diff；未验证其完整游戏正文/翻译注入（WOLF 只读 adapter 本身不支持回写）；**裸启+日区对照未做**（见 §2.2）。
- 高 DPI>100%/多显示器未验（当前 1920×1080/96 DPI）；宿主缩小/移动用 Win32 `SetWindowPos`（未模拟真实鼠标拖边）；未测 Detach/重嵌 在 1.87.44 上重复（Round28 在 1.87.43 同产品源码已验证通过）；Kirikiri 真机回归未做；其它 WOLF 游戏未找到/未测。
- H 对低于 ~924 宽的窗口最小布局宽限制：Static 溢出宿主窗口右侧/底部，这是 WPF 布局层现象（HostArea MinWidth），本轮未改产品，如实记录。
- `Ruins` Game.ini mtime 更新及 `日本語_受領.txt`（日区运行）是运行时写入，未删除/未手动编辑；`run-wolf-other29.ps1` 最终版本为日区测试保留 `RunInJapanese = $true`（新脚本，仅 Ruins 用）。

## 5. 复现/证据索引

```powershell
# 运行前确认无 GTBox/Game
Get-Process GTBox,Game -ErrorAction SilentlyContinue
# 第二个 WOLF Ruins（实际 H 安装版；脚本已设 RunInJapanese=true）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\run-wolf-other29.ps1 `
  -Key ruins -Tag wolf29-ruins-jp45 -ExePath H:\Game\Other\GTBox\GTBox.exe -ObserveAfterHostSec 46 -WaitSec 80 -WaitFreeSec 20
# 已测 WOLF 宿主缩小边界（实际 H 安装版）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\run-wolf-shrink29.ps1 `
  -Tag wolf29-shrink -WaitFreeSec 20
```

- 报告：本文件 `docs\evidence\wolf-embed-other-2026-12-23.md`；前轮：`wolf-embed-layout-2026-12-23.md`、`wolf-embed-fix-2026-12-23.md`、`wolf-embed-robust-2026-12-23.md`。
- 新脚本（本轮仅新增）：`tools\compat-wolf-embed\run-wolf-other29.ps1`、`run-wolf-shrink29.ps1`；已提交脚本/产品未改。
- 证据：`tools\compat-wolf-embed\evidence\round29\`（`run-ruins-H144.log`、`run-ruins-jp-H144.log`、`run-ruins-jp45-H144.log`、`run-wolf29-shrink-H144.log`、`ruins-before.json`、`ruins-dir-diff.json`、`ruins-jp-dir-diff.json`、`bare-ruins-t12.png`、`ruins-h144\`、`ruins-jp-h144\`、`ruins-jp45-h144\`、`shrink-h144\` 各含 result.json / geometry / OCR / PNG / timeline）。
- 原始 audit：`H:\File\DeepSeek\gtbox-audit-20261223\evidence\{ruins-h18740-wolf29-ruins-h, ruins-h18740-wolf29-ruins-jp, ruins-h18740-wolf29-ruins-jp45, hentaiusagi-h18740-wolf29-shrink}`；独立 data/home 同前缀 `data\...`/`home\...`。
- 合规：未改产品/版本/已提交脚本，未 commit/push/Release/签名/联网，未碰 H 真实库，真实游戏直跑无复制无额外备份，未手动编辑游戏文件；运行结束后 `Get-Process GTBox,Game` 为 0。
