# GTBox 1.87.77 更新说明（Round109；ponytail；运行方式弹窗）

用户确认按建议实现：原卡片“注入运行/附加运行…”合成一个「运行方式…」弹窗，解决长按钮被挡住/显示不全及运行语义混淆。**本地构建/安装验证，未推送 GitHub。**

## 游戏库卡片
- 移除独立长按钮「附加运行/注入…」与旧「注入运行」；卡片只保留 **「运行方式…」**（`RunModeButton`）和「开始翻译」。
- 点击「运行方式…」打开构成主义纸底模态 `RunModeDialog`：标题 `选择运行方式 · <游戏名>`、说明 `不修改游戏文件；运行时译文仅在本次运行生效。`；三主选项 + 底部次级「附加到已打开的游戏…」、取消、确认；Esc 可取消；默认高亮第一个可用选项，不记忆；禁用项显示真实原因；UIA IDs：RunModeDialog/RunModeEmbedButton/RunModeLaunchAttachButton/RunModeLaunchOnlyButton/RunModeAttachExistingButton/RunModeCancelButton/RunModeConfirmButton。

## 四类独立路由（不是同一行为换皮）
1. **嵌入模式**（非 Electron 的 Embed/WebFile/StaticHttp 可用；Electron 置灰并说明不支持窗口内嵌）→ 既有 GTBox 内嵌/内置宿主运行时注入路径 `RunInHostCoreAsync(true)`，不写回游戏文件。
2. **启动游戏后附加运行**（Electron CdPAttach 可用；其它引擎不支持独立启动后 CDP 附加则置灰原因）→ 非 adopt `ElectronHostController`：GTBox 启动独立窗口 + 分配调试端口 + CDP 运行时注入 + 始终置顶 [GT] 悬浮工具栏；已有同游戏 GTBox Electron 宿主时直接激活不重复启动。
3. **仅打开游戏（无注入）** → 先安全断开同游戏 GTBox 的 Electron/原生/RuntimeHost 注入宿主或工具栏（不杀用户外部游戏进程），再走抽出的 `LaunchGameOnlyAsync` 既有普通启动（RunInJapanese/工作目录/Electron 清 ELECTRON_RUN_AS_NODE；不带任何注入调试参数、不建宿主、不显示工具栏）。
4. **附加到已打开的游戏…**（底部次级入口）→ 保留 R53/R108 显式附加路径：已运行带调试端口 Electron/原生窗口只接管不重启不结束；`explicitOnly` 模式下无候选明确提示，不自动启动、不杀进程。

## 能力解析与自检
- 新增 `RunModeChoices.Build(plan, game)` 纯能力解析 + `SelfTest.RunMode`；Debug 完整隔离 selftest **1591/1591 PASS**（audit `r109-runmode-dialog\chona\build-debug\selftest.log`）。
- 真实 Debug H 隔离 worldA（Sunmeadow 16477真实工程）UIA/真机 checks 全 True：卡片只显示运行方式+开始翻译、无旧Attach按钮；弹窗标题/说明/三选项/底部入口可读；Electron 嵌入禁用原因可读、启动后附加默认启用、仅打开与附加已打开启用；取消/Esc 无进程无覆盖层；启动后附加→Sunmeadow `--remote-debugging-port=59761`、[GT] `exStyle=0x80008 owner=0`、CDP `__gtbox installed=true`；仅打开→Sunmeadow 正常进程命令行无调试参数、无 overlay。
- 报告：`docs/evidence/run-mode-dialog-r109-2026-12-25.md`；轻证据：`tools/compat-ui/evidence/chona-r109/`；外部audit `r109-runmode-dialog\chona`。
- 已知未验：嵌入模式本轮未用真实 MV/Twine/RenPy 跑通（能力自检 + Electron禁用真机）；附加已打开实例 PID 不变未在 R109 重跑（代码沿用既有路径）；“先注入→仅打开”的宿主断开链、RunInJapanese 真机未跑。
- 构建/安装/全页UIA/聚焦门禁以最终本地归档结果为准；未签名；**未 push/未 Release**。
