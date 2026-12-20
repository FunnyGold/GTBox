# GTBox 1.87.5 更新说明

本版完成质量审查剩余四个 Medium 项（F-05/F-06/F-07/F-08）的修复，并修复 1.87.3/1.87.4 剪贴板/OCR 生命周期重写引入的首次弹窗回归与取消恢复加载态 UX 问题。

## 重要：剪贴板/OCR 首次弹窗回归修复
- 1.87.3 生命周期重写时把显示浮窗改为 `ShowIfHidden`，错误地要求 `win.IsLoaded`；而新建浮窗首次 `Show()` 之前 `IsLoaded=false`，导致 **首次按 F9 或 F8 时浮窗永不显示**（主窗口会显示，但热键第一次无效，直到其它路径加载窗口）。真实 UI 回归 `r3-core-1874` 在 A-01 命中（20s 等到不到浮窗）。
- 修复：`ShowIfHidden` 改为 `if (!win.IsVisible) win.Show();`（已关闭的旧窗由 Closed 清空引用 + 代际/IsAlive 过滤，不会被误显示）。
- 真实 UI 复跑 `r11-final`：A/B/C/D/E/F/G 共 **48 / 48 PASS**（含 G-07 取消恢复后重试 G-08）（详见 `docs/evidence/ui-lifecycle-regression-2026-12-20.md`）。

## 剪贴板/OCR 取消恢复加载态的 UX 修复
- 观察：慢 Provider 在途时先 F9 再按 F8，框选时按 Esc 取消，会把已取消的旧 F9 加载窗恢复出来，停在“正在翻译…”且重试/复制按钮禁用。
- 修复：`ClipboardTranslateWindow` 新增 `IsBusy`（ShowLoading/ShowOcrLoading/ShowOcrBusy=true；结果/错误=false）。`TriggerScreenshotOcrAsync` 取消框选恢复旧窗前若 `IsBusy`：剪贴板旧窗显示原文 + “已取消正在进行的剪贴板翻译。原文保留；可点“重新翻译”或按 Ctrl+Alt+Shift+F9 再试。”并使重试可用；OCR 加载旧窗显示“已取消正在进行的 OCR 翻译。可重新框选（点“重新翻译”）或按 Ctrl+Alt+Shift+F8 再试。”，有原文时可重译、无原文时重新框选。

## 质量修复 F-05：汉化补丁真实导入后台化 + O(rows+segments) 索引
- `GamePatch.ImportAsync`：调用线程只做 O(segments) 轻量快照（Segment 引用+字段）；`await Task.Run` 内完成 `ReadAndVerify`（ZIP 解压+SHA+逐行校验）、归档 SHA 校验与 `BuildPlanFromSnapshot`；回 UI 线程后校验快照时效、应用/回滚并 `ProjectSaveQueue.Enqueue`。后台不触碰 live 项目/VM 属性；期间用户编辑会重算，不覆盖新译、不丢更新。
- 匹配改为 `ExactKey(规范化 File 忽略大小写, Locator, Original)` + `Original` 字典索引，候选桶保持原顺序；逐行状态机/精确优先/原文回退/ExistingPolicy/计数摘要与旧实现一致。
- `MainViewModel.GamePatch.cs`：交互预检改 `Task.Run(() => GamePatch.Preview(...))`，回 UI 后再写 `LastGamePatchPreview/Summary`，不在后台触发 PropertyChanged。
- 验证：新 `tools/quality-fixes-test/gamepatch` **20/20 PASS**（220 随机场景×skip/overwrite×预览/导入，新旧逐字段/逐段 0 差异）；原 `tools/game-patch-test` **130/130 PASS**。
- 性能（Release）：2k×10k `Preview` 1,873.7ms→40.6ms（46.2×）；`ImportAsync` 调用线程阻塞 2,198.9ms→3ms，总耗时 64.3ms；5k×20k `Preview` 9,998ms→135.5ms（73.8×），总导入 152.8ms；10k×50k Preview 299ms/导入445ms。UI 线程心跳（5k×20k）最大间隔 49ms（旧实现 2k×10k 已停顿2,054ms）。
- 限制：未启动真实 WPF Dispatcher，使用同型单线程 SynchronizationContext 测试桩；应用阶段 7,690 次译文 PropertyChanged 仍在 UI 线程；无 CancellationToken；非 UI 线程最终应用/回滚并发写无锁（与修复前相同）。

## 质量修复 F-06：连通性自检取消/异常时探针 usage 不丢
- `ProviderReliability.cs`：探针 `Record/Flush` 移入 finally；新增 `ProbeUsageTracker`：每探针独立 ProviderContext 只 Accumulate 一次，立即 `UsageLedger.TryPersist` 落盘（失败保留待链退出重试），可选 `onUsageChanged` 回调刷新统计；公开 `CheckChainAsync` 追加可选尾参（旧调用兼容）。
- 主代理接线 `MainViewModel.ProviderHealth.cs`：传 `_ => RefreshStats()`，取消/中途异常也会刷新界面统计。
- 验证：`tools/quality-fixes-test/f06-f07` **15/15 PASS**，覆盖真实 HTTP 中途取消、被取消探针已拿 usage 仍入账一次、后续探针异常首 probe usage 仍在磁盘、回调异常不影响、无 usage/失败带 usage 等。旧 `provider-fallback-test` 37/37、`local-fallback-test` 43/43。

## 质量修复 F-07：回退时浮窗 tokens 不再少报
- `ServerTranslationResult` 追加 init 字段：`BilledPromptTokens / BilledCompletionTokens / BilledTotalTokens / BilledRequests`（旧字段/构造/解构/旧 TotalTokens=最后一次尝试 语义保持不变；/v1/chat/completions 契约未改）。所有实际入账尝试（含失败/被回退/取消前已拿到的 usage）汇总；total 缺失按 p+c 兜底与总账一致。PoC D：旧字段 0/0/0，Billed=50/10/60，总账实际 60。
- App 透传：`ClipboardTranslateResult`、`OcrTranslateResult` 新增 Billed*/Attempts/FallbackAttempts/FallbackUsed/ActualProviderName；`MainViewModel.Clipboard.cs` 从 ServerTranslationResult 复制；ScreenOcrService 成功映射新增字段。
- UI 状态行：`ConstructivistShellWindow.Clipboard.cs` 新增 `FormatTokenPart`；剪贴板/OCR/重译状态行有回退（FallbackUsed/Attempts>1/BilledRequests>1）时显示 `共 X tokens（含回退尝试）`，实际返回引擎用 `ActualProviderName`，不再显示“0 tokens”误导。缓存命中仍显示“缓存命中（0 token）”。

## 质量修复 F-08：资产包导入与 Glossary 并发锁
- `GlossaryStore` 新增 `WithGate<T>(Func<T>)`（与 Save/Load 同线程可重入）；`SnapshotEntries()` 改 public 复用既有加锁/重试。`AssetPack.Import` 将术语冲突计划/应用/`SaveOrThrow`/TM merge/失败回滚整体包进 `WithGate`，锁外不再改 `Entries`；`AssetPack.Export` 改用受锁快照。已核查无 TM→Glossary 反序锁环。
- 验证：既有 `asset-pack-test` **147/147 PASS**；新并发 PoC 33/33 PASS（旧实现复现半更新读取：读取端曾见 32 条半列表；新实现 6 轮导入+6读线程+并发保存，指纹违规0/异常0，失败回滚时只读旧完整表）；报告 `docs/evidence/f08-glossary-concurrency.md`。
- 限制：UI 线程其它直接写 `Entries` 路径未全部纳入锁（既有）；`SnapshotEntries` 仍浅拷贝（为 UI 绑定/RecordHit）；回滚 `glossary.Save()` 仍为 F-02 前尽力保存语义。

## 真实 UI 回归（1.87.5 候选生命周期）
- 子智能体 `ui-lifecycle-regression`（tokenrouter05，task-44）真实 UI 回归最终 **48/48 PASS**（r11-final）：F9 热键首次显示/快速连续两次 F9 最终属于最后一次；F8 真实遮罩+真实鼠标拖选白底窗 `2468`（真实下拉选 en-US）→原文 `2468`/译文 `【译】2468`；原文真实编辑为 `Edited OCR source 8642`→重新翻译；空白区无文字→重新翻译重新出现遮罩→Esc 恢复原错误态；F9 旧窗→F8 遮罩隐藏→Esc/右键恢复同一 HWND/内容/状态一致；无旧窗 F8→Esc 无僵尸窗；假慢 Provider 3500ms 时 F9 在途加载态/直接 Esc 关闭 4.8s 后不弹异常/进程存活；F9在途按 F8 进入遮罩。
- 发现并修复：首次 F9/F8 不显示的 ShowIfHidden 回归；G-07 在途 F9→F8→Esc 恢复僵尸加载态 UX：修复后 r10 G-07 产品行为已正确（retryEnabled=True/sourcePreserved=True，OCR误读状态断言）；r11 调整断言后 **48/48 PASS**，G-08 真实点击“重新翻译”重新加载并得到译文【译】…7777。
- 未验证：F-07 回退 tokens 展示的真实 UI 慢回退链（仅 Core harness + 编译/selftest）；日文实拍 OCR/多屏/高 DPI。

## 验证汇总
- Debug 构建 0 错误；完整 selftest **1399 / 1399 PASS**（`quality-fixes-round9-selftest.log`）；安装版 1.87.5 待复核。
- 质量修复 harness：F05 gamepatch 20/20；F06/F07 15/15；F08 新 PoC 33/33；原 game-patch-test 130/130、asset-pack-test 147/147、provider-fallback-test 37/37、local-fallback-test 43/43。
- **注意**：GitHub Release v1.87.4 含首次 F9/F8 不显示回归；本版 1.87.5 为本地修复版，未推送 GitHub（需用户明确同意才推送/Release）。未做签名证书。
- 尚未修：质量审查 F-11..F-36 其它低项（见 `quality-review-1.86-1.87-2026-12-20.md`）。
