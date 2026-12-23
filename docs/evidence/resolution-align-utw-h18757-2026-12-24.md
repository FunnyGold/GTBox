# Round41 补充：H1.87.57 安装版 + 真实 UTW 库洛房间「对齐游戏分辨率」warm 实测

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；**未改任何产品文件**；H 安装版 `H:\Game\Other\GTBox\GTBox.exe`（只读，1.87.57+487246bb…，SHA256 A2002F70…）；外部 audit `H:\File\DeepSeek\gtbox-audit-20261223\r41-resolution-align\chona-h`；轻证据 `tools\compat-resolution-align\evidence\r41-utw-h18757-evidence.json`、`r41-utw-h18757-host.log`。
**结论：通过。** H1.87.57 真实安装版在 warm UTW 库洛房间上：初始 host `320,110,1280×860` / Static `328,140,1264×822` / 游戏 `1264×686` 居中留黑 → 通过悬浮栏真实点击「对齐游戏分辨率」后 **host `192,109,1536×863`、HostArea/Static `200,139,1520×825`、游戏窗 `200,139,1520×825` client `1520×825`、relStatic 0/0/0/0**（UTW 真实初始客户区 1520×825，公式 1520+16=1536、825+38=863，整窗≤工作区不触发 clamp）；幂等再点/强制重排/脱离后重嵌/重嵌后再对齐/宿主拖到 (60,40) 后再对齐全部保持或恢复该几何；关闭宿主后主界面回前存活、游戏/残留0。

## 结果明细（H PID40864；主窗 hwnd0x16D0AAE，`320,110,1280,860`；01:32:05.899 UIA点击注入运行）
悬浮层由真实点「GTBox 覆盖层」中心打开（rect `1148,194,430,560`，UIA含「对齐游戏分辨率」「强制重排」「重新嵌入」「脱离窗口」等）；各动作均真实点击文本成功（actions: align-resolution/align-again-idempotent/force-relayout/detach/reembed/align-after-reembed/align-after-move 全部 clicked True；move-host-for-realign 是 Win32 `SetWindowPos(host,60,40,NOSIZE|NOZORDER|NOACTIVATE)` dispatched）。
| 阶段 | host 外框 (物理px，100%DIP) | Static/HostArea | 嵌入游戏 rect / client | relStatic / inside / centered |
|---|---|---|---|---|
| initial（默认） | `320,110,1280×860` | `328,140,1264×822` | `328,208,1264×686` / 1264×686 | 0/68/0/68，True，True（大面板上下留黑） |
| **aligned（首次点对齐）** | **`192,109,1536×863`** Normal | **`200,139,1520×825`** | **`200,139,1520×825` / 1520×825** | **0/0/0/0，True，True** |
| aligned-again（幂等再点） | `192,109,1536×863` | `200,139,1520×825` | `200,139,1520×825` / 1520×825 | 0/0/0/0 True True |
| after-align-relayout（强制重排） | `192,109,1536×863` | `200,139,1520×825` | `200,139,1520×825` / 1520×825 | 0/0/0/0 True True |
| detached（脱离） | `192,109,1536×863` | `200,139,1520×825` | 顶层 `80,80,1520×825` parent=0x0 style=0x94000000 | — |
| reembedded（重新嵌入） | `192,109,1536×863` | `200,139,1520×825` | `200,139,1520×825` / 1520×825 | 0/0/0/0 True True |
| aligned-after-reembed（重嵌后再对齐） | `192,109,1536×863` | `200,139,1520×825` | `200,139,1520×825` / 1520×825 | 0/0/0/0 True True |
| moved-away（拖宿主到60,40） | `60,40,1536×863` | `68,70,1520×825` | `68,70,1520×825` / 1520×825 | 0/0/0/0 True True |
| **aligned-after-move（拖走后再对齐）** | **`192,109,1536×863`** | **`200,139,1520×825`** | **`200,139,1520×825` / 1520×825** | **0/0/0/0 True True** |
- host/game 各阶段 Responding=True，无异常/崩溃；`aligned` 无工作区 clamp（1536×863 位于工作区）；host 居中位置 `192,109`（left=(1920−1536)/2=192；top按该显示器工作区计算）；重嵌后/拖动后点对齐均回到同一位置，验证 generic 要求的“already 也重新居中/clamp”与 `InitialClientWidth/Height` 在普通已嵌入重嵌中保留原 1520×825。
- 日志：H 数据日志 `r41-utw-h18757-host.log`（6行）最终行 `[01:32:53] 会话进程未响应关闭请求，强制结束进程树 PID=17384`（EndLaunchedProcess 强杀游戏；关闭为本脚本外部 WM_CLOSE，非游戏自关/自动关闭路径）。对齐操作的 `NativeHostWindow.Log` 仅写宿主 UI LogText，未落 gtbox 日志（非本轮要求持久化）；几何证据来自外部 stage JSON。
- **关闭**（`CloseWindow(host)` WM_CLOSE 01:32:50.560）：`gameGoneMs=2741、hostGoneMs=3041、mainForegroundMs=3056`；`after.residualBeforeCleanup=[]、appAlive=True、residualGame=[]、mainAfter={visible:true,iconic:false,isForeground:true,rect:[320,110,1280,860],title:'GTBox — 游戏翻译工作台'}、foregroundAfter=GTBox#40864 主窗`；finally 才结束本轮 H 做环境清理；收尾无任意 GTBox/Game/UTW 进程。**appPid 未被当残留误杀**（外部脚本沿用已修 residual 逻辑）。
- 运行前确认空档：library WOLF 结束时先等 `prewait=29.3s` 直到 GTBox/Game/UTW=0 再启动，无并发 UI。
- **失败探针说明（不计结果）**：首次 `h18757-utw1` 带初始截图+OCR+前置最大化/移动脚本，UTW 在约 01:28:19 自身异常退出 `exit=-1073741819 (0xC0000005)`，H 旧/新自动关闭逻辑按预期记录主日志并自动关宿主回主窗（原 H 日志 `[01:28:19] INFO 宿主自动关闭：游戏进程已退出（exit=-1073741819），自动关闭宿主并返回 GTBox 主界面。`；这侧证 R39 持久日志对非零退出码有效）。非对齐/非 H 崩溃；旋即简化为无截图/无 OCR/无前置动作的 h18757-utw2 完整成功。未重复该崩溃以定位是 UTW 对截图/OCR 时机敏感还是样本自身偶发。

## 未验/边界
- 仅 H1.87.57 + 100% DPI + 真实 warm UTW 库洛一轮完整成功（外加 4 轮 WOLF 已在主报告 `resolution-align-overlay-2026-12-24.md`）；非100%DPI/多显示器真实clamp/其它引擎未测；本次 UTW 实际初始客户区 1520×825（不是1536×864），未触发工作区 clamp；WOLF 4轮见原报告。
- 未改任何产品文件/版本；外部脚本/大输出留在 `H:\File\DeepSeek\gtbox-audit-20261223\r41-resolution-align\chona-h\{run-align-utw.ps1,utw2-run.out,evidence\...,data\...}`；轻证据只保留上述 json/log。
