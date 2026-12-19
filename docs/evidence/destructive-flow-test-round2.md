# 破坏性回归A（第二轮）：真实 UI 重复补齐 → 写回 → 撤销 → 还原最近备份 实测报告

- 任务：task-26（completed）；承接 task-24 未完成的破坏性链路；用户已明确授权对游戏做破坏测试。
- 日期：2026-12-19 14:35:11–14:35:32（Asia/Shanghai）
- 被测程序：`E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（1.85.41 / HEAD b03dfba；SHA-256 `81574747818cfca1aa6c1e2a05f82664056ff7a33660534c58bda986937dbaf5`；未重编译 App）
- 驱动方式：**真实 UI 自动化**——Windows PowerShell 5.1 STA + UIAutomationClient（`InvokePattern.Invoke()` 真实点击新 Shell 按钮）；弹窗用 Win32 `EnumWindows` 按 pid 枚举全部顶层 HWND，再从每个 HWND `AutomationElement.FromHandle` 读取按钮/文本并 Invoke。
- 样本（仓库外隔离副本）：`E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow-r2\games\DemoMv-DF`（`tests\fixtures\DemoMv` 的副本，未写夹具原目录、未写 H 盘）
- 数据目录（隔离）：`E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow-r2\data`（`GTBOX_DATA_DIR`；只登记这一个副本游戏）
- 脚本：`tools\destructive-flow-test\run-destructive-flow-r2.ps1`；控制台日志 `tools\destructive-flow-test\last-console-r2.log`
- 最终证据目录：`tools\destructive-flow-test\runs\20261219-143511\`（`summary.txt`、`result.json`、各阶段 `*.ui.json`、`*.dialog.json`、`*.png`、哈希 JSON）
- 中间一次失败尝试的证据也保留：`tools\destructive-flow-test\runs\20261219-143315\`（11 PASS / 1 FAIL，仅弹窗识别方式失败，用于说明根因）

## 结论

**28 项检查全部 PASS，0 FAIL。** 在真实 GTBox Debug UI 上完整走通：

1. 「扫描重复原文」→ 真实显示 `1 组重复 · 多出 1 条 · 可补齐 1 条…`；
2. 「补齐重复译文」→ Info 提示 `已把重复原文的译文补齐：1 条。` → `df-2` 得到 `旅行者，欢迎。` 并落盘（3/3 已译）→ 状态刷新为 `可补齐 0 条`；
3. 「写回游戏文件…」→ 出现真实确认框（标题 `GTBox`，列出 `www/data/Map001.json`、`www/data/Map002.json`，`取消`/`确定`）→ 点 `确定` → 两个数据文件 SHA-256 改变且内容正确；自动生成写回前备份（manifest + 内容寻址 blob，SHA-256 = 写回前原文）；项目 `LastPatchBackupId` 落盘；「撤销上次写回」按钮由禁用变可用；无临时文件/多余文件残留；
4. 「撤销上次写回」→ 真实确认框 `还原到 2026-12-19 14:35:20 的备份？将覆盖 2 个游戏文件。` → 点 `确定` → Info `已还原 2 个文件` → **11/11 个游戏文件 SHA-256 与写回前完全一致**；`LastPatchBackupId` 清空、备份保留；「撤销上次写回」重新禁用；
5. 第二次「写回游戏文件…」→ 再次确认写回（内容相同，按设计去重复用同一份备份 `20261219-143520-74f14f`）→ 数据再次变更、Undo 再次可用；
6. 「还原最近备份…」→ 真实确认框 → 点 `确定` → Info `已还原 2 个文件` → 11/11 文件 SHA-256 与初始完全一致、无残留；`LastPatchBackupId` 清空、Undo 禁用、备份记录保留。

**未发现需要修复的产品缺陷；本轮未修改任何产品源码（Shell/XAML/Core 均未动）。**

## 相对第一轮的修正

| 第一轮问题 | 根因 | 第二轮修正 |
|---|---|---|
| 扫描显示 `没有重复原文`、补齐 `没有可补的` | 夹具错误：`df-1` 原文无空格、`df-2` 是全角空格；`DuplicateScan.Normalize` 只把全角空格归一成**普通空格**并压缩连续空白，两者归一化后仍不相等 | 把 `df-1` 改成全角空格变体 `旅の人、　ようこそ。`（U+3000），`df-2` 用半角空格变体 `旅の人、 ようこそ。`（U+0020）。两者 Normalize 后**都等于** `旅の人、 ようこそ。`；但原始字符串不同，所以补齐前写回的 `ExpandByText` 原文键不会替 `df-2` 写入，能证明“补齐 → 写回”因果链 |
| 写回确认框未捕获，脚本提前收尾 | 弹窗探测依赖 UIA `Role==Dialog`/`AutomationId==OkButton` 风格匹配，且首版只查 `RootElement` 子节点；写回确认框没有被该方式识别（同轮补齐 Info 框被识别） | 改用 Win32 `EnumWindows` + `GetWindowThreadProcessId` 枚举该 pid 的**全部**顶层 HWND（可见/不可见都记录到 `*.windows.json`），跳过主窗口后对每个可见窗口 `AutomationElement.FromHandle`，凡含按钮 `确定`/`知道了`/`取消` 即视为弹窗；文本取窗口内全部 Text 控件，按按钮显示名 Invoke |
| `library.json` 单元素数组变成对象触发启动警告 | PowerShell 管道对单元素数组解包 | `ConvertTo-Json -InputObject $lib`（第一轮已修） |

说明：第二轮首跑（`runs\20261219-143315`）已用 `EnumWindows` 成功捕获补齐 Info 框并验证 DUP 全流程，但 `Get-Dialogs` 仍只认 `AutomationId=OkButton`，故 PATCH-02 失败（11 PASS / 1 FAIL，窗口列表已证明存在可见的 `GTBox` 顶层框）；改为按按钮显示名识别后全部通过。具体是 AutomationId 缺失还是其他控件树差异，未再深挖（不影响产品结论）。

## 夹具与项目

- 副本 `www\data\Map001.json`：`events[0].pages[0].list[1].parameters[0]` = `旅の人、　ようこそ。`（全角空格 U+3000）
- 副本 `www\data\Map002.json`：`events[0].pages[0].list[2]` 新增 401 台词 `旅の人、 ようこそ。`（半角空格 U+0020），原 `list[2]` 的 405 顺延为 `list[3]`（`我が名は闇の王。`）
- 项目 `data\projects\df-demo-mv.project.json`（3 段，模拟历史扫描留下的含重复条目项目）：
  - `df-1` Map001 `list[1]` 原文全角变体 → 已译 `旅行者，欢迎。`
  - `df-2` Map002 `list[2]` 原文半角变体 → 初始空
  - `df-3` Map002 `list[1]` 原文 `よくぞここまで来たな、勇者よ。` → 已译 `竟能来到这里啊，勇者。`
- 设置：`LastGameId=df-demo-mv`、`ProviderId=echo`、`SourceLang=ja`、`TargetLang=zh-CN`、`UpdateAutoCheck=false`、`AutoCoverOnLaunch=false`、窗口 1500×980；无网络请求、无 LLM 调用。

## 28 项实测结果（全部来自真实 UI 进程 + 磁盘/日志取证）

| # | ID | 检查项 | 结果 | 关键证据 |
|---|---|---|---|---|
| 1 | UI-01 | 启动 Debug exe，进入新 Shell 翻译中心 | PASS | pid 22656，主窗口 `GTBox — 游戏翻译工作台`；`01-startup-windows.windows.json`（仅主窗可见） |
| 2 | UI-02 | 项目随游戏自动载入；写回/扫描/补齐/还原可用、撤销初始禁用 | PASS | `apply=True undo=False restoreLatest=True scan=True fill=True`（`01-loaded.ui.json`） |
| 3 | DATA-01 | 初始 3 条 2 条已译，`df-2` 为空 | PASS | 已译=2；`00-initial-project.json` |
| 4 | DUP-01 | UIA InvokePattern 点击「扫描重复原文」 | PASS | 按钮可用并成功 Invoke |
| 5 | DUP-02 | 扫描显示真实分组与可补数 | PASS | UIA 文本：`1 组重复 · 多出 1 条 · 可补齐 1 条（列表按重复次数排序，最多显示 200 组）`（`02-after-scan-duplicates.ui.json`） |
| 6 | DUP-03 | UIA 点击「补齐重复译文」 | PASS | 按钮可用并成功 Invoke |
| 7 | DUP-04 | 补齐后弹出 Info 提示 | PASS | 对话框 `dup-fill-info.dialog.json/.png`：title `GTBox`，按钮 `知道了`，正文 `已把重复原文的译文补齐：1 条。 记得点「回写」才会写进游戏文件。` |
| 8 | DUP-05 | 已有译文补到空条目并保存落盘 | PASS | 运行后磁盘 `projects\df-demo-mv.project.json`：`df-2='旅行者，欢迎。'`，已译 3/3（`03-project-after-fill.json`） |
| 9 | DUP-06 | 补齐后重复状态刷新 | PASS | UIA 文本变为 `1 组重复 · 多出 1 条 · 可补齐 0 条…`（`03-after-fill-duplicates.ui.json`） |
| 10 | PATCH-01 | UIA 点击「写回游戏文件…」 | PASS | 命令执行，弹窗出现 |
| 11 | PATCH-02 | 写回确认框列出预演改动文件 | PASS | 对话框 `patch-confirm.dialog.json/.png`（HWND `0x46089E`，类 `HwndWrapper…`）：窗口标题 `GTBox`，内容 `DemoMv 破坏性回归 · 全部已翻译条目` + `www/data/Map001.json` + `www/data/Map002.json`，按钮 `取消`/`确定`；**无“缺少译文”**（刚补齐的 df-2 已进入写回范围），skipped 为空 |
| 12 | PATCH-03 | 点确认框「确定」 | PASS | 窗口关闭、写回继续 |
| 13 | PATCH-04 | 写回完成：两文件哈希改变、写入 LastPatchBackupId | PASS | 备份 ID `20261219-143520-74f14f`；Map001 `6a4da84f…→42181263…`，Map002 `0e52e602…→cedd166a…`；`04-project-after-apply.json` |
| 14 | PATCH-05 | 写回内容正确（含补齐的重复条目） | PASS | 写后解析：Map001 `list[1]`=`旅行者，欢迎。`；Map002 `list[1]`=`竟能来到这里啊，勇者。`、`list[2]`=`旅行者，欢迎。`（补齐的 df-2，半角空格位置）、`list[3]`=`我が名は闇の王。`（未列入项目，保持原文） |
| 15 | BAK-01 | 自动生成写回前备份（内容寻址），清单 SHA=写回前原文 | PASS | `data\backups\df-demo-mv\20261219-143520-74f14f\manifest.json`：`Kind=patch`、`Files=[Map001.json, Map002.json]`、两条 Entries 的 SHA-256/大小（362/344B）与初始哈希一致；`blobs\<sha>` 两个 blob 存在（706 B，去重后）；`04-backup-manifest.json`、`04-backup-files.json` |
| 16 | PATCH-06 | 写回后文件集合不变，无 `.gtbox-tmp`/`.tmp`/`.bak` 残留 | PASS | 11/11 文件，`extra=[] missing=[] tmp=[]` |
| 17 | UI-03 | 写回后「撤销上次写回」禁用→可用 | PASS | `05-after-apply-settled.ui.json`：`undo.enabled=True restore.enabled=True` |
| 18 | UNDO-01 | UIA 点击「撤销上次写回」 | PASS | 按钮可用并成功 Invoke |
| 19 | UNDO-02 | 撤销前真实确认框 | PASS | `undo-confirm.dialog.json/.png`（HWND `0x6809B0`）：`确认 / 还原到 2026-12-19 14:35:20 的备份？ / 将覆盖 2 个游戏文件。 / 取消 / 确定` |
| 20 | UNDO-03 | 撤销后逐文件 SHA-256 = 写回前，无临时/新增残留 | PASS | 11/11 文件哈希与初始一致，`extra=[]`；Map001 `6a4da84f54a0…`、Map002 `0e52e60260cf…`；`05-after-undo-hashes.json`；Info 框 `undo-result-info`：`已还原 2 个文件`（按钮 `知道了`） |
| 21 | UNDO-04 | 撤销后 `LastPatchBackupId` 清空、备份保留 | PASS | `05-project-after-undo.json`：`LastPatchBackupId=null`；manifest 仍存在；`已还原 2 个文件` |
| 22 | UI-04 | 撤销后「撤销上次写回」重新禁用、「还原最近备份」仍可用 | PASS | `06-after-undo.ui.json`：`undo.enabled=False restore.enabled=True` |
| 23 | PATCH-07 | 第二次写回成功、备份关联、再次可用 | PASS | 备份 ID 仍 `20261219-143520-74f14f`（内容未变，去重复用）；Map001/Map002 再次变为 `42181263…`/`cedd166a…`；`undo.enabled=True`；`06-second-apply-hashes.json`、`06-project-after-second-apply.json` |
| 24 | RESTORE-01 | UIA 点击「还原最近备份…」 | PASS | 按钮可用并成功 Invoke |
| 25 | RESTORE-02 | 还原前真实确认框 | PASS | `restore-latest-confirm.dialog.json/.png`（HWND `0x950960`）：`确认 / 还原到 2026-12-19 14:35:20 的备份？ / 将覆盖 2 个游戏文件。 / 取消 / 确定` |
| 26 | RESTORE-03 | 还原后逐文件 SHA-256 = 写回前，无残留 | PASS | 11/11 一致，`extra=[]`；`07-after-restore-latest-hashes.json`；Info 框 `restore-latest-result-info`：`已还原 2 个文件` |
| 27 | RESTORE-04 | 还原后 `LastPatchBackupId` 清空、Undo 禁用、备份记录保留 | PASS | `07-project-after-restore-latest.json`、`08-after-restore-latest.ui.json`：`undo.enabled=False`；manifest 仍在；`07-backup-dirs-after.json` 列出一个备份目录 |
| 28 | LOG-01 | 日志无未处理异常/回写失败/保存失败/冲突 | PASS | `data\logs\gtbox-20261219.log` 仅 INFO（见下） |

应用日志（完整见审计目录 `data\logs\gtbox-20261219.log`）：

```
[14:35:20] INFO  已更新 2 个文件、3 处文本
[14:35:20] INFO  已备份 2 个文件 → ...\data\backups\df-demo-mv\20261219-143520-74f14f（去重后 706 B）
[14:35:20] INFO  已更新 2 个文件、3 处文本
[14:35:23] INFO  已还原 2 个文件
[14:35:26] INFO  已更新 2 个文件、3 处文本
[14:35:26] INFO  备份内容未变化，复用已有备份 20261219-143520-74f14f（2 个文件）
[14:35:26] INFO  已更新 2 个文件、3 处文本
[14:35:28] INFO  已还原 2 个文件
```

（每次写回两条 `已更新…`：一条是 `PreviewOnly` 预演日志，一条是实际写回后日志；实际写回另有 `已备份…`/复用备份日志佐证，且磁盘哈希/备份/`LastPatchBackupId` 三者均已核对。）

## 阶段哈希（SHA-256 完整值）

| 阶段 | Map001.json | Map002.json |
|---|---|---|
| 初始（写回前） | `6a4da84f54a0089de74d64cebd7134365bf89c234ffdda8ee48babd381075c85` | `0e52e60260cf4f2085883ebf4a3a002cd18cebd2ad365fc28fb03eca776fdebd` |
| 第一次写回后 | `42181263e3bfb9def2406d37ed2522c9cd55ad06e43c7f17eea64cb02ef1c2f7` | `cedd166a18dfe84fd5c7ce9273e91516b9929a2e545e372aa2dd6ee35fd48ddd` |
| 撤销上次写回后 | `6a4da84f54a0089de74d64cebd7134365bf89c234ffdda8ee48babd381075c85` | `0e52e60260cf4f2085883ebf4a3a002cd18cebd2ad365fc28fb03eca776fdebd` |
| 第二次写回后 | `42181263e3bfb9def2406d37ed2522c9cd55ad06e43c7f17eea64cb02ef1c2f7` | `cedd166a18dfe84fd5c7ce9273e91516b9929a2e545e372aa2dd6ee35fd48ddd` |
| 还原最近备份后 | `6a4da84f54a0089de74d64cebd7134365bf89c234ffdda8ee48babd381075c85` | `0e52e60260cf4f2085883ebf4a3a002cd18cebd2ad365fc28fb03eca776fdebd` |

其余 9 个游戏文件（Actors/CommonEvents/Items/MapInfos/Skills/System/Game.exe/plugins.js/rpg_core.js）在全部阶段哈希保持初始值，完整清单见 `00-initial-hashes.json`、`04-after-apply-hashes.json`、`05-after-undo-hashes.json`、`06-second-apply-hashes.json`、`07-after-restore-latest-hashes.json`、`08-game-dir-final-hashes.json`。

备份 manifest（`data\backups\df-demo-mv\20261219-143520-74f14f\manifest.json`）：`Id=20261219-143520-74f14f`、`Kind=patch`、`Note=翻译回写前备份`、`Files=[www/data/Map001.json, www/data/Map002.json]`；Entries 的 `Sha256` 分别等于上表初始值，blobs 位于 `data\backups\df-demo-mv\blobs\6a4da84f…`（362B）与 `…\blobs\0e52e602…`（344B）。

## 观察与说明（非缺陷）

- **第二次写回复用同一备份 ID**：第二次写回内容与第一次完全相同，`BackupService` 去重返回原备份 `20261219-143520-74f14f`（日志：`备份内容未变化，复用已有备份 …（2 个文件）`；`BackupManifest.Deduplicated` 注释为设计行为）。因此本轮只产生 1 个备份目录，“还原最近备份”还原的是这份最新且唯一的备份；多备份并存时按 `CreatedAt` 降序取最新一份由代码保证，本轮未构造多备份场景。
- **写回后翻译页 UIA 文本快照未采集到状态栏「已更新 2 个文件、3 处文本（备份：…）」字样**：`05-after-apply-settled.ui.json` 中未出现该文案（可能该状态栏不在当前页 UIA 可见树/或仅在其它区域）；但撤销按钮启用状态、重复状态文案、对话框与磁盘证据均正确，未将其列为缺陷。
- **补齐保存时序**：`FillDuplicates` 走 `_ = ProjectSaveQueue.Enqueue(...)` fire-and-forget；本次点击补齐→关闭 Info→等待落盘（约 1.5s 内 `df-2` 已写入磁盘）→再点写回，未丢保存。**未覆盖**“补齐后不等 Info 关闭/立刻关进程”的极端时序（见残余）。

## 未覆盖 / 残余风险（未验证）

- 取消路径：确认框点「取消」不写回/不还原（代码路径存在 `Ui.Confirm` 返回 false 即 return，本轮未点取消）。
- 多备份并存时的「还原最近备份」排序、旧备份保留策略/Prune/删除/清空备份。
- 写回过程中断（杀进程、磁盘满、只读文件、文件被占用、并发写同一游戏）与临时文件异常清理；仅验证正常路径无残留。
- 写回后重启应用时 `LastPatchBackupId`/撤销按钮持久化状态（本轮单进程内完成；`LastPatchBackupId` 已证实落盘）。
- 大项目/大文件性能与 UI 卡顿、非 MV/MZ 引擎、整包翻译自动回写、`--selftest` 回归套件（未运行，也未改代码）。
- 上述残余项按 lead 指示未继续扩展。

## 证据索引

- `tools\destructive-flow-test\runs\20261219-143511\summary.txt`、`result.json`（28/28 PASS，时间线、exe SHA-256）
- UI 快照：`01-loaded.ui.json`、`02-after-scan-duplicates.ui.json`、`03-after-fill-duplicates.ui.json`、`04-after-apply.ui.json`、`05-after-apply-settled.ui.json`、`06-after-undo.ui.json`、`07-after-second-apply.ui.json`、`08-after-restore-latest.ui.json`
- 截图：`01-loaded.png`、`02-after-apply.png`、`03-after-undo.png`、`04-after-restore-latest.png`
- 弹窗：`dup-fill-info.dialog.*`、`patch-confirm.dialog.*`、`undo-confirm.dialog.*`、`undo-result-info.dialog.*`、`patch2-confirm.dialog.*`、`restore-latest-confirm.dialog.*`、`restore-latest-result-info.dialog.*`
- 哈希/项目/备份：`00-initial-hashes.json`、`00-initial-project.json`、`03-project-after-fill.json`、`04-after-apply-hashes.json`、`04-backup-manifest.json`、`04-backup-files.json`、`04-project-after-apply.json`、`05-after-undo-hashes.json`、`05-project-after-undo.json`、`06-second-apply-hashes.json`、`06-project-after-second-apply.json`、`07-after-restore-latest-hashes.json`、`07-project-after-restore-latest.json`、`07-backup-dirs-after.json`、`08-data-dir-files.json`、`08-game-dir-final-hashes.json`
- 审计目录（保留）：`E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow-r2\`（`data\`、`games\DemoMv-DF\` 保持测试结束状态：内容已还原，项目 3/3 已译，含 1 份去重备份）
- 第一轮报告与证据：`docs\evidence\destructive-flow-test.md`、`tools\destructive-flow-test\runs\20261219-140711\`（历史失败记录保留，结论以本第二轮为准）

## 自查声明

所有 PASS 均有当时真实 GTBox 进程的 UIA 快照 / 弹窗 JSON+截图 / 游戏文件 SHA-256 / 项目 JSON / 备份 manifest+blob / 应用日志支撑；未把预演日志当作写回成功，未修改产品源码、版本号，未提交/推送/发布/签名；测试结束已正常关闭被测 GTBox 进程，无残留进程。
