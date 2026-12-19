# GTBox 1.87.3 更新说明

本版是质量/安全修复 + Unity/XUnity 安装 GUI 落地 + 并行验证批次（H2 PoC、真实 UI 回归、只读质量审查）。

## 1. 数据安全修复（来自只读质量审查的 High 项）

### F-01：翻译记忆库瞬时 IO 失败不再清空原库
- `TranslationMemoryStore.EnsureFreshLocked` 区分“文件不存在 / JSON 损坏 / 瞬时 IO、权限、锁失败”：
  - 瞬时失败时**保留上次成功载入的内存表**，不提交新文件戳（下次读取继续重试），并记录 `_lastReadFailure`；
  - `FileInfo` 状态读取失败也按瞬时失败处理，不再当作“文件不存在”清空；
  - 所有写路径（`Enabled` setter、`Merge` 非 dry-run、`ReplaceAll`、`Clear`）先经 `EnsureWritableLocked()`：若最近读取失败则**抛 IOException 拒绝覆盖原库**，不再用空表/旧表落盘；
  - 损坏库（JSON/版本）仍保持“按空库处理、不修改磁盘”的既有语义。
- 质量审查隔离 PoC（真实 `FileShare.None/Delete/Read` 独占后解锁再 Merge）：修复前原 2 条 TM 变为仅剩 1 条（数据丢失）；修复后 3 条齐全，**数据丢失=False**。

### F-02：资产包导入术语落盘失败不再假成功
- `GlossaryStore` 新增 `SaveOrThrow()`：锁超时、IO/权限错误、目录占位、损坏留档失败等一律抛出；普通 UI 保存的 `Save()` 仍只记录警告不崩溃界面。
- `AssetPack.Import` 术语保存改调 `SaveOrThrow()`：保存失败进入回滚路径（内存术语恢复快照并尽力保存、TM `ReplaceAll(tmSnapshot)` 回滚），最终抛出中文 `IOException("资产包导入落盘失败，已回滚到导入前状态：…")`，不再显示“已导入术语 N 条”的假成功。
- 质量审查 PoC：修复前 `glossary.json` 被目录占用/只读时 Import 仍返回成功；修复后抛 IOException 且回滚，不再出现术语未落盘、TM 已写入的半成功。

## 2. 剪贴板/OCR 浮窗生命周期与竞态修复（质量审查 F-03/F-04/F-09/F-10）
- **取消与代际校验**：F9 剪贴板、F8 截图 OCR、OCR 修改后重译统一使用 `BeginClipboardOperation`（递增 `_clipboardRequestSeq` 并取消旧 `CancellationTokenSource`）；所有 await 之后检查代际与窗口 `IsLoaded`；旧回调静默退出，不再覆盖新结果/对已关闭窗口调用 `Show()`。
- 翻译调用现在传 `CancellationToken`：`_vm.TranslateClipboardTextAsync(text, cts.Token)`、`TranslateRecognizedAsync(rec, (text, ct) => _vm.TranslateClipboardTextAsync(text, ct), cts.Token)`。关闭浮窗（Esc/✕）会取消在途请求；请求取消/取代不再被当作“翻译异常”误报。
- F8 开始时会取消正在进行的旧 F9/重译，防两个热键交叉覆盖；框选期间 F9 忽略。
- **取消框选恢复旧浮窗**（F-10）：按 F8 前隐藏的已有译文浮窗，若用户按 Esc/右键/选区无效取消，则重新显示原浮窗（保留原内容）。
- **OCR 错误态重试语义**（F-09）：`ClipboardTranslateWindow` 新增 `OcrRetryNeedsReselect`；截图失败/识别失败/无文字状态点“重新翻译”会**重新打开框选遮罩**（不是重译空原文）；正常识别结果/预算阻断/取消/翻译失败仍重译已有可编辑原文；源=目标语言提示改为“去设置改目标语言后点重新翻译”（无需重新截图）。

## 3. Unity / XUnity 一键安装 GUI（子智能体 xunity-gui-dev，task-40，tokenrouter04）
- 新增 Core `CommandLine/XUnityInstallRunner.cs` + VM partial `MainViewModel.XUnityInstall.cs`，并在 `MainViewModel` 构造中初始化 `InitXUnityInstall()`。
- 设置 → 运行参数 → **Unity / XUnity 安装选项** 新增 **“安装/更新 XUnity 汉化包…”** 按钮（`OnInstallXUnityClick`）+ **“取消安装”** + 状态/日志尾行/禁用原因。
  - 仅当当前选中游戏/项目可识别为 Unity 且目录有候选 exe、非 Busy 时按钮启用；非 Unity 游戏按钮禁用并显示可读原因（真实 Debug UI 隔离数据当前 Twine 游戏显示原因且按钮 `enabled=False`）。
  - 点击先由 VM `BuildXUnityInstallConfirmText()` 生成只读确认文案（目标游戏/目录/将写入内容/IL2CPP 警告/实际命令），经 `Ui.Confirm` 用户确认后才执行。
  - 后端以真实 CLI 子进程 `xunity --install --game <root> --port ... [--font ...] [--tmp-font ...] --il2cpp-auto|--no-il2cpp-auto` 运行（`Environment.ProcessPath` + `--cli`；gtbox-cli 宿主不加），重定向 stdout/stderr、取消杀进程树、有界日志尾行（≤200 行/8KB）、错误摘要/成功重启提示；后端不自动弹消息框。
- 离线隔离 harness `tools/xunity-gui-test/run.ps1`：**62 / 62 PASS**（参数/引号/日志尾行/宿主解析/错误摘要/取消杀进程树/进程内回退/真实 CLI 在 %TEMP% 假游戏已装跳过+本地 stub 全离线安装+IL2CPP 拒绝不写配置/真实 VM CanExecute/Busy/取消/预览只读等）。
- **未验证**：真实外网下载 BepInEx/XUnity、真实 Unity 游戏内渲染、实际 GUI 点击安装全流程（后端与确认入口已接，需真实 Unity 样本后续验收；测试全用离线 stub）。

## 4. 并行验证/研究证据（不改变默认行为）
- **真实 UI 点击回归二轮**（子智能体 `ui-realclick-r2`，task-38，tokenrouter03）：用真实键盘/剪贴板粘贴（`ShowWindow/SetForegroundWindow` + `SendKeys`：`Alt+N → Ctrl+A → Ctrl+V → Enter`）走通原生文件对话框。**最终 55 / 55 PASS**：
  - 资产包 `.gtbpack` 真实导出到审计 out 路径（1210 B，白名单/manifest/SHA/3 术语/4 TM）+ 真实导入（预检：新增 2、跳过冲突 1、锁定冲突保留；`glossary.json` 4 条且 `勇者→旧本地译名`（locked）未被覆盖；人工 TM 4 条绑定 `ur-demo-mv`；`translation-cache.json` 未写；UI 刷新 TM 4 条）。
  - 补丁包 `.gtboxpatch` 真实导出（825 B，3 条译文）+ 真实导入（3/3 匹配、填充 2、保留旧译 1：`ur-1=旅行者，欢迎。`、`ur-2=旧译保留值`、`ur-3=吾乃暗黑之王。`；游戏目录 11 文件 SHA 不变；重启后译文/TM/glossary 仍持久）。
  - 暂停/继续真实 UI：本地假慢服务（950ms/请求），真实点击“开始翻译”→确认→运行中点“暂停或继续翻译”→动态状态 `翻译已暂停（在途请求已收尾，已译结果已保存）`，磁盘 2/6、UI 2/6；1.8s 稳态请求/响应/已译均不增长；再点继续完成 6/6；共 3 请求×2 条、每原文一次；usage `prompt=360/completion=180/total=540/requests=3` 只入账一次；最终 6/6 100%、空闲、暂停按钮禁用。
  - 报告 `docs/evidence/ui-realclick-regression-r2-2026-12-20.md`；中间 44 PASS/11 FAIL 均归因于脚本/UIA 动态状态读法（AutomationProperties.Name/JSON 字段/PowerShell 数组/窗口标题/旧值写错），修正后全 PASS；未发现产品缺陷，未改产品源码。
- **H2 MV/MZ 实时补译技术验证/PoC**（子智能体 `h2-realtime-spike`，task-37，tokenrouter02）：报告 `docs/evidence/p0-h2-realtime-spike.md`、`tools/h2-realtime-spike/`、新增未接线的 `src/GTBox.Core/Runtime/H2RealtimeBridge.cs`（默认关闭独立桥模板）。用 Python + 本机 Edge headless + 本地 mock，加载隔离真实 MV `rpg_windows.js` 原型：**48/48 PASS**（C# 生成脚本 lib/default 各 48/48；stub 49/49）：
  - 未命中原文同步显示，异步回环 POST 经本地 mock 返回译文后自动替换/重绘（首帧/打字结束后到达均回填）；预翻字典命中零 H2 请求；关闭零行为；客户端/服务端预算/缓存/401/403/预检/超时/冷却去重验证。
  - 设计：独立外层包 `Window_Message.prototype.startMessage`，会话 token+Origin 回环校验的 `/h2/translate` 候选契约（现有 LocalTranslationServer 尚未实现）；**未接产品默认路径**；MZ 未运行、真实 WebView2/游戏/选项窗/滚动文本未验证。下一步按报告里程碑实现后端端点与宿主注入。
- **只读质量审查**（子智能体 `quality-review-187`，task-39，tokenrouter05）：报告 `docs/evidence/quality-review-1.86-1.87-2026-12-20.md`（36 条 F-01..F-36，含 PoC 实测）与 `tools/quality-review-20261220/`。本轮已修 F-01/F-02/F-03/F-04/F-09/F-10；PoC 反向验证查找替换超时不会按段线性放大（12 段×100ms 总耗时 ~120ms）；其余中/低项（F-05 补丁导入 UI 线程/O(n²)、F-06 连通性取消 usage 落盘、F-07 回退后 UI tokens 少报、F-08 资产包并发改 Glossary、F-11+ 等）列入后续。

## 验证汇总
- Debug 构建 0 错误；完整 selftest **1399 / 1399 PASS**（`quality-fixes-selftest.log`）。
- 质量 PoC 重跑：TM 瞬时 IO 三种模式 `数据丢失=False`；Glossary 保存失败 `IOException` 并回滚；F-07 已知仍存在（未修，报告列为后续）。
- XUnity harness **62 / 62 PASS**；真实 Debug UI UIA 设置页确认“安装/更新 XUnity 汉化包…”按钮/状态/非 Unity 禁用原因可见（Twine 游戏按钮 disabled）。
- 安装版 1.87.3 selftest 待复核；未 push GitHub、未发 Release、未做签名证书。

## 仍未修 / 限制
- 质量审查 F-05/F-06/F-07/F-08 及 F-11..F-36 未在本版全修；H2 仅 PoC，默认不启用；XUnity 真实下载/Unity 实机未验；真实文件对话框/暂停回归在本轮代码修改前（1.87.2）完成，1.87.3 的剪贴板/OCR 生命周期改动仅构建+selftest，未重新跑 F8/F9 实机自动化（建议下一轮补）。
