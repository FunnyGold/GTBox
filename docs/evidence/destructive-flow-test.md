# 破坏性回归A：真实 UI 写回 / 撤销 / 还原 / 重复补齐 实测报告

> **【第二轮更新 · 2026-12-19 14:35】** 本文件记录的是第一轮的部分结果（夹具与弹窗探测未就绪，写回/撤销/还原未验证）。第二轮已修正夹具（全角/半角空格变体使 Normalize 后真正相等）并用 `EnumWindows` + 通用按钮名识别捕获真实确认框，在相同 Debug exe（1.85.41）上 **28/28 PASS** 完整走通「扫描重复原文→补齐重复译文→写回游戏文件→撤销上次写回→再次写回→还原最近备份」，未发现产品缺陷。**结论以第二轮报告为准：[destructive-flow-test-round2.md](destructive-flow-test-round2.md)**；第二轮证据 `tools\destructive-flow-test\runs\20261219-143511\`。以下第一轮内容仅作历史记录保留。

- 任务：task-24（status: 部分完成，主链路 **未验证**，详见下）
- 日期：2026-12-19 14:05–14:08（Asia/Shanghai）
- 被测程序：`E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（1.85.41 / HEAD b03dfba，未重编译 App）
- 样本：`tests\fixtures\DemoMv` 的隔离副本 → `E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow\games\DemoMv-DF`
- 隔离数据目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow\data`（`GTBOX_DATA_DIR`）
- 驱动方式：**真实 UI**（Windows PowerShell 5.1 + UIAutomationClient，`InvokePattern.Invoke()` 点击新 Shell 翻译中心按钮）
- 原始证据：`tools\destructive-flow-test\runs\20261219-140711\`（UI 快照 `*.ui.json`、截图 `01-loaded.png`、初始/最终哈希、结果 `result.json`/`summary.txt`）；控制台 `tools\destructive-flow-test\last-console.log`
- 脚本：`tools\destructive-flow-test\run-destructive-flow.ps1`（可重跑；`dump-ui.ps1` 为排障用树导出；`probe-dialog.ps1` 写了未运行）

## 结论（一句话）

真实 UI 启动、项目自动载入、翻译工具条 5 个按钮、初始禁用/启用状态已实测通过；
**重复补齐、写回、撤销、还原最近备份四条核心链路本次均未跑通到数据写盘**：前两者因我自造的重复夹具不成立（属测试设计问题，不是产品缺陷结论），后两者因自写 UIA 对话框探测 `Get-Dialogs` 未捕获到确认框而中止（写回是否真的弹出过确认框本次未取得直接证据）。**不能据此判定产品有无缺陷**；按要求停止继续尝试，未覆盖项如实列为未验证。

## 隔离与样本构造

1. 复制 `tests\fixtures\DemoMv` 到审计目录，不写仓库夹具、不写 H 盘原始样本。
2. 在副本 `www\data\Map002.json` 的 `events[0].pages[0].list[2]` 插入 401 台词 `旅の人、　ようこそ。`（中间为全角空格 U+3000），其余指令顺延（`list[3]` 仍为 `我が名は闇の王。`）。
3. 手工构造 `data\projects\df-demo-mv.project.json`（模拟此前扫描得到的含重复原文项目）：
   - `df-1`：`www/data/Map001.json` · `events[0].pages[0].list[1].parameters[0]` · 原文 `旅の人、ようこそ。`（**半角/无空格**）· 已译 `旅行者，欢迎。`
   - `df-2`：`www/data/Map002.json` · `events[0].pages[0].list[2].parameters[0]` · 原文 `旅の人、　ようこそ。`（**全角空格 U+3000**）· 译文空
   - `df-3`：`www/data/Map002.json` · `events[0].pages[0].list[1].parameters[0]` · 原文 `よくぞここまで来たな、勇者よ。` · 已译 `竟能来到这里啊，勇者。`
4. `settings.json` 复制自既有隔离模板并改：`LastGameId=df-demo-mv`、`ProviderId=echo`、`SourceLang=ja`、`TargetLang=zh-CN`、`UpdateAutoCheck=false`、`AutoCoverOnLaunch=false`、`WindowWidth=1500`、`WindowHeight=980`；`library.json` 仅登记副本。
5. 首次运行因脚本把单元素游戏库数组序列化成对象，GTBox 弹出「数据文件警告 / 游戏库文件曾损坏…」；修正为 `ConvertTo-Json -InputObject $lib` 后正常载入（这是测试脚本缺陷，非产品问题）。

## 实测结果

| ID | 检查项 | 结果 | 证据 |
|---|---|---|---|
| UI-01 | 启动 Debug exe（`GTBOX_NEWFRONT_PAGE=1`），UIA 找到新 Shell 窗口并进入翻译中心 | **PASS** | 窗口 `title=GTBox — 游戏翻译工作台`，pid 17848；`01-loaded.png`/`01-loaded.ui.json` |
| UI-02 | 游戏与项目自动载入；`写回游戏文件`/`扫描重复原文`/`补齐重复译文`/`还原最近备份` 可用；`撤销上次写回` 初始禁用 | **PASS** | `apply=True undo=False restore=True scan=True fill=True`（`01-loaded.ui.json` 按钮 enabled） |
| DATA-01 | 初始项目 3 条 2 条已译，`df-2` 译文空 | **PASS** | 已译=2；`00-initial-project.json` |
| DUP-01 | UIA `InvokePattern` 点击「扫描重复原文」成功 | **PASS** | 控制台日志；按钮启用 |
| DUP-02 | 扫描后 UI 显示「1 组重复 · 可补齐 1 条」 | **FAIL（夹具设计缺陷，非产品结论）** | 实际文案：`没有重复原文`。原因：`df-1` 原文 `旅の人、ようこそ。` 与 `df-2` 原文 `旅の人、　ようこそ。` 仅差一个全角空格；`DuplicateScan.Normalize` 只把全角空格变成**普通空格**，两条归一化后仍不相等（`…、ようこそ。` ≠ `…、 ようこそ。`），故扫描正确地判为无重复。 |
| DUP-03 | UIA 点击「补齐重复译文」成功 | **PASS** | 按钮启用；Invoke 已调用 |
| DUP-04 | 补齐后弹 Info「已把重复原文的译文补齐」 | **FAIL（同上，无可补条目）** | 未弹 Info；实际无补齐 |
| DUP-05 | 补齐后 `df-2` 译文写入并保存 project JSON | **未验证（FAIL）** | 运行后 `projects/df-demo-mv.project.json`：`df-1=旅行者，欢迎。`、`df-2=[]`、`df-3=竟能来到这里啊，勇者。`，已译仍为 2/3；日志无保存错误 |
| DUP-06 | UI 重复状态文案刷新 | PASS（仅状态刷新） | 补齐后 UIA 文本 `没有可补的`（`03-after-fill-duplicates.ui.json`）；因 filled=0，状态分支正确 |
| PATCH-01 | UIA 点击「写回游戏文件…」成功 | **PASS（仅点击分派）** | 控制台日志 14:07:44.593 |
| PATCH-02 | 捕获写回确认框（预演文件列表/确定/取消） | **未验证 / FAIL（探测失败）** | 12 秒内自写 `Get-Dialogs` 未返回任何对话框，`*.dialog.json` 为空（连 `dup-fill-info` 也没有）；**无法区分**「未弹出」还是「探测 helper 没找到」 |
| PATCH-03..06 | 确认后写回、前后哈希、备份目录/ID、临时文件残留 | **未验证** | 见下「运行后磁盘状态」：文件未变、无备份、`LastPatchBackupId=null`；不能认定写回成功 |
| UI-03 | 写回后「撤销上次写回」启用（HasPatchBackup/UndoPatchCommand 刷新） | **未验证** | 未完成写回，无该状态样本 |
| UNDO-01..04 | 点击撤销 → 确认 → 逐文件 SHA-256 恢复 → 项目标记清空 → 按钮再禁用 | **未验证（未执行）** | 脚本在未捕获确认框分支跳过 |
| PATCH-07 | 第二次写回并生成新备份 | **未验证（未执行）** | — |
| RESTORE-01..04 | 点击还原最近备份 → 确认 → 哈希恢复 → 标记/按钮状态 → 备份保留 | **未验证（未执行）** | — |
| LOG-01 | 运行日志无未处理异常/回写失败/保存失败/冲突 | 通过（仅限已有日志） | `data\logs\gtbox-20261219.log` 仅 3 行 INFO；含 `[14:07:44] INFO 已更新 2 个文件、2 处文本` |

### 关键澄清：日志里的「已更新 2 个文件、2 处文本」不等于写回成功

`MvMzAdapter.Apply` 在 `PreviewOnly=true` 预演结束时也会执行 `Log.Info(result.Summary)`（`src\GTBox.Core\Engines\MvMzAdapter.cs` 第 436–449 行：先在内存中统计 `FilesChanged/ValuesChanged`，再 `Log.Info`）。因此该日志只是**确认框弹出前的预演结果**。运行后实际磁盘：
- 最终 11 个游戏文件 SHA-256 与初始**全部相同**（`08-game-dir-final-hashes.json` vs `00-initial-hashes.json`）；
- `data\backups` 下**没有任何 manifest/blob**（`08-data-dir-files.json` 不含 backups）；
- `projects\df-demo-mv.project.json` 中 `LastPatchBackupId` 为空、`Revision=0`；
- 但 `ApplyCoreAsync` 的完成路径会写 `StatusText=已更新…` 并刷新；本次 UI 快照在点击前采集，未取得确认后的状态。

→ 判定：**写回没有实际执行**（停在确认框前，或确认框打开时被脚本 `CloseMainWindow` 关闭）；本次没有产品 bug 证据，也没有写回成功证据。

## 原始哈希（SHA-256，前 16 位；完整值见 `tools\destructive-flow-test\runs\20261219-140711\00-initial-hashes.json`）

| 文件 | 初始 = 最终 | 判定 |
|---|---|---|
| `www/data/Map001.json` | `5f7a2b59ce92b30f…` | 未变 |
| `www/data/Map002.json` | `1462b246fa1d5ce7…` | 未变 |
| 其余 9 个文件（Actors/CommonEvents/Items/MapInfos/Skills/System/plugins.js/rpg_core.js/Game.exe） | 初始=最终（完整值在证据 JSON） | 未变 |

没有可报告的「写回后哈希 / 备份 ID / 撤销后哈希 / 还原后哈希」——这些步骤未达到。

## 发现与归因

1. **必须修（测试脚本自身，不是产品）**：重复样本构造错误，`df-1` 需与 `df-2` 只差「全角空格 vs 半角空格」，本次 `df-1` 是无空格，导致 `Normalize` 后不相等。后续重跑需把 `df-1` 原文改为 `旅の人、　ようこそ。`（目的地注释中已有修正思路；也可直接在项目 JSON 里把 `df-1` 原文改成与 `df-2` 仅空白不同的文本）并在样本 `Map001.json` 同步替换为全角空格；或者利用 `DuplicateScan` 对连续空白压缩的规则构造两条同文条目。
2. **待定位（harness）**：Windows PowerShell 5.1 的 `Get-Dialogs` 在本轮没有捕获到任何 `ThemedDialog`（连预期会弹出的补齐 Info 也没有——因为补齐 0 条不弹 Info 属正常；写回确认框是否弹出需现场截图或枚举 HWND 才能判断）。建议后续用 `EnumWindows` + `GetWindowText` 或直接截屏确认框存在，再调用 `InvokePattern`；`dump-ui.ps1` 可手工启动后查看实况。
3. **测试脚本小缺陷**：`library.json` 单元素数组曾序列化为对象，触发启动期「数据文件警告」模态框阻塞 45 秒；已修（`ConvertTo-Json -InputObject $lib`）。
4. **未发现**可归因于 GTBox 产品代码的 bug；`LOG-01` 在已产生日志范围内干净。

## 未验证清单（后续重跑建议顺序）

- [ ] 重复原文扫描文案 `1 组重复 · 多出 1 条 · 可补齐 1 条`（先修夹具）
- [ ] 「补齐重复译文」Info 文案、`df-2` 即时可见、后台 `ProjectSaveQueue` 落盘（尤其：补齐后**立刻**点写回/关窗口是否会丢保存——代码为 fire-and-forget `_ = ProjectSaveQueue.Enqueue`，建议作为首要风险点验证）
- [ ] 写回确认框预演内容（2 个文件、无“缺少译文”）→ 确定 → `Map001/Map002` 哈希改变且内容正确（`Map002 list[2]` 写入「旅行者，欢迎。」）
- [ ] 写回前自动备份 manifest/blobs 路径与 SHA（等于写回前原文）、`LastPatchBackupId` 落盘、`UndoPatchCommand` 由禁用→可用
- [ ] 写回后无 `.gtbox-tmp`/`.tmp`/`.bak` 残留、文件集合不变
- [ ] 「撤销上次写回」确认→Info→逐文件哈希恢复原始→`LastPatchBackupId` 清空、备份保留、按钮重新禁用
- [ ] 第二次写回生成新备份（或去重复用旧备份）后「还原最近备份…」确认→Info→哈希恢复→状态清空/按钮禁用
- [ ] 重启应用后 `HasPatchBackup`/撤销按钮仍正确（本次未测）

## 证据索引

- `tools\destructive-flow-test\runs\20261219-140711\summary.txt`（16 项检查：PASS=8、FAIL=4、其余未执行）
- `...\result.json`（exe SHA-256、检查明细、时间线、UI 快照索引）
- `...\01-loaded.ui.json`、`01-loaded.png`（真实新 Shell 翻译中心加载态，按钮 enabled 状态）
- `...\02-after-scan-duplicates.ui.json`（`没有重复原文`）、`03-after-fill-duplicates.ui.json`（`没有可补的`）
- `...\00-initial-hashes.json`、`08-game-dir-final-hashes.json`、`08-data-dir-files.json`、`03-project-after-fill.json`
- `tools\destructive-flow-test\last-console.log`（完整控制台输出）
- 未改动任何产品源码、未改版本号、未提交/推送/发布、未签名；审计目录外未写入；本轮被测 GTBox 进程已退出（无残留）。

## 自查声明

本报告只把有 UIA 快照/哈希/日志支撑的事项标为 PASS；写回/撤销/还原/补齐的写盘结果均为「未验证」，未把预演日志当作成功，也未把本次测试夹具问题写成产品缺陷。
