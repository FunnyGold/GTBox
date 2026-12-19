# GTBox 1.86.0 更新说明

本版是 H1 屏幕取词工作台第一阶段 **M1：剪贴板取词翻译 + 全局热键 + 悬浮译文窗**。

## 剪贴板取词翻译
- 翻译中心次级操作栏新增 **“剪贴板翻译”** 按钮；全局任何位置按 **Ctrl+Alt+Shift+F9** 也可触发（主窗口存在期间注册；退出注销；被占用时按钮仍可用）。
- 触发后在 UI 线程读取剪贴板纯文本（Trim；空/空白提示“剪贴板里没有可翻译的文本”），调用 `MainViewModel.TranslateClipboardTextAsync(text)`：
  - 内部复用真实 `LocalTranslationServer.TranslateOneWithUsageAsync`（不 Start/不监听端口），沿用当前引擎、控制码保护、术语表（本游戏+全局）、机翻缓存、预算熔断与 usage 总账；
  - 不新建 provider、不绕过预算、不修改项目或游戏文件、不读屏幕；
  - 同一时刻 Only 一次剪贴板翻译（SemaphoreSlim 串行），取消可释放；100,000 字符上限；
  - 空文本/纯空白直接成功返回空译文、不请求模型；超长/Provider 失败/取消返回 `Ok=false` + 中文 Error（不抛异常）；
  - usage 只由 server `UsageLedger.Accumulate` 记一次；回调只在 UI 线程保存设置并刷新统计，不重复入账；预算已达拒绝且 0 请求（已有缓存仍可命中）。
- **悬浮译文窗** `ClipboardTranslateWindow`（Constructivist 风格，置顶、不占任务栏、可拖动、Esc/✕ 关闭）：
  - 显示只读原文、译文（可选择）、状态行（引擎/缓存命中 0 token/usage/耗时/错误原因）；
  - **复制译文** 按钮（写入剪贴板并提示）、**重新翻译** 按钮（再次读取当前剪贴板并翻译）、关闭；
  - 全局热键再按会重新读取剪贴板并更新同一个浮窗（正在翻译时防重入）。

## 验证
- Debug 构建 0 错误；完整 selftest **1399 / 1399 PASS**。
- 后端隔离 harness **58 / 58 PASS**（`tools/clipboard-translate-test/results.txt`）：真实/规则模拟 provider + 隔离数据，覆盖：
  - 正常翻译 + 术语/控制码保护还原（`勇者よ、\N[1]薬草を三つ持っている。` → 含术语替换/控制码保留译文）
  - 缓存命中 0 请求/0 新增 usage；预算 42/42 拒绝且 0 请求、已有缓存仍命中、提高预算恢复
  - provider HTTP 500 中文 Error、在途取消 3ms 返回并释放闸门、预取消、空/空白/null、100,001 字符拒绝、缺 Key 中文错误 0 请求
  - 并发相同文本仅 1 次请求 + 1 次入账；游戏文件/项目/glossary/library 哈希全不变；内存=磁盘总账
- **真实 Debug UI 实测**（隔离数据、当前 Provider=echo）：
  - 剪贴板写入 `Hello world from GTBox clipboard test` → 点击“剪贴板翻译” → 浮窗原文一致、译文 `【译】Hello world from GTBox clipboard test`；
  - 再写 `Hotkey clipboard text 42` → 用 Win32 真实注入 `Ctrl+Alt+Shift+F9` → 同一浮窗显示原文与译文 `【译】Hotkey clipboard text 42`；
  - 测试后恢复原剪贴板并关闭进程；截图 `docs/evidence/h1-clipboard-translate-window.png`。

## 限制 / 未验证
- 仅剪贴板文本翻译，**不含屏幕截图 OCR**（M2 待做）；不读取/覆盖当前剪贴板外的其它格式（仅纯文本）。
- 全局热键固定为 Ctrl+Alt+Shift+F9，暂无设置 UI/改键/冲突提示界面；热键注册失败不提示（按钮入口仍可用）。
- 本路径复用主引擎，未使用 H4 回退链/LocalTranslationServer 监听；不支持多行拆段（整段文本交 provider）；真实 provider 翻译质量未在本轮验证（使用 echo/规则 Mock）。
- 浮窗始终居中显示，暂无“记住位置/贴附游戏窗口/逐行对照”；多显示器 DPI 未实测。
- 未推送 GitHub、未发 Release、未做签名证书。
