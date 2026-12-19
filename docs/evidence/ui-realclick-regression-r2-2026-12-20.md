# GTBox 1.87.2 真实 UI 点击回归（第二轮，隔离数据）— 2026-12-20

- 任务：`task-38`（子智能体 `ui-realclick-r2`）
- 被测程序：`dist\GTBox-1.87.2-win-x64\GTBox.exe`
  - `FileVersion=1.87.2.0`，`ProductVersion=1.87.2+c04141c03c074ee6ba678bb3019f263823772e75`
  - 文件 SHA-256：`c7a2ad3a2225cba0ef29b82e14212c62bd3dff3c1e27c50f782a851716be1fe1`
  - 未修改版本号/Shell/XAML/产品源码，未 commit/push/Release/签名。
- 隔离数据根：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick-r2`
  - `data\`：`GTBOX_DATA_DIR`（独立 `settings.json/library.json/projects/glossary.json/translation-memory.json`）
  - `games\DemoMv-UR\`：`tests\fixtures\DemoMv` 的仓库外副本（11 个文件）
  - `out\`：真实 UI 导出的审计产物目录
- 自动化脚本：[run-ui-realclick-r2.ps1](../../tools/ui-realclick-regression/r2/run-ui-realclick-r2.ps1)（Windows PowerShell 5.1 STA + UIAutomation + Win32 + `SendKeys.SendWait`）
- 假慢 OpenAI 服务：[Program.cs](../../tools/ui-realclick-regression/r2/fake-openai/Program.cs)（仅监听 `127.0.0.1` 随机端口，延迟 950ms/请求，记录请求 JSONL）
- **最终有效运行：`20261220-0249-r2-final`，PASS=55 / FAIL=0 / TOTAL=55**
  - 证据目录：[runs/20261220-0249-r2-final](../../tools/ui-realclick-regression/r2/runs/20261220-0249-r2-final)（`checks.json`、UI/对话框快照、PNG 截图、假服务事件日志、磁盘校验 JSON）
  - 完整运行日志：[run-20261220-0249-r2-final.log](../../tools/ui-realclick-regression/r2/run-20261220-0249-r2-final.log)

## 一、总览

| 项 | 结果 | 关键结论 |
|---|---|---|
| 1a `.gtbpack` 真实 UI 导出到审计 out | **PASS** | SaveFileDialog 中 `Alt+N→Ctrl+A→Ctrl+V→Enter`；审计 out 精确落盘 1,210B，zip 白名单/计数/哈希/内容/无敏感信息全部通过；Info 路径与目标完全一致 |
| 1b `.gtbpack` 真实 UI 导入 | **PASS** | OpenFileDialog 键盘粘贴关闭；预检框文案正确；点击确定；术语新增2、锁定冲突保留、普通冲突保留；TM新增4且全部绑定 `ur-demo-mv`；未写翻译缓存；UI 开关刷新为已存4 |
| 2a `.gtboxpatch` 真实 UI 导出到审计 out | **PASS** | SaveFileDialog 真实键盘粘贴；审计 out 精确落盘 825B，zip 仅白名单两文件，3 条译文/manifest 自洽；Info 路径一致 |
| 2b `.gtboxpatch` 真实 UI 导入 | **PASS** | OpenFileDialog→预检框→确定→Info；ur-1/ur-3 空译被填充、ur-2 旧译保留（skipExisting）、落盘；游戏目录 11 文件 SHA-256 前后一致 |
| 重启持久化 | **PASS** | 关闭重启后 UI 译文 3 条仍在、翻译记忆仍开启且已存4、进度 3/3 100%，磁盘 glossary 4/TM 4 |
| 3 开始→暂停→稳态→继续→完成（真实 UI） | **PASS** | 6 条未译小项目；点击暂停时假服务 1 请求在途；暂停状态含已暂停/已保存；在途完成后仅 2/6 落盘；稳态 1.8s 无新请求/响应；继续后完成 6/6；总请求 3×2 条无重复；usage 只入账一次 360/180/540、requests=3 |
| 4 损坏包 UI 报错（可选） | 未验证（非任务硬性要求） | 未执行；不影响以上 1–3 项结论 |

**结论：最终 55 项断言全部 PASS，未发现需要修复的真实产品缺陷。**

## 二、真实文件对话框自动化（本次修复重点）

- 四个原生 `#32770`（资产导出/补丁导出 SaveFileDialog，资产导入/补丁导入 OpenFileDialog）均使用：
  1. `ShowWindow`/`BringWindowToTop`/`SetForegroundWindow`，记录 `foregroundBefore==foregroundAfter==目标对话框 hwnd`；
  2. 备份当前剪贴板文本（原长度 7，存在文本）→ `Set-Clipboard`/`Clipboard.SetText` 写入完整审计路径；
  3. `System.Windows.Forms.SendKeys.SendWait('%n')`（`Alt+N` 聚焦文件名）→ `SendWait('^a')` → `SendWait('^v')` → 读回 Win32 Edit 文本与目标路径**逐字一致** → `SendWait('{ENTER}')`；
  4. 等待对话框关闭（全部 `closed=True`）；`finally` 恢复原剪贴板（全部 `clipboardRestored=True`）。
- **完全未向 #32770 的文件名 Edit 发送 `WM_SETTEXT`**；`WM_GETTEXT` 仅用于粘贴后的回读校验。
- 证据：
  - `asset-export-save.file-dialog.result.json`：对话框 `0x10E0922`、Edit id=1001、回读一致、Enter 后关闭、剪贴板恢复；
  - `patch-export-save.file-dialog.result.json`：对话框 `0x270AAE`、Edit id=1001；
  - `asset-import-open.file-dialog.result.json`：对话框 `0x260AC0`、Edit id=1148/ComboBox id=1148、回读一致、关闭；
  - `patch-import-open.file-dialog.result.json`：对话框 `0x120AD8`、Edit id=1148、关闭。
- 审计 out 实际产物（非默认目录产物）：
  - `out\DemoMv-UR.gtbpack`：1,210 字节，SHA-256 `d491cc74c5b88e115cc4431db90bdc339fe01ae326e4bc1e040bd4a5913454f5`；
  - `out\DemoMv-UR.gtboxpatch`：825 字节，SHA-256 `b244366d6c4589113805ac98296ff2c9c80ad33310f41e7badb1f584b5733f7f`。
- 说明：首轮 `WM_SETTEXT` 的失败是自动化注入方式与 Shell 内部状态不一致，不是产品缺陷；本轮用真实键盘/剪贴板已全部走通。

## 三、逐项真实证据

### 1. 资产包 `.gtbpack`

导出（`ASSET-EXPORT-01..05`、`ASSET-PACK-01..05`）：
- 发送方隔离数据：项目 3 条已译（旅の人、ようこそ。→旅行者，欢迎。；よくぞここまで来たな、勇者よ。→竟能来到这里啊，勇者。；我が名は闇の王。→吾乃暗黑之王。），glossary 3 条（勇者/旅人/魔王），人工 TM 1 条（おはよう→早上好）。
- UIA 点击「导出资产包…」→ 原生 Save 对话框真实键盘粘贴 → 真实 Info 框显示：
  > 已导出翻译记忆+术语资产包：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick-r2\out\DemoMv-UR.gtbpack`  
  > 术语 3 条；翻译记忆 4 条……大小 1,210 字节 · 格式版本 v1……不包含 API Key、翻译缓存、项目路径或设置。
- `01-asset-pack-validation.json`：zip 条目仅 `manifest.json`（format=gtbox-asset-pack, version=1, glossaryCount=3, tmCount=4）、`glossary.json`（3 条：勇者/旅人/魔王）、`tm.jsonl`（4 行：3 条项目已译 + おはよう→早上好）；manifest 声明的两个文件 size/SHA-256 与实际条目一致；文本不含盘符绝对路径/api_key/sk-/gtbox-audit。

导入（`UI-02`、`ASSET-IMPORT-01..06`、`ASSET-DATA-01..03`、`ASSET-UI-01`）：
- 接收方隔离数据：glossary 2 条：`勇者→旧本地译名`（Locked=true，冲突）+ `史莱姆→史莱姆旧译`（普通冲突）；`translation-memory.json` 删除（不存在）；项目 3 条：ur-1 空、ur-2 `旧译保留值`、ur-3 空；无 translation-cache.json。
- UIA 点击「导入资产包…」→ OpenFileDialog 键盘粘贴 → 应用内确认框 `asset-import-confirm.dialog.json/.png`（窗口标题 GTBox，正文标题「导入资产包」）：
  > 资产包格式 v1，已通过完整性校验。来源游戏：DemoMv 真实点击回归；术语 3 条；翻译记忆 4 条。  
  > 术语：已有同名条目只新增、不覆盖；已锁定条目始终保护；翻译记忆存入独立人工记忆库（不写入机翻缓存），绑定到当前选中游戏；不会调用翻译服务、不消耗额度、不改动机翻缓存。确认导入吗？
- 点击「确定」→ 真实 Info 框：
  > 已导入资产包：术语 新增 2、更新 0、无变化 0、跳过冲突 1、锁定跳过 0；翻译记忆 新增 4、替换 0、无变化 0、保留较新/跳过旧译 0。
- 磁盘 `03-after-asset-import-glossary.json`：4 条：`勇者→旧本地译名`(locked=True) 保留、`史莱姆→史莱姆旧译` 保留、`旅人→旅行者` 新增、`魔王→魔王大人` 新增。
- 磁盘 `03-after-asset-import-tm.json`：4 条人工 TM（原文 おはよう、よくぞここまで来たな、勇者よ。、我が名は闇の王。、旅の人、ようこそ。），全部 `GameId=ur-demo-mv`。
- `translation-cache.json` 不存在（未写机翻缓存）。
- UI 快照 `s2-after-asset-import.ui.json/.png`：CheckBox「启用翻译记忆」`helpText=翻译记忆：开 · 已存 4 条 · 命中 0 次`、toggle=true。
- 注：锁定冲突项在默认 `GlossaryConflict=skip` 下先计入「跳过冲突 1」，故「锁定跳过 0」；最终磁盘结果证明锁定旧译未被覆盖，属于统计口径而非覆盖失败。

### 2. 汉化补丁 `.gtboxpatch`

导出（`PATCH-EXPORT-01..05`、`PATCH-PACK-01..04`）：
- UIA 点击「导出汉化补丁…」→ SaveFileDialog 真实键盘粘贴至 `out\DemoMv-UR.gtboxpatch` → Info 显示精确路径、含 3 条已译文本、825 字节、ja→zh-CN、mv、不改游戏文件。
- `01-patch-pack-validation.json`：zip 仅 `manifest.json`（format=gtbox-patch、entryCount=3、files 哈希匹配）与 `translations.jsonl`（3 条：旅行者，欢迎。/竟能来到这里啊，勇者。/吾乃暗黑之王。）无资源/可执行/绝对路径/密钥。

导入（`PATCH-IMPORT-01..06`、`PATCH-DATA-01..02`、`PATCH-UI-01`）：
- UIA 点击「导入汉化补丁…」→ OpenFileDialog 键盘粘贴 → 预检框 `patch-import-confirm.dialog.json/.png`：
  > 补丁包已通过完整性校验（来源：DemoMv 真实点击回归，ja → zh-CN）。  
  > 补丁共 3 行，匹配当前项目 3 行；未匹配忽略 0 行；未译将被填充：2 条；已有译文不同、将被保留（默认 skipExisting）：1 条；已有译文与补丁相同（无需改动）：0 条。  
  > 导入只合并到当前项目并保存项目文件（失败会自动回滚）；不会修改游戏文件、不会调用翻译服务或消耗额度。确认导入吗？
- 点击「确定」→ Info：
  > 已导入汉化补丁：补丁匹配 3/3 行，未匹配忽略 0 行；新填充 2 条、覆盖 0 条、保留已有 1 条、已相同 0 条（已有译文不同共 1 条）；已保存到项目文件（未修改游戏文件）。
- 磁盘 `03-after-patch-import-project.json`：ur-1=`旅行者，欢迎。`（由空填充）；ur-2=`旧译保留值`（未被覆盖）；ur-3=`吾乃暗黑之王。`（由空填充，正确对应第三条原文 `我が名は闇の王。`）。
- 游戏目录 `02-game-hashes-before-import.json` 与 `03-game-hashes-after-import.json` 逐文件比较：11 个文件全部 SHA-256 完全一致；导出后也一致。
- UI 快照 `s2-after-all-imports.ui.json/.png`：3 个译文编辑框实时读回 `旅行者，欢迎。/旧译保留值/吾乃暗黑之王。`。

### 3. 重启持久化

关闭会话2后重新启动为会话3（pid=11908）：
- `s3-restarted.ui.json/.png`：三个译文编辑框读回 `旅行者，欢迎。 / 旧译保留值 / 吾乃暗黑之王。`；进度文本 `已译 3 / 3（100%）`；TM CheckBox 开启且 `已存 4 条`、命中0。
- `04-restart-disk-glossary.json` 4 条、`04-restart-disk-tm.json` 4 条仍在。`RESTART-01..03` 全 PASS。

### 4. 开始→暂停→继续→完成（真实 UI）

配置与项目：
- 本地假服务 `http://127.0.0.1:59734/v1`（仅本机随机端口），950ms/请求；ProviderId=`openai`、Model=`fake-local-model`、ApiKey 为测试占位、Concurrency=1、BatchOverride=2、context=off、Cache/Glossary=false；6 条未译短文（无重复）。
- `05-pause-provider-config.json`、`05-pause-project-before.json`、`fake-openai.events.jsonl`。

真实操作与观测：
1. UIA 点击「开始翻译」→ 真实应用内确认框 `pause-start-confirm.dialog.json/.png`：
   > 全部未翻译：将用「OpenAI 兼容接口」翻译 6 条文本（约 69 字符）。继续吗？
2. UIA 点击确认框「确定」启动；轮询到「暂停或继续翻译」可用且假服务已有请求后，UIA 点击暂停（02:48:44.864）。
   - 假服务第1请求于 02:48:44.251（本地时间）到达，此时 responses=0、active=1、maxActive=1；点击暂停时确为在途。
3. UI 动态状态经 UIA **HelpText** 连续读回：
   - `02:48:44.978 翻译正在暂停：等待 1 个在途请求收尾…`
   - `02:48:45.148 翻译正在暂停：等待 1 个在途请求收尾…`
   - `02:48:45.391 翻译已暂停（在途请求已收尾，已译结果已保存）`
   - 假服务第1响应于 02:48:45.243 正常返回（耗时993ms）；无第2请求；errors=0。
4. 暂停稳态（`05-paused-project.json`、`05-paused-status.json`、`s4-paused.ui.json/.png`）：
   - 磁盘已译 2/6，UI 进度 `已译 2 / 6（33.3%）`；暂停时磁盘 settings usage 仍为 0/0/0。
   - 又等待 1.8s（>950ms）：requests 1→1、responses 1→1、active=0、doneOnDisk 2→2，无增长。
5. 再次 UIA 点击「暂停或继续翻译」（`resumeClicked=True`）：状态回到 `翻译进行中`；随后假服务依次收到第2、3请求，各2条，全部正常返回；最终 6/6 落盘为【译】+原文，UI 进度 `已译 6 / 6（100%）`、6 个编辑框均为【译】结果，状态 `空闲`、暂停按钮恢复禁用。
6. `05-fake-openai-summary.json` / `fake-openai.events.jsonl`：总请求3、响应3、错误0、maxActive=1、批次大小2,2,2；请求原文合并6条且去重6条、每条恰出现一次（おはよう、旅人。／今日もいい天気だね。／この村には古い井戸がある。／魔王の城は北の山の向こうだ。／準備ができたら出発しよう。／どうか無事でいてくれ。）。
7. `05-final-usage.json` 与重启后读取的磁盘 `settings.json`：`UsagePromptTokensTotal=360`、`UsageCompletionTokensTotal=180`（合计540）、`UsageRequestsTotal=3`，恰好等于3个请求各120/60/180，仅入账一次；暂停保存未提前入账、继续未重复计费。
8. `PAUSE-00..11` 全 PASS。

## 四、自动化失败归因（中间运行，不是产品失败）

中间运行 `20261220-0242-r2` 为 44 PASS/11 FAIL，逐项复核均为**测试脚本的读取方式或期望值错误**，据此仅修正 r2 脚本后复跑得到最终 55/55 PASS：

1. **`PAUSE-05` / `PAUSE-11`（重点：AutomationProperties.Name）**：主窗口 `翻译任务状态` TextBlock 设置了固定 `AutomationProperties.Name="翻译任务状态"`，UIA `Name`/TextPattern 读不到动态绑定值，原脚本因此读到固定字符串而误判失败；实际控件 `HelpText`（与 ToolTip 同源）暴露动态值。改用 `HelpText` 后读回真实的 `翻译正在暂停…`、`翻译已暂停（在途请求已收尾，已译结果已保存）`、`翻译进行中`、`空闲`，全部 PASS。**不是产品暂停/状态更新失败**；仅是无障碍自动化读法需注意。
2. `ASSET-PACK-02` / `PATCH-PACK-02`：测试误用 `FormatName`，实际 manifest JSON 字段为小写 `format`；包内值与哈希原本正确。
3. `ASSET-PACK-03`：Windows PowerShell 5.1 `ConvertFrom-Json` 返回数组被 `@(...)` 包成单元素导致 `.Count=1`；展开后 3 条。
4. `ASSET-IMPORT-03` / `PATCH-IMPORT-03`：测试误把应用内预检框正文标题当成窗口标题；窗口标题为 `GTBox`，正文含「导入资产包」/「导入汉化补丁包」，预检文案和按钮原本正确。
5. `ASSET-IMPORT-05`：原断言以为锁定冲突应计「锁定跳过 1」；实际 `conflict=skip` 先于 `cur.Locked` 判断，统计为「跳过冲突 1、锁定跳过 0」，磁盘已证实锁定旧译保留。结果正确，仅统计归类口径；不是锁定保护失效。
6. `PATCH-DATA-01` / `PATCH-UI-01` / `RESTART-01`：测试期望误把第2条译文写给 ur-3；补丁包第3行原文 `我が名は闇の王。` 的正确译文就是 `吾乃暗黑之王。`，产品填充/UI/重启读回均正确。
7. 另有首次预跑 `20261220-0234-r2` 因测试脚本重建审计目录时遗漏重建 `out\`，导致保存对话框按 Enter 后父目录不存在而未写文件；补齐目录后正常。这是测试夹具问题，不是产品缺陷。

**最终没有真实产品失败项；未对后端做任何修复。**

## 五、清理与改动范围

- 所有启动的 GTBox 进程均按自身 pid 正常关闭；假服务进程按自身 pid 停止；最终 `Get-Process GTBox,FakeOpenAi` 为空。
- 每次文件对话框后用户剪贴板原文本已恢复（四个结果 JSON 全部 `clipboardRestored=true`、原长度7）。
- 本子任务仅新增 `tools\ui-realclick-regression\r2\` 与本报告；未覆盖首轮 `tools\ui-realclick-regression` 其它文件，未改产品源码/版本号/Shell/XAML。工作树中其它并发队友的改动不属于本任务。
- 审计根内保留最终数据与导出包，便于复核；最终时点隔离项目为会话4的6条已译译文。

## 六、证据索引（最终运行 `20261220-0249-r2-final`）

相对 `tools\ui-realclick-regression\r2\runs\20261220-0249-r2-final\`：
- `checks.json`（55 项断言）、`run-20261220-0249-r2-final.log`
- 键盘对话框：`asset-export-save.file-dialog.result.json`、`patch-export-save.file-dialog.result.json`、`asset-import-open.file-dialog.result.json`、`patch-import-open.file-dialog.result.json` 及对应 `.win32.json`
- 导出验证：`01-asset-pack-validation.json`、`01-patch-pack-validation.json`
- 应用内弹窗：`asset-export-info.dialog.json/.png`、`patch-export-info.dialog.json/.png`、`asset-import-confirm.dialog.json/.png`、`asset-import-info.dialog.json/.png`、`patch-import-confirm.dialog.json/.png`、`patch-import-info.dialog.json/.png`、`pause-start-confirm.dialog.json/.png`
- 落盘/重启：`02-receiver-glossary-before.json`、`02-project-receiver-before.json`、`03-after-asset-import-glossary.json`、`03-after-asset-import-tm.json`、`03-after-patch-import-project.json`、`04-restart-disk-glossary.json`、`04-restart-disk-tm.json`、`00/02/03-*game-hashes*.json`
- 暂停/继续：`05-pause-project-before.json`、`05-paused-project.json`、`05-paused-status.json`、`05-final-project.json`、`05-final-usage.json`、`05-fake-openai-summary.json`、`fake-openai.events.jsonl`
- 截图/UI：`s1-loaded.*`、`s2-loaded.*`、`s2-after-asset-import.*`、`s2-after-all-imports.*`、`s3-restarted.*`、`s4-loaded.*`、`s4-paused.*`、`s4-final.*`
- 审计产物：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick-r2\out\DemoMv-UR.gtbpack`（1210B）、`...\out\DemoMv-UR.gtboxpatch`（825B）
