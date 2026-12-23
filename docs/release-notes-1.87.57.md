# GTBox 1.87.57 更新说明（Round 41/80；ponytail；悬浮按钮「对齐游戏分辨率」首个可测版本）

本版落实用户 2026-12-23 新需求①的**第一版一键功能**：打开并嵌入游戏后，在悬浮 GT 面板的「运行」动作区点 **「对齐游戏分辨率」**，让 GTBox 宿主/嵌入区域按游戏实际分辨率 1:1 对齐并居中。产品仅 3 文件 **+236/-0**（`NativeHostWindow.xaml.cs` +177、`SelfTest.EmbedDisplay.cs` +32、`NativeEmbedSession.cs` +27）+版本号7文件+报告/小证据；无 XAML 布局改动/无新功能之外的改变/不改确认门/退出/加载流程。**说明：本轮只做一键对齐；未做持久化模式/按游戏记忆/自动跟随游戏切分辨率；打开后再注入与可取消加载条仍待后续阶段。** 目标active；本轮本地构建/安装/commit/镜像；**未push/未Release/未签名**（上次授权仅v1.87.53）。

## 1. 实现
- **`NativeEmbedSession.cs` +27**：
  - 新增只读 `InitialClientWidth/InitialClientHeight`：在 `Embed(host)` 改窗口样式/SetParent/Resize **之前**记录真实客户区；条件 `haveClient && !IsEmbedded`——初次/Detach后重嵌/`TryRecoverGameWindow`（先置IsEmbedded=false）会更新，**普通“重新嵌入”对同一已嵌窗口不会用宿主适配后的尺寸覆盖原始记录**（独立复审must-fix已修）。
  - `GetGameClientSize()`：只读探测当前游戏客户区，无效回退窗口外框，再失败返回(0,0)；只在Initial无效时兜底。
- **`NativeHostWindow.xaml.cs` +177**：
  - `ComputeResolutionAlignedWindow(gameW,gameH,dpiScale,gameDpiUnaware,fixDpi,workW,workH)` 纯函数：固定边框 `16×38 DIP`（左右：6margin×2+Border2×2=16；上下：标题栏28+下margin6+Border2×2=38）；DPI与现有`ResizeSessionToHost`/`EmbedDisplay.DpiAwareSize`一致（fixDpi+unaware时HostArea DIP=游戏W×H；否则=W/dpi）；工作区小于目标时等比floor缩放整窗入工作区并保持宽高比；非法输入返回0。
  - `TryGetMonitorWorkAreaDip`：MonitorFromWindow+GetMonitorInfo.rcWork物理像素按当前DPI转DIP，失败回退SystemParameters.WorkArea。
  - `AlignHostToGameResolutionAsync`：仅`_session is {IsEmbedded:true}`且`!_actionBusy`可执行；优先Initial，无效用GetGameClientSize；收起左右侧栏→Dispatcher.Yield(Loaded)+身份守卫→计算目标/当前显示器工作区→`WindowState=Normal`、必要时临时 `MinWidth=Math.Min(940,targetW)/MinHeight=Math.Min(600,targetH)`（解决WOLF 976×578<默认MinHeight600，防止WPF撑到600拉高游戏）→设置Width/Height/Left/Top（**无论already与否都按当前显示器居中**，同尺寸被拖到角落也复位；must-fix已修）→UpdateLayout+ResizeSessionToHost→Log/Toast（含实际面板像素与1:1/工作区限制）；异常/无效不改窗口，不阻塞UI，不新增timer/线程。
  - `BuildOverlayActions` 在「重新嵌入」旁新增 **`Label="对齐游戏分辨率"`**（悬浮GT展开→运行页；仅Embedded&&!busy启用，否则禁用并给原因）；`Execute`调用上法；执行后Overlay自动刷新/Toast。
- **`SelfTest.EmbedDisplay.cs` +32（5条新Check，非4）**：WOLF960×540@100%→宿主窗976×578/面板960×540；UTW1536×864@100%→1552×902；DPI1.25 fix+unaware→960×540/窗976×578、aware→768×432/窗784×470；工作区800×450→面板732×412/窗748×450等比不越界；非法0/负/过大/dpi0/NaN/Infinity→0不崩溃。fresh Debug基线1528→**1533**；H基线1531→预期1536。
- 独立复审（generic，`docs\evidence\resolution-align-overlay-review-2026-12-24.md`20.5KB）：**最终Ship无剩余must-fix无过度改动**；过程中抓出2个must-fix（①Initial被普通reembed覆盖；②already忽略位置不居中）均已在最终diff修复并复核。非阻断/未验：①非100%DPI时`ResizeSessionToHost` `(int)`截断 vs 日志`Math.Round`，125% aware UTW数学上约1534×863而非1536×864（未改，需高分屏实测）；②`MinWidth/MinHeight`对齐后在本窗口生命周期保持降低（WOLF940×578）不恢复，属当前结构trade-off；③本轮未做持久化/自动跟随/按游戏记忆；④warm仅WOLF960×540@100%，未真机UTW/125-150%DPI/多显示器混合DPI/Maximized直接对齐/GetGameClientSize兜底/普通已嵌入reembed后对齐/同HWND内改分辨率；⑤Initial=0兜底可能读到宿主调整后的尺寸；非1:1引擎原生分辨率探测有限（仅初始嵌入/重建时记录）。

## 2. 验证
- **fresh Debug**（`tools\compat-resolution-align\build-debug`）最终含2个must-fix修复重建0错；隔离selftest **1533/1533 PASS**（`tools\compat-resolution-align\evidence\selftest-r41-debug.log` 00:47:02；5条新对齐断言全PASS）。
- **真实WOLF2.23 warm 4轮（r41a1–a4，最终Debug，真实`E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；无副本/无备份/未编辑存档/独立data-home）**：每轮真实UIA展开悬浮GT→运行页物理点击`对齐游戏分辨率`（clicked=True）：
  - 初始 host `320,110,1280×860` / HostArea Static `328,140,1264×822` / game `480,281,960×540` centered大黑边；
  - **对齐后 host `472,251,976×578`、HostArea/Static `480,281,960×540`、game `480,281,960×540` client`960×540`、relStatic`0/0/0/0`、inside=True、centered=True、samePx**（1:1无拉伸/无黑边，4轮一致；含100%DPI物理=DIP）；
  - 再点一次幂等/点「强制重排」后再对齐：仍976×578/Static960×540/game960×540；「脱离窗口」→game顶层`80,80,960×540`；「重新嵌入」→回`480,281,960×540` rel0；host/game Responding=True无崩溃。
  - 关闭段证据：**a1–a3 runner初版误把正常存活的appPid当残留强杀，仅引用对齐几何，不作关闭证据**；**a4修脚本后有效**：gameGone=571ms、hostGone=881ms、mainForeground=898ms；关闭后`residualBeforeCleanup=[]、appAlive=True、residualGame=[]`，mainAfter visible=True/iconic=False/isForeground=True/rect`[320,110,1280,860]`/title GTBox主窗口/foregroundAfter=GTBox主窗；finally只做环境清理H。
  - 证据：`tools\compat-resolution-align\{run-align.ps1,evidence\r41-align-a1..a4.out,r41-align-evidence.json,selftest-r41-debug.log}`（约292KB小文件；大PNG/work在外部audit，build/selftest/work已清）；报告`docs\evidence\resolution-align-overlay-2026-12-24.md`12.9KB。
- **独立library在H安装版重复测试**：WOLF2.23+UTW库洛各3轮暖启动，含对齐前/后/第二次幂等/强制重排后再对齐/脱离重嵌后再对齐/拖宿主后再对齐/关闭回主窗残0；脚本外部`H:\File\DeepSeek\gtbox-audit-20261224\r41-resolution-align\run-resolution-align-r41.ps1`；实际结果见§3/交付补记（完成则据此更新；若未跑完如实列未验）。
- **未验/限制**：见上；本轮仅100%DPI WOLF真机（UTW/高分屏等由library独立复测）；仍只一键动作，无自动跟随/按游戏记忆；打开后注入/可取消加载条尚未实现。

## 3. 最终交付（待构建补齐）
- 版本1.87.57；产品3文件(+236/-0)+版本号7文件+报告/小证据。待clean commit/build/install H/selftest预期1536/全页UIA97/97/聚焦46/46/镜像；**H dist仅留1.87.57；镜像当前52–56五版满→新增57删最旧52保留53–57五版**；**未push/未Release/未签名**（上次授权仅v1.87.53；GitHub最新仍v1.87.53/main d1eb2699）。目标active Round41/80。
