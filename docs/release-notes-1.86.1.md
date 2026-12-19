# GTBox 1.86.1 更新说明

本版是质量/收尾批次：清理 dead settings、让引擎禁用开关真正生效、把 H4 回退链接通本机翻译服务与剪贴板翻译，并完成 H1-M2 OCR 取词后端（UI 待下一步接线）。

## 设置治理
- 删除从未生效的 dead settings：`FontName`、`WindowWidth`、`WindowHeight`、`InstallRuntimePlugin`（含 MainViewModel 包装属性）。旧 `settings.json` 中残留这些字段可正常读取（未知字段忽略），不影响既有用户设置。
- `ProviderSettings.Enabled` 不再是死字段：设置页翻译引擎新增 **“允许此引擎参与备用回退链（取消勾选则回退时跳过它）”** 复选框（`MainViewModel.ProviderEnabled`）。关闭后 H4 `ProviderFallback.BuildPlan` 会在回退时跳过该引擎，并在回退计划摘要中显示跳过原因；不影响手动将该引擎选为主引擎。切换主引擎/勾选时同步刷新回退计划摘要。

## H4 本机实时服务 + 剪贴板翻译接入回退链
- `LocalTranslationServer.TranslateOneWithUsageAsync` 现在使用 `ProviderFallback.BuildPlan`：主引擎网络/超时/408/429/5xx/无效响应等失败时按配置回退链尝试备用（每个候选仅 1 次，总次数≤链长，不循环）；401/403/402/456/400/404/缺 Key/取消/预算不回退；回退前复查取消与预算；空链/全部被跳过时完全保持旧行为与旧错误文案。
- 每次尝试独立 ProviderContext，`finally` 中按实际已拿到的 usage 调 `RecordServerUsage` 恰好一次；失败尝试不虚增、不重复；缓存命中仍先于预算/provider（0 请求 0 usage）。
- 回退成功后仍只对最终译文执行一次术语还原、控制码还原、`GlossaryEnforce`、写缓存；`GameId` 语义不变；`server.Errors` 只统计最终失败请求。
- `ServerTranslationResult` 保持旧字段/构造/解构兼容，新增可选只读字段 `ProviderId / ProviderName / Attempts / FallbackAttempts / FallbackUsed / AttemptErrors`；`/translate`、`/v1/chat/completions` 状态码与 JSON 结构未变。
- 本机实时翻译服务与 H1 剪贴板翻译自动获得回退能力（剪贴板代码无需改）。

## H1-M2 OCR 取词后端（已落盘，UI 区域选择器尚未接线）
- 新增 `src/GTBox.App/Ocr/ScreenOcrService.cs`、`OcrTextNormalizer.cs`、`ScreenOcrModels.cs`：
  - 显式 OCR 语言解析（`ja-JP/ja`→实际可用 `ja`、`zh-CN`→`zh-Hans-CN` 等；语言缺失/未知返回错误，不再静默回退到错误语言）；可用语言列表/校验。
  - 屏幕区域截图 `CaptureScreenRegionAsync(PixelRect)`、`GetVirtualScreenBounds`、`PixelRect.FromDip`（DPI 换算）；返回 PNG bytes。
  - `RecognizePngAsync` / `RecognizeRegionAsync`：PNG 块结构校验（IHDR/IDAT/IEND/长度越界/截断→`InvalidImage`），超时/取消/空图/坏图错误码；行级结果（原文、坐标、归一化文本）。
  - 日文 CJK 字符间 OCR 空格归一化（保留 ASCII 单词间空格/普通标点），行级重建；竖排尽力。
  - `RecognizeAndTranslateAsync` / `RecognizeRegionAndTranslateAsync` 重载：可注入 `vm.TranslateClipboardTextAsync` 或字符串翻译委托，识别→归一化→复用真实翻译（缓存/预算/tokens/术语），保留 Raw/Normalized 供重试。
- 测试 `tools/ocr-m2-test/`：**80 / 80 PASS**，覆盖日/英/中/混排/竖排真实 OCR、日文去空格、语言缺失不回退、坏图（截断 PNG→InvalidImage）、GDI 真实区域截图（920×420 自建窗口只识别选区内文本）、真实 `vm.TranslateClipboardTextAsync` 方法组接入（首轮 30/12/42 tokens、术语占位恢复、二次 OCR 缓存命中 0 请求/0 tokens、预算 42/42 BudgetBlocked 无外呼）、委托异常/空白译文错误、取消/超时。证据 `tools/ocr-m2-test/results.txt`、`summary.json` 与隔离截图。

## 验证汇总
- Debug 构建 0 错误；完整 selftest **1399 / 1399 PASS**（`integration-1.86.1-selftest.log`）。
- H4 本机回退 harness **43 / 43 PASS**（`tools/local-fallback-test/results.txt`）：旧路径兼容、全跳过旧错误文案、500/429/真实10s超时/连接拒绝→备选成功、401/403/402/456/400/404/缺Key不回退、空正文/非JSON→回退、失败尝试 usage 50/10 只入账一次、取消、入口预算0请求与回退前熔断、ProviderEnabled=false、付费保护、术语+控制码+GameId+缓存命中0请求、真实 HTTP /translate 与 /v1/chat/completions。
- 既有 H4 主翻译回退 harness **37 / 37 PASS**；既有剪贴板 harness **58 / 58 PASS**。
- 设置页真实 Debug UI（隔离数据）：ProviderEnabled 复选框/备用回退链输入/付费开关/“检查主备连通性”均在窗口内可见且启用。
- 1.86.1 安装后待复核；未 push GitHub、未发 Release、未做签名证书。

## 限制 / 未验证 / 下一步
- **H1-M2 用户界面尚未接线**：区域框选窗口、截图热键、OCR 语言选择、可编辑原文修正浮窗尚未实现；本轮仅后端服务+harness 就绪，下一步主代理接 UI 并做真实屏幕实测。
- 本机服务回退：每候选仅 1 次尝试（无同引擎 RetryCount/二分）；真实超时跟随 `TimeoutSeconds` 且最小约 10s；缓存键仍以主引擎 Id 为前缀（回退成功的译文写入主键；切回退配置不会使旧缓存失效）；`/v1/chat/completions` 结果 usage 不含被回退失败尝试的 usage（仅总账/回调）；本机服务无项目 TM 参与。
- 剪贴板浮窗状态里的引擎名仍为调用前快照主引擎；回退后真实引擎信息可从 `ServerTranslationResult.ProviderName/ProviderId/FallbackUsed` 读取（可在后续 UI 展示）。
- 真实 provider 翻译质量、真实游戏画面 OCR、多屏混合 DPI、WPF 区域选择器浮层未验证。
