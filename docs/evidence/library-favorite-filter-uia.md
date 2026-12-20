# 游戏库“仅显示收藏”/排序方式 真实 UIA 核对（1.87.14 Debug，主代理）

- 被测：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`，ProductVersion `1.87.14+1cdb5b5ffcd1c4c61dfacadf205416228c099346`（16:48 后 Debug 构建，含收藏筛选/排序 XAML/VM）。
- 隔离数据：`E:\Downloads\DeepSeek\gtbox-audit-20261218\favorite-uia2`（library.json 复制自 `favorite-uia`：Alpha/Beta/Gamma 三个游戏，Gamma Favorite=true，LastLaunchAt Gamma 最早；settings.json 复制自 r14 隔离 echo，无新字段，验证旧 settings 默认）。
- 页面：`GTBOX_NEWFRONT_PAGE=0`（游戏库）。
- 初始 UIA 控件：
  - CheckBox Name“仅显示收藏”，AutomationId `LibraryFavoriteOnlyCheck`，rect=(999,363,81,16)，offscreen=False；
  - ComboBox Name“排序方式”，AutomationId `LibrarySortCombo`，rect=(1094,356,170,30)，offscreen=False；
  - TextBlock Name“排序：收藏优先 · 最近启动 ↓”，AutomationId `LibrarySortDescription`；
  - 3 个 `CardFavoriteButton`：依次 Name“取消收藏”（Gamma，已收藏置顶）、“收藏”、“收藏”。
- 操作 1：对“仅显示收藏”CheckBox 真实 `TogglePattern.Toggle()`，等待 1.2 秒 → `CardFavoriteButton` 数量 3→**1**（仅 Name“取消收藏”）；再次 Toggle 等待 0.8 秒 → 恢复 3 个（“取消收藏”,“收藏”,“收藏”）。某次交互后正常关闭，settings 中 `LibraryFavoriteOnly=true` 落盘（最后一次切换为 false 时随后恢复）。
- 操作 2：清空 settings 为新副本；UIA `SetFocus()` 到“排序方式”ComboBox，真实键盘 `SendKeys {DOWN}` 两次，等待 1.2 秒 → `LibrarySortDescription` 文本变为 **“排序：名称 A→Z”**；再等待 1.5 秒正常 `WindowPattern.Close`，settings `LibrarySortMode=2` 落盘。排序后卡片标题未逐项在 UIA 中采到（名称由其他元素/模板覆盖），具体 mode 2 顺序由 Release harness 110/110 的 Delta/Kilo/Alpha 断言覆盖。
- 未做：ComboBox 下拉弹层展开项真实点击（尝试 UIA SelectionItem 未命中桌面根树 popup；改用键盘 Down 成功）；截图像素验收；保存失败的真实 UI 回弹（由 harness VM 模拟写坏 settings 验证）。
