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


## 最终验收补记（本地 H1.87.80+389bf19509a4d2707235d959700546504d95eb4a；未 push/Release）
- 根因实证：`Constructivist.xaml` 仅合并在主窗口 Window.Resources，`Application.Current.TryFindResource("CButtonSignal")` 为 null；`RunModeDialog.MakeButton` 确认按钮 Style=null 退回系统浅灰底但本地 Foreground=White。修复后运行方式弹窗在独立 Window 内加载 Constructivist 主题，Paper/Signal 字典命中。
- H1.87.80 安装版 H selftest **1594/1594 PASS**（`r112-build-1.87.80\selftest\logs\selftest-20261225-202811.log`）；全页 UIA **97/97、6/6 PASS**（`r112-uia-smoke-H1880`）。
- 真实安装版 Sunmeadow 弹窗截图/UIA（audit `r112-dialog-style`）：确认按钮「以所选方式运行」rect 1187,818,138x40 实采主色 **#C8251C 红底 4009 px + #FFFFFF 白字 260 px**；取消与「附加到已打开的游戏…」实采主色 **#EFE6D4 纸底 + #17140F 黑字**；选项行主色 #FFF9EC 纸底；不再出现灰底白字。UIA 读到弹窗6个 RunMode* IDs、Electron嵌入禁用、开始翻译仍可进翻译中心；测试后进程清零。
- Setup 96,209,937B / zip 105,676,474B；H 安装1.87.80；H dist仅1.87.80；镜像76–80五版；未签名未推送（本次用户仅反馈bug，需新授权发布）。
