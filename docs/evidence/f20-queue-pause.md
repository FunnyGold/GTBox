# F-20：队列在回写/读项目等非翻译步骤期间暂停状态与实际不符（修复证据）

- 日期：2026-12-20
- 基线：`1.87.9` / HEAD `f7b4010`（工作树初始干净；未改版本号、未 commit/push/Release/签名）
- 任务：task-57
- 结论：**已实现安全最小修复。非翻译的「读取项目」「回写（队列 apply 项与翻译后自动回写）」作为暂停门在途步骤，暂停请求等该步骤完整收尾后才显示「已暂停」并触发 Drained 落盘；无暂停语义不变。**
- 验证：Release 构建 0 错误；新增隔离 harness **28/28 PASS**；旧 task-control **53/53 PASS**；h5 **32/32 PASS**；内置 selftest **1399/1399 PASS**。未重建 Debug exe（全部用 Release 或独立输出）。

## 1. 根因（对应审查 F-20）

1. `MainViewModel.cs` 的队列 `foreach` 只在项首 `await WaitTaskControlGateAsync`；`Mode=="apply"` 项走 `PreviewAndApplyAsync`（预览/确认/备份/保存项目/写游戏文件）期间不经过暂停门，也不计入暂停门的在途计数。
2. 切换加载另一游戏项目 `Task.Run(() => ProjectStore.Load(...))` 同样不在在途计数内。
3. `PauseTranslation()` 一旦 `gate.Pause()`，因为 `ActiveBatches==0` 会立即触发 Drained 并调度项目保存；`ComputeTaskStateText` 仅凭 `gate.IsPaused && ActiveBatches==0` 就显示「已暂停」，尽管回写/加载仍在进行。

## 2. 改动（仅 2 个生产文件 + 新测试 + 本报告）

### 2.1 `src/GTBox.App/MainViewModel.TaskControl.cs`
- 新增字段 `_taskControlInFlightSteps`、`_taskControlInFlightStepLabel`（L29-32），记录非翻译的不可中断在途步骤及阶段标签。
- 新增 `RunTaskControlInFlightStepAsync<T>(stepLabel, action, ct, completed)`（L157-195）：
  - 复用现有 `TranslationTaskGate.EnterAsync/Exit` 的在途名额（**未修改 `TranslationTaskGate.cs`**）。`EnterAsync` 在未暂停时立即占 1 个名额；若此刻已暂停则挂起，不执行该步骤。
  - 步骤体用 `ConfigureAwait(true)` 回到原（UI）上下文；步骤完整结束后才在 `finally` 清减计数并调用 `gate.Exit()`。因此暂停发生在步骤中时，`Pause` 不会触发 Drained；步骤是最后一个在途项时，`Exit` 才触发 Drained 保存当前项目。
  - 取消令牌沿用调用方的 `_cts.Token`：只在 `EnterAsync` 等待阶段抛 OCE，**不中止也不强行中断已在进行的磁盘读写**。
- 新增 `GetTaskControlInFlightStepLabel()`（L197-201）。
- `PauseTranslation()`（L307-319）：`StatusText` 在存在在途步骤时改为 `正在暂停：正在完成当前{读取项目|回写}，完成后暂停…`；普通翻译批次在途仍为原「正在暂停：等待在途请求收尾…」。
- `ComputeTaskStateText()`（L349-365）：暂停且存在在途步骤时返回 `{队列|翻译}正在暂停：正在完成当前{读取项目|回写}，完成后暂停…`，优先于预算/已暂停文案；步骤结束且 Drained 完成后才回到「已暂停（在途请求已收尾，已译结果已保存）」。
- `IsTranslationPaused` 等公开属性语义不变（暂停门已关闭，可能仍在收尾）；`CanResumeTranslation` 在步骤收尾期间为 true，点继续可撤销暂停请求，但同样不会打断正在进行的写盘。

### 2.2 `src/GTBox.App/MainViewModel.cs`
- L2329-2337：队列加载项目包装为「读取项目」在途步骤；完成后 `SetTaskControlProject(loaded)`（将 `runActive` 置 false，使读项目步骤收尾不触发项目落盘）；加载为空时也把 `runActive` 置 false，避免误保存上一项项目。
- L2342-2344：项目就绪后、进入回写/翻译前补 `await WaitTaskControlGateAsync(_cts.Token)` 检查点。
- L2358-2360：队列 `Mode=="apply"` 项的 `PreviewAndApplyAsync`（预览确认/备份/保存项目/写回）包装为「回写」在途步骤。
- L2406-2408：`AutoApplyAfterQueue` 分支在计算并执行自动写回前补暂停门检查点（暂停落在翻译最后批次收尾后时在此停住）。
- L2414-2416：自动回写的 `PreviewAndApplyAsync` 同样包装为「回写」在途步骤。
- 未改 XAML：暂停按钮文字固定为「暂停 / 继续」，状态 `TextBlock` 绑定 `TranslationTaskStateText`，会显示上述准确阶段文案；无「按 IsTranslationPaused 直接显示已暂停」的绑定需要改。

### 2.3 正常无暂停路径
- `gate.EnterAsync/Exit` 未暂停时立即返回，仅做计数/事件通知；`WaitWhilePausedAsync` 立即返回。不增加等待或重试，不改服务层、保存队列、usage 入账、历史记录。
- 测试 D：两项回写无暂停直接完成，仅 195ms，暂停保存 0 次，行为与原先一致。

## 3. 行为对照

| 场景 | 修复前 | 修复后 |
|---|---|---|
| 队列 apply 项在写回/预览/备份期间点暂停 | 立即显示「已暂停（在途请求已收尾）」并 Drained，实际继续写回 | 显示「队列正在暂停：正在完成当前回写，完成后暂停…」；Drained 不触发；`PreviewAndApplyAsync` 完整结束后才显示「已暂停（…已译结果已保存）」并落盘 |
| 回写完成后暂停驻留 | 下一项开头才等 | 下一项在项首 `WaitTaskControlGateAsync` 挂起；不进入第二项，不重复 Drained |
| 翻译最后批次收尾后自动回写前暂停 | 直接开始 `PreviewAndApplyAsync` 自动写回 | 在自动回写前检查点挂起，ConfirmPatch/写游戏文件均未发生；继续后才自动回写 |
| 切换加载另一游戏项目（45k 段慢加载）期间暂停 | 立即报已暂停，仍有加载/可能进入回写 | 显示「队列正在暂停：正在完成当前读取项目，完成后暂停…」；加载完成、`SetTaskControlProject` 后 `Exit` 不触发落盘；停在检查点，不进入回写；继续后正常写回 |
| 已暂停时 Stop | 可用 | 仍走 `_cts.Cancel()`，等待门/检查点立即 OCE 退出；不中断已在进行的写盘；停止后剩余项「已取消」，可重置状态后重新启动完成 |

## 4. 测试与证据

新增隔离 harness：`tools/quality-fixes-test/f20/`（`Program.cs`、`F20QueuePauseHarness.csproj`、`results.txt`），引用 **Release** 输出 `src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0`。使用真实 `MainViewModel` + WPF `Dispatcher` + `DispatcherSynchronizationContext`（单 UI 线程）、真实 MV 适配器、本机 127.0.0.1 假 OpenAI（无外网/真实 Key）、独立 `tools\quality-fixes-test\f20\work` 数据目录（运行后清理临时数据；日志保留）。日志与源码 diff 均在 `tools/quality-fixes-test/f20/`。

| 验证 | 产物/日志 | 结果 |
|---|---|---|
| Release 构建 `src\GTBox.App\GTBox.App.csproj -c Release` | `tools\quality-fixes-test\f20\source.diff`（源码改动） | **0 错误**（增量 13.9s；首次完整构建 34.9s） |
| 新增 F-20 harness | `tools\quality-fixes-test\f20\results.txt`、`\source.diff` | **28/28 PASS，exit 0** |
| 旧 task-control 回归（新 Release 产物，`-p:GTBoxBinDir=...Release...`，`H5_WORK` 指向 f20 下临时目录） | `tools\quality-fixes-test\f20\task-control-53.log` | **53/53 PASS，exit 0** |
| h5 低项回归（同上） | `tools\quality-fixes-test\f20\h5-32.log` | **32/32 PASS，exit 0** |
| 内置 selftest（Release `GTBox.exe --selftest`） | `tools\quality-fixes-test\f20\selftest.out.log`、`selftest.err.log` | **1399/1399 PASS，exit 0**（48.1s；stderr 仅 native-memory 负向命令行自测输出，无失败） |

### 4.1 F-20 harness 场景与关键实测

- **A. 队列 apply 项：回写步骤内暂停**（2 个 apply 项）
  - 在真实 `PreviewAndApplyAsync` 的 `Ui.ConfirmPatch` 回调内（此时回写步骤已占在途名额，预览已算出、尚未备份/写文件）调用 `PauseTranslation()`：
    - 前：`TranslationTaskStateText == "队列进行中"`、未暂停、`CanResume==false`。
    - 后：`TranslationTaskStateText == "队列正在暂停：正在完成当前回写，完成后暂停…"`、`StatusText == "正在暂停：正在完成当前回写，完成后暂停…"`、`IsTranslationPaused==true`、`CanResumeTranslation==true`、`ActiveBatches==1`。
    - 此时 `TranslationPauseSaveTask == null`、`TranslationPauseSaveCount == 0`、Map001 内容未变（写回尚未改文件）。
  - 回写步骤收尾后（实测 elapsed 212ms）：状态 `队列已暂停（在途请求已收尾，已译结果已保存）`，`TranslationPauseSaveCount==1`、`Failures==0`、`TranslationPauseSaveTask.Status==RanToCompletion`，Map001 已完整写入「【译】…」。
  - 暂停驻留 400ms：不再触发 Drained，队列项 2 仍「待处理」，Map002 未改动；Resume 后项 2 写回、两项均成功、状态「队列执行完成」/「空闲」；总 ConfirmPatch 2 次、暂停保存仍 1 次。
- **B. 自动回写前检查点**（翻译项 3 段单批，`AutoApplyAfterQueue=true`，假服务延迟 400ms）
  - 最后批次在途时暂停：状态 `队列正在暂停：等待 1 个在途请求收尾…`（未误报为回写步骤）。
  - 批次收尾、Drained 保存成功（saves=1）并等 600ms：`ConfirmPatch==0`、Map003 未改动；队列项状态为「完成（3 条已译） · Token 本轮…」且不含「自动回写中」；状态保持已暂停（已保存）。
  - Resume 后：`ConfirmPatch==1`、Map003 写入「【译】三枚目…」、项状态「完成 + 已更新 1 个文件、3 处文本（备份…）」、队列完成且空闲，saves 仍 1，假服务请求 1 次。
- **C. 切换游戏慢加载项目**（game2 项目 45003 段，实测加载收尾约 1.26s）
  - `StartQueueCommand.Execute(null)` 同步运行到 `Task.Run(ProjectStore.Load)` 在途后立即 `PauseTranslation()`：
    - 状态/`StatusText` 均为「正在暂停：正在完成当前读取项目，完成后暂停…」；`ActiveBatches==1`；`TranslationPauseSaveTask==null`、saveCount=0；`Project.GameId` 仍是 game1、ConfirmPatch 0 次。
  - 加载结束后状态 `队列已暂停（在途请求已收尾）`（读项目不触发落盘：saveTask 仍 null、saveCount 0）；再等 500ms 仍 ConfirmPatch 0 次、game2 Map001 原样、队列项仍「待处理」、无错误。
  - Resume 后：ConfirmPatch 1 次、game2 Map001 写入「【译】二番目のゲーム…」、队列完成且状态空闲、无错误（全程 ~3.9s）。
- **D. 无暂停回归**：启动后「队列进行中」、可暂停；两项直接完成，saves=0、saveTask=null、ConfirmPatch=2、无错误；结束「空闲」/「队列执行完成」，耗时 195ms（<8s）。
- **E. 已暂停后 Stop**：第一项写完并已暂停落盘后 `StopCommand.Execute(null)`；39ms 内收尾，状态「队列已停止（已完成的部分已保存）」，项 1 写回保留、项 2/3「已取消」、Map002/Map003 未改动、无错误；将已取消项改回待处理后再次启动，剩余两项正常写回完成、saves 仍 1、状态空闲、无错误。

旧回归结果：`task-control-53.log` 末行「汇总：通过 53 / 53，失败 0」；`h5-32.log` 末行「汇总：通过 32 / 32，失败 0」；`selftest.out.log`「结果：通过 1399 / 1399 全部通过」并 `[PASS]` 1399 行、`[FAIL]` 0 行。

### 4.2 复现命令
```powershell
cd E:\Downloads\DeepSeek\GTBox
dotnet build src\GTBox.App\GTBox.App.csproj -c Release
$rel = (Resolve-Path 'src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0').Path
dotnet build tools\quality-fixes-test\f20\F20QueuePauseHarness.csproj -c Release
$env:F20_WORK = (Resolve-Path 'tools\quality-fixes-test\f20').Path + '\work'
& tools\quality-fixes-test\f20\bin\Release\net10.0-windows10.0.19041.0\F20QueuePauseHarness.exe
# 旧回归使用 Release 新产物，不重建 Debug exe：
dotnet build tools\task-control-test\TaskControlHarness.csproj -c Release -p:GTBoxBinDir=$rel
dotnet build tools\quality-fixes-test\h5\H5LowFixesHarness.csproj -c Release -p:GTBoxBinDir=$rel
$env:H5_WORK = (Resolve-Path 'tools\quality-fixes-test\f20').Path + '\work-legacy'
& tools\task-control-test\bin\Release\net10.0-windows10.0.19041.0\TaskControlHarness.exe
$env:H5QF_WORK = (Resolve-Path 'tools\quality-fixes-test\f20').Path + '\work-h5'
& tools\quality-fixes-test\h5\bin\Release\net10.0-windows10.0.19041.0\H5LowFixesHarness.exe
# 内置 selftest（Release）：
Start-Process -FilePath "$rel\GTBox.exe" -ArgumentList '--selftest' -Wait -PassThru -RedirectStandardOutput tools\quality-fixes-test\f20\selftest.out.log -RedirectStandardError tools\quality-fixes-test\f20\selftest.err.log
```

## 5. 限制与未完全覆盖（如实声明）

1. **未做真实 WPF 窗口点击/关窗/按键 UI 自动化**：F-20 harness 用真实 ViewModel、真实 MV 适配器、WPF Dispatcher/同步上下文与真实文件系统，但 `UiService.ConfirmPatch` 为测试实现（在回调内同步请求暂停并返回 true，模拟在回写步骤内点暂停）；未验证真实模态「回写预览」对话框中能否点击主窗暂停按钮（若为模态阻塞，用户可在对话框取消/确认后于下一检查点暂停，结论仍安全）。真实 UI 的可见按钮/文案绑定由主代理的 UI 专项另行覆盖。
2. **不可中断步骤的暂停生效时机**：回写/备份/写文件/项目保存在整个 `PreviewAndApplyAsync` 期间不可中断（延续既有安全设计，写盘使用 `CancellationToken.None`），暂停只等整个步骤完成；步骤耗时取决于项目大小、磁盘与用户确认对话框滞留时间。读项目步骤同样等 `ProjectStore.Load` 返回。
3. **队列项尾簿记不在在途步骤内**：`RecordQueueHistory → QueueHistoryStore.Append`、`SaveQueue`、`RefreshStats/ApplyFilter`、`RefreshBackupList`、翻译后的 usage 设置保存等簿记/UI 刷新可能在暂停落点附近完成一次；但不会开始下一项翻译/回写/读项目，也不会再写游戏文件。若要求连历史 JSON 也严格冻结，可后续把 `Record` 纳入步骤，但会扩大改动面。
4. **仅覆盖队列路径**（`StartQueueAsync` 的 apply 项、自动回写、项目加载）；单项目 `RunTranslationAsync` 原有的批次门语义未改；`TrialAsync`、外部文件翻译、术语翻译/候选批量、本地实时翻译服务等未接暂停门的路径保持原状（见 H5 报告 §5）。
5. **`TranslationTaskGate.ActiveBatches` 现在同时包含非翻译在途步骤名额**：未改 `GTBox.Core` 源码/注释（写作用域外），但行为与「在途项计数」一致；普通翻译批次在途时不受影响（旧 53/53、h5 32/32 已覆盖）。
6. **未做强杀/断电/磁盘满场景**：停止只取消尚未放行的等待，不强行中止正在写盘；这与既有「写回不中断」安全取向一致。`F-21`（暂停自动落盘的未跟踪后台任务等）不在本任务范围。
7. **工作树中其他文件**（`tools/ui-lifecycle-regression/f23-f25-*` 等）是并行 UI 专项的产物，不属于本任务，本任务未触碰、未提交。未 commit/push/Release/签名/改版本号；未重建 Debug exe。
