# GTBox 1.87.80 更新说明（Round112；ponytail；修复“运行方式…”弹窗部分文字白色不可见）

用户反馈：选择运行方式弹窗点开后，有些字体是白色的，看不清。

## 根因
- `RunModeDialog` 是独立 WPF `Window`；`Themes/Constructivist.xaml` 只合并到主窗口 `ConstructivistShellWindow` 的 `Window.Resources`，不在 `Application.Resources`。
- 旧代码 `Paper()/Signal() = Application.Current?.TryFindResource(...)` 取不到 `CButtonSignal/CButtonPaper` 样式：
  - 确认按钮「以所选方式运行」样式为空（回退系统默认浅灰按钮底），但本地 `Foreground=White` → **白字落在浅色系统按钮上，几乎看不见**；取消/附加按钮也未用构成主义样式。
- 修复：`RunModeDialog` 构造时把 `pack://application:,,,/GTBox;component/Themes/Constructivist.xaml` 合并进自身 `Resources`；`Paper()/Signal()` 改为先查当前窗口 `TryFindResource` 再回退 Application；MakeButton 在样式仍为空时显式兜底背景/边框/文字（signal 红底白字、paper 纸底黑字），确保不会白字落浅底。
- 所有字号/颜色/ClearType/布局/三选项+附加已打开/取消/Esc/AutomationId 保持1.87.78起已验收内容。

## 验收
- 本地1.87.80构建安装；H selftest/UIA门禁结果以归档为准；真实打开运行方式弹窗确认按钮应为红底白字（可读对比度），取消/附加为纸底黑字；未签名；**未 push/未 Release（需新授权）**。
