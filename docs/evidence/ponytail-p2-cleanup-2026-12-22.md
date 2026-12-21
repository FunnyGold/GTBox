# ponytail-review P2 小修证据（1.87.29 工作树 / task-128）

> 子任务：`ponytail-p2-cleanup-dev`。全程简体中文；代码、标识符、命令、日志原文除外。已加载并遵循 `ponytail`（full：最小完整改动、读调用方、必要自检、`shortcut:` 注释）。**未 commit / push / Release / 签名 / 改版本号 / 联网；未碰 H 真实数据；真实样本只读、运行副本均在仓库外隔离目录。**
>
> 工作副本 `E:\Downloads\DeepSeek\GTBox`，起始 HEAD `577b114`（1.87.29）；共享树有其他 agent 并行改动（UnityAdapter/NativeEmbedSession/experimental 等）不在本任务写集，未触碰或回滚。写集：`XUnityBackendServer.cs`、`GodotAdapter.cs`、`GenericAdapter.cs`、`IEngineAdapter.cs`（经 lead 在 06:32/06:46 消息明确授权加入 .md 文案清理）、`SelfTest.XUnity.cs`、`SelfTest.cs`、新增 `SelfTest.GodotStats.cs`、`tools\ponytail-p2-cleanup\`、本报告。`GodotRunCopy.cs` 无需改动：其只消费 `stats.FilledTotal`，会自动继承修复后的口径。
>
> 隔离根 `WORK = E:\Downloads\DeepSeek\gtbox-compat-20261221\ponytail-p2-cleanup\`；历史基线根 `BASE = E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-runcopy\`。

## 0. 结论

| 项 | 结论 | 关键实测 |
|---|---|---|
| ① XUnity 历史队列 | **已修**：`_hitHistory/_missHistory` 各限 512 条、超出丢最旧；单锁保证并发严格不越界；`LastHit`/`Hits`/`Misses`/`TryTake` 逐条语义不变 | 初始 5 请求 `Hits=2 Misses=3 queuedHits=2 queuedMisses=3`；+200 未命中 `Misses=203 queuedMisses=203`；总 1000 未命中 `queuedMisses=512`；1000 命中 `queuedHits=512`；并发 1024 未命中 `queuedMisses=512`；实际 CLI `--once` 400 请求输出 200+200 条逐条日志、exit 0 |
| ② Godot `Excluded` 统计/写回 | **已修**：写入候选 `allGroups/i18nSegs` 过滤 `Excluded`；`FilledTotal/FilledByExt/UnsafeFilledByExt/原因` 不计 Excluded，另计 `ExcludedFilled/ExcludedUnsafeFilled` 并单独告警；`AllByExt/UnsafeAllByExt/覆盖总量` 继续含全部条目 | 三份真实样本只读预览 + 历史元数据断言全 PASS、样本哈希不变：Mobhent `8849/8693/7987/706/46文件`、Sachiko `1179/1179/657/522/8文件`、BDCC `46801/210/210/0/1文件`。合成真实落盘 run-copy（2 条 Excluded 已填 + 1 条正常）：`filled=1 written=1 skipped=0 totalEntries=3`，排除文件/i18n 保持原文 |
| ③ Generic `.md` 死扩展 | **已清**：`GenericTextFilter.Extensions` 移除 `.md`，用户可见能力文案去掉 `/MD`；保留 `LooksLikeDocumentFile` 对 `.md` 直接调用仍判文档（不再被通用扫描枚举） | 夹具新增非噪声 `dialogue/story.md` 仍不产出条目；扩展仅 `.json,.txt,.csv,.ks`；`EngineCatalog.Get("generic").Note` 与提取警告不再宣称 MD |
| 回归 | **全绿** | Core/App Debug 构建 0 错误；隔离完整 `--selftest` **1478/1478 全部通过**（共享树含并行任务新增；本任务新增 3 条断言均 PASS）；独立 harness 全部 exit 0；`check_samples.py` 全 PASS |

## 1. ① XUnityBackendServer 历史队列有界

### 1.1 调用方/范围

- 全仓 grep：`TryTakeHit/TryTakeMiss` 仅 `src\GTBox.Core\CommandLine\XunityServeCommand.cs` L112–119 drain；GUI `RuntimeTranslationPrep.cs` L132 创建 server 后不消费。旧 `ConcurrentQueue` 无界，GUI 长会话单调增长（review 已实测 200 未命中后 queuedMisses=203）。
- 本次不改 CLI 调用方（行为/输出格式不变），在共享后端根因处收口。

### 1.2 修改（`src\GTBox.Core\Runtime\XUnityBackendServer.cs`）

- L33：`private const int MaxHistoryLength = 512;`，`_historyGate` 单锁 + `Queue<T>` 替换原 `ConcurrentQueue<T>`；`TryTakeHit/TryTakeMiss` 持同一锁出队（空队列仍 `false`，FIFO）。
- L53–59：`EnqueueBounded<T>` 在锁内 `if (history.Count >= 512) history.TryDequeue(out _); history.Enqueue(item);`，因此生产者并发也不会瞬时/最终超过 512。
- L290/L296：命中/未命中分别调用 `EnqueueBounded`；`Interlocked.Increment(ref _hits/_misses)`、`LastHit=(key2,found)` 未改；无 key 的未命中仍只增 `Misses` 不入队。
- 保留 code comment：`// shortcut: history is diagnostics-only and keeps the latest 512 entries per queue; upgrade to a sink if full-session replay is required.`（ponytail 要求）。
- 删掉不再使用的 `using System.Collections.Concurrent;`。

### 1.3 实测（`WORK\logs\harness-xunity.log`，工具 `tools\ponytail-p2-cleanup\harness` 的 `xunity`/`cli-once`）

```
[XUnity] 初始5请求: Hits=2 Misses=3 queuedHits=2 queuedMisses=3 LastHit=(Line 1, 译文1)
[XUnity] 再200未命中: Hits=2 Misses=203 queuedHits=2 queuedMisses=203
[XUnity] 总1000未命中: Hits=2 Misses=1000 queuedHits=2 queuedMisses=512 窗口首=Overflow miss 285 窗口尾=Overflow miss 796 drained=512
[XUnity] 1000命中: Hits=1000 Misses=0 queuedHits=512 LastHit=(Line 1, 译文1) 窗口首=(Line 0, 译文0) 窗口尾=(Line 1, 译文1) drained=512
[XUnity] CLI drain模拟: 1000请求(500命中/500未命中) -> 逐条可取 500+500 条; Hits=500 Misses=500; 取后空=0/0
[XUnity] 并发1024未命中: Misses=1024 queuedMisses=512 (<=512)
```

- 初始 5 次完全复现 review：2 命中（`Line 1`）+3 未命中，队列 2/3，`LastHit` 正确；再加 200 未命中后 `Misses=203 queuedMisses=203`（203≤512，未到上限故不丢）。
- 总 1000 未命中后队列=512，保留的 FIFO 尾窗口首=`Overflow miss 285`、尾=`Overflow miss 796`；逐条 drain 512 条后 `TryTakeMiss` 为空。1000 命中同理保留最新 512，`LastHit=(Line 1,译文1)`，取空后 `false`。累计 Hits/Misses 始终为精确总数（2/1000、1000/0）。
- 并发：16 worker ×64 未命中（8 路并发客户端）后 `Misses=1024 queuedMisses=512`。
- **实际 CLI `--once` 实跑**（`WORK\logs\harness-cli-once.log`）：用隔离 `GTBOX_DATA_DIR` 保存 2 条 Unity 测试项目，后台调用真实 `XunityServeCommand.Run("--game ... --port ... --once")`，在启动信号后 8 worker 各发 50 请求=400（200 命中+200 未命中）。结果 `exit=0`、命中行 `200`、未命中行 `200`、结尾 `结束：命中 200 次，未命中 200 次。`；样本输出：
  - `命中 Line 0  →  译文0   [200/200]`
  - `未命中 CLI miss 7-1`
  CLI 源码未改。
- 自测新增（`SelfTest.XUnity.cs`）：启动独立 server，520 命中+520 未命中不消费，分别 drain 恰 512 条，首条为第 8 条（丢最旧 8 条）、末条为第 519 条；总计数 520/520，`LastHit` 最新，取空后 `TryTake*` 为 false。旧“多条命中逐条入历史”“未命中 200 返回原文仍计 Misses”断言继续通过。

### 1.4 已知限制（如实）

- 每队列 512 是诊断历史的硬上限；CLI 每 500ms drain 一次，正常速率下逐条全量。**若单个 500ms 窗口内同一类事件超过 512 条，最旧的会被丢弃、不会出现在逐条日志里**；`LastHit`、`Hits/Misses` 累计统计不受影响。这是任务允许的“512 丢最旧”最小方案；若以后需要完整回放会话日志，应改为持久 sink/显式 opt-in 流（代码 `shortcut:` 已注明）。

## 2. ② Godot Excluded 不计入 FilledTotal 且不写入

### 2.1 根因与真实项目边界

- `GodotAdapter.ApplyCore` 原 `allGroups`（L619）与 `i18nSegs`（L674）只过滤 `HasTranslation && Original != Translated`，未过滤 `Segment.Excluded`，所以带译文且被排除的段仍会进入写回；新统计遍历所有 `HasTranslation` 的段也把 Excluded 计入 `FilledTotal/FilledByExt/UnsafeFilledByExt`，甚至加“未写入原因”。
- 只读核对三份隔离项目 JSON（`BASE\data-*\projects\*.project.json`）：
  - **Mobhent**：total 8849，`Excluded=156`（全部未译，已填中的 Excluded=0），已填 8693，分布 `.json 8693 + .gdc 156`。
  - **BDCC**：total 46801，`Excluded=46591`（全部 `.tscn 42057 + .txt 4534` 等未译，已填中的 Excluded=0），分布 `.tscn 40840 + .txt 4534 + .tres 1217 + .json 210`。
  - **Sachiko**：total 1179，`Excluded=0`，已填 1179，分布 `.json 1152 + .gdc 24 + .res 3`。
- 因此 **`AllByExt/UnsafeAllByExt` 必须继续统计全部条目（含 Excluded 未译）**，否则 BDCC 46801、Mobhent 8849 及既有“还有多少未译/非白名单”覆盖告警会被破坏；只让 `FilledTotal/写入候选` 排除 Excluded，并另记被排除的已填条数用于如实告警。

### 2.2 修改（`src\GTBox.Core\Engines\GodotAdapter.cs`）

- `GodotPatchStats`：更新 `FilledTotal/FilledByExt/UnsafeFilledByExt` 注释为“未排除且已填”；新增 `ExcludedFilled`（已填但被排除、不写入不计入 Filled）与 `ExcludedUnsafeFilled`（其中非安全白名单 pck 的条数）。`AllByExt/UnsafeAllByExt` 注释仍是全部条目（含未翻译/排除）。
- 写回过滤：`allGroups`（L624）加 `!s.Excluded`；`i18nSegs`（L686）加 `!s.Excluded`。安全文本模式与全量模式共用 `allGroups`；i18n 合并/新建路径同样不再改 Excluded。
- 统计循环（L626 起）：`AllByExt`、`UnsafeAllByExt` 仍先对所有段累加；`!seg.HasTranslation` 跳过；若 `seg.Excluded` 则 `ExcludedFilled++`（pck 非安全再加 `ExcludedUnsafeFilled++`）后 `continue`，不进 `FilledTotal/FilledByExt/UnsafeFilledByExt`，也不加未写入原因。非排除段原逻辑不变。
- `AddCoverageWarnings`（L1043 起）：
  - 主对账仍是 `已填译文 F 条：实际写入 W 条，跳过/未匹配 F-W 条（原因…）`；仅当 `ExcludedFilled>0` 追加一条 `已排除 N 条已填译文（不写入、不计入已填统计）。`（真实三样本 ExcludedFilled=0，不改变其告警数字/文案）。
  - 最后一条“项目共 T 条…”的 `unfilled` 改为 `max(0, total - FilledTotal - ExcludedFilled)`，`untranslatedUnsafe` 再减 `ExcludedUnsafeFilled`，避免把“已填但被排除”误报成尚未翻译；对 Excluded 未译的真实样本保持原覆盖口径和数字。
- `GodotRunCopy.Build` 继续用 `stats.FilledTotal` 生成 `FilledTranslations/WrittenTranslations/SkippedOrUnmatched` 与返回文案，无需改代码；Excluded 已填不再混入 skipped 或导致误写。

### 2.3 真实三样本只读核对（`WORK\logs\preview-*.log`、`check-samples.log`）

方式：独立 harness 读取隔离项目 JSON，对只读样本 exe/同目录 pck 调用 `ApplyCore(PreviewOnly=true, CreateBackup=false, mergeI18nInPlace=true, safeTextOnly=true, statsArg=stats)`；`PreviewOnly` 不执行备份/Build/写盘，前后 SHA-256 相同（`sampleHashesUnchanged=True`）。`Committed=false` 是只读预览的预期（未提交），`Stats.Written/ValuesChanged/FilesChanged` 为预览计算结果。

`python -X utf8 tools\ponytail-p2-cleanup\check_samples.py --baseline-root BASE --logs-dir WORK\logs` 输出：

```
PASS Mobhent: total=8849 excluded=156 excludedFilled=0 FilledTotal=8693 Written=7987 skipped=706 files=46 AllByExt={'.gdc': 156, '.json': 8693} hashesUnchanged=True
PASS Sachiko: total=1179 excluded=0 excludedFilled=0 FilledTotal=1179 Written=657 skipped=522 files=8 AllByExt={'.gdc': 24, '.json': 1152, '.res': 3} hashesUnchanged=True
PASS BDCC: total=46801 excluded=46591 excludedFilled=0 FilledTotal=210 Written=210 skipped=0 files=1 AllByExt={'.json': 210, '.tres': 1217, '.tscn': 40840, '.txt': 4534} hashesUnchanged=True
ALL PASS: 3 份真实项目与历史基线、修复后只读预览统计一致。
```

断言脚本同时逐项核对：项目只读重算（Total/Excluded/ExcludedFilled/Filled/扩展分布）== 历史隔离 `gtbox-run-copy.json` 的 `FilledTranslations/WrittenTranslations/SkippedOrUnmatched/ProjectEntriesTotal/ProjectEntriesByExt/UnwrittenByReason/ValuesChanged/FilesChanged` == 修复后预览 stats/ValuesChanged/FilesChanged。对应历史基线文件为 `BASE\data-{mobhent,sachiko,bdcc}\projects\*.project.json` 与 `BASE\data-*\godot-run\*\gtbox-run-copy.json`，未写这些数据。三份历史日志/元数据原本记录的核心数不变：
- **Mobhent**：已填 8693 / 写 7987 / 跳过未匹配 706 / 46 文件。
- **Sachiko**：1179 / 657 / 522 / 8 文件；未写入原因 495 未匹配 + 27 非白名单（`.gdc 24 + .res 3`）。
- **BDCC**：项目 46801 / 已填 210 / 写 210 / 跳过 0 / 1 文件；46591 条未译且 `Excluded=true` 仍完整计入 `AllByExt` 与覆盖告警。

> 说明：`PreviewOnly` 在 pending 非空时于 `AddCoverageWarnings` 调用前返回，所以预览日志的 `warnings` 只含逐条预览提示、不含覆盖汇总告警；因此真实样本的覆盖告警数字由 `stats`+历史元数据核对，**告警文字/新增“已排除 N 条”分支**由下列合成真实落盘验证和自测验证。未对真实大包重跑会落盘/启动的 run-copy（避免写入大副本与超时），也没有更改原件。

### 2.4 合成真实落盘与自测

- `SelfTest.GodotStats.cs`（新 1 条断言，已注册到 `SelfTest.cs`）：合成 PCK 含 `keep.json`（正常译 1）、`excluded.json`（已译但排除）、`same.json`（非排除但同原文）、`secret.tscn`（非白名单安全类型但已译排除）、`empty.tscn`（排除未译）、`i18n/en.json`（已译排除）。结果全 PASS：
  - `patch.ValuesChanged=1 FilesChanged=1 stats.Committed=true stats.Written=1 stats.FilledTotal=2 stats.SameAsOriginal=1 stats.ExcludedFilled=3 stats.ExcludedUnsafeFilled=1`；
  - `AllByExt={.json:3,.tscn:2,i18n/*.json:1}` 共 6；`FilledByExt={.json:2}` 共 2；`WrittenByExt={.json:1}` 共 1；`UnsafeAllByExt={.tscn:2}`、`UnsafeFilledByExt` 空；未写入原因仅“译文与原文相同”1；
  - 实际 PCK 回读：`keep.json` 写入“你好”；`excluded.json` 仍为 `{"Secret":"Secret"}`、`secret.tscn`/`empty.tscn` 未改、`i18n/en.json` 仍 `{"Hello":"Hello"}`、未生成 `i18n/zh_CN.json`；
  - 告警包含 `已填译文 2 条：实际写入 1 条，跳过/未匹配 1 条（译文与原文相同（无需写入） 1 条）。`、`已排除 3 条已填译文（不写入、不计入已填统计）。`，最后一条为 `项目共 6 条，只有 2 条已填译文，其余 1 条尚未翻译（不写入）`（未把 3 条已填排除误当未译）。
- 独立 harness `godot-runcopy-synthetic`（`WORK\logs\harness-godot-runcopy.log`，使用真实 `GodotRunCopy.Build` 写到隔离 `WORK\work-synthetic\data\godot-run\...`）：PCK 含正常 `keep.json` + 排除已填 `excluded.json`/`i18n/en.json`。`ok=True filled=1 written=1 skipped=0 totalEntries=3`，meta `ProjectEntriesByExt={".json":2,"i18n/*.json":1}`、`UnwrittenByReason={}`；副本中 `keep.json={"你好":"你好"}`、`excluded.json={"Secret":"Secret"}`、`i18n/en.json={"Bye":"Bye"}`、无 `zh_CN.json`；进度/告警含 `已排除 2 条已填译文（不写入、不计入已填统计）。`；返回文案含 `已填译文 1 条、实际写入 1 条、跳过/未匹配 0 条`。

## 3. ③ Generic `.md` 死扩展清理

- 事实核对：`GenericTextFilter` 实际合并在 `src\GTBox.Core\Engines\GenericAdapter.cs`（原 `GenericTextFilter.cs` 不存在）；`Extensions` 原含 `.md`，但 `LooksLikeDocumentFile` 对 `.md` 一律 `return true`，提取阶段永远跳过，`.md` 不可能产出译文/回写条目。经 lead 授权后只做本项清理，不改提取/过滤的其他逻辑。
- 修改：
  - `GenericAdapter.cs` L310：`Extensions = { ".json", ".txt", ".csv", ".ks" }`（删除 `.md`）。
  - `GenericAdapter.cs` L10 XML 注释、L94 警告文案：去掉 `/ MD`、`/MD`，不再把 `.md` 宣传为可扫描正文。
  - `IEngineAdapter.cs` L40 `LimitedGenericNote`、L63 `EngineCatalog` 的 generic `Note`：去掉 `/MD`（其余说明未动）；`SelfTest.cs` 中能力展示断言继续通过。
  - 保留 `LooksLikeDocumentFile` 的 `ext == ".md" return true` 作为公共辅助方法直接调用时的保守判定；由于 `.md` 不在 `Extensions`，`EnumerateFiles`/`IsAllowedFile` 不再枚举它，不再把 Markdown 计入 `SkippedNoise`（此前也是读入后跳过），提取条目/文件数不变。
- 测试：`SelfTest.cs` 通用夹具新增 `dialogue/story.md`（非 README/噪声名的普通 Markdown 正文）；新增断言 `Extensions` 无 `.md`、`IsAllowedFile("dialogue/story.md")==false`、结果文件无 `.md`、提取警告与 `generic.Note` 不含 `MD`。原 4 文件/15 条、噪声 0 泄漏、回写只改真实对白 JSON 等全部继续通过。

## 4. 构建、自测与证据索引

- `dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug --nologo -v:minimal`：成功，0 警告 0 错误。
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --nologo -v:minimal`：成功，0 错误（原有包/异步/WinForms 相关警告仍在；沿用既有 `WebClient` 测试写法增加一条 SYSLIB0014 警告，无新增错误）。App 输出 `GTBox.dll` 由 App 项目生成。
- 完整隔离自测（`GTBOX_DATA_DIR=WORK\selftest-data`，`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe --selftest`）：`SELFTEST_EXIT=0`；日志 `WORK\selftest-data\logs\selftest-20261222-063756.log` 尾部：
  ```
  结果：通过 1478 / 1478  ✔ 全部通过
  ```
  新增 3 条均 PASS：`XUnity 后端：不消费的命中/未命中历史各限 512 条、保留最新且累计统计不变 — hits=520 misses=520 keptHits=512 keptMisses=512`；`通用过滤：.md 不再是通用扫描扩展名（不枚举、不产出条目、文案不虚报） — .json,.txt,.csv,.ks`；`Godot 统计：Excluded 已填译文不写入、不计入 FilledTotal/Written，但保留在覆盖总量 — filled=2 written=1 excludedFilled=3 excludedUnsafe=1 values=1 ...`。1478 是本任务运行当时的共享树总数（含其他并行 agent 的新增自测；起始 review 基线约 1468），不把并行增量归因于本任务。
- 独立 harness 构建：`dotnet build tools\ponytail-p2-cleanup\harness\PonytailP2Cleanup.csproj -c Debug` 0 错误；`xunity`、`cli-once`、`godot-runcopy-synthetic`、三组 `godot-preview` 全部 exit 0；`check_samples.py` exit 0。
- 证据文件（仓库外，未入库）：`WORK\logs\harness-xunity.log`、`harness-cli-once.log`、`harness-godot-runcopy.log`、`preview-{mobhent,sachiko,bdcc}.log`、`check-samples.log`；自测原始日志 `WORK\selftest-data\logs\selftest-20261222-063756.log`；合成 run-copy 元数据 `WORK\work-synthetic\data\godot-run\p2-godot-stats\gtbox-run-copy.json`。全部隔离，未修改真实样本/历史项目/历史元数据。
- 工具源码（仓库内）：`tools\ponytail-p2-cleanup\README.md`、`harness\PonytailP2Cleanup.csproj`、`harness\Program.cs`、`check_samples.py`。

## 5. 边界、未做项与残余风险

1. 真实样本只做只读预览与历史元数据/日志对账，未重新落盘/启动 Mobhent/Sachiko/BDCC 的真实 run-copy；实际落盘的统计/告警分支由合成 run-copy 与自测覆盖。`PreviewOnly` 不生成 `AddCoverageWarnings` 文案，真实样本的告警文本未逐字重放，但其数字来源与旧一致且新增分支仅在 `ExcludedFilled>0` 触发（三样本均为 0）。
2. 历史队列上限 512 的最旧丢弃只影响**单轮 CLI drain 窗口内超过 512 条的逐条事件日志**；累计 Hits/Misses 与 LastHit 不丢。若需“所有会话事件绝不丢”的记录，需要另做持久 sink/opt-in，不在本次最小修复内。
3. 未改其他引擎、版本号、`.md` 过滤的其他逻辑、未 commit/push/Release/签名、不联网、未碰 H 真实数据。
