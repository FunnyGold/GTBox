# GTBox 1.87.6 更新说明

本版落地 **H2 实时补译后端端点**（默认关闭，尚未接宿主/游戏注入），并修复质量审查剩余的中低风险项 F-11～F-33 中的可落地项及 F-24 HttpClient 复用。同时包含 1.87.5 的首次 F9/F8 弹窗回归修复。

## H2 MV/MZ 实时补译后端（新增，默认关闭）
- 新增 `src/GTBox.Core/Server/H2RealtimeTranslationService.cs`，`LocalTranslationServer` 最小路由 hook；仓库无独立 LocalHttpServer。
- **默认关闭**：`server.H2Options.Enabled=false`、`Token=""`；仅显式启用且 token 为 ≥16 个可见 ASCII 才路由，否则任意方法 `/h2/translate` 404、不调 Provider。
- 契约（见 `docs/evidence/p0-h2-backend-1.87.6.md`）：
  - `OPTIONS`：合法回环 Origin → 204，带 `Access-Control-Allow-Origin/Methods/Headers/Max-Age` + `Vary: Origin`；不翻译、不占限流、不需 token。
  - `POST`：先校验回环 Origin（仅裸 `http/https` 的 `127.0.0.1/localhost/[::1]`，其它/带路径/带 userinfo/控制字符 403 不回显 ACAO），再 `X-GTBox-H2-Token` 常量时间比较（SHA-256+FixedTimeEquals；错/缺 401），`Content-Type` 非 JSON 415，坏 JSON/缺 text/v≠1/maxChars 非法 400，超限 413；滑动窗口 429 `rate_limited`、并发超限 503 `busy`。
  - 翻译复用 `TranslateOneWithUsageAsync`（术语/控制码、TranslationCache、UsageLedger、预算、回退链）。首次 200 `cached:false` 真实 usage；服务端缓存命中 200 `cached:true` usage 全 0、不调 Provider、不入账、预算已满仍可用；预算熔断 429 `{ok:false,error:"budget_exhausted",used,budget}`；上游失败 502 `{ok:false,error:"translation_failed"}` 不泄上游正文/Key；断开连接触发取消在途、迟到响应不入账。
- 宿主接入（下轮）：`var token=server.H2Options.RotateToken(); server.H2Options.Enabled=true;` 后把 `http://127.0.0.1:<Port>/h2/translate` 与 header 注入 H2 桥；本轮**未改** WebView2/宿主/RuntimeInjection/UI/设置项，未在真实游戏验证。

## F-24：单条翻译 HttpClient 复用
- `LocalTranslationServer` 改为进程级静态 `SocketsHttpHandler` + `HttpClient(Timeout=Infinite)`；每次引擎尝试独立 linked CTS `CancelAfter(max(10, TimeoutSeconds))`；超时 OCE 归一化为 `timeout` TranslationException 保持旧摘要/回退/取消语义。`ServerTranslationResult` 追加可选 init `BudgetStopped`（默认 false，兼容旧构造）。
- 实测连续 5 次真实 Provider 请求复用 1 条 keep-alive TCP；慢请求等待 10s 超时期间另一快速请求 23ms 成功；超时回退 Echo 恢复后共享客户端继续正常。

## H1 低项（F-11/F-12/F-13/F-22/F-30/F-33）
- F-11：`OcrService` 新增每次调用隔离的结构化入口 `RecognizePngDetailedAsync`→`OcrEngineResult`（旧 API/LastError 保留兼容）；`ScreenOcrService` 不再读取静态 `LastError`，超时/取消/异常路径统一观察后台任务迟到异常。
- F-12：`TranslateRecognizedAsync` 字符串委托重载拆成两个显式空值检查（空识别结果/空委托分别报错），去掉相同三元。
- F-13：`OcrTextNormalizer` 改为有方向去空格：ASCII 标点不再吞右侧空格（`Hello world. Next`/`Note: 日本語`/`Version 1.0, 世界` 保留）；`かい ?`→`かい?`、日文/中文 CJK 归一化保持通过。
- F-22：`Clipboard.cs` 代码挂接 `OcrLanguageCombo.SelectionChanged`，记录 OCR 语言；仅当前有 OCR 浮窗时同步源语言；`RetranslateEditedOcrAsync` 先按当前 OCR 下拉同步源语言，并补齐源=目标时不调翻译提示。未改 XAML。
- F-30：`EnsureClipboardWindow` 增加 `_clipboardTranslateWindowClosed` 标记不复用已关闭旧窗；三个流程及异常/框选/读取失败 catch 统一用 `EnsureClipboardWindow()` 显示并记日志，不写已关闭窗口。
- F-33：新增 `ClipboardRetryPolicy`（3 次/50ms，仅 ExternalException/COMException 重试，耗尽抛原异常）；读取改直接 `Clipboard.GetText()` 重试（保留 STA/CTS 取消）；复制 `SetText` 同样重试，失败仍显示原“复制失败：原错误”。
- 验证：OCR harness 扩到 **103/103 PASS**（原80+新增23，含真实 Windows OCR）；F33 重试夹具 8/8 PASS；源码契约走查 21/21 PASS。F22/F30/F33 未跑真实 WPF UI（避让 UI/剪贴板争用），合并后需重跑生命周期回归（本轮 selftest 已过，UI回归未重跑）。

## H5/术语低项（F-14/F-15/F-16/F-17/F-19/F-21）
- F-14：`TranslationEstimator` 预估扣除 TM 精确命中（Enabled 时 FindAll，不增加 HitCount）与机翻缓存命中（同 key/术语 Protect(countHits:false)）；PlannedRequests/ProviderSegments/Chars/tokens/费用/耗时按扣除后口径，Summary/Notes/Detail 明示“已扣 TM/缓存命中”。
- F-15：最坏请求数=planned×(1+clamp Retry 0..10)×(1+已启用备用数)，Notes 拆计划/单引擎重试上界/含回退最坏，文案一致。
- F-16：术语翻译传取消令牌（`_cts` 为空时专用 `_glossaryCts`，OnTaskControlStopRequested 一并取消）；取消不算失败/不弹错，保存已填术语+usage 落盘并刷新统计。
- F-17：仅当未回退且 UsedProviderIds 恰为主引擎一个时显示按主引擎单价估算费用；回退/多引擎/实际非主引擎/来源不明只显示真实 tokens+实际引擎名并说明未按主引擎单价估算。
- F-19：估算 getter 不同步全量计算：只读缓存，初始占位“估算中…（正在后台计算预估，不调用模型）”；后台 Task.Run 防抖刷新（初始60ms/后续300ms，单飞+补跑）；显式 EstimateTranslationAsync/RefreshTranslationEstimate 保持同步等待结果兼容旧测试。
- F-21：跟踪全部暂停自动保存任务；`EndTaskControlAsync` 摘 gate 后 await `Task.WhenAll(暂停保存)`；RunTranslationAsync/StartQueueAsync finally 改为 await；OnClosing 有界等待最多3s。
- 验证：既有 task-control harness **53/53 PASS**；新增 H5 harness **32/32 PASS**（TM4条+缓存2条扣减与HitCount不变；最坏8×3×2=48/Retry50钳到10→176；术语取消保留21条+usage300/150落盘且无错误弹窗；回退/多引擎/非主引擎费用文案；首次 getter 0ms 占位后后台刷新；暂停立即停止仍 await 暂停保存 RanToCompletion 磁盘=内存）。

## 杂项低项（F-18/F-25/F-26/F-27/F-28/F-29/F-31）
- F-18：`MainViewModel.RefreshStats` 统一 `OnPropertyChanged(nameof(TmStatusText))`，翻译/剪贴板/OCR/术语/补丁/资产包后 TM 已存/命中计数及时刷新。
- F-25：FindReplace 新增 `FindReplaceScopeAllProject`（默认 true=整个项目全量）、`FindReplaceScopeText/Warning`、`FindReplacePreviewForDefaultScope()`；命令与 Shell `OnProofreadPreviewClick` 改走默认全项目；旧无参/显式 scope 语义保留兼容旧测试，切换范围使旧预览失效、子集范围有提示；XAML 范围切换控件未加。
- F-26：单条撤销定位改为 Segment 对象优先且须属于当前项目；裸 Id 字符串仅唯一匹配兼容，重复 Id 拒绝；选中项 Id 优先选中对象，显式参数解析失败不回退选中项。
- F-27：GamePatch BuildPlan.ApplyRow 改为单一最终状态互斥分类；Filled/Updated/ExistingKept/AlreadySame 不重叠，Filled+Updated==ChangedSegments。
- F-28：新增 MatchedExact/MatchedByOriginalFallback 及精确/回填命中段数、写段数、跨文件/Locator 不同/多候选/同原文多译风险计数；Summary 与（授权最小改）MainViewModel.GamePatch 确认弹窗显示分项与风险提示；默认匹配策略不变，无“仅精确”开关。
- F-29：`DefaultAssetPackImportStrategy` 读取 GlossaryImportAddOnly(true→skip/false→overwrite) 与 GlossaryImportScope(all/global/game→all/global/project)；确认前以同策略只读 DryRun 展示范围/冲突策略/预计结果，实际导入复用同一 strategy；结果/摘要附带生效策略。术语页静态说明未改。
- F-31：TranslationService.TranslatePendingAsync 重试循环/延迟判断均用 Math.Clamp(retries,0,10)；HiddenSettings 复核无需改。
- 验证：新 misc harness **41/41 PASS**；proofread-harness **122/122 PASS**；game-patch-test 更新 F27 过时重叠计数断言后 **130/130 PASS**；asset-pack-test **147/147**；F08New **33/33**；F05 等价性 harness 更新为只严格比较匹配/写入结果与逐段最终状态（F27/F28 有意的计数/摘要变化由 misc/新测试验证）后 **20/20 PASS**。

## 验证汇总
- Debug 构建 0 错误；完整 selftest **1399 / 1399 PASS**（首次尝试 355/356 因 glossary.json 被外部短暂占用抛 IOException，重跑 1399/1399 PASS；疑为并行测试/扫描争用，记录为环境瞬时干扰）。
- 关键回归：H2 backend 81/81、local-fallback 43/43、OCR 103/103、H5 32/32+旧53/53、misc 41/41、proofread 122/122、game-patch 130/130、asset-pack 147/147、F08 33/33、F05 20/20。
- 1.87.6 安装版 selftest/安装 H 待复核。**未推送 GitHub、未发 Release**；GitHub 仍为 v1.87.4（含首次 F9/F8 不显示回归，1.87.5 已本地修，但需用户明确同意后才推送 hotfix）。未做签名证书。
- 尚未做：H2 宿主 WebView2 注入/设置UI/真机/MZ；F22/F30/F33 与全量生命周期真实 UI 在 1.87.6 上复跑；F-23/F-29 静态说明/F-32 等未改；质量审查其余 info 项。
