# GTBox 1.87.76 更新说明（Round108；ponytail；附加运行/注入自动启动 + 悬浮按钮始终置顶 + 提取/注入覆盖继续补全）

## 1. 附加运行/注入：已有实例优先附加，未运行则由 GTBox 启动并注入
- 游戏库卡片按钮更新为 **「附加运行/注入…」**（AutomationId `AttachRunningButton` 保持），Tooltip 说明新语义。
- `MainViewModel.Runtime.cs`：保留已有窗口/已带调试端口 Electron 实例的显式附加（不重启、不结束、不写回原游戏；带端口实例真实 PID 不被改变，沿用既有 adopt 路径）。
- **未检测到运行中实例 / 普通双击/Steam 的 Electron 未带 `--remote-debugging-port`**：不再提示“不会自动启动”，改为 `FallbackStartFromAttachAsync` → `RunInHostCoreAsync(true)`：
  - Electron：由 GTBox 正常启动游戏（分配本机 loopback 调试端口）、连接 CDP、注入运行时译文并打开 `[GT]` 悬浮工具栏；
  - Native/内置宿主引擎：回退 GTBox 正常启动/嵌入/宿主注入路径；仅 `plan.Supported=false` 时才如实拒绝并说明原因。
- 状态/Info 明示“未检测到已运行实例，已由 GTBox 启动并注入”；日区说明更新：由 GTBox 启动时按正常启动设置，已运行实例附加不适用日区/不重启。

## 2. 悬浮工具栏始终置顶（Topmost）
- `ConstructivistHostOverlayWindow.cs`：外部悬浮工具栏（Electron `ElectronWindowAnchor.UseExternalTopmost=true`）不再设置隐藏/主窗 Owner；保留内嵌宿主（false）Owner 原样。
- Loaded/SourceInitialized/Activated/Deactivated 后及 500ms DispatcherTimer 重新断言：`Topmost=true` + Win32 `SetWindowPos(hwnd, HWND_TOPMOST, …, SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE|SWP_SHOWWINDOW)`；`SetWindowLongPtr(GWLP_HWNDPARENT,0)` 清除隐式 owner；不抢焦点、点击仍可操作；关闭清 timer。
- 真实 Debug H 真机（隔离 worldA，真实 Electron Sunmeadow）：无运行实例点击 `附加运行/注入…` → **GTBox 自动启动 Sunmeadow**（PID 父进程=H，命令行含 `--remote-debugging-port=…`）、`[GT]` 工具栏出现；Win32 `exStyle=0x80008`（含 WS_EX_TOPMOST）、`GetWindow(GW_OWNER)=0`、切换前台窗口后仍 TOPMOST=True；主状态读到“已由 GTBox 启动并注入运行时翻译…”。报告 `docs/evidence/attach-inject-launch-topmost-r108-2026-12-25.md` + `tools/compat-ui/evidence/chona-r108/`。

## 3. 类似提取不完全/注入后翻译不完全的检查与补全
- 背景：R107 已修复 Sunmeadow 纯叙事模板漏提取（+475条）与动态 DOM 节点/属性旧译文缓存覆盖，详见1.87.75说明。
- R108 继续检查同一类模式并补：
  - `ElectronAdapter.ExtractTemplateUiTexts` 纯叙事模板进一步支持：以 `*`/`(`/`"`/省略号开头的旁白、引号/反引号转义（`\'`/`\"`/`\``）、正文中的 `/`与`:`（如 Patreon URL、比例/时间），仍排除代码字符 `{}` `=` `;` `<` `>` `[]` `\`、CSS选择器、camelCase/行内噪声与日/中文变体；真实只读重提取又新增 **322** runtime候选（包含引号旁白、星号动作、括号旁白等），DeepSeek 3子代理补译 **307条有效新译文**（15噪声保持原文未加入）合并真实 `Sunmeadow Ranch-win32-x64.zh-CN.gtbproj` → **16,477/16,477 全译**（runtime 3,520），Revision 3，9,769,228B，SHA-256 `b845640b78d88995a3a8ea5b04e9a45a92cc8e7fc3107e336f8f3b2d9ae7c95d`；原 `.gtboxpatch`保留。
  - 审计确认仍存在边界（如实列）：极少数含 `${...}` 动态模板/代码片段拼接的原文无法静态还原为具体运行时值；纯 Canvas/WebGL直接绘制文字不在 DOM 注入范围；一次提取仍有字体/CSS/内部说明噪声未全过滤；这些已写入报告不宣称零缺口。
- 检查范围：R107/R108于真实Sunmeadow 的 `.gtbproj`、app.asar JS模板与 `_say`叙事模板、真实 H CDP/DOM/Overlay 序章7句+HUD、RuntimeInjection动态节点/属性（Node11/11）、以及 Electron/Twine/Godot等既有回归自检/UIA；未对所有已安装游戏逐一全流程通关。

## 验证/产物
- 代码/文档提交见 git；H1.87.76（最终 commit 见安装版 ProductVersion）；Debug 完整隔离 selftest **1590/1590 PASS**（R108 chona 13:29:43）；H selftest/UIA/聚焦门禁以本轮最终归档结果为准。
- 未签名。仅按用户本次“全部完成后推送一次更新”授权发布一次；前次1.87.75未推送。
