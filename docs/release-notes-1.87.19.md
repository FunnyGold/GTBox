# GTBox 1.87.19 更新说明

本版是重排优先级后的第一批集成（**本地版本，尚未推送 GitHub/Release**）：落地 P0-1 发布 UIA 冒烟门禁、P0-2 H2 服务端剩余边缘测试并修复 1 个真实 bug、P0-3 游戏库多选批量后端，同时完成路线图/交接/当前优先级文档重排。应用 UI 与上一版一致（后端新命令尚未接 XAML）。

## 1. P0-2：H2 服务端 `Retry-After` 真实 bug 修复（代码变更）
- **问题**：`H2RealtimeTranslationService.TryAdmit` 的请求窗口（80 请求/60 秒）分支把最早入队时间 `_window.Peek().AtMs` 当成到期时间传给 `RetryAfterFor`，导致 `AtMs-nowMs` 为负被钳为 1，429 `rate_limited` 的 `Retry-After` 恒为 1（字符窗口正确传 `AtMs+windowMs` 返回 60）。
- **修复**（`src\GTBox.Core\Server\H2RealtimeTranslationService.cs` 1 行+注释）：传 `_window.Peek().AtMs + windowMs`。
- **验证**（`tools\quality-fixes-test\h2-edge3\` Release harness，`SUMMARY: 31/31 passed`，exit0）：
  - 修复前 HTTP seq81/82 与直接 service i=81 均 `Retry-After: 1`；修复后两者均 **60**。
  - A 请求窗口：82 次真实本机 `/h2/translate` POST 约 364ms；1–80 次 200；81/82 次 429 `rate_limited`；provider=80、Accepted=80、RateLimited=2；客户端 429 置 `serverBudgetExhausted=true/blockedBudget=1/failures=0/lastError="budget_exhausted"`，后续新原文不再请求。
  - B 字符窗口：53×300=15900 字符全 200；第54条（16200>16000，54≤80）429 `rate_limited`、`Retry-After: 60`；provider 53 次/15900 字符；缓存命中复用 0 usage。
  - C 并发：provider 延迟1000ms，2在途时第3/4条各1ms内 503 `{"ok":false,"error":"busy"}`+`Retry-After: 1`，完成后第5条 200；provider=3/Accepted=3/Busy=2。
  - D maxQueue=4（客户端桥，服务端无队列）：`MaxInFlight=2,AbortStale=false` 时 2在途+4排队，第7条 `blockedQueue=1`、仅 fetch6 次；默认 AbortStale=true 会取消旧在途/排队（源码设计，非 bug）。
  - E failureCooldownMs=15000：首条 provider 500→502、原文保留；冷却内同原文 `failedDedupe=1`、无新 provider；不同原文可成功；真实等待 **15401ms** 后同原文恢复 HTTP200 并回填。
  - F dedupeHits、abortStale 均通过；retry 检查确认无请求级自动重试，恢复靠冷却到期后再次触发。
- **未验证边界**：60 秒窗口真实到期后的再放行（只验证窗口内拒绝）；14999/15000ms 精确边界、timeout/网络错误冷却、真实 WebView2/GUI/引擎 UI 参与（本轮是真实 .NET 回环服务 + Node vm 真实桥脚本/mock 引擎）；旧宿主 stale `_h2State`/authFailed UI 提示仍留后续。报告 `docs\evidence\p0-h2-edge3-2026-12-21.md`。

## 2. P0-1：发布级真实 UIA 冒烟门禁（工具，不随应用发布）
- 新增 `tools\release-ui-smoke\`：`run-release-ui-smoke.ps1`、`uia-rules.ps1`、`test-uia-rules.ps1`、`README.md`。
- 内容：真实启动 6 个主页面；设置页真实 UIA Invoke 左栏5节并断言各节真实内容控件数量/关键文案/字段值；检查在屏普通 Button/Edit/ComboBox 高度 36px（明确例外：标题栏40×28、卡片紧凑60×32、滚动条窄滑块、翻译中心列表多行 Edit 36–96）；检查所有在屏非滚动条元素无横向溢出；失败 exit1。
- **对 H 盘安装版 1.87.18 实测**：带 `-ExpectedVersion 1.87.18` **95/95 PASS、6/6页、5/5节、exit0、95.3s**；默认参数复跑 **94/94 PASS、exit0、96.9s**；合成负控自测 **12/12 PASS**（“只剩4个标题栏控件”和“侧栏完整但内容区空白”都被拒绝）。Page4 可见85元素≥50；Page5 107≥80；五节 paneOps 17/42/7/8/4，nonNavOps 25/50/15/16/12；36px 违规0、越界0；卡片45×3按钮均60×32。H真实数据仅元数据前后一致；模板137文件哈希一致。
- **集成后 Debug 1.87.19 复跑**：95/95 PASS、6/6页、5/5节、exit0（`audit\round23-uia-smoke-debug`）。
- 报告 `docs\evidence\release-ui-smoke-gate-2026-12-21.md`。过程披露：正式脚本在隔离副本关闭自动更新；一个前期探索探针的临时副本曾保留自动更新并检查过一次更新（仅写临时副本，未影响真实数据）。
- 未验证：像素视觉仍需人工/视觉模型核对；未对业务事务/自动更新联网做门禁。后续应把本门禁纳入发版前必跑步骤。

## 3. P0-3：游戏库多选批量后端（代码，尚未接 UI）
- 新增 `src\GTBox.App\MainViewModel.LibraryBatch.cs`（609行，partial `MainViewModel`）；`MainViewModel.cs` 仅加 1 行 `RefreshLibrarySelectionVisibility()` 钩子；标签模型实际为 `LibraryTag`。
- 公开能力：`LibraryMultiSelectMode`（会话级默认false）、`SelectedLibraryGames/SelectedLibraryCount/HasLibrarySelection`、`SetLibraryMultiSelectMode`、`IsLibrarySelected`、`ToggleLibrarySelection`、`SelectAllFilteredLibrary`/`SelectAllVisibleLibrary(IEnumerable<GameEntry>?)`、`ClearLibrarySelection`、`RefreshLibrarySelectionVisibility`、`BatchAddTagToSelected(LibraryTag?)`、`BatchRemoveTagFromSelected(LibraryTag?)`、`BatchSetHiddenForSelected(bool)`、`BatchRemoveSelectedFromLibrary()`；批量操作一次 `TrySaveLibrary`，失败整体回滚并 Ui.Error/Log/StatusText；批量移除仅去库条目+关联标签，不删游戏文件/项目/备份；无 XAML/对话框改动。
- **测试**：`tools\quality-fixes-test\library-batch\` Release harness **133/133 PASS**（隔离临时数据，含选择/批量标签/隐藏/移除持久化、筛选清理、独占 library.json 回滚+字节不变、移除后26个文件字节一致等）；Release selftest 1399/1399；1.87.19 集成后 Debug selftest 1399/1399、batch harness 133/133 复跑通过。
- **未做**：XAML多选UI/工具条/确认框待主代理后续接入并做真实 UIA；跨游戏批量入队未实现（报告只读评估：QueueItem/QueueStore 带 GameId 且执行器可按项加载项目，但入队仍绑定当前项目/Maps，切换游戏会清空重载队列，SaveQueue 依赖 SelectedGame），不建议跳过加载硬入队。报告 `docs\evidence\library-batch-backend.md`。

## 4. P0-1：文档重排
- 新建 `docs\当前优先级-2026-12-21.md`；更新 `docs\功能路线图-2026-12-19.md`（开头加当前优先级入口、尾部修正发布状态并补 1.87.18）；追加交接；新增 `docs\evidence\roadmap-rebaseline-2026-12-21.md`。

## 5. 集成验证与交付状态
- 版本 **1.87.19**；Debug 构建 0 错误（`1.87.19+2e69b98…`）；Debug selftest **1399/1399 PASS**（round23-selftest-iso）；新增 harness：release-ui-smoke 95/95、h2-edge3 31/31、library-batch 133/133。
- 1.87.19 Release/Setup 与 H 重装在本记录后执行；**1.87.19 尚未推送 GitHub / 未发 Release**（GitHub 最新公开仍 v1.87.18；是否发布待用户明确授权）。未签名。
