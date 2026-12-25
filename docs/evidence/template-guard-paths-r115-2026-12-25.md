# R115 runtime-template 占位符安全全路径 + App自检报告（2026-12-25/26）

范围：仅改 `TemplatePlaceholderGuard.cs`、`Storage/Stores.cs`、`Translation/PortableText.cs`、`App/MainViewModel.FindReplace.cs`、`App/Views/ConstructivistShellWindow.xaml.cs`、新增 `App/SelfTest.TemplateGuard.cs` 并注册 `SelfTest.cs`；未改 RuntimeInjection/RuntimeDictionary（其工作树改动来自并行代理）；未改真实工程、未 bump/commit/push。

## 1. 现状与接入
### 已有
- `TranslationService` 结果写回边界（R114）：所有 Provider 最终 `restored` 经过术语/控制码/清洗后，仅当 `Kind=="runtime-template"` 用 `TemplatePlaceholderGuard.IsValid` 校验；不合法不写 `Translated`/不写缓存、标 `Failed=true`+Error、计 failed、可重试；普通段不经过此分支。
- `Providers.cs` OpenAI 兼容 SystemPrompt 要求保留 `⟦n⟧` 同集合每号一次（R114）。

### 本轮新增/加固（全部复用 TemplatePlaceholderGuard，不重复实现规则）
1. **Guard API 扩展**（`src\GTBox.Core\Translation\TemplatePlaceholderGuard.cs`）
   - `TemplateKind="runtime-template"`、`InvalidMessage` 统一中文错误文案、`IsTemplateKind()`。
   - `IsAcceptableSegment(kind, original, translated)`：非模板段恒 `true`（普通条目无 `⟦⟧` 不误报）；模板段空/空白译文（待译）允许；非空必须 `IsValid`（原文/译文非空、原文占位1..8、连续编号且不重复、译文编号集合相同且每个一次、无残留 `⟦⟧`；集合同但乱序合法）。
2. **集中落盘防线（所有保存/导出的最终边界）**（`src\GTBox.Core\Storage\Stores.cs`）
   - `ProjectStore.WriteSnapshotJsonGuarded` 开头校验 `snapshot.Segments`：若存在 `runtime-template` 且非空译文不合法，`Log.Warn` 明确含条目Id/File/Locator+`InvalidMessage`，返回 `ProjectWriteResult.Failed`，**不备份/不序列化/不写盘/不提交租约**。覆盖 ProjectSaveQueue 后台保存、延迟编辑保存、直接 Save/重试等所有经该入口的写入。
   - `ProjectStore.SaveCopyToPath` 同样校验：不合法 `error="拒绝保存：动态模板 <id> ..."`、返回 false、不创建目标文件（workspace/导出工程复制也拦截）。
   - 普通条目/空译文待译模板不受影响。
3. **导入核心**（`src\GTBox.Core.Translation\PortableText.cs`）
   - `ImportResult` 新增 `Rejected`，`Total=Updated+Unmatched+Rejected`，`Summary` 明示"N 条动态模板译文占位符非法已拒绝写入（保留旧译文/空并标失败，可重试）"。
   - `Apply(project, seg, target, result)`：进入匹配/赋值前检查 `IsAcceptableSegment`；非法时**不改 `seg.Translated`（保留旧值或空）**、`seg.Failed=true`、`seg.Error=InvalidMessage`、`result.Rejected++`、不计 Matched/Updated。覆盖 CSV/JSON/JSONL/分片 CSV/`.gtbpack`等凡走 PortableText.Import/ImportSplit 的导入路径（CLI 与 UI 共用此核心；summary 可显示 Rejected）。
4. **手工编辑路径**
   - `MainViewModel.FindReplace.cs`：
     - `CommitTranslationEdit`：赋值/记历史前检查 `IsAcceptableSegment`；非法返回 false、不改 `Translated`、标 Failed/Error、`Ui.Error("修改未保存："+)`。
     - `RecordTranslationEdit`（TwoWay 绑定已先写值的失焦路径）：若非法，**恢复旧译文 `oldV`**、标 Failed/Error、`Ui.Error`，不记录历史/不标记编辑；普通段照旧。
   - `ConstructivistShellWindow.xaml.cs OnTranslationEditorLostFocus`：早于防抖保存检查 `runtime-template`；非法时恢复 `oldSnapshot ?? ""`（空待译）、标 Failed/Error、同步 TextBox.Text、`MessageBox.Show` 明确提示、**return 不启动650ms保存**；随后刷新指标。普通段/合法模板/清空照旧。
5. **实际覆盖/边界**
   - 经 TranslationService 的翻译/重新翻译（含 Retranslate/Glossary 重译/批量翻译）→ 已有 guard。
   - 手工单条编辑 → LostFocus + Commit/Record 前置拒绝；内存暂恢复旧值并标 Failed。
   - CSV/JSON/JSONL/分片/AssetPack 中走 `PortableText` 的导入 → Apply 拒绝；UI Transfer 的 `StatusText=res.Summary` 自动包含 Rejected；`Ui.Info("导入完成。"+res.Summary)` 也含，但若全部条目都被拒且无匹配，Transfer 既有逻辑可能落到“没有匹配到任何条目”诊断弹窗（Summary仍提及拒绝）——未改 UI 细分文案。
   - **GamePatch.cs 的 `ApplyToProject` 变更循环、AssetPack Import 的段赋值、FindReplace 批量替换/Glossary 直接改译文** 尚未逐点前置校验；它们写内存后若保存，会被 `ProjectStore.WriteSnapshotJsonGuarded` 最终拒绝（不落盘，Log含条目标识），但这些路径的即时结果/UI提示不会逐条标 Failed→列为边界；Estate `SaveCopyToPath` 同样兜底。
   - 其它绕过 `TranslationService`/PortableText/ProjectStore 的自定义工具写工程 JSON 不在本代理范围/未保证；RuntimeDictionary 对非法模板自身也会跳过（`RejectedTemplates`）。

## 2. App级自检（新增 `src\GTBox.App\SelfTest.TemplateGuard.cs`，注册于SelfTest.cs末尾）
`TestTemplateGuardPaths` 共 **16 断言，全PASS**：
- Guard：合法模板通过；编号集合相同乱序合法；缺失/重复/多余编号拒绝；残留 bracket 拒绝；普通段无 `⟦⟧` 不受影响；模板空译文待译允许；模板非法非空拒绝。
- 保存边界（实际 `ProjectStore.SaveCopyToPath` 写临时目录）：非法 runtime-template 拒绝写盘且 error 含“动态模板”，目标文件不存在；合法模板+普通段落盘成功；普通条目无 `⟦⟧` 不误报。
- 导入边界（实际 `PortableText.Import` JSON）：非法模板译文 `Rejected=1, Updated=0`、旧译文保持空、`Failed=true`+Error 含动态模板；合法模板再导入 `Rejected=0, Updated=1`、译文=合法、Failed=false；普通条目照常导入。
- 字典防线：`RuntimeDictionary.FromSegments` 遇非法模板跳过、`RejectedTemplates=1`、`TemplateRules=0`、普通词典保留 `Start Game`。

### Debug 自测结果（如实）
- `GTBox.App` Debug 构建 **0错误**（期间 RuntimeInjection CS0136 由并行代理修复后重建成功）。
- Debug `GTBox.exe --selftest` 官方日志（`...\bin\Debug\net10.0-windows10.0.19041.0\data\logs\selftest-20261226-000016.log`；repo副本 `tools\compat-electron-sunmeadow\evidence\r115-template-guard\selftest-debug-final.log` 等）：
  - **R115新增16项全部 PASS**（日志中 `[PASS] R115...` 计数=16）。
  - 总计 **通过 1610 / 1611，失败 1**。
  - 唯一失败：`[FAIL] 术语表：按术语表重译只动命中的条目 — 命中项(空) / 未命中项 旧译文二`（`SelfTest.GlossaryAdvanced.cs:119`，r1 Kind=message，r1原文“勇者が来た”、旧译文“旧译文一”，重译后 r1.Translated 为空）。该用例与本轮 guard 的 Kind 条件无关（message 段 `IsAcceptableSegment` 恒 true、Save guard 仅检查 runtime-template），但重跑（`selftest-20261226-000517.log`）仍失败；未在timebox内定位根因，**不声称全绿**；建议lead核对基线/并行改动或单独排查术语表重译异步超时。H安装版selftest未由本代理运行。
- 真实工程只读验证（临时C# console引用Core，不写工程）：
  - `ProjectFileFormat.TryReadValidProject` 成功（formatValid=True，err空）。
  - `segments=16681`、`runtime-template=196`、`RuntimeDictionary.TemplateRules=196`、**`RejectedTemplates=0`**、`invalidTemplateTranslations=0`、普通dictCount=4932。真实工程全译与加载不受 guard 影响。

## 3. 产物/证据
- 本报告：`docs\evidence\template-guard-paths-r115-2026-12-25.md`
- 轻证据：`tools\compat-electron-sunmeadow\evidence\r115-template-guard\`（官方Debug selftest日志/重跑日志）。
- 未改真实 `.gtbproj`/游戏目录；未 commit/push/bump。

## 4. 后续（边界）
- 可在后续给 GamePatch/AssetPack/批量替换调用处复用 `IsAcceptableSegment` 做前置拒绝/汇总；当前最终落盘已保证不写非法模板。
- 需由lead定位/确认既有术语表重译失败是否并行/基线问题；R115 16项全过、核心请以官方日志为准。
