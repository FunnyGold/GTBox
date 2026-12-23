# 翻译中心统一下载/导出入口：发布 UIA 规则更新与聚焦真实弹窗验证（task-206 Round36，2026-12-23）

## 0. 结论

- **已完成并实际验证通过**：更新 `tools\release-ui-smoke\uia-rules.ps1`（page1 必需改为统一「导入译文」「导出译文」，旧格式快捷入口/四步流水线/翻译并导出 JSON 加入可见文本禁用检查），扩展 `test-uia-rules.ps1` 合成正/负控自测；新增独立真实 UIA 聚焦脚本 `translation-transfer-smoke.ps1`。
- **对 chona fresh Debug（不在旧 H1.87.51 上跑新期望）实际结果**：
  - 聚焦传输入口 UIA：**PASS，45/45 checks，exit 0**（真实 UIA 点「导出译文」→自绘弹窗六选项全可见→取消关闭→再次打开→真实 Esc 关闭→均回翻译中心且主窗存活可见、新按钮仍在、旧入口/旧步骤仍不存在；未点击任何格式选项、未实际导出）。
  - 全量发布 UIA 回归（6 页 + 设置五节）：**PASS，97/97 checks，pages 6/6，exit 0**，确认 page1 新规则通过且其它页无回归。
  - 规则自测：三脚本 PowerShell 语法解析 **0 errors**；`test-uia-rules.ps1` 合成自测 **16/16 PASS**；历史旧页快照静态被新规则拒绝（未启动旧 H）。
- **未发现产品 P0/P1**。仅写 `tools\release-ui-smoke\` 与本文档；未修改 `src/`/产品/版本，未 commit/push/Release/签名，未联网、未启动 Steam/游戏，未触碰旧安装版 H1.87.51（仅核对/未运行）；真实 H data 顶层元数据前后未变。

## 1. 改动清单（仅 tools/release-ui-smoke）

### 1.1 `uia-rules.ps1`

- **page1 必需文本变更**（`Test-UiaPageGate` switch page1）：
  - 保留：`TRANSLATION · 翻译`、`翻译中心`、`提取文本`、`开始翻译`、`搜索原文或译文`（chona 计划确认页1仍保留提取/开始翻译等核心操作）。
  - **新增必需：`导入译文`、`导出译文`**（标题行统一两按钮）。
  - **移除旧必需：`导出CSV`/`导出 CSV`、`导出JSONL`/`导出 JSONL`、`导出分片`、`导出完整JSON`/`导出完整 JSON`**。
  - page1 的 `control-minimums` 仍为 `Edit>=1, ComboBox>=1`；列表行、多行 Edit 例外、搜索框、其它页规则全部未改。
- **新增禁用文本数据（$UiaGateSpec）**：
  - `translationForbiddenEntries`（10组）：`导出CSV`、`导出JSONL`、`导出分片`、`导出完整JSON`、`导出资产包`、`导入资产包`、`导出汉化补丁`、`导入汉化补丁`、`仅导出已译JSON`、`导入译文…`。
  - `translationForbiddenFlow`（5组）：`翻译并导出JSON`、`01提取`、`02翻译`、`03导出JSON`、`04运行`（归一化后同时覆盖带空格/全角括号变体，如 `翻译并导出 JSON`、`01 提取`、`03 导出 JSON`、`04 运行（注入）`）。
- **新增归一化/匹配函数**：
  - `ConvertTo-UiaNormalizedText`：移除所有空白、统一中/英文括号、转小写；因此 Button Name（如 `导出CSV`）与可见 Text（如 `导出 CSV`）同口径捕获，按钮/文本任一残留都会命中。
  - `Find-UiaForbiddenTexts`：对 `Get-UiaVisibleElements` 返回的所有在屏元素（排除 ToolTip/Popup/离屏）的 UIA Name 做子串匹配，返回命中组。
- **新增 2 条 page1 检查**（导致 page1 checks 总数由 5 → **7**）；
  - `legacy-export-entries-absent`：禁用旧格式/旧独立入口（含旧导入省略号样式）。
  - `legacy-steps-and-translate-export-absent`：禁用旧 01–04 流水线及翻译并导出 JSON。
  - 原 `key-texts` 缺失详情仍输出；新检查失败详情列出命中的旧文案组。最终 `ok` 仍聚合所有 checks；其它页检查未增删。

### 1.2 `test-uia-rules.ps1`（合成规则自测，无 GUI）

新增 4 条自测（原有 12 条保留）：
1. `page1-unified-transfer-accepted`：仅有新 `导入译文`/`导出译文` 的 page1 合成快照通过，7 checks 全 ok。
2. `page1-legacy-export-entries-rejected`：注入旧 `导出CSV`、`导出完整JSON`、`导出资产包…` 可见文本、`仅导出已译 JSON`、`导入译文…` → 新检查 FAIL，详情命中全部旧入口组。
3. `page1-legacy-flow-steps-rejected`：注入 `翻译并导出 JSON` 与 `01 提取`/`02 翻译`/`03 导出 JSON`/`04 运行（注入）` → 新检查 FAIL，详情命中全部旧流程组（归一化去空格匹配）。
4. `old-page1-without-export-translation-rejected`：旧排版（有旧 `导出CSV`、无 `导出译文`）→ page1 FAIL，`key-texts` 与 `legacy-export-entries-absent` 均失败。

结果：`test-uia-rules.ps1` **16/16 PASS**；日志 `tools\release-ui-smoke\runs\selftest-round36.log`。
（额外只读静态验证：用历史记录旧页快照 `runs\20261221-020720-348\page-1.uia.json` 调 `Test-UiaPageGate`，未启动旧H：`page1.ok=False`，`key-texts` 缺 `导出译文`，两项禁用检查分别命中旧入口 10 组与旧流程 5 组；其它 page1 几何/列表/搜索检查仍通过。）

### 1.3 新增 `translation-transfer-smoke.ps1`（独立聚焦真实 UIA）

- **定位**：独立新脚本，不改已有 `run-release-ui-smoke.ps1`；点源加载新 `uia-rules.ps1` 复用归一化/禁用匹配/规则门。
- **参数**：`-ExePath`（默认 `H:\Game\Other\GTBox\GTBox.exe`，新版本可指 fresh Debug/H）、`-DataDir`（只读模板，默认 `H:\File\DeepSeek\gtbox-library-test\data-wiring-visual`）、`-OutDir`、`-TempRoot`、`-WindowWidth 1100`、`-WindowHeight 900`、`-ExpectedVersion`、`-KeepTempData`、`-StartupTimeoutSec 35`、`-PageSettleMs 1800`、`-DialogTimeoutMs 5000`。
- **安全/隔离**：只把 DataDir 模板用 robocopy 复制到 `%TEMP%\gtbox-translation-transfer\<stamp>\data`（非真实 H 数据）作为 `GTBOX_DATA_DIR`；临时副本重映射 covers 并强制 `UpdateAutoCheck=false`/更新源回环占位；不访问真实用户/H data；只结束本脚本启动的自有 PID；结束清理临时目录（`-KeepTempData` 可保留）；不启动任何游戏/Steam、不联网、不改源码/版本/存档。
- **流程**：启动 H 到 page1（`GTBOX_NEWFRONT_PAGE=1`）→ 稳定后保存初始 UIA 快照 → 断言新导入/导出按钮可见且 enabled、旧入口/旧流程文本不在可见 UIA Name → page1 `Test-UiaPageGate` 全部通过 → 真实 UIA `InvokePattern` 点「导出译文」→ 等待**独立顶层 WPF Window** → 读取可见 UIA，断言标题含「导出译文」、六个选项按钮全部可见且 enabled（按 AutomationId `ExportFormat*` 或实际名称匹配；只读，不点击任何选项）→ 真实 Invoke「取消」→ 等待弹窗关闭，确认主进程仍存活、主窗仍可见、新按钮仍在、旧文本仍无 → 再次 Invoke「导出译文」→ 弹窗重开六选项仍全可见 → 按 Esc（若确认弹窗在前台用 `SendKeys.SendWait('{ESC}')`，否则仅向弹窗句柄 PostMessage WM_KEYDOWN/WM_KEYUP VK_ESCAPE，不向其它窗口发键）→ 等待关闭并复核主窗/按钮/旧文本 → 清理并写摘要。
- **不做什么**：不点六选项中的任何格式（不触发实际导出/保存对话框），不点「导入译文」，不点 New Game/Load/Options，不启动 Google/Steam/游戏，不写真实 H data。
- **输出**：`runs\<stamp>-translation-transfer\` 下 `summary.json`、`summary.txt`、`console.log`、`page1-initial.uia.json`、`page1-after-cancel.uia.json`、`page1-after-esc.uia.json`、`export-dialog-open.uia.json`、`export-dialog-reopen.uia.json`、`app-logs\*`（纯文本）。
- **用法**：
  ```
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\translation-transfer-smoke.ps1 -ExePath H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\build-debug\GTBox.exe
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\translation-transfer-smoke.ps1 -ExePath H:\Game\Other\GTBox\GTBox.exe -ExpectedVersion 1.87.52
  ```

## 2. 实际运行结果（fresh Debug；未运行旧 H1.87.51）

### 2.1 被测 fresh Debug

- 路径：`H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\build-debug\GTBox.exe`（chona 18:04 重建/fresh Debug，lead 告知 selftest 1526/1526 PASS）。
- 本脚本 preflight 实测：FileVersion `1.87.51.0`、ProductVersion `1.87.51+1521171c732e967f834189f0ade8bd66a871824a`（fresh Debug 尚未版本号+bump，构建基于 1.87.51 基线）；size `195,072B`；SHA256 `450173b52ddd86c01d4d4765cf4d5b63c1b7e719b805e147753e64c19528040c`；构建文件 mtime18:05:05；chona 新源码 `TranslationTransferDialog.xaml(.cs)`、`ConstructivistShellWindow.xaml`、`MainViewModel.Transfer.cs` 等已生效。
- **旧安装版 `H:\Game\Other\GTBox\GTBox.exe`（1.87.51+582ddb1a）未运行任何期望新 UI 测试**；只读版本核对。

### 2.2 聚焦脚本运行（`translation-transfer-smoke.ps1`）

- 输出目录：`H:\File\DeepSeek\GTBox\tools\release-ui-smoke\runs\20261223-180634-translation-transfer-debug2\`。
- 结果：**VERDICT PASS / exit 0 / checks=45 pass=45 fail=0**；耗时约18s级（18:06:34启动→18:06:55收尾）。摘要文件：`summary.json`、`summary.txt`、`console.log`。
- 关键 checks（全部 PASS）：
  1. `initial-import-button-enabled`：可见 enabled Button `导入译文` ×1；`initial-export-button-enabled`：`导出译文` ×1，rect x=1046,y=150,84×36（实为不同 AutomationId：`ImportTranslationButton`/`ExportTranslationButton`）。
  2. `initial-legacy-entry-texts-absent`、`initial-legacy-flow-texts-absent`：可见 UIA Name 无旧入口（导出CSV/JSONL/分片/完整JSON/资产包/汉化补丁/仅导出已译JSON/旧导入省略号）与无旧步骤/翻译并导出 JSON。
  3. `page1-rule-gate`：新规则 page1 **checks=7 failed=[]**（含列表行/多行 Edit/搜索框/控制最小值/新必需/两禁用检查）。
  4. `cancel-export-click-invoked`：真实 UIA InvokePattern 点「导出译文」（x1046,y150,84×36）。
  5. `export-dialog-opened`：**独立顶层自绘 WPF Window**（不是 Overlay），`title='GTBox 译文交换'`、`rect=720×468`；`export-dialog-title`：可见名含「导出译文」（TitleText 动态设为导出译文）。
  6. 六选项均可见、enabled，实际名称/AutomationId/位置：
     | 选项 | UIA Name | AutomationId | rect(x,y,w,h) |
     |---|---|---|---|
     | CSV | `导出为 CSV 表格` | `ExportFormatCsv` | 275,413 327×78 |
     | JSONL | `导出为 JSONL 行式` | `ExportFormatJsonl` | 610,413 327×78 |
     | 分片 | `导出为 分片 CSV 索引` | `ExportFormatSplit` | 275,499 327×78 |
     | JSON | `导出为 JSON 交换` | `ExportFormatJson` | 610,499 327×78 |
     | 资产包 | `导出为 资产包 .gtbpack` | `ExportFormatAssetPack` | 275,585 327×78 |
     | 汉化补丁 | `导出为 汉化补丁 .gtboxpatch` | `ExportFormatGamePatch` | 610,585 327×78 |
     （注：分片实际可见 Label 为 `分片 CSV 索引`，比 chona 消息中的简写多“索引”；脚本同时按 Aid 与实际完整别名匹配，已覆盖。）
  7. `export-dialog-cancel-button-visible`：Button `取消`/Aid `TransferCancel` enabled；`export-dialog-cancel-click-invoked`：真实 UIA Invoke；`export-dialog-cancel-closes`：弹窗关闭 true；`main-alive-after-cancel`：processAlive=True、mainWindowVisible=True；`after-cancel-*`：两新按钮仍在 enabled、旧入口/旧流程仍 absent。
  8. `esc-export-click-invoked`：再次真实 Invoke「导出译文」；`export-dialog-reopened-for-esc`：弹窗重开（新顶层 hwnd）；`export-reopen-option-*` 六项全部 PASS、`export-dialog-reopen-six-options` true。
  9. `export-dialog-esc-sent`：`SendKeys-SendWait-ESC (foreground confirmed)`（确认弹窗在前台）；`export-dialog-esc-closes`：弹窗关闭 true；`main-alive-after-esc`：processAlive=True、mainWindowVisible=True；`after-esc-*`：两新按钮仍在 enabled、旧入口/旧流程仍 absent。
  10. `cleanup-owned-processes`：owned=1、stillRunning=[]；`h-real-data-metadata-unchanged`：True（H data 顶层 5 文件元数据前后一致，metadata only）；`cleanup-temp-data`：隔离 temp removed=True。
- **全程没有点击任何导出格式选项、没有触发实际导出或保存文件对话框，没有点击导入按钮/NewGame/Load/Options**；无产品异常/P0/P1。

### 2.3 全量发布 UIA 回归（`run-release-ui-smoke.ps1`，同一 fresh Debug）

- 命令：`powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\run-release-ui-smoke.ps1 -ExePath H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\build-debug\GTBox.exe -ExpectedVersion 1.87.51 -OutDir tools\release-ui-smoke\runs\<stamp>-release-ui-debug`
- 输出目录：`H:\File\DeepSeek\GTBox\tools\release-ui-smoke\runs\20261223-180814-release-ui-debug\`；结果：**VERDICT PASS (exit 0)，checks 97/97 passed，pages 6/6 passed**，耗时98s（18:08:15→18:09:53）。
- 页面：page-0 游戏库 PASS；**page-1 翻译中心 PASS（含新规则 7 checks）**；page-2 术语表 PASS；page-3 工具箱 PASS；page-4 设置 PASS（5 个 left section 真实 Invoke 全部 PASS：翻译引擎 paneOps17/15 nonNav25/15；运行参数42/30 nonNav50/30；数据与备份7/6 nonNav15/8；外观与字体8/7 nonNav16/8；本地服务4/4 nonNav12/6）；page-5 更新与关于 PASS。
- 收尾：cleanup-owned-processes PASS（6个自有PID none）；H真实data顶层元数据前后True；模板源manifest before==after（sha256 `dcea030a…8c0e`，files=137 unchanged=True）；临时隔离数据 removed=True。
- 结论：更新后的规则对 fresh Debug 的 page1 新 UI 通过、其它 5 页及设置 5 节均无回归；未发现产品 P0/P1。

## 3. 开发过程/边界（如实）

- 语法：`uia-rules.ps1`、`test-uia-rules.ps1`、`translation-transfer-smoke.ps1` 在 Windows PowerShell 5.1 下解析 **parseErrors=0**；文件保持 UTF-8 BOM（PowerShell 5.1 中文兼容）。
- 首轮聚焦脚本诊断运行 FAIL（`export-dialog-opened` false）：原因为本代理脚本 `Find-UiaButton` 形参 `$Aid` 被局部 `$aid` 大小写不敏感遮蔽，返回了第一个有 AutomationId 的按钮（导入按钮）而非导出按钮；已改名 `$ExpectedAid/$autoId` 修复并重跑，**属于验证脚本自身 bug，不是产品问题**；诊断轮输出在 `runs\20261223-180443-translation-transfer-debug\`（保留备查）。chona 实际按钮/弹窗/选项/取消/Esc 均正常。
- 未实际验证：未点击「导入译文」查看导入弹窗/识别；未点击六个导出选项进入保存对话框（任务明确不实际导出）；未测试 Esc 在非前台/输入法组合键行为；无人工目视/像素对比（本脚本以 UIA Name/Aid/Invoke/键盘事件为证据）；fresh Debug 版本标识仍为1.87.51基线，不等于正式新版本H；未来新H发布后建议用同命令 `-ExpectedVersion 1.87.52` 再跑聚焦+全量。
- 未触碰范围：未改 `src/`、未改产品/版本、未commit/push/Release/签名；未改真实 H 安装版或运行旧H新期望测试；未启动 Steam/游戏；未复制/备份/编辑游戏或存档；只写 `tools/release-ui-smoke/`（含 runs 纯文本日志/UIA快照）与本报告 `docs/evidence/translation-center-transfer-uia-2026-12-23.md`；真实 H data 只读顶层元数据探针未变；新Debug与源码改动属chona。

## 4. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\translation-center-transfer-uia-2026-12-23.md` |
| 规则（改） | `H:\File\DeepSeek\GTBox\tools\release-ui-smoke\uia-rules.ps1`（page1 必需/禁用/归一化；7 checks） |
| 规则自测（改） | `H:\File\DeepSeek\GTBox\tools\release-ui-smoke\test-uia-rules.ps1`（16/16 PASS；日志 `runs\selftest-round36.log`） |
| 聚焦脚本（新） | `H:\File\DeepSeek\GTBox\tools\release-ui-smoke\translation-transfer-smoke.ps1` |
| 聚焦真实运行证据（45/45 PASS） | `H:\File\DeepSeek\GTBox\tools\release-ui-smoke\runs\20261223-180634-translation-transfer-debug2\{summary.json,summary.txt,console.log,page1-initial.uia.json,page1-after-cancel.uia.json,page1-after-esc.uia.json,export-dialog-open.uia.json,export-dialog-reopen.uia.json,app-logs\}` |
| 全量发布UIA运行证据（97/97 PASS） | `H:\File\DeepSeek\GTBox\tools\release-ui-smoke\runs\20261223-180814-release-ui-debug\{summary.json,summary.txt,console.log,page-0..5.uia.json,settings-section-0..4.uia.json,app-logs\}` |
| 诊断首轮（脚本bug记录） | `tools\release-ui-smoke\runs\20261223-180443-translation-transfer-debug\`（FAIL 1/14 因脚本Find-UiaButton遮蔽；非产品；保留备查） |
| 被测 fresh Debug | `H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\build-debug\GTBox.exe`（FileVersion1.87.51.0/ProductVersion1.87.51+1521171c…/SHA256 450173b5…8040c；chona构建；本轮未修改） |
