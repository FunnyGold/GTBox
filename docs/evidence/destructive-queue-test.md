# 破坏性回归B：翻译地图 / 队列 / 停止 / 整包翻译 实测报告

- 时间：2026-12-19 14:08–14:10（Asia/Shanghai），GTBox 1.85.41，HEAD `b03dfba`
- 角色：子智能体 `destructive-queue-test`（task-25）
- 结论：**核心链路实测通过（真实命令 + 真实 HTTP 到本地假 OpenAI-compatible 服务 + 隔离真实 MV 游戏副本），61 PASS / 3 FAIL；3 个 FAIL 中 2 个暴露一个低危状态文案覆盖问题（未修），1 个是 harness 断言写错（产品行为正常）。未发现阻断队列/停止/整包的致命缺陷。**
- 范围限制：这是**进程内核心驱动**的真实运行（真实 `MainViewModel` 实例、与 UI 按钮绑定的同一批 `ICommand`、WPF STA 线程 + `DispatcherSynchronizationContext` + 真实 `DispatcherTimer` 采样），**不是可见窗口上的鼠标点击/UIA**；UI 接线与视觉由主代理/其他子智能体覆盖。全程未改任何 `src` 后端、XAML、Shell、版本号；未提交、未推送、未签名。

## 1. 隔离与安全

| 项 | 值 |
|---|---|
| 隔离根目录 | `E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-queue\` |
| 隔离 `GTBOX_DATA_DIR` | `...\destructive-queue\data\`（运行时校验 `AppPaths.DataDir` 完全一致，否则拒绝运行） |
| 隔离游戏副本 | `...\destructive-queue\game\A Nursery Tale Story\`：从 `E:\Other\Game\RPG\[RPG.AI汉化] 一个童谣故事 A Nursery Tale Story\A Nursery Tale Story` robocopy `/E`，2242 个文件、865.8 MB；原目录只读未写入 |
| 设置来源 | 复制既有隔离样本 `gtbox-audit-20261218\p2-real-samples\data-mv\settings.json`，其中全部 provider 的 `ApiKey` 原本即为空；仅将 `openai` 的 BaseUrl 改为 `http://127.0.0.1:18841/v1`、ApiKey 填**占位假 key** `sk-local-fake-not-a-secret`、Model=`fake-local-model`；`ProviderId=openai`、`CacheEnabled=false`、`UseGlossary=false`、`AutoScanGlossary=false`、`AutoApplyAfterQueue=false`(自动回写场景临时开)、`SourceLang=ja`、`TargetLang=zh-CN`、`BatchOverride=16`、`ContextScope=file` |
| 真实密钥 | **未读取、未复制、未打印任何真实 API Key**；请求日志只记录 `hasFakeBearer` 布尔和 scheme，不记录 Authorization 值 |
| 假服务 | `tools\destructive-queue-test\Harness\Program.cs` 内 `FakeOpenAiServer`（`HttpListener`，仅绑定 `127.0.0.1:18841`）：`POST /v1/chat/completions`，解析 user 消息末尾“待翻译数组 JSON”，返回 `choices[0].message.content = JSON([ "【译】"+原文 ... ])` 与 `usage{prompt,completion,total}`；可设 `DelayMs` 模拟长请求，并统计客户端断开。**无任何外网访问** |
| 证据归档 | `tools\destructive-queue-test\evidence\run-full.log`（完整输出）、`probe.log`、`requests-summary.jsonl`（91 条请求/响应事件，含调用文本，请勿公开传播）；运行目录原证据 `destructive-queue\evidence-140908\`、`evidence-140847\`（probe） |
| harness | `tools\destructive-queue-test\Harness\DqHarness.csproj` + `Program.cs`，引用当时最新 Debug 构建 `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.dll`/`GTBox.Core.dll`（构建时间 13:32，晚于所有主源码改动） |

## 2. 测试数据基线

- 提取（`ExtractCommand` 真实执行，probe 运行）：耗时 1150 ms，扫描 92 个数据文件，得到 **3401 条**文本（对白 2569、选项 32、名称/说明 800），合并 3212 条重复句。
- 地图：`Maps` 从 `MapInfos.json` 加载 **80 张**；有文本的 55 张，初始待译 **1224 条**（55 张均有待译）。
- 初始项目文件：`data\projects\dq-nursery-20261219.project.json`，1,333,469 字节，sha256 `abe8bf6c47252e72ec187949365c2be68533acdba3a2c9b2dcbfad226859be4b`。
- 全流程 `all` 运行 14:09:08 启动，承接 probe 已提取的同一项目（“已有项目：3401 条，跳过提取”），以保持真实 3401 条项目结构。

## 3. 场景与结果（按执行顺序）

### 3.1 只翻当前地图 `TranslateMapCommand`（地图 11，待译 84/84）— 通过（附带 1 个观察）

| 指标 | 实测 |
|---|---|
| 确认框 | 出现 1 次 `TranslateMapAsync` 的确认（由 `IUiService.Confirm` 自动确认并记录） |
| 耗时 / HTTP 请求 | 765 ms / **1 个请求**（84 条一次发给假服务，size=84，usage prompt 1020 / completion 510 / total 1530） |
| 变更范围 | 待译 84→0；本次新译条目 84 条，**全部且仅在 Map011.json**；其他地图无新增译文 |
| 译文抽样 | `events[2].pages[4].list[7].parameters[0] => 【译】（阿德乔在这里。该怎么办呢・・・？）`，来自假服务 |
| 游戏文件 | `www\data\Map011.json` sha256 前后未变（本场景只翻不写回） |
| 项目落盘 | project 文件 sha256 改变；`ProjectStore.Load(gid)` 重新读盘可见 Map011 译文 |
| UI 恢复 | `Busy=false`、`BusyOwners=[]`、`TranslateMapCommand.CanExecute=true` |
| **FAIL / 观察** | `vm.StatusText` 最终为 **“列表只显示前 3000 条，请用搜索缩小范围”**，而不是 RunTranslationAsync 曾设置的“翻译完成：…”；原因是 3401 条项目触发 `ApplyFilter()` 的列表截断提示，覆盖了最终状态。**低危显示缺陷，未修**（见 §4） |

### 3.2 加入当前地图 → 开始队列（地图 34，待译 92/92）— 通过

| 指标 | 实测 |
|---|---|
| 清空后 | 队列空，`QueueSummaryText="空 · 在下方「翻译队列」里加入地图后再执行"` |
| `EnqueueCurrentCommand` | 1 项：`A Nursery Tale Story · 当前地图 · 翻译（1 张）`，`Status=待处理`，`Mode=translate`，`MapIds=[34]`，`StatusText="已加入队列：当前地图（1 张）"`，`QueueSummaryText="1 项待执行（共 1 项）"` |
| 持久化 | `data\queue.json` 生成，`QueueStore.Load()` 可读回同一项 |
| `StartQueueCommand` | 可执行；执行耗时 723 ms，**1 个 HTTP 请求**（92 条，usage 1530） |
| 条目最终状态 | `完成（92 条已译） · Token 本轮 1,530（输入 1,020 / 输出 510，1 次带 usage） · 累计 2,940 tokens（2 次带 usage）`；`Done=92/92`、`Total=92`；地图 34 待译 0 |
| UI 状态 | `vm.StatusText="队列执行完成"`、`Busy=false`、`BusyOwners=[]`；之后 `StartQueueCommand.CanExecute=false`（无待处理），摘要 `0 项待执行（共 1 项）` |
| 队列历史 | `QueueHistory[0].Source=queue`、`Mode=translate`、`Result` 与条目最终状态一致 |
| 项目落盘 | `ProjectStore.Load` 可见 Map034 译文 |

### 3.3 连翻 3 张：入队（`EnqueueRangeCommand`）→ 重复加入拒绝 → 开始队列 — 通过

| 指标 | 实测 |
|---|---|
| 批次设置 | `MapBatchCountIndex=1`，`MapBatchCountText="连翻 3 张"`；选中地图 7 |
| 入队 | `Label="地图 7 起 3 张"`，`MapIds=[7,8,9]`，`Status=待处理` |
| 重复入队 | 再次执行同命令：队列仍为 1 项（1→1），`StatusText="队列里已有相同的任务"`（未提示地重复入队） |
| 执行 | 耗时 464 ms，**3 个 HTTP 请求**（count 分别 4/1/2 条，对应三张地图），`item.Status=完成（7 条已译） · Token 本轮 555（输入 370 / 输出 185，3 次带 usage） · 累计 3,495 tokens（5 次带 usage）`，`Done=7/7`、`Total=7` |
| 结果 | 地图 7/8/9 待译各清零；`vm.StatusText="队列执行完成"`、`Busy=false`；`QueueHistory` 新增 3 条（每张地图一条，`Source=queue`），总历史 4 条 |
| 备注 | `Done=Total=7` 是去重合并后的项目条目数；回写时一处译文会写入多个重复出现位置 |

### 3.4 全部加入 / 加入回写当前：入队与持久化（**未执行全部地图翻译**）— 通过

- `ClearQueueCommand` 后执行 `EnqueueAllCommand`：1 项，`Label="全部地图"`，`MapIds.Count=80`，等于 `Maps.Count`。**验证后立即 `ClearQueueCommand`，未点开始队列**，避免把 55 张/1224 条剩余全部翻完；所以“全部加入→真实执行完所有地图”**未验证**。
- 选中已翻好的地图 11，执行 `EnqueueApplyCurrentCommand`：1 项，`Display=...回写当前地图 · 回写（1 张）`，`Mode=apply`，`MapIds=[11]`，`Status=待处理`。
- 再建一个全新 `MainViewModel`（同隔离库）：其 `TranslationQueue.Count=1`、`Mode=apply`、`MapIds=[11]`，证明队列从 `queue.json` 跨实例恢复。

### 3.5 执行回写队列（`Mode=apply`，地图 11，84 条译文/86 处出现）— 通过

| 指标 | 实测 |
|---|---|
| 耗时 / 翻译请求 | 556 ms / **翻译 HTTP 请求增量=0**（纯回写，不调模型） |
| 预览/确认 | `ConfirmPatch` 1 次：changed=1 个文件、skipped=0、warnings=0（实际 changed 含 Map011.json） |
| 游戏文件变化 | `www\data\Map011.json` sha256 `7b83d392b34b…` → `3176f314924f…`，文件内容出现 `【译】` |
| 写前备份 | `data\backups\dq-nursery-20261219\` 子目录数 0→2 |
| 条目最终状态 | `已更新 1 个文件、86 处文本（备份：20261219-140913-6f18e4）`，`Done=86`、`Total=84`，`Mode=apply` |
| UI/历史 | `vm.StatusText="队列执行完成"`、`Busy=false`；`QueueHistory[0].Mode=apply`、`Source=queue`、`Result` 与状态一致；项目在写前已保存备份标记（`ProjectSaveQueue.Enqueue(..., "before-patch")`） |
| 观察（低危，未修） | `Done=86 > Total=84`：apply 模式下 `item.Done=result.ValuesChanged`（出现位置数 86），而 `item.Total=ready.Count`（项目条目 84），进度显示会出现 86/84 的不一致；不影响实际写回 |

### 3.6 队列结束自动回写（`AutoApplyAfterQueue=true`，地图 15，待译 18）— 通过

| 指标 | 实测 |
|---|---|
| 执行 | 耗时 1082 ms，**1 个 HTTP 请求**（18 条），待译 18→0 |
| 游戏文件 | `Map015.json` sha256 `2333fccee810…` → `ea6164d9bda5…`，写回后含 `【译】` |
| 备份 | 备份目录数 2→3（本次自动回写单独备份；备份 ID `20261219-140914-f7635c`） |
| 条目最终状态 | `完成 + 已更新 1 个文件、18 处文本（备份：20261219-140914-f7635c）`；`vm.StatusText="队列执行完成"`、`Busy=false`；队列历史 `Result` 等于该状态 |
| 设置 | 自动回写只对 `Settings.AutoApplyAfterQueue` 为真时触发；本场景结束已设回 `false` |

### 3.7 停止长翻译（队列模式 `StopCommand` + 重试）— 行为通过；1 个 harness 断言错误

设置：`Concurrency=2`、假服务 `DelayMs=1600`；选中地图 42（待译 78）。实际每张地图 78 条一次请求（见下“单请求”说明），因此只发出并挂起 1 个请求。

| 阶段 | 实测 |
|---|---|
| 停止前 | 服务端总请求 6→7（新增 1 个：count=78，delay=1600）；`item.Status=翻译中 0/78`，`Busy=true`，`BusyOwners=[翻译队列]`，`StopCommand.CanExecute=true`，`StatusText=已加入队列：当前地图（1 张）` |
| Stop 调用 | `StopCommand.Execute` 后立即 `StatusText="正在停止…"`；**调用后 304 ms** 队列退出（Stop 时刻为启动后 358 ms；总耗时 662 ms，远小于服务端 1600 ms 延迟） |
| 退出状态 | `item.Status="已取消"`、`Done=0/78`；`vm.StatusText="队列已停止（已完成的部分已保存）"`、`Busy=false`、`BusyOwners=[]`、`Progress=0` |
| 请求/中断 | 停止后总请求保持 7（未再发新请求）；**1 个在途请求 1600 ms 后被服务端观测到客户端断开**（`response_failed: HttpListenerException 指定的网络名不再可用`）。整包结束时全流程 `aborted=2`（另一个来自 5c 直接翻译停止） |
| 数据 | 未启用自动回写，`Map042.json` sha256 未变；磁盘项目该地图已保存译文 0/78（本场景取消前未完成任何 chunk，所以“已完成部分已保存”未被正向验证） |
| 可重试 | 队列仍保留 1 项 `已取消`，`StartQueueCommand.CanExecute=true`，`QueueSummaryText="1 项待执行（共 1 项）"` |
| **FAIL（断言错误，非产品缺陷）** | 检查 `_server.Requests == requestsAtStop && requestsAtStop <= 2` 实际值 `requests=7 atStop=7`：7==7 成立（停止后无新请求），但 `7 <= 2` 失败，因为断言把“本次在途数”误写成“服务器累计请求数≤2”。本次实际只新增 1 个在途请求（前序累计 6），且被成功中断。**产品行为正确** |
| 5b 取消后重试 | 延迟设回 0、并发 10 后再次 `StartQueueCommand`：耗时正常、**仅 +1 个请求**（78 条一次补齐），条目 `完成（78 条已译） · Token 本轮 1,320 …`，`Done=78/78`、地图 42 待译 0、含 `【译】` 译文；历史新增一条 `Result=完成…`。说明取消后的待处理状态与重试恢复正确 |
| 说明 | 本轮实际每个地图范围被合成 1 个请求（count 等于整张地图待译数，如 84/92/78/75），未形成多 in-flight；因此“并发多请求同时取消 / 取消时已有部分 chunk 完成并落盘”**未验证** |

### 3.8 直接“只翻当前地图”途中停止（`TranslateMapCommand` + `StopCommand`）— 取消行为通过；1 个同一显示缺陷

- 选中地图 76（待译 75），`DelayMs=1600`；发出 1 个请求（count=75）后 350 ms 调 `StopCommand`。
- **停止后 406 ms 退出**；`Busy=false`、`BusyOwners=[]`、`Progress=0`、`TranslateMapCommand.IsRunning=false`；`TranslateMapCommand.CanExecute=true`；服务端记录该请求在 1600 ms 时客户端断开（`aborted` 第 2 个）。
- **FAIL（与 3.1 同一根因）**：退出后 `vm.StatusText` 是“列表只显示前 3000 条，请用搜索缩小范围”，而不是 RunTranslationAsync 的 `已停止翻译（已完成的部分已保存）`；导致断言 `StatusText.StartsWith("已停止翻译")` 失败。停止本身在 406 ms 生效、UI 租约恢复均通过。
- 此场景取消前无 chunk 完成，未验证“已停止翻译（已完成的部分已保存）”正向数据保留（队列 5b 的“取消后重试补完”已验证恢复）。

### 3.9 整包翻译 `WholePackTranslateCommand`（剩余 3139 条）— 通过（附 2 个观察）

| 指标 | 实测 |
|---|---|
| 前置 | 清空队列；`PreviewWholePack()` 返回 64 个 chunks / 3139 条；`WholePackTranslateCommand.CanExecute=true` |
| 确认框 | 2 个真实确认：①整包确认（“3139 条待翻，会分成 64 个请求…”）②`TranslateAsync` 的“全部未翻译：将用「OpenAI 兼容接口」翻译 3139 条文本（约 65,369 字符）”；之后自动进入回写确认 `ConfirmPatch`（changed=67、warnings=85、skipped=0） |
| 耗时 / HTTP 请求 | 3378 ms / **82 个真实请求**（GUID/日志见 requests-summary.jsonl seq10–seq91）；其中对个别超长/异常 chunk 有自动二分重试（例如 seq74–84 同一长原文 254→127→63… 条） |
| 翻译结果 | 待译 3139→0；全部 3401 条内存/磁盘译文一致（`disk=3401 mem=3401`）；译文含 `【译】`；`LastTimingSummary` 有“请求 15：254 条 / 1.3s / www/data/CommonEvents.json”等耗时记录 |
| 自动询问回写 | 因 `done>0 && engine.CanPatch` 调用 `ApplyCoreAsync`；`ConfirmPatch` changed=67（其中地图 56 个），warnings=85（已写回过/原文已变化的条目被安全跳过并提示，不强行覆盖），skipped=0 |
| 游戏文件 | 67 个 `www/data` 文件被改动（地图 56 个）；`Map011.json` 写回后仍为合法 JSON 且含 `【译】`（len=48878）；`StatusText="已更新 67 个文件、6555 处文本（备份：20261219-140922-cb89fd）"` |
| 备份 | `data\backups\dq-nursery-20261219\` 目录数 3→4（整包回写前备份） |
| UI 恢复 | `Busy=false`、`BusyOwners=[]`、`WholePackTranslateCommand.IsRunning=false`；结束后 `StatusText` 为回写摘要（`ApplyCoreAsync` 正常覆盖了整包完成文案） |
| 观察1（低危，未修） | 确认框按 `PreviewWholePack()` 的 400 条/24000 字符预估算“64 个请求”，但实际 `TranslateAsync` 按 `BatchOverride=16` 等分批并含重试，本次共 82 个请求；用户看到的“将分成几个请求”与实际不一致 |
| 观察2 | warnings=85 主要是此前场景已回写过（Map011/15 等）后整包再次应用时，项目原文与文件现有文本不再匹配，属安全跳过；非失败。`Patches` 显示 `changed=67 warnings=85 skipped=0` |

### 3.10 重复原文扫描 / 补齐（真实命令）— 仅执行了“无重复”分支，正向补齐未验证

- 通过反射找到公开命令 `ScanDuplicatesCommand`、`FillDuplicatesCommand`，两者 `CanExecute=true`，真实调用：
  - `ScanDuplicatesCommand` → `StatusText="重复原文：没有重复原文"`，`Busy=false`，无 Info/Error。
  - `FillDuplicatesCommand` → `StatusText="重复原文：没有可补的"`，`Busy=false`，无 Info/Error。
- 因为提取阶段已合并 3212 条重复句，此时项目无重复原文可补，**未覆盖存在重复条目时的实际补齐写入**（可由 covering A 覆盖或补测）。

## 4. 发现的问题与修复状态

| # | 严重度 | 现象 | 证据 | 处理 |
|---|---|---|---|---|
| 1 | 低（显示/反馈） | `RunTranslationAsync` 的 `finally` 调 `ApplyFilter()`；当项目条目数 >3000（本项目 3401）时，`ApplyFilter` 把 `StatusText` 改为“列表只显示前 3000 条，请用搜索缩小范围”，覆盖了刚设置的“翻译完成：…”（`TranslateMapAsync` 完成场景 3.1）和“已停止翻译（已完成的部分已保存）”（直接翻译停止场景 3.8）。用户因此看不到完成/取消的最终反馈，队列模式因 StartQueueAsync 结束后再设 StatusText 未受影响 | `run-full.log` 中 2 个 FAIL；“耗时 765ms…Status=列表只显示前 3000 条…”；“TranslateMap Stop…vm.Status=列表只显示前 3000 条…” | **未修**。时间不足以做最小修复+回归；根因在 `MainViewModel.cs` `RunTranslationAsync` finally 中 `ApplyFilter()` 覆盖状态，或 `ApplyFilter` 的截断提示不应写入 StatusText。未改任何 src |
| 2 | 低（计数展示） | 回写队列 `Done=86/84`：apply 模式 `Done=result.ValuesChanged`（出现位置数）大于 `Total=ready.Count`（项目条目数） | `run-full.log`：“item.Status=已更新 1 个文件、86 处文本…Done=86/84” | **未修**，仅记录；不影响写回/历史/备份 |
| 3 | 低（确认文案） | 整包确认框称“会分成 64 个请求”，实际发送 82 个请求（实际批大小与预览估算 400/24000 不一致，且含自动二分重试） | `run-full.log` Confirms 与 requests seq10–91 | **未修**，仅记录；实际翻译/回写全部完成 |
| 4 | — | 3 个 FAIL 中“停止：不再发出新请求（in-flight=2 已被取消）”是 harness 断言把本次在途数误写为服务器累计数；实际 `requests=7 atStop=7`，停止后无新请求，1 个在途请求被中断 | requests seq7 `response_failed`；run 日志 | harness 断言问题，**非产品缺陷** |

**总修复：0 个源码文件。** 未发现需要立即阻断发布的后端功能 bug；上述 1–3 为低危可读性/反馈问题，建议主代理评估是否修复（若要修 #1，仅需保证 `ApplyFilter` 不覆盖翻译结束/取消的 `StatusText`，例如截断提示用独立属性/仅在非翻译中更新，但未在本轮实施）。

## 5. 未验证 / 残余风险（如实标注）

1. **可见窗口 UI 未点击**：未启动 GTBox.exe 窗口做 UIA/鼠标点击，也未截图“地图与队列…”面板；证据等级为“进程内真实命令 + WPF Dispatcher 核心驱动”。按钮到命令的 XAML 绑定、布局、可见性由主代理/UI 子智能体负责。
2. **“全部加入→开始队列”未真实执行**：仅验证入队 80 张并持久化后清空；避免 55 张/1224 条的长时间全量队列（整包翻译另测已覆盖剩余 3139 条）。
3. **连翻 N 张只测 N=3 默认选项**：`MapBatchOptions` 的 2/5/10 张未逐项执行；`EnqueueToEndCommand` / `TranslateToEndCommand` 未测。
4. **回写全部（`EnqueueApplyAllCommand`）未测**；自动回写只测了 `AutoApplyAfterQueue` 单地图成功场景；自动回写遇到取消/失败/无引擎回写能力的路径未测。
5. **停止的多 in-flight 场景未覆盖**：实测每个地图范围被合成 1 个请求（尽管 `Concurrency=2`），所以只取消 1 个在途请求；未验证并发多请求全部中断、取消时已完成 chunk 的周期/最终落盘内容及重试去重。取消后“已完成的部分已保存”未被正向验证（取消时 Done=0/78）。停止途中若恰在回写确认/备份窗口的行为未测。
6. **重复补齐正向数据未验证**：只执行到“没有重复原文 / 没有可补的”；重复条目存在时的补齐、写回文件是否同步未测。
7. **整包翻译**：验证了带 85 个 warnings 的安全跳过场景；“全部文件均可写、零 warnings”的干净整包未单测。整包中途取消、失败重试后失败计数未单测（但 82 请求全成功且最终 pending=0）。
8. **设置项**：本轮在全量 `3401` 条真实项目上测试，树里较大的“前 3000 条截断”状态覆盖仅在此规模触发；小项目（<3000 条）下 StatusText 很可能正常，未单独验证小项目。真实模型输出（非 `【译】+原文` 的结构）不属本轮范围；未访问外网、未用真实 Key。

## 6. 复现

```powershell
# 证据与隔离目录已保留在 E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-queue\（含 game 副本、data 隔离库、requests/run 日志）
$env:DQ_BASE='E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-queue'
$env:DQ_PORT='18841'
E:\Downloads\DeepSeek\GTBox\tools\destructive-queue-test\Harness\bin\Debug\net10.0-windows10.0.19041.0\DqHarness.exe probe
E:\Downloads\DeepSeek\GTBox\tools\destructive-queue-test\Harness\bin\Debug\net10.0-windows10.0.19041.0\DqHarness.exe all
```

- 重新构建：`dotnet build tools\destructive-queue-test\Harness\DqHarness.csproj -c Debug`（需要 `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.dll` 存在）。
- `all` 是全流程顺序执行、会真实改写隔离游戏副本的 `www\data` 并生成备份；**只能对隔离副本/隔离 `GTBOX_DATA_DIR` 运行**。当前隔离副本已被本报告测试改写（67 个 data 文件含 `【译】`，data 目录中已有项目/队列/4 组备份），原游戏副本未动。
- 本轮 `all` 输出汇总：`通过 61 / 64，失败 3`（FAIL 明细与归因见 §3.1、§3.7、§3.8）。
