# 更新通知过长无法点击修复 — 实测记录（2026-12-20）

- 被测：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（1.87.4 修复后）。
- 隔离数据：`E:\Downloads\DeepSeek\gtbox-audit-20261218\long-notice-ui\data`（复制自 data-wiring-visual，设置 `UpdateFeedUrl=http://127.0.0.1:61234/update.json`、`UpdateAutoCheck=false`）。
- Mock 清单：`E:\Downloads\DeepSeek\gtbox-audit-20261218\long-notice-ui\update.json`，`version=9.99.0`、`notes` 含 60 节长说明 + 模拟绿色版确认文案（总正文 5632px 高）。
- 操作：启动 → `GTBOX_NEWFRONT_PAGE=6` 更新与关于页 → UIA 真实点击“检查更新” → 弹出自绘 `ThemedDialog`（Update 确认）。
- 实测结果（修复后）：
  - 工作区 `[System.Windows.SystemParameters.WorkArea] = 0,0,1920,1080`
  - 对话框 Win32 rect `(680,24)-(1240,1056)`，高 1032，全部在屏幕内（修复前初次版本窗口被初始居中在 y=420，高度增长后底部 1452 超出屏幕）
  - “取消”按钮 rect `1035,968,86,34`，“确定”按钮 rect `1129,968,86,34`，均在对话框内部
  - ScrollPattern：`VerticallyScrollable=True`，初始 `VerticalScrollPercent=0` → `SetScrollPercent(-1,100)` → 读回 `100`
  - 点击“取消”成功后，顶层可见窗口数 2→1（对话框关闭）
  - 截图：`docs/evidence/update-notice-long-dialog.png`（560×1032）
- 根因/修复：`src/GTBox.App/ThemedDialog.xaml` 正文从无约束 TextBlock 改为 ScrollViewer；`ThemedDialog.xaml.cs` 改为 `SizeToContent=Manual`，`Loaded` 时按 `MessageText.Measure` 高度设定 `MessageScroll.Height` 与窗口 `Height`（上限工作区高度-48，Minimum 280），随后按 Owner 中心重新计算 Left/Top 并夹回工作区。
- 回归：Debug 构建 0 错误；完整 `--selftest` 1399/1399 PASS（`long-notice-selftest.log`）。
