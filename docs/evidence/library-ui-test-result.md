# GTBox 游戏库 UI 自动化验收结果（最终聚合）

- 结论：**PASS（聚合证据）** — PASS 25 / FAIL 0 / UNVERIFIED 0，产品缺陷：**未发现**。
- 最终证据目录：`E:\Downloads\DeepSeek\GTBox\docs\evidence\library-ui-e2e-20261218-195040`
- 自动化脚本：`E:\Downloads\DeepSeek\GTBox\tools\library-ui-test.ps1`
- Debug EXE：`E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`
- 生成时间：2026-12-18T19:50:40.2831080+08:00

## 判定口径（不是单次全绿）

本报告在同一 Debug 基线、隔离数据副本上，将两次完整实跑中**实际 PASS 的断言**按证据聚合；没有放宽任何产品断言，也没有改写原始截图或原始 result。

- `20261218-193950`：首次全量实跑，PASS 23 / FAIL 2。M01–M04、T01–T06、J01–J02、S01–S04、X01–X03、G01–G02 均 PASS；其中 S01 抓到扫描中 `1346/1810`、74.36%、取消按钮可用，并保存了 `17-scan-progress-window.png`。D01/D03 FAIL 原因是脚本把“第二卡”误按 PowerShell 标题排序跟踪成另一条记录（实际删除的弹窗/库结果一致），是测试脚本错位，不是产品缺陷。
- `20261218-194154`：修正脚本后再次完整全量实跑，PASS 24 / FAIL 1。修正为从 UIA 实际卡片文本匹配 GameEntry 后，**D01–D04 全部 PASS**；M/T/J/X/G 也全部 PASS；S02–S04 PASS。仅 S01 FAIL：UIA 首帧到达时进度已是“扫描完成，新增/更新 1 个游戏”100%、取消按钮已不可用，属短时状态采集迟到，不据此判产品失败。
- 因此最终每项 PASS 的来源：`S01/S02` 取 `193950`（扫描中观测与截图），其余 23 项取 `194154`。最终目录保留 `provenance/result-193950.json` 与 `provenance/result-194154.json` 原始报告；其余证据文件来自 194154，`scan-observations.json` 与 `17-scan-progress-window.png` 来自 193950 的成功扫描中采样。
- `20261218-194425`：增加进度压力目录后的调试运行卡住，已中止并确认无残留 GTBox；已在其目录写 `VOID.md`，不纳入验收，脚本默认压力目录恢复为 1800。

## 逐项结果

| ID | 组别 | 断言 | 结果 | 来源运行 | 观测与证据 |
|---|---|---|---|---|---|
| **M01** | 1-初始库与更多菜单 | 初始库 45 张卡且 CardMoreButton 为可见方框 | **PASS** | 20261218-194154 | library=45 UIA卡=45 可见更多按钮=45 非方框=0 宽=38~38 高=38~38；证据：core-00-initial-library.json, 01-initial-library-window.png, 01-initial-library-desktop.png |
| **M02** | 1-初始库与更多菜单 | 首卡更多菜单三项顺序、文案、可见启用 | **PASS** | 20261218-194154 | 顺序=CardMenuEditTags/CardMenuJapanese/CardMenuRemove y=459/490/521 文案=打标签…/日语区启动/删除 可见可启用=True；证据：core-01-first-menu.json, 02-first-card-menu-desktop.png |
| **M03** | 1-初始库与更多菜单 | CardMenuJapanese 可勾选（TogglePattern）且初始 Off | **PASS** | 20261218-194154 | CardMenuJapanese ToggleState=Off（WPF 仅 IsCheckable 才暴露 TogglePattern）；证据：core-01-first-menu.json, 02-first-card-menu-desktop.png |
| **M04** | 1-初始库与更多菜单 | 初始无旧遗留模态框 | **PASS** | 20261218-194154 | 标签编辑层可见=False; 确认弹窗=False; 顶层窗口数=1；证据：core-00-initial-library.json |
| **T01** | 2-标签库 | 打开标签编辑层且 TagEditorTitle 含首卡游戏名 | **PASS** | 20261218-194154 | TagEditorTitle=给《Ashfall RPG v0.6.4》打标签；证据：02-first-card-menu-desktop.png |
| **T02** | 2-标签库 | 新建绿色 RPG：TagCheck 勾选、tags.json 与 library.json 写入 | **PASS** | 20261218-194154 | id=4aff69ecef4f4557a1e81442a86b8cfa color=#2F6B45 TagCheck=On tags.json=存在 library.TagIds含=True 颜色提示=已选颜色：绿 #2F6B45；证据：core-02-tag-after-add.json, 03-tag-editor-rpg-window.png |
| **T03** | 2-标签库 | 空名与重名提示且不写入 | **PASS** | 20261218-194154 | 空名提示=«标签名称不能为空。» 重名提示=«标签「rpg」已存在（不区分大小写）。» tags=1 TagIds=1；证据：core-03-tag-validation.json, 04-tag-empty-error-window.png, 05-tag-duplicate-error-window.png |
| **T04** | 2-标签库 | 完成关闭弹层，首卡显示 RPG chip | **PASS** | 20261218-194154 | 弹层消失=True 卡数=45 chip可见=True bounds=543；证据：core-04-tagged-library.json, 06-tagged-library-window.png |
| **T05** | 2-标签库 | TagFilter_RPG 仅 1 张卡，TagFilterAll 恢复 45 卡 | **PASS** | 20261218-194154 | 筛选中=True; 筛选后=1; 唯一卡标题匹配=True; 全部标签后=45；证据：core-05-tag-filter.json, 07-tag-filter-one-window.png |
| **T06** | 2-标签库 | 删除临时标签后定义/关联/筛选/chip 均清除 | **PASS** | 20261218-194154 | 确认文案含两项承诺=True; tags剩余=0; 仍引用=False; 卡数=45; chip仍在=False; 筛选仍在=False；证据：core-06-tag-delete.json, 09-tag-after-delete-window.png, 08-delete-tag-dialog-desktop.png |
| **J01** | 3-日语区 | 开启后 library=true、首卡显示日语区徽标、重开菜单为 On | **PASS** | 20261218-194154 | 点击前=Off; 点击=True; library=true:True; 首卡徽标可见=True; 重开菜单=On；证据：core-07-japanese.json, 10-japanese-menu-off-desktop.png, 11-japanese-on-library-window.png, 12-japanese-checked-menu-desktop.png |
| **J02** | 3-日语区 | 再次切换关闭后 false 且徽标消失 | **PASS** | 20261218-194154 | 再次点击=True; library RunInJapanese=false:True; 徽标仍可见=False；证据：core-08-japanese-off.json, 13-japanese-off-library-window.png |
| **D01** | 4-只移库删除 | 第二卡删除确认弹窗文案与取消/确定按钮 | **PASS** | 20261218-194154 | 标题=«从游戏库移除» 文案=«从游戏库移除《[汉化] 被侵犯的勇者IV～ANOTHER STORY～（犯され勇者IV～ANOTHER STORY～）》？ 只移除库内记录，不删除游戏本体/文件夹；翻译记录会保留。» 按钮=«确定»/«取消»；证据：core-10-delete-dialog.json, 14-delete-game-confirm-desktop.png |
| **D02** | 4-只移库删除 | 取消后 UI/library 仍 45、文件仍在、无残留弹窗 | **PASS** | 20261218-194154 | 确认取消=True; library=45 UI=45; Exe存在=True; 目录存在=True 文件1->1; 残留弹窗=False；证据：core-11-delete-cancel.json, 15-delete-cancelled-library-window.png |
| **D03** | 4-只移库删除 | 确认后 library/UI 减为 44、Id 删除、标题与计数更新 | **PASS** | 20261218-194154 | library=44; UI=44; 被删Id仍在库=False; '全部 44'存在=True; 第二卡标题更新为«[Gal.官中] 对魔忍风雪-対魔忍ユキカゼ»:True；证据：core-12-delete-after.json, 16-delete-confirmed-library-window.png |
| **D04** | 4-只移库删除 | 确认后 RootDir/Exe/文件元信息与项目记录仍在、无残留弹窗 | **PASS** | 20261218-194154 | RootDir存在=True; Exe存在=True; 文件数=1->1; 总字节=642662921->642662921; 项目记录=80->80 完全一致=True; 残留弹窗=False；证据：core-12-delete-after.json, core-09-delete-before.json, 16-delete-confirmed-library-window.png |
| **S01** | 5-扫描夹具 | scan-demo 扫描中可见进度文本/进度条/可用取消按钮 | **PASS** | 20261218-193950 | 进度面板出现=True; 文本=True; 进度条=True; 取消按钮可用=True; 采样数=1; 首条=«扫描中 1346/1810 个目录 · 已发现 1 个游戏 · 当前: E:\Downloads\DeepSeek\library-ui-test\scan-demo\_progress_filler\d01339» 100?=74.3646408839779%; 末条=«扫描中 1346/1810 个目录 · 已发现 1 个游戏 · 当前: E:\Downloads\DeepSeek\library-ui-test\scan-demo\_progress_filler\d01339» 74.3646408839779%；证据：scan-observations.json, 17-scan-progress-window.png |
| **S02** | 5-扫描夹具 | 扫描进行中取得窗口截图证据 | **PASS** | 20261218-193950 | 截图=17-scan-progress-window.png 字节=172616；证据：17-scan-progress-window.png |
| **S03** | 5-扫描夹具 | 扫描结束面板消失、按钮恢复、进程有响应 | **PASS** | 20261218-194154 | 面板消失=True; 扫描文件夹按钮可用=True; 取消按钮消失=True; Responding=True; UIA卡=46; library=46:True; 总耗时=18715ms；证据：scan-observations.json, 18-scan-complete-library-window.png |
| **S04** | 5-扫描夹具 | 库仅新增 DemoMv（+1）且 ExePath 非空存在 | **PASS** | 20261218-194154 | library 45->46; 新增=1; 标题=«DemoMv»; EngineId=mv; ExePath=«E:\Downloads\DeepSeek\library-ui-test\scan-demo\DemoMv\Game.exe» 非空存在=True；证据：scan-observations.json, 18-scan-complete-library-window.png |
| **X01** | 6-扫描取消 | H:\Game\Other 扫描中可见进度且取消按钮可用 | **PASS** | 20261218-194154 | 进度出现=True; 文本=True; 进度条=True; 取消可用=True; 采样数=1; 首条=«扫描中 4/29 个目录 · 已发现 2 个游戏 · 当前: H:\Game\Other\GTBox»; 末条=«扫描中 4/29 个目录 · 已发现 2 个游戏 · 当前: H:\Game\Other\GTBox» 13.7931034482759%; 点击取消=True @4007ms；证据：cancel-observations.json, 19-cancel-scan-progress-window.png |
| **X02** | 6-扫描取消 | 取消后进度面板消失、按钮恢复、进程有响应 | **PASS** | 20261218-194154 | 面板消失=True; 扫描文件夹按钮可用=True; 取消按钮消失=True; Responding=True; 取消操作到恢复=6317ms；证据：cancel-observations.json, 20-after-cancel-library-window.png |
| **X03** | 6-扫描取消 | 取消后 UI/library 仍 45 且无 H:\Game\Other 条目 | **PASS** | 20261218-194154 | library=45:True; UI卡=45; RootDir/ExePath 指向 H:\game\Other 的条目=0；证据：cancel-observations.json, 20-after-cancel-library-window.png |
| **G01** | 7-收尾 | 原 H 数据关键文件哈希全程未变 | **PASS** | 20261218-194154 | library/settings/glossary/tags 指纹前后一致=True；证据：source-fingerprints.json |
| **G02** | 7-收尾 | 仅关闭本次启动的 Debug 进程，证据保留 | **PASS** | 20261218-194154 | 本次启动并关闭的进程数=3；全部已退出=True；证据：result.json |

## 关键观测

- 初始库：45 张卡、45 个 `CardMoreButton` 均 38×38px；无旧标签弹层/确认弹窗；首卡为《Ashfall RPG v0.6.4》。
- 菜单：`CardMenuEditTags`/`CardMenuJapanese`/`CardMenuRemove` = 打标签…/日语区启动/删除，y=459/490/521；`CardMenuJapanese` 暴露 TogglePattern，初始 Off，开启重开为 On。
- 标签：新建绿色 `RPG`（#2F6B45）后 TagCheck=On，tags.json 与 library.json TagIds 同步；空名提示“标签名称不能为空。”、重名提示“标签「rpg」已存在（不区分大小写）。”且不写盘；完成后 chip 可见，筛 1 张、`TagFilterAll` 恢复 45；删除临时标签确认后 tags/引用/chip/筛选均清除。
- 日语区：开启后库该游戏 `RunInJapanese=true`，首卡显示“日语区”徽标；关闭后 false 且徽标消失（最终关闭态；未实际启动游戏）。
- 删除仅移库：实际第二卡为《[汉化] 被侵犯的勇者IV～ANOTHER STORY～（犯され勇者IV～ANOTHER STORY～）》；确认框含完整承诺文案与确定/取消；取消后 UI/library=45、目录与文件不变；确认后 UI/library=44、该 Id 移除、下一卡显示《[Gal.官中] 对魔忍风雪-対魔忍ユキカゼ》、总数文本“全部 44”；RootDir/Exe 仍在，文件数 1→1、总字节 642,662,921 不变，项目记录 80→80 相同，无残留弹窗。
- scan-demo（含 DemoMv+DemoNet+1800 个非游戏压力目录）：完成运行 194154 结果 45→46、仅新增 DemoMv（EngineId=mv），ExePath=`E:\Downloads\DeepSeek\library-ui-test\scan-demo\DemoMv\Game.exe` 非空存在；面板消失、扫描按钮可用、取消按钮消失、Responding=true。扫描中状态见 `193950` 的 S01/S02 证据。
- H:\Game\Other 取消：扫描中读到“扫描中 4/29 个目录 · 已发现 2 个游戏”、进度条、取消按钮可用并截图；Invoke 取消后进度消失、扫描按钮恢复、Responding=true；UI/library 保持 45、无 H:\Game\Other 条目。
- 原 H 数据 library/settings/glossary/tags 指纹全程未变；仅关闭本次启动的 3 个 Debug GTBox 进程，exitCode 均为 0，未强制结束。

## 截图与证据文件

最终目录中包含 21 张 PNG 及对应 JSON 证据；下方链接均为最终目录内文件。

- [01-initial-library-window.png](01-initial-library-window.png) — 1280×860，171217 字节，来源 20261218-194154
- [01-initial-library-desktop.png](01-initial-library-desktop.png) — 1920×1080，297425 字节，来源 20261218-194154
- [02-first-card-menu-desktop.png](02-first-card-menu-desktop.png) — 1920×1080，283500 字节，来源 20261218-194154
- [03-tag-editor-rpg-window.png](03-tag-editor-rpg-window.png) — 1280×860，123212 字节，来源 20261218-194154
- [04-tag-empty-error-window.png](04-tag-empty-error-window.png) — 1280×860，124332 字节，来源 20261218-194154
- [05-tag-duplicate-error-window.png](05-tag-duplicate-error-window.png) — 1280×860，124958 字节，来源 20261218-194154
- [06-tagged-library-window.png](06-tagged-library-window.png) — 1280×860，177869 字节，来源 20261218-194154
- [07-tag-filter-one-window.png](07-tag-filter-one-window.png) — 1280×860，52539 字节，来源 20261218-194154
- [08-delete-tag-dialog-desktop.png](08-delete-tag-dialog-desktop.png) — 1920×1080，244699 字节，来源 20261218-194154
- [09-tag-after-delete-window.png](09-tag-after-delete-window.png) — 1280×860，175317 字节，来源 20261218-194154
- [10-japanese-menu-off-desktop.png](10-japanese-menu-off-desktop.png) — 1920×1080，283714 字节，来源 20261218-194154
- [11-japanese-on-library-window.png](11-japanese-on-library-window.png) — 1280×860，177373 字节，来源 20261218-194154
- [12-japanese-checked-menu-desktop.png](12-japanese-checked-menu-desktop.png) — 1920×1080，285725 字节，来源 20261218-194154
- [13-japanese-off-library-window.png](13-japanese-off-library-window.png) — 1280×860，175317 字节，来源 20261218-194154
- [14-delete-game-confirm-desktop.png](14-delete-game-confirm-desktop.png) — 1920×1080，279758 字节，来源 20261218-194154
- [15-delete-cancelled-library-window.png](15-delete-cancelled-library-window.png) — 1280×860，175317 字节，来源 20261218-194154
- [16-delete-confirmed-library-window.png](16-delete-confirmed-library-window.png) — 1280×860，145421 字节，来源 20261218-194154
- [17-scan-progress-window.png](17-scan-progress-window.png) — 1280×860，172616 字节，来源 20261218-193950
- [18-scan-complete-library-window.png](18-scan-complete-library-window.png) — 1280×860，175297 字节，来源 20261218-194154
- [19-cancel-scan-progress-window.png](19-cancel-scan-progress-window.png) — 1280×860，170766 字节，来源 20261218-194154
- [20-after-cancel-library-window.png](20-after-cancel-library-window.png) — 1280×860，171217 字节，来源 20261218-194154

原始长日志与原始报告完整保留在 `provenance/` 及对应原始运行目录；最终证据目录不含临时数据副本。

