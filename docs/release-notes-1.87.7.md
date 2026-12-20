# GTBox 1.87.7 更新说明

本版完成 **H2 MV/MZ 实时补译宿主接线**（默认关闭，可实验性开启）与设置页开关/隐私说明，并修复 F-35（回退/自检错误脱敏所有候选密钥）与 F-23（主窗关闭取消/有界等待在途剪贴板/OCR）。同时包含 1.87.5/1.87.6 全部修复。

## H2 实时补译宿主接线（实验性，默认关闭）
- 设置新增 `RealtimeFallbackEnabled`（默认 false，旧 settings 兼容）。设置 → 本机翻译服务区新增：
  - **启用实时补译（未命中原文按需机翻并回填；可能将游戏文本发送给你配置的 Provider，会产生 API 用量）** 复选框；
  - 状态行 `RealtimeFallbackStatusText`（默认“实时补译：关（默认；未命中的原文保持原样）”）；
  - 说明：仅 MV/MZ 内嵌运行时宿主且本机翻译服务运行中时生效；默认关闭，不改变现有词典补丁行为。
- Core `H2RealtimeBridge.cs` 新增 `H2RealtimeHostSession`/`H2RealtimeHostBridge`：`TryBegin` 原子 `RotateToken()+Enabled=true`（32 位 hex 仅内存），按 SourceLang 选 `sourcePattern`（ja→假名/汉字/拉丁；zh→汉字；ko→谚文；其它拉丁）；客户端脚本由现有 `BuildScript` 生成，`ToString`/Endpoint 不含 token。`Release`/`Detach` 旧会话不误关新会话；`TryParseReceipt` 只接受 `ok&&enabled`、`wrapped=false` 标等待、拒绝 exceptionDetails、错误码过滤。
- App 新 partial `MainViewModel.RealtimeFallback.cs`：`RealtimeFallbackEnabled/StatusText/SourcePattern/ServerOptions`（仅 `_server.Running` 时暴露同一 LocalTranslationServer 的 H2Options）、按 owner 引用释放当前会话、开关变化通知已打开宿主。
- `RuntimeHostWindow.xaml.cs`：可选第 4 参；在真实 `installed=true` 回执后且 `H2宿主已注入 && IsEnginePatchHost && _translateOn && 设置开 && _server.Running` 才 `ExecuteScriptAsync(session.Script)`（独立脚本，现有字典补丁之后）；导航/重载/强制重注/关闭翻译开关/关闭设置/窗口关闭均释放会话→禁用 H2Options+清 token；重新打开翻译/重注/重开设置会重装并轮换 token。`RuntimeHostView` 无生产入口未接线；Program.cs 自测路径三参构造不启用 H2。
- 主代理接线：`MainViewModel.Server.cs` StartServer 成功后/StopServer 后调用 `SyncRealtimeFallbackHostsAfterServerChange()`；XAML 添加绑定；真实 Debug UI UIA 核对开关/状态/说明可见（rect 750,484 等）且默认关。
- **已验证**：`tools\quality-fixes-test\h2-host` **97/97 PASS**（含真 LocalTranslationServer 回环 HTTP：OPTIONS204/CORS、200 echo、缓存命中 usage=0、401/403、释放后404、轮换后旧 token401、/health 200；日志/settings/状态无 token；旧 settings 默认关可持久化）；`h2-backend` **81/81**；Debug 构建 0 错；完整 selftest **1399/1399**。
- **未验证（重要）**：真实 WebView2 进程内执行 H2 脚本/回执、真实 MV/MZ 游戏画面与插件、真实 Provider 外网/计费、真实设置页点击开启后宿主注入；注入路径仅 App 编译 + 源码契约断言 + 与窗口同序门控的模拟宿主对真 Core/回环服务验证。`RuntimeHostView` 未接。ja 模式中文未命中可能多送一次请求；多宿主接管后旧窗口需重新注入。

## F-35：错误脱敏清除所有配置候选密钥
- `ProviderFallback.ScrubAllSecrets(settings,text,currentSecret)`：清除 `settings.Providers` 中所有非空且长度≥8 的 ApiKey（含停用候选，去重，长密钥优先）+ 当前候选按原 `ScrubSecret`；`BriefScrubbed` 先完整脱敏再单行/截断，避免截断边界残留密钥。
- `LocalTranslationServer` 失败摘要/取消错误/最终 Error/catch/日志与 `ProviderHealthChecker` 摘要/DisplayText/日志统一 scrub；原 `ScrubSecret/Brief` 语义保持。隔离 harness（mock provider 抛含多把密钥异常，日志/摘要/DisplayText 全文扫描）通过；H4 provider-fallback 37/37、local-fallback 43/43。

## F-23：主窗关闭取消并等待在途剪贴板/OCR
- `Clipboard.cs` 新增 `_clipboardShuttingDown` 守卫 F9/F8/重译入口；`DisposeClipboardHotkey` 首步显式触发 VM `ClipboardOperationShutdownRequested` → `CancelClipboardOperation()`（不依赖浮窗 Closed）。
- `MainViewModel.OnClosing` 先触发取消，再有界等待 `_clipboardTranslateGate.Wait(2000)`（成功才 Release；超时记日志安全 detach），位于暂停保存等待与 SaveSettings 之前；UI 外层续体依靠代际失效/IsAlive/关闭标志安全 detach，不在 UI 线程等外层 Task 以免死锁。
- 验证：F35/F23 harness **33/33 PASS**（含源码结构断言与多密钥脱敏实测）；F23 真实 WPF 关窗/慢在途未实测（仅源码结构断言+selftest/生命周期回归参考）；不阻碍正常退出（有界2秒）。

## 1.87.6 真实 UI 生命周期回归（子智能体 ui-lifecycle-1876，tokenrouter03）
- 在 Debug `1.87.6+6fd98c5` 上真实热键/鼠标/UIA 回归：**56 / 56 PASS**（runs/r12-1876-final；报告 `docs\evidence\ui-lifecycle-regression-1.87.6.md`）：
  - 旧 A–G 48 项无回归：首次 F9、连续 F9 属 B2、F8 真实遮罩+鼠标拖选白底窗 `2468`（真实下拉 en-US）→原文 2468/译文【译】2468 可编辑、编辑重译、空白无文字→重新翻译重新框选→Esc 恢复、F9 旧窗 F8 隐藏后 Esc/右键恢复同 HWND 同内容、F8 期间 F9 不抢出、3500ms 慢服务在途 Esc 关闭 4.8s 无异常进程存活/F8→Esc 恢复可重试→点击重译成功。
  - **F22 8/8 PASS**（新）：仅剪贴板旧浮窗时切 en-US 不改源语言；OCR(en-US) 后 Settings.SourceLang=ja→en 并落盘，假慢服务请求提示语为“源语言：英语；目标语言：简体中文”；浮窗打开时真下拉 en-US→ja-JP 立即同步 SourceLang=en→ja 且不新增请求；点重译新请求为“源语言：日语；目标语言：简体中文”；切 zh-CN（=目标）点重译显示源=目标未调用翻译、原文保留/译文清空、请求数不增；切回 en-US 重译完成并 SourceLang=en，TargetLang 全程 zh-CN 未改。
- 说明：测试运行于 09:03:52 重建的 GTBox.dll（含当时未提交的 H2/F35 改动；GTBox.exe 字节同 08:22 构建）；最终 1.87.7 构建后只做了 selftest 与设置页 UI 可见性核对，未重新整套跑 56 项；严格发布前建议固定构建复跑。

## 验证汇总
- Debug 构建 0 错误；完整 selftest **1399/1399 PASS**（round11-selftest.log）；H2 host harness 97/97；h2-backend 81/81；F35/F23 33/33；UI lifecycle 56/56（1.87.6 构建）；OCR 103/103 等 1.87.6 回归保持。
- 1.87.7 安装版 selftest/安装 H 待复核；**未推送 GitHub、未发 Release**；GitHub 仍为 v1.87.4（含首次 F9/F8 不显示回归，1.87.5/1.87.6/1.87.7 已本地修复，需用户明确授权后才推送 hotfix）。未做签名证书。
- 尚未做：真实 WebView2/MV/MZ/Provider 真机验证 H2；1.87.7 完整 UI 生命周期 56项复跑；F23 真实慢退出实测；F25 XAML范围切换、F28仅精确开关、F29静态说明等小项；其余低/信息项。
