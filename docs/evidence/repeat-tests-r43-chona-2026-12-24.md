# Round43 独立交叉复测（chona）：H1.87.58 预启动接管重复 4 轮 + 新 data WOLF 对齐/跟随闭环第二遍

日期：2026-12-24；H 安装版 `H:\Game\Other\GTBox\GTBox.exe`（**只读**）：FileVersion 1.87.58.0，ProductVersion `1.87.58+ff7a326b531bab0676cc899267e0634f788e7998`，SHA256 `BB010B499E4DA6A205B43D3063AA872630D3302D38B1BAF2471B585B3F8F5CC5`。**未改任何产品文件、未 commit/push/Release、未碰真实库/模板/存档/无游戏副本/无额外备份/未点「结束游戏」**。库/测试脚本外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\`（`run-prelaunch-r43.ps1` 及其自带 `v2-helpers.ps1`、`run-follow-r43.ps1`、`prelaunch\`、`follow-work\`、`*.out`）；轻证据 `tools\compat-resolution-align\evidence\repeat-r43-chona\`（11 文件，约 30KB 文本/JSON；无大 PNG/work）。

## 0. 结论：**通过（独立交叉复测，全部检查 True、无失败项）**
- **预启动真实游戏→H1.87.58「注入运行」接管，WOLF×2轮 + UTW×2轮：4/4 轮 completed、error 空、6/6 检查 True（共24项全True）、checkFailedRounds=0**：
  - 始终只有 1 个预启动游戏进程，接管嵌入的是**原 PID/原 HWND**，**无新起第二个游戏**；`inject.preGamePids` 与 `attach.currentPids` 一致、`newPids=[]`。
  - H 自有 `GTBox 覆盖层` 悬浮 GT 可见（rect `1514,194,64×44`）；真实点击展开后 UIA 按钮含 **`对齐游戏分辨率`,`强制重排`,`脱离窗口`,`重新嵌入`**（及 `跟随宿主面板` 等）；四轮均 align/强制重排/脱离/重新嵌入 clicked=True（未点结束游戏）。
  - **对齐 1:1**：WOLF 两轮 aligned host `976×578` / HostArea `960×540` / game `960×540`，inside/centered/samePx=True；UTW 两轮 aligned host `1536×863` / HostArea `1520×825` / game `1520×825`，inside/centered/samePx=True。
  - **脱离原游戏活**：四轮 detach 后原预启动 PID 仍 alive、顶层窗口1个；重新嵌入恢复同 PID 内嵌。
  - **关闭宿主不杀原游戏**：四轮 WM_CLOSE 宿主后 hostGone 296–491ms、mainForeground 204–392ms、appAlive=True；原预启动 Game/UTW PID 仍 alive=True、恢复独立顶层窗口1个（WOLF `80,80,960×540`；UTW `80,80,1520×825`）、无新 Game PID；测试 cleanup 只结束自有预启动游戏/H PID，`finalOtherGtbox=[] / finalOtherGame=[]`，**残0**。
- **H1.87.58 新 data WOLF 对齐/跟随闭环第二遍（manual→auto-follow→follow-restart）三阶段全部通过**：手动对齐落主日志1条；重启同 data 自动对齐新增1条；点「跟随宿主面板」清键并恢复 host 1280×860/game 960×540 居中，日志新增 follow 1条；再重启保持默认1280×860且**不新增自动对齐行**。持久日志总15行：align **2行**（手动1+自动1）、follow **1行**、失败 **0行**；最终 mode dict `{}`；三阶段关闭 appAlive=True/resid=[]/主窗可见前台。
- 启动前/轮间均确认 `GTBox/Game/UTW=0`（无 library 并发；`prebusy=` 空）；四轮及 follow 三阶段结束后收尾无任意 GTBox/Game/UTW 进程。

## 1. 预启动接管 WOLF 2.23 ×2 轮
真实游戏 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；每轮独立 data/home；接口 `run-prelaunch-r43.ps1 -HostExe H1.87.58 -Engine WOLF -Rounds 2 -OutRoot ...\prelaunch -WaitFreeSec 20`；每轮 6/6 checks True。
| 项 | WOLF-r1 | WOLF-r2 |
|---|---|---|
| 预启动 | PID **18948**，hwnd `0xB09D0`，rect `464,219,976×579`，client `960×540`，alive=True | PID **13168**，hwnd `0x1A09CA`，rect `464,219,976×579`，client `960×540`，alive=True |
| H | PID17504 主窗 `0x150936`；UIA点注入02:59:06.427 clicked=True（当前游戏仅PID18948） | PID6980 主窗 `0x1C0908`；UIA点注入02:59:41.607 clicked=True（当前游戏仅PID13168） |
| 接管嵌入（原PID/HWND） | host `0x190918` t+0.48s 出现；embed t+0.63s：child `0xB09D0` **pid18948** rect `480,281,960×540`；current=[18948] new=[] | host `0x1109D0` t+0.34s 出现；embed t+0.6s：child `0x1A09CA` **pid13168** rect `480,281,960×540`；current=[13168] new=[] |
| 悬浮GT/按钮 | GT可见 rect`1514,194,64×44`；展开 True，found=[对齐游戏分辨率,强制重排,脱离窗口,重新嵌入] | GT可见 同；展开 True，found 同四项 |
| 对齐（动作 clicked=True） | pre host`1280×860`/area`1264×822`/game`960×540` → **aligned host`976×578`/area`960×540`/game`960×540` inside=True centered=True samePx=True** | pre 同 `1280×860/1264×822/960×540` → **aligned host`976×578`/area`960×540`/game`960×540` inside/centered/samePx=True** |
| 强制重排→再对齐 | 强制重排 clicked=True；重排后再对齐/重嵌后再对齐均成功，无异常 | 同；全部成功无异常 |
| 脱离→原游戏 | 脱离窗口 clicked=True；after-detach **alive=True pids=[18948] topWindows=1**；重新嵌入 clicked=True 恢复 | 脱离窗口 clicked=True；after-detach **alive=True pids=[13168] topWindows=1**；重新嵌入 clicked=True 恢复 |
| 关闭宿主 | WM_CLOSE host `0x190918` sent=True；**hostGoneMs=491 / mainFgMs=392**；原游戏 **alive=True pids=[18948] 顶层窗口1** `0xB09D0` rect`80,80,960×540`；appAlive=True | WM_CLOSE host `0x1109D0` sent=True；**hostGoneMs=476 / mainFgMs=387**；原游戏 **alive=True pids=[13168] 顶层窗口1** `0x1A09CA` rect`80,80,960×540`；appAlive=True |
| cleanup/残0 | gameClosedByTest=True（自有预启动）；finalOtherGtbox=[] finalOtherGame=[]；残0 | 同；残0 |

## 2. 预启动接管 UTW 库洛房间 ×2 轮
真实 exe `E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`；每轮独立 data/home；`-Engine UTW -Rounds 2`；每轮 6/6 checks True。
| 项 | UTW-r1 | UTW-r2 |
|---|---|---|
| 预启动 | PID **17824**，hwnd `0xF088A`（UnrealWindow），rect `0,0,1920×1080`，client `1920×1080`，alive=True | PID **13012**，hwnd `0xF0940`，rect `0,0,1920×1080`，client `1920×1080`，alive=True |
| H | PID5080 主窗 `0x110902`；UIA点注入03:00:39.603 clicked=True（仅PID17824） | PID5988 主窗 `0x1A08FE`；UIA点注入03:01:26.108 clicked=True（仅PID13012） |
| 接管嵌入（原PID/HWND） | host `0xF09FA` t+0.63s；embed t+0.78s：child `0xF088A` **pid17824** rect `520,248,1536×864`（嵌入时）；current=[17824] new=[] | host `0xC0968` t+0.64s；embed t+0.9s：child `0xF0940` **pid13012** rect `520,248,1536×864`；current=[13012] new=[] |
| 悬浮GT/按钮 | GT可见 rect `1514,194,64×44`；展开 True，found=[对齐游戏分辨率,强制重排,脱离窗口,重新嵌入] | 同；展开 True，found 同四项 |
| 对齐（动作 clicked=True） | pre host`1280×860`/area`1264×822`/game`1264×686` → **aligned host`1536×863`/area`1520×825`/game`1520×825` inside/centered/samePx=True** | pre host`1280×860`/area`1264×822`/game`1264×686` → **aligned host`1536×863`/area`1520×825`/game`1520×825` inside/centered/samePx=True** |
| 强制重排→再对齐 | clicked=True，全部成功无异常 | 同 |
| 脱离→原游戏 | after-detach **alive=True pids=[17824] topWindows=1**；重新嵌入 clicked=True 恢复 | after-detach **alive=True pids=[13012] topWindows=1**；重新嵌入 clicked=True 恢复 |
| 关闭宿主 | WM_CLOSE host `0xF09FA` sent=True；**hostGoneMs=321 / mainFgMs=217**；原 UTW **alive=True pids=[17824] 顶层窗口1** `0xF088A` rect`80,80,1520×825`；appAlive=True | WM_CLOSE host `0xC0968` sent=True；**hostGoneMs=296 / mainFgMs=204**；原 UTW **alive=True pids=[13012] 顶层窗口1** `0xF0940` rect`80,80,1520×825`；appAlive=True |
| cleanup/残0 | finalOtherGtbox=[] finalOtherGame=[]；残0 | 同；残0 |

- 4轮全部 checks：`no-second-game-process`, `existing-game-embedded-same-pid`, `overlay-gt-expand-buttons-visible`, `align-1to1`, `host-close-does-not-kill-existing-game`, `host-close-returns-main` 均 **True**；每轮 `status=completed`、`error` 空。
- 说明：UTW 嵌入时原客户区被宿主初始适配后为 `1264×686`，对齐使用**嵌入前原客户区** `1520×825`（R41 InitialClientWidth/Height 逻辑），故 host `1536×863`、HostArea/game `1520×825`（1520+16 / 825+38），1:1（有效降级窗口客户区）通过；与 H1.87.57 基线行为一致。

## 3. H1.87.58 新 data WOLF 对齐/跟随闭环第二遍（H1.87.58，新 `wolf42-persist-r43`）
外部 runner `run-follow-r43.ps1`（同 R42 三阶段，独立新 data/home；每阶段独立 Tag，真实悬浮层点击 + `CloseWindow(host)` WM_CLOSE）：
- **manual**：initial host `320,110,1280×860` / Static `328,140,1264×822` / game `480,281,960×540` client960×540 relStatic `152/141/152/141` centered → 动作 `align-resolution:True` → **aligned host `472,251,976×578` / Static `480,281,960×540` / game `480,281,960×540` client960×540 rel `0/0/0/0` inside+centered**；close `gameGoneMs=719 / hostGoneMs=893 / mainForegroundMs=906`，after appAlive=True residual=[] main 可见前台。主日志新增 **1条** `[03:02:43] INFO 已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1`。
- **auto-follow（同 data 重启）**：未点对齐，initial 与 auto-aligned-observed 均 **host `472,251,976×578` / Static `480,281,960×540` / game `480,281,960×540` rel0/0/0/0**（启动自动对齐成立）；本阶段动作仅 `follow-host-panel:True`；点「跟随宿主面板」后 **host `320,110,1280×860` / Static `328,140,1264×822` / game `480,281,960×540` client960×540 rel `152/141/152/141` centered**；close `701/848/861ms`，appAliveTrue residual=[] main可见前台。主日志新增自动对齐 **1条** `[03:03:04] … 1:1`（累计 align 2=手动+自动各一条），新增 follow **1条** `[03:03:16] INFO 已切回跟随宿主面板：宿主窗口 1280×860 DIP，游戏等比跟随面板。`
- **follow-restart（同 data 再重启）**：initial 与 observed 均默认 **host `320,110,1280×860` / Static `328,140,1264×822` / game `480,281,960×540` rel152/141/152/141 centered**；本阶段无任何 overlay 动作；close `723/869/884ms`，appAliveTrue residual=[] main可见前台。日志总15行，**alignCount 仍2（无新增自动对齐行）**；settings.json 最终 `EmbedResolutionModePerGame = {}`；失败行0。
- 与 R42 Debug 三阶段的第二遍交叉结果一致（H1.87.58 安装版也通过）。

## 4. 未验/限制（如实）
1. 本轮**未点击「结束游戏」**（按 lead 指示只验证对齐/强制重排/脱离/重嵌/关闭宿主；既有进程结束路径产品风险仍不在此报告背书）；未测显式附加入口/adoptOnly/去重/加载条（H1.87.58 尚无；预启动接管仍走现有隐式「注入运行」路径）。
2. 预启动接管轮次仅测 100% DPI WOLF/UTW 各2轮 + 对齐1:1/脱离/重嵌/关宿主不杀原游戏；未在预启动场景验证 `EmbedResolutionModePerGame=match` 的启动自动对齐或跟随恢复（预启动 data/home 每轮独立 fresh，无持久偏好）；冷启动 H1.87.58 新 data 的 WOLF 闭环另在 §3 覆盖；UTW 的 R42 自动/跟随/重启持久由 library 测试（本代理未重复）。
3. 非100%DPI/多显示器真实clamp、`_hwndWatch` TryRecover 后自动对齐、其它引擎未测；`ResizeSessionToHost` Math.Round 非100%DPI 实际效果未真机。
4. H1.87.58 安装版 SHA 见头；未改产品/版本/真实库，未保存大图/work 到 repo；外部 audit 保留完整 work/event，repo 仅轻证据11文件（prelaunch-summary.json、follow-summary.json、4轮 events/host-close日志、follow-host.log，约30KB）；收尾无 GTBox/Game/UTW 进程。
