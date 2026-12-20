# 翻译中心「重新翻译」后端证据（v1.87.19 / main 8154017 工作树）

日期：2026-12-21
范围：仅后端（ViewModel 重译流程 + TranslationService 最小绕过机制 + Release 隔离 harness + 本报告）。
不在范围/未改动：XAML、Shell、版本号、Release 签名/发布、真实 GTBox 数据、外网；不 commit/push。

---

## 1. 改动文件

| 文件 | 改动 |
|---|---|
| `src/GTBox.App/MainViewModel.Retranslate.cs`（新建） | `public partial class MainViewModel`：`RetranslateSegmentsAsync(...)`、运行报告 `TranslationRunReport`、诊断只读属性、备份/快照/清空/恢复/汇总辅助方法 |
| `src/GTBox.App/MainViewModel.cs`（最小改动） | 仅 `RunTranslationAsync`：新增可选参数 `bool skipConfirm = false, HashSet<string>? forceProviderSegmentIds = null, TranslationRunReport? report = null`；跳过确认、注入绕过集合、各结束分支写入 report；旧调用（2 参数）完全兼容 |
| `src/GTBox.Core/Translation/TranslationService.cs`（最小改动） | 新增 `public HashSet<string>? ForceProviderSegmentIds { get; set; }`；在 RunAsyncCore 的人工 TM `TryLookup` 与机翻缓存 `cache.TryGet` 读取前各加一个 `ForceProviderSegmentIds?.Contains(seg.Id) != true` 判断；Provider 成功后原有 `cache.Set(key, restored)` 原样保留 |
| `tools/quality-fixes-test/retranslate/`（新建） | `RetranslateTest.csproj`（只引用 Release 产物，不重建 Debug）、`Program.cs`（真实 `MainViewModel` + WPF Dispatcher + 仅回环 127.0.0.1 假 OpenAI provider + 独立临时 `GTBOX_DATA_DIR`）、`run.log`/`results.txt`/`selftest*.log` |
| `docs/evidence/retranslate-backend.md` | 本报告 |

说明：`ConstructivistShellWindow.xaml(.cs)` 的改动由主代理完成，未触碰；其时间戳早于本次 Release 构建，后端 harness/selftest 使用的 Release 产物已包含当时最新的 UI + 本后端。

---

## 2. 公开 API / 诊断属性

### 2.1 供 Shell 调用（签名保持任务约定）

```csharp
public async Task RetranslateSegmentsAsync(
    IReadOnlyCollection<Segment> requested,
    string scopeLabel = "当前筛选范围")
```

- `requested`：待重译的条目集合（可为当前筛选结果、整页、多选等）。方法内部只解析**当前 `Project` 内**的 live 条目（优先同一引用，其次按 `Id`），并按引用+`Id` 去重。
- `scopeLabel`：仅用于确认框/汇总文案的展示名，默认 `"当前筛选范围"`；空白回退默认值。
- 本方法内部已自行确认一次，Shell 不应再弹确认；可随时用现有 `StopCommand` 停止。

### 2.2 只读诊断属性（可选，测试/UI 状态提示用）

- `LastRetranslateEligibleCount`：本次去重后符合 `!Excluded && HasTranslation` 的条数。
- `LastRetranslateSkippedCount`：`requested` 中被跳过条数（未译/已排除/不在当前项目/重复）。
- `LastRetranslateBackupFileName`：本次生成的备份文件名（无则空串）。
- `LastRetranslateOutcome`：`completed` / `partial` / `canceled` / `budget` / `save-failed` / `error` / `clear-save-failed` / `no-eligible` / `empty` / `canceled-confirm` / `project-changed`。

### 2.3 TranslationService

```csharp
public HashSet<string>? ForceProviderSegmentIds { get; set; }
```

- 默认 `null`：TM / 机翻缓存读取逻辑与旧行为完全一致。
- 非空且包含 `seg.Id`：仅跳过该段的「人工 TM 命中」与「机翻缓存命中」两处读取（`preview=true` 本来就不读）；仍走 Provider 的正常分批、重试、回退链、术语保护/还原、控制码保护、usage 记账、checkpoint 保存。
- Provider 成功后仍执行原有 `if (!preview && settings.CacheEnabled) cache.Set(p.CacheKey, restored);`，新译文覆盖旧缓存键；对人工 TM 不做任何写入/删除。
- 未通过临时修改 `Settings.CacheEnabled` 等全局设置实现。

### 2.4 RunTranslationAsync（私有，兼容扩展）

```csharp
private async Task RunTranslationAsync(
    Func<Segment, bool> selector, string label,
    bool skipConfirm = false,
    HashSet<string>? forceProviderSegmentIds = null,
    TranslationRunReport? report = null)
```

- `skipConfirm=true` 时不弹原有的二次确认；旧调用不传时仍按原逻辑确认一次。
- `forceProviderSegmentIds` 非空时赋给本次 `TranslationService.ForceProviderSegmentIds`。
- `report` 由重译流程传入，记录 `Completed/Canceled/BudgetStopped/SaveFailed/Errored/Message`；旧调用不传无任何影响。
- 原有进度 `Progress<TranslationProgress>`、`AcquireBusy("翻译")`、`_cts`/Stop、预算检查、usage 入账、`RequestTranslationSave` checkpoint、`_lastTranslationCompleted`、失败提示与异常捕获语义全部保留。

---

## 3. 行为语义（对应任务 a–g）

1. **前置检查与范围过滤**
   - `Project is null` → `Ui.Info("请先选择游戏并提取文本，再进行重新翻译。")` 返回。
   - `Busy`（含任何具名租约）→ `Ui.Info("当前有任务正在进行，请等它结束或先停止后再重新翻译。")` 返回。
   - 调用现有 `PrepareTranslation()`（provider 存在/API Key/预算预检/源目标语言不同）；失败直接返回。
   - 空集合/无已译 → `Ui.Info` 并返回（不弹确认、不写任何东西），设置 `LastRetranslateOutcome` 与计数。
   - 仅处理当前 `Project.Segments` 内的 live 条目、`!Excluded && HasTranslation`、去重；未译、已排除、不在当前项目、重复项被跳过并计数。不修改这些条目的任何字段。
2. **一次确认**：`Ui.Confirm(message, "重新翻译")` 一次。文案含 `scopeLabel`、将重译 N 条、原文约字符数、跳过条数、先备份 `.bak-retranslate-yyyyMMdd-HHmmss` 并保存旧译文/失败快照、只改这批其他不动、强制走当前 Provider 并跳过旧 TM/机翻缓存（不修改人工 TM）、失败/停止时恢复旧译、可能消耗额度。取消 → 直接返回，内存/磁盘/缓存/备份均不变。
3. **备份 + 快照 + 清空保存**
   - 通过 `ProjectStore.PathFor(gameId)` 定位项目文件，复制为 `…project.json.bak-retranslate-yyyyMMdd-HHmmss`（沿用 Glossary 模式；`File.Copy(..., true)` 同秒同名覆盖；源文件不存在或复制异常只 `Log.Warn`，不阻断，内存快照兜底；汇总写明备份名或未生成备份）。
   - 对每个目标保存 `(Translated, Failed, Error)` 快照后临时清空 `Translated/Failed/Error`。
   - `await ProjectSaveQueue.Enqueue(projectAtStart, "retranslate-clear")`；若返回 false/异常：立即恢复所有目标旧 `Translated/Failed/Error`，尝试 `Enqueue(..., "retranslate-restore")` 落盘（失败如实 `Ui.Error`），`ApplyFilter/RefreshStats/RefreshProjectProgress/RefreshLanguageHistogram`，`StatusText`/`Ui.Error` 说明“清空保存失败、未调用翻译引擎、旧译文已恢复（/恢复结果保存失败）”，**不调用 Provider**。
4. **调用现有翻译流程**
   - `await RunTranslationAsync(seg => targetRefs.Contains(seg), $"重新翻译 {targets.Count} 条", skipConfirm: true, forceProviderSegmentIds: forceIds, report: runReport)`。
   - 目标清理后视为待译；绕过集合按目标 `Id` 传入；保留进度/停止/预算/usage/checkpoint 保存/错误捕获。
5. **返回后恢复（RunTranslationAsync 内部已捕获取消/失败/保存失败，不向外抛）**
   - 逐目标：`HasTranslation`（有新译）→ 保留新译；
   - 否则先记录本次 `Failed/Error`，恢复 `oldTranslated`：若本次 `Failed || Error 非空` → **保留本次 Failed/Error**（让用户看到失败且旧译文仍在）；否则（取消/未尝试/无新失败）→ 恢复 `oldFailed/oldError`（不把取消标成失败）。
   - 若 `restoredCount > 0`：`await ProjectSaveQueue.Enqueue(projectAtStart, "retranslate-restore")` 真正等待落盘；失败 `Log.Warn` + 末尾 `Ui.Error`，汇总明确写“恢复结果保存失败（旧译文已恢复到内存，磁盘可能未写入）”，绝不假称已保存。
   - 刷新：`ApplyFilter(); RefreshStats(); RefreshProjectProgress(); RefreshLanguageHistogram();`
   - 汇总写入 `StatusText` 并 `Ui.Info(summary)`：完成/停止/部分失败/保存失败状态、新译 X 条、保留旧译文 Y 条、本次失败数、原因（条目失败详情最多 3 个去重/截断、取消/预算/保存失败/异常）、恢复是否已保存、范围 `scopeLabel`、备份文件名。
6. **其他条目/人工 TM/缓存**
   - 非目标条目逐字段不变（含排除标志、失败状态、译文）。
   - 人工 TM 原条目不修改；目标成功后仍照常写机翻缓存覆盖旧键（遵循原 `Settings.CacheEnabled` 语义；`CacheEnabled=false` 时与原翻译一样不写缓存）。
7. **保存/并发/租约**
   - 确认后持有外层 `AcquireBusy("重新翻译")` 直到恢复与汇总结束（`RunTranslationAsync` 内层 `AcquireBusy("翻译")` 可重入）；进度/Stop 仍走现有 `_cts`。
   - 项目切换：确认后若 `Project` 已不是起始项目则取消；运行中项目被切走时仍对起始项目对象执行恢复并尝试保存，不修改新项目对象。

---

## 4. 测试

### 4.1 构建

```powershell
dotnet build src\GTBox.App\GTBox.App.csproj -c Release -v:m --nologo
# 42 个警告（均为既有），0 个错误

dotnet build tools\quality-fixes-test\retranslate\RetranslateTest.csproj -c Release -v:m --nologo
# 1 个警告（CS4014：测试用 _uiDispatcher.BeginInvoke 故意不等待），0 个错误
```

### 4.2 新 Release harness：39/39 PASS（EXIT=0）

命令：直接运行 `tools\quality-fixes-test\retranslate\bin\Release\net10.0-windows10.0.19041.0\RetranslateTest.exe`（输出保存于 `tools\quality-fixes-test\retranslate\run.log` 与 `results.txt`）。

覆盖矩阵：

| 测试节 | 覆盖点 | 结果 |
|---|---|---|
| A | 成功重译替换旧译文；只弹 1 次确认；绕过旧 cache（预置错译，请求体证实被送往 Provider）与旧人工 TM（预置错译，仍调用 Provider）；新译文覆盖缓存（内存+磁盘）；人工 TM 不变；未译/已排除/范围外/外部对象逐字段不变；eligible=3/skipped=4；`.bak-retranslate-yyyyMMdd-HHmmss` 备份与重译前磁盘字节一致；新译已保存；usage 入账；内存与磁盘逐字段一致 | 11/11 PASS |
| B | 无已译（仅未译/排除/外部）不弹确认不调 Provider；空范围；用户取消确认（1 次确认，无 Provider、无备份、内存/磁盘不变）；`Busy` 拒绝；释放租约后空闲无错误 | 5/5 PASS |
| C | Provider 500 失败：部分成功 f1 保留新译；失败 f2/f3 恢复旧译文并保留本次 `Failed=true` + `Error`（含 HTTP 500/FAKE_PROVIDER_DOWN）；非目标 f4 不变；磁盘与内存一致（失败状态+旧译文落盘）；备份仍在；汇总含“保留旧译文 2 条/本次失败 2 条/旧译文已恢复并保存/备份名” | 5/5 PASS |
| D | Stop 取消（请求 2 在途时 `StopCommand` 停止、请求 3 未发出）：已完成 c1 保留新译；未完成 c2/c3 恢复旧译且不标失败（`Failed=false, Error=""`）；磁盘一致；汇总含已取消/已完成部分保留/恢复已保存/备份名；释放空闲 | 5/5 PASS |
| E | 预算熔断（预算 50，首条 usage 165 后停止）：只 1 个请求；b1 新译保留、b2/b3 恢复旧译不标失败；usage 入账；汇总含预算停止/保留旧译/备份名；磁盘一致 | 4/4 PASS |
| F | 清空保存失败（加载后外部修改磁盘触发版本冲突）：不调用 Provider；内存旧译文/旧失败状态恢复；外部磁盘版本未被覆盖；`Ui.Error`/`StatusText` 如实报告保存失败与恢复保存失败；备份仍生成；空闲 | 5/5 PASS |
| G | 服务层回归：`ForceProviderSegmentIds=null` 时人工 TM 默认命中（不调 Provider，TmHitCount=1）、机翻缓存默认命中（0 请求）；强制时分别绕过旧 TM/旧缓存并调用 Provider；TM 条目保持不变；强制绕过缓存后成功后 `cache.Set` 覆盖旧键 | 4/4 PASS |

原始输出（`run.log` 关键原文）：

```text
翻译中心「重新翻译」后端 Release 隔离 harness  2026-12-21 03:59:13
隔离数据目录：C:\Users\Administrator\AppData\Local\Temp\gtbox-retranslate-17228-a6b7f3c7；仅回环 127.0.0.1:53438 假 Provider；不启动 GUI/不访问外网。

== A. 成功重译：只重译范围内已译条目、绕过旧 cache/旧 TM、其他不变、备份/摘要/磁盘一致 ==
[PASS] A1 只弹一次 Ui.Confirm，且文案包含范围/条数/备份/保存旧快照/跳过旧TM与机翻缓存/消耗额度 | confirms=1; msgLen=267
[PASS] A2 三条目标均被 Provider 重译为新译文且 Failed=false/Error 空 | a=【新译】原文A-缓存命中; b=【新译】原文B-TM命中; c=【新译】原文C-普通
[PASS] A3 旧机翻缓存与旧人工 TM 均被绕过：请求体确实包含 A（旧cache）与 B（旧TM）且包含 C，仅 3 条 | requests=1; texts=[原文A-缓存命中 | 原文B-TM命中 | 原文C-普通]
[PASS] A4 非目标逐字段不变：未译/排除(仍排除)/范围外/外部对象 均未被修改 | d=''; e='旧译E'/excluded=True; f='旧译F'; foreign='旧外译'
[PASS] A5 人工 TM 未被改写/删除：仍为预置错译；A/C 未被写入人工 TM | tmB=【旧人工TM错译】
[PASS] A6 成功译文照常写入机翻缓存并覆盖旧键（内存与磁盘缓存均为新译） | memA=【新译】原文A-缓存命中; diskA=【新译】原文A-缓存命中
[PASS] A7 统计保留：eligible=3、skipped=4（未译 1/排除 1/重复 1/外部 1） | eligible=3; skipped=4; outcome=completed
[PASS] A8 生成 .bak-retranslate-yyyyMMdd-HHmmss 备份，内容等于重译前磁盘字节；得到备份名 | rt-success.project.json.bak-retranslate-20261221-035914
[PASS] A9 汇总含完成/新译数/保留数/备份名，StatusText 与 Ui.Info 一致 | status=重新翻译完成：新译 3 条，保留旧译文 0 条；新译已保存；范围「当前筛选范围」；备份：rt-success.project.json.bak-retranslate-20261221-035914; infos=1; errors=0
[PASS] A10 usage 记账保留：本轮 token 已累加到 Settings 账本 | prompt=130; completion=65; requests=1
[PASS] A11 磁盘项目与内存逐字段一致（新译/未译/排除/范围外）且队列落盘成功 | 内存与磁盘逐字段一致; flush=True
...
== C. Provider 失败：部分成功保留新译，失败项恢复旧译文且保留本次 Failed/Error，磁盘一致 ==
[PASS] C2 成功项 f1 保留新译；失败项 f2/f3 恢复旧译文，同时保留本次 Failed=true 与非空 Error（含 HTTP 500/FAKE_PROVIDER_DOWN） | f2=(旧译2/True/接口请求失败（HTTP 500）：翻译服务暂时出错，请稍后重试。 服务返回：{"error":{"message":"F); f3=(旧译3/True)
...
== D. 停止/取消：已完成项保留新译，未尝试/未完成项恢复旧译文且不标失败，磁盘一致 ==
[PASS] D4 汇总为已停止（已取消，已完成部分保留）：新译 1 / 保留 2 / 旧译文已恢复并保存 / 备份名；Ui.Errors 为空 | outcome=canceled; status=重新翻译已停止（已取消，已完成部分保留）：新译 1 条，保留旧译文 2 条；原因：已取消/停止翻译；旧译文已恢复并保存；范围「取消部分范围」；备份：rt-cancel.project.json.bak-retranslate-20261221-035915
...
== F. 清空保存失败（外部修改导致版本冲突）：恢复内存旧值、不调用 Provider、不覆盖外部版本、如实报告保存失败 ==
[PASS] F1 清空保存失败即停止：未调用 Provider（0 请求），确认一次 | requests=0; confirms=1
[PASS] F2 内存旧译文/旧失败状态已恢复（x1=旧译1、x2=旧译2，Failed=false/Error 空） | x1=(旧译1/False); x2=(旧译2/False)
[PASS] F3 外部磁盘版本未被覆盖（仍为「外部进程译文」），未假称已保存 | disk0=外部进程译文
[PASS] F4 Ui.Error/StatusText 如实报告清空保存失败+旧译文已恢复+恢复结果保存失败；outcome=clear-save-failed | outcome=clear-save-failed; status=重新翻译已停止：清空旧译文后的保存失败或被外部版本冲突拒绝，未调用翻译引擎；旧译文已恢复。恢复结果保存失败，请检查磁盘/版本冲突。
[PASS] F5 备份仍生成且内容为外部磁盘版本；eligible=2；释放后恢复空闲 | backups=1; eligible=2; busy=False

== G. TranslationService 默认行为回归（ForceProviderSegmentIds=null 仍命中 TM/cache；强制时走 Provider 并覆盖旧 cache、不改 TM） ==
[PASS] G1 默认（ForceProviderSegmentIds=null）：人工 TM 照常命中，不调用 Provider、TmHitCount=1 | translated=【旧TM命中】; requests=0; tmHits=1
[PASS] G2 强制绕过旧人工 TM：仍调用 Provider 得到新译；TmHitCount=0；人工 TM 条目保持不变 | translated=【新译】TM强制绕过原文-回归; requests=1; tmHits=0; tm=【旧TM不应命中】
[PASS] G3 默认（ForceProviderSegmentIds=null）：机翻缓存照常命中，不调用 Provider | translated=【旧缓存命中】; requests=0
[PASS] G4 强制绕过旧机翻缓存：调用 Provider 得到新译，且成功后照常 cache.Set 覆盖旧键 | translated=【新译】缓存强制绕过原文-回归; requests=1; cache=【新译】缓存强制绕过原文-回归

汇总：PASS 39 / FAIL 0（共 39 项）
EXIT=0
```

完整 39 条原始输出见 `tools\quality-fixes-test\retranslate\results.txt`（UTF-8）与 `run.log`。

### 4.3 Release selftest：1399/1399 PASS（EXIT=0）

```powershell
$p = Start-Process -FilePath "…\src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe" `
  -ArgumentList '--selftest' -RedirectStandardOutput "…\tools\quality-fixes-test\retranslate\selftest.log" `
  -RedirectStandardError "…\tools\quality-fixes-test\retranslate\selftest.err" -PassThru -Wait
# EXIT=0
```

- `selftest.log` 中 `[PASS]` 计数 = **1399**，`[FAIL]` 计数 = **0**。
- 原文结尾：

```text
[PASS] P2-3 命令面板：上下移动索引夹在首尾，空列表返回 -1  — ok
========================================================================
结果：通过 1399 / 1399  ? 全部通过
· 已清理本次自测新建的 12 个项目文件

日志：E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\data\logs\selftest-20261221-040309.log
```

- 说明：原始 `selftest.log` 为控制台默认 ANSI(GBK) 编码，已另存 `selftest-utf8.log`（UTF-8）便于查阅；`selftest.err` 仅含 selftest 故意探测未知 native-memory 子命令的帮助文本（既有行为）。
- selftest 使用 Release 目录下 `selftest-work` 隔离工作目录，不读写真实 GTBox 数据。

---

## 5. 未验证项 / 限制

**未验证（交由主代理/后续）**
- Shell UI 的按钮接线、Command、真实窗口显示、确认框/摘要展示、UIA 自动化（由主代理完成；本后端只保证公开签名和 `StatusText`/`Ui.Info`/`Ui.Error` 文案）。
- 真实第三方 Provider（OpenAI 兼容/DeepSeek 等）与外网请求：按约束仅使用回环 127.0.0.1 假 Provider。
- 真实大型项目（数万条）上的耗时/内存/UI 卡顿，以及真实用户中途切换游戏/关闭窗口等交互。
- 手动暂停/继续（TaskControl 暂停门）与重新翻译组合：流程复用现有 `RunTranslationAsync`/`BeginTaskControl`，未在本次 harness 中单独覆盖暂停态；暂停时通过 `RequestTranslationSave` 保存已译结果，恢复/取消后本流程仍会在返回时恢复未完成项。

**已知限制/设计取舍**
- 备份文件名与 Glossary 现有实现一致按秒生成，`File.Copy(..., true)`；同一秒内对同一项目再次重译会覆盖同名 `.bak-retranslate-*` 备份。
- 备份失败（项目尚未有磁盘文件或 IO 异常）不阻断重译；只在内存快照兜底、`Log.Warn`，汇总显示“未生成项目备份文件”。
- 清空保存失败后的恢复保存若再次失败（如持续版本冲突），内存已恢复旧译文但磁盘无法写入，由 `Ui.Error`/报告如实提示；不修改外部磁盘版本。
- 绕过只针对 TM 与机翻缓存的**读取**；Provider 成功后机翻缓存写入仍受现有 `Settings.CacheEnabled` 开关约束（`CacheEnabled=false` 时与原翻译一样不写缓存）；人工 TM 永不改写。
- 旧失败条目若本次成功重译，新成功会清除其 `Failed/Error`（与正常翻译一致）；旧失败条目若本次被取消/未尝试，则保持原 `oldFailed/oldError`。
- 运行中 `Project` 被切走属于防御路径：仍对起始项目恢复并尝试落盘，不触碰新项目；正常 UI 流程由外层 Busy 租约阻止切换。
- 汇总中的条目失败详情每条最多 80 字符、最多 3 条去重（完整错误仍保留在 `Segment.Error` 与日志中）。
