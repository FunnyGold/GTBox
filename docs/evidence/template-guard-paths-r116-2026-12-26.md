# R116 runtime-template 直接写入路径即时拒绝/提示报告（2026-12-26）

范围：基线 clean `777c05d2/1.87.83`；未碰 Runtime*/ElectronAdapter、未改真实 `.gtbproj`、未 bump/commit/push。仅最小集中拦截并复用 `TemplatePlaceholderGuard`：
- `src\GTBox.Core\Proofread\FindReplaceEngine.cs`
- `src\GTBox.App\MainViewModel.FindReplace.cs`（VM失败分支提示）
- `src\GTBox.Core\Assets\GamePatch.cs`
- `src\GTBox.Core\CommandLine\Cli.cs`
- `src\GTBox.App\SelfTest.TemplateGuard.cs`（新增R116断言）

## 1. 各直接写入路径检查与处理
### ① 批量查找替换 FindReplace（本轮重点）
- 实际链路：`MainViewModel.ApplyFindReplaceAsync` → `FindReplaceEngine.Apply(project, preview)` → 写 `e.Segment.Translated` → `SaveProofreadChangesAsync`。
- **实际 Preview 已有内置保护（已实测）**：`FindReplaceEngine.Preview` 将 `⟦n⟧` 当作受保护控制码；试图 `Find="⟦1⟧" ReplaceWith="⟦0⟧"`、删除 `⟦1⟧`、或替换文本额外插入 `⟦0⟧`（如 `背包`→`背包 ⟦0⟧`）都会得到 `CanApply=false`（BlockReason：替换会改变受保护标记结构 / 匹配被跳过），所以正常 UI 预览路径**本来就无法产出改坏占位的 After**；正常普通段替换照常。
- **本轮集中防御**（防手工/旧缓存/直接调用 Apply 绕过 Preview）：`FindReplaceEngine.Apply` 在确定 targets 后、任何内存写入前计算非法模板目标数：
  - `FindReplaceApplyResult` 新增 `RejectedTemplates`。
  - 任一 target 为 `runtime-template` 且 `After` 不通过 `TemplatePlaceholderGuard.IsAcceptableSegment(Original, After)` → **整批不应用**（不写任何段，普通段旧值也不动、不产生 batch/undo/历史）；返回 `Success=false, RejectedTemplates=N, Error="查找替换被拒绝：N 条动态模板译文占位符非法（须保留相同 ⟦n⟧ 编号集合且每个恰好一次），已保留全部原译文、未应用本次替换。"`。
  - `MainViewModel.ApplyFindReplaceAsync` 的失败分支若 `RejectedTemplates>0` 立即 `Ui.Error(msg)` 明确弹窗提示（保留原失败分支的预览清空/状态更新）；不保存/不落盘。
- 验证：临时Core控制台实际调用：
  - 实际 Preview 改/插入占位均 CanApply=0（保护生效）；
  - 强制构造 `CanApply=true` 的非法模板预览（t0 After 重复⟦0⟧、同时普通段 n1 After 合法）→ `Apply` 返回 `Success=False, RejectedTemplates=1`，t0 保持 `饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧`、t1 保持 `开始游戏 1`（整批不应用）；
  - 普通段项目 `Find=1,Replace=2` → `Success=True, RejectedTemplates=0, AppliedSegments=1, Translated=开始游戏 2`。
- 边界：Undo/Redo 只恢复合法旧值（Apply 已拒绝非法 After，旧值合法）；若导入历史遗留非法数据需另行处理。

### ② GamePatch（补丁 JSON/导入）
- `ApplyToProject` 在 `BuildPlanFromSnapshot` 得到 `plan.Changes` 后、写入任何 `Segment.Translated` 之前新增守卫：
  - `GamePatchImportResult.RejectedTemplates` 新增。
  - 若任一变更目标为 `runtime-template` 且 `c.NewTranslated` 不合法：**整批不应用/不保存**，`Saved=false`、`RejectedTemplates=N`、`Summary="补丁导入被拒绝：N 条动态模板译文占位符非法（...），已保留全部原译文、未改动项目。"`、`Log.Warn` 同一消息；调用方/UI 以 `result.Summary` 显示；不产生部分更新/回滚风险。
  - 普通段/空待译模板照旧。预览（DryRun）不写内存/磁盘；实际导入会拒绝并返回 Summary。
- 未新增针对 GamePatch 的专项 selftest（本轮仅编译与逻辑审计）；最终 ProjectStore 兜底仍在。

### ③ AssetPack 导入
- 只读确认 `AssetPack.cs` 导入只处理 Glossary/TM 计划（`AssetPackImportResult` 仅 TM/术语统计），**唯一涉及 `project.Segments` 的位置在 line348-352（读取段生成统计/导出，不写 `Translated`）**；AssetPack 不携带写入 runtime-template 译文的入口，无新增拦截必要；若未来扩展段写入，ProjectStore 最终防线仍会拒绝非法占位，须补前置提示。

### ④ CLI import / 手工其他入口
- `Cli.Import` 走 `PortableText.Import(project, inPath)`：R115 已在 `PortableText.Apply` 拒绝非法模板、保留旧值/标Failed、`res.Rejected++` 并计入 `Summary`；随后 `ProjectStore.Save` 会因非法未写入而正常保存旧/合法内容（或最终防线再拦）。
- 本轮增强：CLI 保存并打印 `导入完成：<res.Summary>` 后，若 `res.Rejected>0`，向 stderr 输出明确错误（含拒绝数+`TemplatePlaceholderGuard.InvalidMessage`）并返回 **退出码2**（此前会返回0，仅Summary文字提示）；普通/全合法导入退出码/输出不变。注意 CLI 不使用 Ui 弹窗，靠 stderr+非零退出码明确提示。
- `--cli apply` / 其它 CLI 写入不经过 PortableText 的路径未逐条改；最终 ProjectStore.WriteSnapshotJsonGuarded 仍拒绝非法 runtime-template 写盘（R115）。
- `MainViewModel.CommitTranslationEdit/RecordTranslationEdit/Shell LostFocus` 手动编辑守卫沿用 R115；FindReplace 批量结果已本轮补前置拦截。手动其它未盘点工具/JSON批量导入若最终经 ProjectStore 仍被拒绝，若绕过 Store 直接写文件不在本代理保证范围。

## 2. SelfTest 增补
`SelfTest.TemplateGuard.cs` 新增3条 R116断言：
1. 实际 `FindReplaceEngine.Preview` 对 `⟦1⟧→⟦0⟧` 修改 CanApply=0（预览保护证据）。
2. 强制合法 CanApply 预览但模板 After 重复⟦0⟧ → `Apply` 整批拒绝、`RejectedTemplates=1`、模板旧值与普通段旧值均不动、Error 含“查找替换被拒绝”。
3. 普通段无⟦⟧批量替换 `1→2` → `Apply Success=True, RejectedTemplates=0, AppliedSegments=1, Translated=开始游戏 2`。

### 构建/验证如实
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore`：**0错误**。
- 临时Core控制台（引用Core，非仓库测试工程）上述 FindReplace 场景均符合预期（强制拒绝/整批保留/普通通过）。
- **App完整Debug selftest本轮未获得全绿新日志**：
  - 修正测试前运行生成的日志 `selftest-20261226-015110.log` 为 `1610/1613`：其中旧R116断言因错误地尝试通过正常Preview改受保护⟦2⟧而失败（已改为直接构造CanApply预览测试Apply防线）；另有既有/并行环境术语表失败2条（`按术语表重译只动命中的条目`、`只重译未落实项`，属术语表/共享环境，不在本轮改动范围）。
  - 修正断言并重建0错误后，尝试隔离APPDATA/TEMP跑Debug selftest超时且未生成新日志（环境存在并行GTBox调试实例），未硬杀进程；因此**不报价新selftest通过数**，请lead在干净隔离环境重跑确认；R116逻辑已由临时Core测试验证。
  - R115 16项guard测试仍在新编译中；R116新增3项已编译进 exe，但未在完整日志中拿到最新结果；如实列出。

## 3. 产物/证据
- 报告：`docs\evidence\template-guard-paths-r116-2026-12-26.md`
- 轻证据：`tools\compat-electron-sunmeadow\evidence\r116-direct-paths\`（`selftest-debug.log` 修正前含旧R116断言的日志；`findreplace-guard-Program.cs` 临时Core验证程序；可复现 `dotnet run --project ...`）。
- 未改真实工程/游戏目录；未 bump/commit/push。
