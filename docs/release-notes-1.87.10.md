# GTBox 1.87.10 更新说明

本版修复 **F-25 真实 UI 专项发现的新 Shell 查找替换范围缺陷**，完成 **F-20 队列在回写/读取项目等非翻译步骤期间暂停状态不准确**的低项修复，并用真实 UI 验证了 **F-23 慢 F9 在途关闭主窗有界退出**（约 275–307ms）与 F-25 范围预览修复。

## F-25 真实缺陷修复：取消“整个项目范围”后必须扫描当前列表筛选范围
- **发现**（ui-f23-f25-tests，1.87.9 固定 Debug）：翻译中心真实点击“失败 1”筛选 chip 后列表只剩 1 条（苹果汁）；打开查找替换，CheckBox“整个项目范围”默认 On 可切换；但取消勾选后再预览仍扫描全量 4 条、命中 3 条，没有子集警告。根因：新 Shell 的 `RefreshTranslateRows()` 用本地 `_translateFilter` + 搜索框只过滤 `TranslateRows`，从不更新 VM 旧 `FilterIndex/SearchText/Segments`；而 `FindReplacePreviewForDefaultScope()` 在关闭全项目时扫描 VM `Segments`（仍全量）。另 `FindReplaceScopeText/Warning` 无 XAML 绑定。
- **修复**：
  - `FindReplacePreviewForDefaultScope(IEnumerable<Segment>? currentFilteredScope = null)`：关闭全项目时用调用方传入的当前筛选行（旧调用/测试不传时仍回退 `Segments`）。Shell `OnProofreadPreviewClick` 传入 `TranslateRows.ToList()`（实际当前列表，最多 3000）。
  - `PreviewFindReplace` 将实际范围物化为列表，子集警告按**实际扫描范围条数**而非 VM `Segments.Count` 判断/显示；全项目/显式范围语义不变。
  - VM 新增 `SetFindReplaceCurrentFilteredCount(int)`；Shell `RefreshTranslateRows` 每次刷新把当前列表条数写入，使 `FindReplaceScopeText` 显示真实“当前筛选范围：X/Y 条”。旧无参/显式 scope 接口兼容，旧测试无 override 时仍用 `Segments.Count`。
  - XAML 校对安全网面板绑定显示 `FindReplaceScopeText`（灰）与 `FindReplaceScopeWarning`（红）。
- **修复后真实 UI 验证**（r5 `runs/f23-f25-1879-r5-f25fix`，Debug 1.87.10 构建字节）：**33/33 PASS**
  - 勾选：摘要“命中 3 处，可替换 3 处，涉及 3 条（扫描 4 条）。”；
  - 取消勾选（列表筛选“失败”仅 1 条）：摘要“命中 1 处，可替换 1 处，涉及 1 条（扫描 1 条）。注意：当前范围仅是界面筛选后的 1 条（项目共 4 条）；如需处理全部译文请先清除筛选或恢复默认的整个项目范围。”；
  - 再勾回：恢复全项目扫描 4 条/命中 3 处无子集警告；仅预览未应用，磁盘项目译文保持原样。
- 回归：`misc` **41/41 PASS**；`proofread-harness` **122/122 PASS**；Debug selftest **1399/1399 PASS**。

## F-20：队列在回写/读取项目等非翻译步骤期间不再虚报“已暂停”
- `MainViewModel.TaskControl.cs` 新增 `RunTaskControlInFlightStepAsync`：复用 `TranslationTaskGate.EnterAsync/Exit` 把“读取项目/回写”作为不可中断在途步骤；步骤退出时才可能触发 Drained/暂停保存；新增步骤计数/标签。`PauseTranslation`/`ComputeTaskStateText` 在步骤期间显示“队列正在暂停：正在完成当前回写/读取项目，完成后暂停…”，步骤结束后才显示“已暂停（在途请求已收尾[，已译结果已保存]）”。
- `MainViewModel.cs` 队列循环：项目加载包“读取项目”步骤；项目就绪后补 `WaitTaskControlGateAsync` 检查点；队列 apply 项与自动回写包“回写”步骤；自动回写前补暂停门检查点。Stop 仍走 `_cts.Cancel`，不打断写盘；Resume 可撤销暂停请求，步骤不被打断；无暂停时 Enter/Exit/Wait 立即返回，不改正常语义/性能。
- 验证：新 `tools\quality-fixes-test\f20` harness **28/28 PASS**（真实 MainViewModel+WPF Dispatcher/单 UI 线程+真实 MV adapter+本机假 OpenAI）：回写步骤内暂停状态不虚报已暂停、不提前保存，步骤后暂停/保存一次、第二项不执行、Resume 完成、Stop 39ms 不挂；翻译最后批次后暂停停在自动回写前；45k 段慢加载期间文案正确、完成后停住；无暂停两项 apply 195ms；旧 `task-control` 53/53、`h5` 32/32、selftest 1399/1399。
- 限制：未做真实 WPF 窗口点击/模态确认对话框实测；回写/备份/读项目整步不可中断，暂停等整步结束；项尾队列历史簿记不在在途步骤内；仅覆盖队列路径。

## F-23 真实 UI 专项验证：慢 F9 在途关闭主窗有界退出
- ui-f23-f25-tests（tokenrouter03）在隔离数据 + 假慢 OpenAI 127.0.0.1:59883（延迟 3500ms）上真实 `Ctrl+Alt+Shift+F9` 加载中（浮窗 retryEnabled=False、假服务已收 request 未 response）关闭主窗：
  - UIA `WindowPattern.Close`：主窗消失 248ms、进程完全退出 **307ms**、exitCode 0；r3 262ms、r5 275ms；
  - 原生 `PostMessage WM_CLOSE`：主窗消失 220ms、进程完全退出 **283ms**、exitCode 0；r3 248ms、r5 276ms；
  - 两方式均无新可见窗口/异常弹窗、无残留 pid、应用日志 0 ERROR、Windows 事件日志 0 崩溃；取消及时传播，gate 在 2 秒内释放，未触发 2s 超时 detach 警告（该强制超时分支未单独实测）。
- 报告 `docs\evidence\ui-f23-f25-2026-12-20.md`（附修复后 r5 结果）；脚本 `tools\ui-lifecycle-regression\f23-f25-uia.ps1`；证据 `runs/f23-f25-1879-r4-final`、`runs/f23-f25-1879-r5-f25fix`；截图 `ui-f23-f25-*.png`。
- 未验证：F8 OCR 在途关闭、强制命中 2s detach、F25 应用替换/撤销和 3000 条截断真实 UI。

## 验证汇总
- Debug 构建 0 错误（1.87.10+f7b4010…含 F25/F20 修复）；完整 selftest **1399/1399 PASS**（round14-selftest.log）；misc 41/41；proofread 122/122；f20 28/28；task-control 53/53；h5 32/32。
- F23/F25 真实 UI 修复后专项 **33/33 PASS**（r5）。
- 1.87.10 安装版 selftest/安装 H 待复核；**未推送 GitHub、未发 Release**；GitHub 仍 v1.87.4（含首次 F9/F8 不显示回归，1.87.5–1.87.10 本地修复，需用户明确授权才推送 hotfix）。未签名证书。
- 待办：授权后推 1.87.10 hotfix；H2 自然游玩/多宿主/插件/真实 Provider/真实中文；F23 强制 2s detach/F8在途关闭；F25 应用替换/撤销/3000截断真实UI；其余残余。
