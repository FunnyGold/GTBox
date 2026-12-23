# Round37 翻译中心布局修复（仅 XAML）：筛选/搜索重叠、工具栏换行间距、右组/主行间距统一

日期：2026-12-23；工作根 `H:\File\DeepSeek\GTBox`；基线 `375013c0`（1.87.52，H只读）；任务 task-207。**唯一产品改动：`src\GTBox.App\Views\ConstructivistShellWindow.xaml`（XAML-only），未改其它产品/版本、未 commit/push、未碰游戏/真实库。**

## 1. 问题与修法
### A) 1100×900 最小宽度筛选按钮与搜索框重叠（lead H1.87.52 基线 UIA）
- 基线：`已翻译 16,838` x457..575 与搜索框 x558..758 重叠 **17px**（面积612）；`失败 0` x580..650 与搜索框重叠 **70px**（面积2520）；筛选项与搜索在同一无列约束 Grid 内（StackPanel 左 + 右对齐 TextBox）。
- 修法：筛选行 Grid 改为两列 `ColumnDefinitions: * / Auto`；左列 `WrapPanel Grid.Column=0`（全部/待翻译/已翻译/失败，4 个按钮统一 `Margin="0,0,5,8"` 允许换行且留行间 **8px**；lead/library 复审后由4补到8）；`TranslateSearchBox` 放 `Grid.Column=1`，`Width=200 Margin="8,0,0,0" VerticalAlignment=Top`，保留原 x:Name/TextChanged/ToolTip/Tag/AutomationProperties。
### B) 次级辅助工具栏换行上下 gap 仅 4px（全部尺寸）
- 基线：次级栏各 Button/CheckBox/ComboBox/TextBlock bottom margin 4/5，导致 1280 第一行按钮 y210..246、第二行 y250 起 gap4；1100 三行 gap4；1440/1600 估算结果/复选框 y250 起 gap4；1920 第二行状态文本 y250..263 gap4。
- 修法：次级辅助 WrapPanel 内所有子项 bottom margin 统一 **8px**（含整包/扫描重复/补齐重复/重复状态/地图与队列/查找替换/剪贴板/OCR语言标签/OCR Combo/截图取词/预估费用/预估结果/补丁精确匹配/TM/队列摘要）；两处分隔线改 `Height="26" VerticalAlignment="Center" Margin="0,0,10,8"`（不撑高行、垂直居中，行高仍由按钮36+8=44决定）；OcrLanguageCombo right margin 5→6 与其它按钮水平 gap6 统一；次级栏顶部 `Margin="0,8,0,0"` 保持。
### C) 主操作行间距统一（lead/library 补充）
- 左组（提取/翻译/停止/暂停继续/重翻）+任务状态 TextBlock bottom margin 6→8；右组（写回/撤销/还原）right margin 6→8（最右 RestoreLatest right 0）、bottom margin 6→8。1100 主行换行 gap 从6→8；≥1280 主行仍单行无换行；无重叠。
### D) 其它未改：标题行、内容间距、主行 158 顶部位置、右侧进度卡/列表结构、全部按钮功能/AutomationProperties 不变。

## 2. 最终验证（fresh Debug 18:55 构建；`tools\compat-ui-transfer\build-debug`，审计后已清理）
- **selftest**：隔离 `--selftest` **1526/1526 全部通过**（exit=0）；日志 `tools\compat-ui-transfer\evidence\selftest-r37-layout-debug.log`（最终 chips margin8 重建后重跑，18:55 后最终审计同一 Debug）。
- **lead 审计脚本**（`H:\File\DeepSeek\gtbox-audit-20261223\r37-layout-audit\audit-layout.ps1 -Exe <fresh Debug>\GTBox.exe -OutDir H:\File\DeepSeek\gtbox-audit-20261223\r37-layout-audit-chona`，复制模板夹具隔离数据、脚本自行启动并关闭 Debug；未覆盖 lead 基线目录）。输出：`r37-layout-audit-chona\{snap-1100x900.json,snap-1280x860.json,snap-1440x900.json,snap-1600x900.json,snap-1920x1040.json,translate-*.png,sizes.json,audit-run.log}`；日志已复制 `tools\compat-ui-transfer\evidence\r37-audit.log`；几何对比文本 `tools\compat-ui-transfer\evidence\r37-layout-geometry.txt`。
- **修复后几何（本代理输出，UIA）**：
  | 尺寸 | 筛选/搜索重叠 | 搜索框 x / 筛选行 | 辅助栏换行 gap | 主操作行 |
  |---|---|---|---|---|
  | **1100×900** | **0**（全部/待翻译与搜索同排 hgap 194/106；已翻译/失败在第二排 y483 起，hgap 181/106，与搜索无纵向交叠） | 搜索 x558 y439 w200 h36；筛选第一排 y439..475、第二排 y483..519（**chip行间 gap 8.0px**，y475→483） | 次级第1排 y256..292 → 第2排 y300..336 **gap 8**；→ 队列摘要 y344..357 **gap 8**（主行→次级 18） | 主第1排 y158..194 → 重新翻译 y202..238 **gap 8**（基线6） |
  | **1280×860** | 0 | 搜索 **x738**（与基线相同） y373 | 第1排 y212..248 → 第2排 y256..292 **gap 8**（基线4） | 单排 y158..194 无换行 |
  | **1440×900** | 0 | 搜索 x898（不变） | 按钮排 y212..248 → 次排(复选框/预估结果) top y261 **gap 13**（基线4）；toolbar行高44 | 单排无换行 |
  | **1600×900** | 0 | 搜索 x1058（不变） | 同 1440：y248→261 **gap 13**（基线4） | 单排无换行 |
  | **1920×1040** | 0 | 搜索 x1378（不变） | 交互控件单排 y212..248（复选框 y222..238 同排）；下一行状态文本 y256 起，距按钮底248 **gap 8**（基线第二排 y250..263 gap4） | 单排无换行 |
  - 交互控件（Button/CheckBox/ComboBox/Edit）两两相交检测：**五尺寸均 `interactive overlaps=0`**；筛选 `overlap_area=0` 全尺寸。基线 1100 的 2 处重叠已消失。
  - 次级栏按钮/行间距：1100 三排 gap均8；1280 两排 gap8；1440/1600 首排→次排可见间距≥8（实际13；复选框/文本垂直居中）；1920 单排。未改其它间距。
- **补修记录**：首版审计后 lead/library 指出 1100 筛选 chips 换行仍 gap4；已将 4 个 chip 的 bottom margin 4→8 并重建 Debug、重跑 selftest 1526/1526、重新采集五尺寸快照（最终几何：1100 chip 行 y439..475 → y483..519 gap8，overlaps=0）。
- **未验/风险**：本模型无图像输入，未逐像素目视 PNG；结论基于 UIA 快照几何（lead 脚本捕获）与交互控件无重叠/间距数值；截图 `translate-*.png` 已保存供 lead/generic/library 目视。未在所有 DPI/更窄（小于1100）窗口验证；未改任何行为/命令/绑定（仅 XAML 布局）。library 另行独立跑新 Debug 几何确认（其 OutDir 独立）。清理：`build-debug`、`selftest-data-r37`、`selftest-home-r37`、临时 patch_r37/analyze_r37 脚本已删；保留 evidence 日志/几何/审计日志；外部 audit 输出保留；收尾无本代理 GTBox 残留。
