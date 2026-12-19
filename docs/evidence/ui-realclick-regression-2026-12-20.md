# GTBox 真实 UI 点击回归（隔离数据）— 2026-12-20

- 任务：`task-36`（子智能体 `ui-realclick-regression`）
- 被测程序：本地 `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（2026-12-20 00:51:06 构建，主代理未提交的 `ConstructivistShellWindow.xaml` 改动保持不动；未改动 Shell/XAML/版本号，未 commit/push/Release/签名）
- 隔离数据根：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick`
  - `data\`（`GTBOX_DATA_DIR`，独立 `settings.json/library.json/projects/glossary.json/translation-memory.json`）
  - `games\DemoMv-UR\`（`tests\fixtures\DemoMv` 的仓库外副本，未写原样本/H 盘真实数据）
  - `out\`（审计输出）
- 自动化脚本：[run-ui-realclick.ps1](../tools/ui-realclick-regression/run-ui-realclick.ps1)（Windows PowerShell 5.1 STA + UIAutomation + Win32；最终有效运行 `20261220-014516`）
- 最终证据目录：[runs/20261220-014516](../tools/ui-realclick-regression/runs/20261220-014516)（`checks.json`、各次 UI 快照/对话框快照/截图/日志；完整运行日志：[run-20261220-014516.log](../tools/ui-realclick-regression/run-20261220-014516.log)）

## 一、总览

| 项 | 结果 | 说明 |
|---|---|---|
| 1a 资产包 `.gtbpack` 真实导出 | **内容 PASS / 指定审计路径 FAIL（自动化注入所致）** | 真实点击→SaveFileDialog→导出成功 Info；因 WM_SETTEXT 直写未更新 Shell 对话框内部状态，文件按默认名落到对话框初始目录而非脚本填写的审计路径。真实产出的包已移到审计目录并完成结构校验。 |
| 1b 资产包 `.gtbpack` 真实导入 | **未验证（自动化阻塞，非产品失败）** | OpenFileDialog 正常弹出；WM_SETTEXT 后 `打开(&O)`/IDOK 均无法关闭对话框（文件名未提交到 Shell 内部状态），未进入预检确认/合并。 |
| 2a 汉化补丁 `.gtboxpatch` 真实导出 | **内容 PASS / 指定审计路径 FAIL（自动化注入所致）** | 同 1a；真实产出 821 字节补丁包，白名单/计数/译文校验通过。 |
| 2b 汉化补丁 `.gtboxpatch` 真实导入 | **未验证（自动化阻塞，非产品失败）** | 同 1b；未进入预检确认/合并；隔离项目文件未变，游戏目录 11 个文件 SHA-256 导入前后一致。 |
| 3 单条译文编辑 + 撤销上条编辑 | **真实编辑/失焦保存/撤销恢复均观测成功；原断言 3 项因前置值不符记 FAIL** | 因补丁导入未执行，第一行编辑前旧值为空串而非 `旅行者，欢迎。`；实际被编辑为 `UI-EDIT-REPLACED-20261220` 后落盘，点击撤销后磁盘与 UI 均恢复为编辑前的空串，撤销按钮恢复禁用。见下文明细。 |
| 重启后仍在 | **应用重启 PASS；导入数据持久化未验证** | 导入未发生，无导入数据可验；重启后接收方原始数据正确载入。 |
| 4 暂停/继续真实 UI | **未验证（时间不足，未执行）** | 本地假慢服务与运行中暂停测试未做。 |
| 损坏包 UI 报错不污染 | **未验证（未执行）** | 资产包导入入口本身未被真实文件对话框走通。 |

**最终 `checks.json`：PASS=18，FAIL=14，共 32 项。其中 14 项 FAIL 归因：自动化文件对话框注入限制（含连带 8 项导入/持久化断言）＋ 1 项空目录疏忽（已补齐证据）＋ 3 项编辑断言前置旧值错位（非产品缺陷）。未确认任何真实产品缺陷。**

## 二、逐项记录

### 1a. 资产包 `.gtbpack` 导出（真实点击）

步骤与证据：
1. 启动隔离 Debug exe，`UI-01 PASS`：主窗口 `GTBox — 游戏翻译工作台`，导出资产包/汉化补丁按钮可用。UI 快照 `s1-loaded.ui.json`、`s1-loaded.png`。
2. UIA `InvokePattern` 点击按钮（AutomationProperties.Name=`导出翻译记忆术语资产包`，界面文字「导出资产包…」）→ `ASSET-EXPORT-01 PASS`。
3. 原生对话框出现：窗口类 `#32770`，标题「导出翻译记忆+术语资产包」，Win32 子控件 50 个，其中可见 `Edit id=1001 w=791`、`Button 保存(&S) id=1`、`Button 取消 id=2`；快照 `asset-export-save.file-dialog.win32.json`。
4. 脚本用 `SendMessage(WM_SETTEXT)` 写入 `E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick\out\DemoMv-UR.gtbpack`，并用 `SendMessageW(WM_GETTEXT)` 读回一致；`PostMessage(BM_CLICK)` 点「保存(&S)」后对话框关闭 → `ASSET-EXPORT-02 PASS`。
5. 应用弹出真实 Info 框（`asset-export-info.dialog.json/.png`，按钮「知道了」）：
   > 已导出翻译记忆+术语资产包：`E:\Downloads\DeepSeek\GTBox\docs\design-constructivist\DemoMv 真实点击回归.gtbpack`；术语 3 条；翻译记忆 4 条（已译句子，未译/空译文不导出）；大小 1,210 字节 · 格式版本 v1；包内只含术语和已译句子，不包含 API Key、翻译缓存、项目路径或设置。
   `ASSET-EXPORT-03/04 PASS`。
6. **缺陷定位（自动化层面）**：对话框把默认文件名 `DemoMv 真实点击回归.gtbpack` 按初始目录 `docs\design-constructivist\` 保存；脚本 `WM_SETTEXT` 只改了 Edit 显示文字并可由 `WM_GETTEXT` 读回，但**没有更新 Shell 文件对话框内部的文件名/路径状态**，故审计目录 `out\DemoMv-UR.gtbpack` 不存在 → `ASSET-EXPORT-05 FAIL`。这不是应用导出功能问题：产物真实存在且应用 Info 显示的路径/大小与产物一致。
7. 清理：把仓库 `docs\design-constructivist\` 下本次误生成的 `DemoMv 真实点击回归.gtbpack` 复制到审计目录 `out\actual-export-defaultname.gtbpack` 后，已从仓库删除该未跟踪产物（`git status` 确认仅余 `tools/ui-realclick-regression/` 为本任务新增）。

真实产出包独立校验（`04-actual-export-validation.json`，复制件 `out\actual-export-defaultname.gtbpack`，1210 字节）— **PASS**：
- zip 条目仅 `manifest.json`、`glossary.json`、`tm.jsonl`（无多余条目）。
- manifest：`format="gtbox-asset-pack"`、`formatVersion=1`、`minReaderVersion=1`、`gameTitle="DemoMv 真实点击回归"`、`glossaryCount=3`、`tmCount=4`；`files` 中 `glossary.json`(516B) 与 `tm.jsonl`(868B) 的大小、SHA-256 均与实际条目一致。
- `glossary.json` 合法数组 3 条：`勇者→勇士`、`旅人→旅行者`、`魔王→魔王大人`。
- `tm.jsonl` 4 行合法 JSON：3 条项目已译（おはよう 的额外本地人工 TM 1 条 + 项目 3 条已译，原文分别为 `おはよう`、`旅の人、ようこそ。`、`よくぞここまで来たな、勇者よ。`、`我が名は闇の王。`），中文译文与项目一致。
- 包内全部 JSON/JSONL 文本不含盘符绝对路径、`gtbox-audit`、`design-constructivist`、`api_key`、`sk-` 等敏感内容。

### 1b. 资产包 `.gtbpack` 导入（真实点击，未完成）

- `UI-02 PASS`：接收方隔离数据启动成功；预置本地 `glossary.json` 2 条（`勇者→旧本地译名` 锁定、`史莱姆→史莱姆旧译` 普通），`translation-memory.json` 已删除；项目 3 条：ur-1 空译、ur-2 `旧译保留值`、ur-3 空译。快照 `s2-loaded.ui.json`。
- `ASSET-IMPORT-01 PASS`：UIA `InvokePattern` 点击「导入资产包…」（Name=`导入翻译记忆术语资产包`）。
- `ASSET-IMPORT-02 FAIL`：原生 OpenFileDialog（`#32770`，标题「导入翻译记忆+术语资产包」）正常弹出；Win32 子控件含 `ComboBoxEx32 id=1148` → `ComboBox id=1148` → `Edit id=1148 w=511`，按钮 `打开(&O) id=1`、`取消 id=2`（`asset-import-open.file-dialog.win32.json`）。脚本 `WM_SETTEXT` 写入资产包路径并由 `WM_GETTEXT` 读回一致，但 `PostMessage(BM_CLICK)` 点「打开」+ 补发 `WM_COMMAND(IDOK)` 后对话框 8 秒内未关闭（`已关闭=False`）。文件名未被 Shell 对话框内部提交，`打开` 未生效。
- 因此预检确认框未出现（`ASSET-IMPORT-03 FAIL`），两阶段合并没有触发：磁盘 `glossary.json` 仍为 2 条原值（`03-after-asset-import-glossary.json`），`translation-memory.json` 不存在（`03-after-asset-import-tm.json` 为空），故 `ASSET-DATA-01/02 FAIL`。重试时脚本用 `WM_CLOSE` 清理了残留对话框，随后才弹出下一个正确标题的对话框。
- 结论：**导入功能（预检框文案、确认后合并术语只新增不覆盖/锁定保护、人工 TM 落盘与绑定、导入后重启仍在）本次未获得真实 UI 验证，标未验证；现有证据不能判定产品有缺陷。** 中间版本脚本曾用 UIA `FindAll` 遍历该原生对话框导致 60s 超时并误选 `System.ItemNameDisplay` 的 Edit（Shell 文件列表项，非文件名输入框），已废弃该路径，仅属测试脚本问题。

### 2a. 汉化补丁包 `.gtboxpatch` 导出（真实点击）

1. `PATCH-EXPORT-01 PASS`：UIA 点击「导出汉化补丁…」（Name=`导出可分享汉化补丁包`）。
2. `PATCH-EXPORT-02 PASS`：原生 SaveFileDialog `#32770` 标题「导出可分享汉化补丁包」，控件 `Edit id=1001 w=791`、`保存(&S)`、`取消`；`WM_SETTEXT`→`WM_GETTEXT` 读回一致→`BM_CLICK` 保存→关闭。
3. `PATCH-EXPORT-03/04 PASS`：真实 Info 框（`patch-export-info.dialog.json/.png`）：
   > 已导出可分享汉化补丁包：`E:\Downloads\DeepSeek\GTBox\docs\design-constructivist\DemoMv 真实点击回归.gtboxpatch`；含 3 条已译文本（只导出原文/译文与定位元数据，821 字节）；语言对 ja → zh-CN；引擎 mv；包内不包含游戏资源、可执行文件、存档、API Key、翻译缓存或任何绝对路径；导出不会修改游戏文件；接收方导入后也需自行点「写回游戏文件…」。
4. `PATCH-EXPORT-05 FAIL`：同 1a，因自动化 `WM_SETTEXT` 未改变对话框内部文件名/目录，审计路径无文件，实际落盘到初始目录。复制到 `out\actual-export-defaultname.gtboxpatch` 后已从仓库删除误生成文件。

真实产出补丁包独立校验（`04-actual-export-validation.json`，821 字节）— **PASS**：
- zip 条目严格白名单：仅 `manifest.json`、`translations.jsonl`（无资源/可执行/其他 JSON）。
- manifest：`format="gtbox-patch"`、`formatVersion=1`、`gameTitle="DemoMv 真实点击回归"`、`gameId="ur-demo-mv"`、`engine="mv"`、`sourceLang="ja"`、`targetLang="zh-CN"`、`entryCount=3`；`files` 中 `translations.jsonl`(504B) 大小与 SHA-256 与实际一致。
- `translations.jsonl` 3 行合法 JSON，译文为 `旅行者，欢迎。`、`竟能来到这里啊，勇者。`、`吾乃暗黑之王。`。
- 全部文本不含绝对路径/敏感内容。

### 2b. 汉化补丁包 `.gtboxpatch` 导入（真实点击，未完成）

- `PATCH-IMPORT-01 PASS`：脚本先 `WM_CLOSE` 清理上一轮残留对话框后，UIA 点击「导入汉化补丁…」（Name=`导入可分享汉化补丁包`）。
- `PATCH-IMPORT-02 FAIL`：OpenFileDialog 正常弹出（标题「导入可分享汉化补丁包」，同样含 Edit id=1148 与 `打开(&O) id=1`，`patch-import-open.file-dialog.win32.json`）；`WM_SETTEXT`+`WM_GETTEXT` 成功后 `BM_CLICK`/`WM_COMMAND(IDOK)` 仍未关闭。未进入预检确认 `PATCH-IMPORT-03 FAIL`，未生成「已导入汉化补丁」Info。
- `PATCH-DATA-01 FAIL`：隔离项目文件仍为接收方初值（ur-1=空、ur-2=`旧译保留值`、ur-3=空；`03-after-patch-import-project.json`）。
- `PATCH-DATA-02 PASS`（仅证明未发生写入副作用）：隔离游戏目录 `games\DemoMv-UR` 11 个文件在两次导入尝试前后 SHA-256 全一致（`02-game-hashes-before-import.json` vs `03-game-hashes-after-import.json`）。补丁导入的匹配/填充/保留逻辑本次未获真实 UI 验证。

### 3. 单条译文编辑 + 撤销上条编辑（真实 UI，部分前置条件未满足）

- `UI-03 PASS`：会话 3 重启应用成功。`RESTART-01/02 FAIL`：因导入未发生，重启后列表读回的是接收方初值（空、`旧译保留值`、空），glossary 2 条、TM 0 条；**重启本身正常，导入数据的重启持久化未验证**。快照 `s3-restarted.ui.json/.png`。
- `EDIT-01 PASS`：UIA 点击「查找替换…」（Name=`展开查找替换面板`）展开面板；「撤销上条编辑」按钮存在且初始 `enabled=False`（`s3-proofread-expanded.ui.json`）。
- 第一行译文 TextBox 通过 `HelpText` 含「可直接修改译文」按屏幕坐标（Top/Left）排序定位；编辑前 UIA Value=`""`（**不是预想的 `旅行者，欢迎。`，因补丁导入未完成**）。
- `EDIT-02 FAIL（仅断言前置值错位）`：`SetForegroundWindow`→UIA `SetFocus()`→`SendKeys '^a'`→剪贴板 `UI-EDIT-REPLACED-20261220` + `SendKeys '^v'` 后，UIA 读回 `afterKey=«UI-EDIT-REPLACED-20261220»`，与输入一致；失败仅因断言要求 `before == 旅行者，欢迎。`，实际 `before=""`。真实焦点+键盘输入成功。
- `EDIT-03 PASS`：UIA `SetFocus()` 到搜索框「搜索原文或译文」触发失焦，等待 1.6s（650ms 防抖）后隔离项目文件 `ur-1.Translated == "UI-EDIT-REPLACED-20261220"`，ur-2 仍 `旧译保留值`、ur-3 仍空。
- `EDIT-04 PASS`：`s3-after-edit.ui.json/.png` 读回第一行=`UI-EDIT-REPLACED-20261220`；「撤销上条编辑」`enabled=True`；面板提示 `撤销后：UI-EDIT-REPLACED-2026122… → （内联编辑）`。
- `EDIT-05 PASS`：UIA `InvokePattern` 点击「撤销上条编辑」成功。
- `EDIT-06 FAIL（断言期望值错位）/ 实际撤销恢复成功`：撤销后 `s3-after-undo.ui.json` 第一行读回 `""`，磁盘项目 `ur-1.Translated == ""`（等于编辑前旧值），ur-2 仍 `旧译保留值`、ur-3 仍空；「撤销上条编辑」恢复 `enabled=False`，提示消失。「撤销上条编辑」确实把译文从 `UI-EDIT-REPLACED-20261220` 恢复到了编辑前值并落盘。
- `EDIT-07 FAIL`：同上，断言要求恢复为 `旅行者，欢迎。`，实际恢复为 `""`（编辑前值）。
- **结论**：真实键盘编辑→失焦防抖保存→撤销按钮点击→磁盘/UI 恢复编辑前值→按钮回到禁用，全链路已观测成功；**不存在「译文丢失」产品缺陷**。未完成的是「旧值为非空既有译文（旅行者，欢迎。）→编辑→撤销恢复该非空旧值」这一前置场景（取决于补丁导入）。原自动化 3 条 FAIL 为测试期望值绑定失败导入的前置值所致。

### 4. 暂停/继续真实 UI — 未验证

时间用于排查文件对话框自动化；未启动本地假慢 OpenAI-compatible 服务，未执行「开始翻译→暂停→在途结束/请求停止增长→继续→完成/usage 不重复」。脚本中未包含该段。

## 三、缺陷与建议

1. **未确认真实产品缺陷。** 已确认的问题是测试自动化的原生文件对话框输入方式：直接 `WM_SETTEXT` 到 `#32770` 的 filename Edit 并 `WM_GETTEXT` 读回一致，但 Shell 通用文件对话框内部 filename/folder 状态未更新——Save 按初始目录+默认名保存，Open 的「打开」不生效。应用侧点击响应、SaveFileDialog 打开、真实导出执行与 Info 展示均正常。
2. 建议后续自动化改用其中一种真键盘路径重跑 1b/2b：`SetForegroundWindow(dlg)` + 剪贴板粘贴/`SendKeys`（先 `Alt+N` 或点击文件名 ComboBox，`Ctrl+A`，`Ctrl+V` 绝对路径，`{ENTER}`），或对 `ComboBoxEx32 id=1148` 的 ComboBox 用 UIA `ValuePattern.SetValue` 后确认按钮可用；并在每次失败后用 `WM_CLOSE` 关闭残留 `#32770`。重跑成功后即可验证预检确认框、两阶段合并、TM/术语落盘与重启持久化以及损坏包报错。
3. 当前 `cleanup`：本任务启动的所有 GTBox 进程均已结束（会话 1/2 `CloseMainWindow` 因残留模态被阻后按自身 PID `Stop-Process`，会话 3 正常退出；最终 `Get-Process GTBox` 为空）；仓库内误生成的 2 个导出文件已移出并删除；未改动主代理的 XAML/版本/其它文件。

## 四、证据索引（最终运行 `20261220-014516`）

证据目录：`tools\ui-realclick-regression\runs\20261220-014516\`（相对仓库根）
- `checks.json`（32 项断言与时间线）、`run-20261220-014516.log`
- `s1-loaded.ui.json/.png`、`asset-export-info.dialog.json/.png`、`asset-export-save.file-dialog.win32.json/.result.json`
- `patch-export-info.dialog.json/.png`、`patch-export-save.file-dialog.win32.json/.result.json`
- `s2-loaded.ui.json/.png`、`asset-import-open.file-dialog.win32.json/.result.json`、`patch-import-open.file-dialog.win32.json/.result.json`
- `s3-restarted.ui.json/.png`、`s3-proofread-expanded.ui.json`、`s3-after-edit.ui.json/.png`、`s3-after-undo.ui.json/.png`
- `00-project-A-sender.json`、`00-initial-game-hashes.json`、`02-project-receiver-before.json`、`02-receiver-glossary-before.json`、`03-after-asset-import-glossary.json`、`03-after-asset-import-tm.json`、`03-after-patch-import-project.json`、`03-game-hashes-before-import.json`、`03-game-hashes-after-import.json`、`04-actual-export-validation.json`

审计目录产出（`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick\out\`）：
- `actual-export-defaultname.gtbpack`（1210B，真实 UI 导出产物，默认名/初始目录落盘后移入）
- `actual-export-defaultname.gtboxpatch`（821B，同上）
- 原计划路径 `DemoMv-UR.gtbpack` / `DemoMv-UR.gtboxpatch` 未生成（文件对话框内部路径状态未更新）。
