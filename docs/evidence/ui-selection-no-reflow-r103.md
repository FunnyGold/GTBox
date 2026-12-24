# Round103 A：游戏库选中强反馈不重排（仅选中卡片自身视觉变化，所有卡片几何不变）

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `73d1ac44`（H1.87.71）；**A 仅改 `src\GTBox.App\Views\ConstructivistShellWindow.xaml`**（B 同批另见 `export-default-game-dir-r103-2026-12-24.md`）。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r103-selection-reflow-exportdir\chona\`；轻证据 `tools\compat-ui\evidence\chona-r103\`（library-before-select.png / library-after-select-second.png / ui-real-cards-before.json / ui-real-cards-after.json 等）。

## 改动
- 卡片 Border 固定 `BorderThickness=2`：`IsSelected` DataTrigger 只设 **Background `#FFE1A6` + BorderBrush `#C8251C`**，**删除原 `BorderThickness=3`**（避免内容宽度/布局变化）；hover 原样、选中 trigger 在 hover 后仍覆盖。
- `✓ 已选中` 徽标从 Grid.Column=2 StackPanel 移出，改为覆盖在**固定 100×100 封面 Border 内层 Grid 左上角**的 overlay（`HorizontalAlignment=Left VerticalAlignment=Top Margin=4 Padding=5,1 Background=#C8251C`，TextBlock 10.5 白字粗体，`AutomationProperties.AutomationId="CardSelectedBadge" Name="已选中"`，默认 Collapsed、`DataTrigger IsSelected=True`→Visible）；不占 StackPanel/不改变行高、列宽或 WrapPanel 排布；未选中完全不可见、无布局参与；已隐藏底部标记仍原样。无其它几何/动画改动，保持构成主义纸/墨/红暖黄选中风格。
- 未改 SyncLibrarySelection/横幅/其它 UI。

## 真实 Debug H 验证（隔离2卡片数据；未启动游戏；无残留）
- H（`r103…\build-debug\GTBox.exe`，PID41764 主窗 0x2240D04）加载隔离数据 2 张卡片；UIA `ListItem`（Name 含 `+LibraryCard`）点击前矩形记录，真实点击「第二测试游戏」卡片文字后再次采集：
  - 点击前 2 张、点击后 2 张；**所有卡片 `left/top/width/height` 完全相同**：card0 `579,471,298,215` before=after（card1 同样逐字段一致；`cards-before.json`/`cards-after.json` 均 220 bytes 相同）；`all-card-rects-identical-before-after=True`（核心验收）。
  - `selection-clicked-second=True`；选中徽标可见数量恰 1（`✓ 已选中` count=1）；横幅更新显示第二测试游戏；`library-before-select.png` / `library-after-select-second.png` 截图存外部audit+轻证据（本代理无图像输入未目视像素，UIA矩形/坐标验证；PNG供视觉复核）。

## 未验/风险
- 真实 H 仅 100%DPI/1280×860、两卡片数据；多行/长标题/隐藏标签/Hidden 卡片组合未多尺寸真机；徽标覆盖封面左上角是否遮挡关键封面视觉由 library 截图复核；hover 与选中颜色组合由 XAML 静态顺序保证未单独像素测。B 真实保存对话框见另一报告；两改动同批共享轻证据。
