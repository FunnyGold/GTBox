# GTBox 1.87.3/1.87.4 真实 UI 生命周期回归报告（2026-12-20）

## 0. 结论

- **最终结果（1.87.5 重建 Debug，含 G-07 `IsBusy` 取消恢复修复）：48 / 48 项 PASS（0 FAIL）**：
  - `FileVersion=1.87.5.0`，`ProductVersion=1.87.5+8054f3ee8ace3cd4529681e6dca55fc90e49bd5f`
  - `GTBox.exe` mtime `2026-12-20 05:53:46 +08:00`，SHA-256 `1df1d7abab7678733f5d0727eadb0745e38e1da499b3ed6b00cc09ab57a0f086`
  - 最终运行 `runs/r11-final`：`2026-12-20 06:04:06`–`06:05:58`（Windows PowerShell 5.1 STA，真实键盘热键、真实鼠标、真实剪贴板、UIA 读回、窗口截图 + 本机 OCR 状态行旁证）。
- **上一版已验证**：`1.87.4+8054f3e`（05:38:55，SHA-256 `065ebb23…d4cc6`）在 `runs/r9-final` 为 **47 / 47 PASS**；其唯一遗留的 G-07 僵尸加载窗观察项已由 lead 在 1.87.5 候选构建修复，本轮 `r10-final`/`r11-final` 复跑确认。
- 本任务开始时的 Debug 输出实际为 `1.87.3.0`（03:46:51），不含 `ShowIfHidden` 首次显示修复；**本次回归真实命中了该产品 bug（见 §4）**，由 lead 修复并重建后复跑通过。
- **G-07 修复已验证**：F9 慢请求在途时按 F8→Esc 取消后，恢复的旧窗不再停在「正在翻译…」僵尸加载态：UIA 原文保留、译文为空、`RetryButton.IsEnabled=True`、`CopyButton.IsEnabled=False`，状态行显示已取消并可重试提示；随后真实鼠标点击「重新翻译」重新进入加载并完成 `【译】…7777`（G-08）。详见 §5。
- 1.87.5 候选构建于 `r11-final` 启动时及报告更新前复核均为 `1.87.5+8054f3e`、mtime `05:53:46`；如之后再次重建，请用 §6 命令复跑。

## 1. 隔离与测试方法

- 隔离审计根：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\`
  - `data\`：未整目录复制真实数据；仅取模板 `settings.json` 并净化（Provider=`echo`、清空所有 API Key、关闭其它 Provider / 回退 / 更新检查 / 缓存 / 术语），空项目、空术语；`library.json` 只含 `DemoMv` 夹具隔离副本 `games\DemoMv-Lifecycle`，指向审计根内。
  - `data-slow\`：仅 G 使用；Provider=`openai` 指向本机 `127.0.0.1:59873` 的假慢服务（延迟 3500ms，仅工具目录内副本，不联网）。
  - **未修改** `E:\Downloads\DeepSeek\gtbox-library-test\data-wiring-visual` 或任何 H 盘/真实样本；未改产品源码、XAML、版本号；未 commit/push/Release/签名。
- 真实输入注入：`keybd_event` 发送 `Ctrl+Alt+Shift+F9/F8`、`Esc`、`Ctrl+A/Ctrl+V`；`mouse_event/SetCursorPos` 做真实点击、右键取消与拖选；剪贴板用 `System.Windows.Forms.Clipboard`。
- 白底 OCR 测试窗：`tools\ui-lifecycle-regression\ocr-test-window.ps1`（独立 WinForms 进程，860×560 @(1040,130)，白底黑字 `2468`，Arial Bold 104px）。非置顶但测试期间主窗口最小化、测试窗为前台；置顶测试窗会压住半透明遮罩导致无法拖选，故不置顶。
- OCR 语言：应用默认选中 `ja-JP`；本机探针实测同一白底窗截图中 `ja` 引擎读空，`en-US` 与 `zh-Hans-CN` 均正确读出 `2468`。因此 ENV-03 通过真实 UI 展开 `OcrLanguageCombo` 并选择「英语 en-US」，属真实用户可执行操作；选择后 C/D/E/G 均用 en-US。**未验证日文实拍 OCR**。
- 动态状态读法限制：`ClipboardTranslateWindow.xaml` 的 `StatusText` 设置了固定 `AutomationProperties.Name="剪贴板翻译状态"`，WPF UIA 的 Text/TextPattern 只返回该固定标签（`statusHelp` 为空），**UIA 读不到动态状态正文**；这不是产品 FAIL。原文/译文/只读性/按钮启用态全部由 UIA `ValuePattern`/`IsEnabled` 读回；可见状态行用窗口截图裁剪 `StatusText` 矩形并 3 倍放大，交给本机 `Windows.Media.Ocr`（`tools\ui-lifecycle-regression\ocr-read`）识别作旁证。OCR 对个别汉字会误读（如「重译…原文」→「里译…原戈」、「翻译剪贴板」→「译剪身」），故状态断言只取稳定关键词，并把原始 OCR 文本原样记入证据。

## 2. 最终逐项结果（`runs/r11-final/checks.json`，1.87.5 重建 Debug，48/48 PASS）

> `r9-final`（1.87.4）的 A–F、G-01–G-06 与本节逐项读数一致；1.87.5 的 `r11-final` 全部复跑通过，并新增 G-08。以下 A–F 括号中的读回值均为 `r11-final` 实测值；对应证据文件位于 `runs/r11-final/`（文件名与 `r9-final` 相同）。

### ENV 环境（3/3 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| ENV-01 | PASS | 被测 exe 版本/哈希/mtime 已记录（见 §0） |
| ENV-02 | PASS | 主窗口 `GTBox — 游戏翻译工作台`，按钮就绪；`pid=37648` |
| ENV-03 | PASS | 真实 UI 下拉选择 OCR 语言 `英语 en-US`；候选 `日语 ja-JP \| 英语 en-US \| 中文 zh-CN` |

### A) F9 真实热键 → 剪贴板英文 → 浮窗原文/译文（5/5 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| A-01 | PASS | 浮窗出现：Win32 标题 `GTBox · 剪贴板翻译`，UIA Name `GTBox 剪贴板翻译浮窗`，可见、hwnd `0x1209A0` |
| A-02 | PASS | UIA `SourceBox`=`Lifecycle A: Hello from clipboard 2468.`，`IsReadOnly=True` |
| A-03 | PASS | UIA `TargetBox`=`【译】Lifecycle A: Hello from clipboard 2468.` |
| A-04 | PASS | UIA 固定标签 `剪贴板翻译状态`（已知限制）；截图状态行 OCR≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens ． 1 ms`（即 完成 · 本地测试（回显） · 0 tokens · 1 ms） |
| A-05 | PASS | `CopyButton.IsEnabled=True`，`RetryButton.IsEnabled=True` |

截图：`docs/evidence/ui-lifecycle-A-f9-result.png`；读回：`runs/r11-final/A-f9-state.json`、`A-f9-window.ui.json`。

### B) 快速连续两次 F9 / 期间交错（4/4 PASS）
第一次剪贴板为 77,000+ 字符的 `B-FIRST-REQUEST …`，紧接着覆盖剪贴板为 `B-SECOND-FINAL 8642 wins` 并再次真实按 F9（echo 几乎即时，未强行声称重叠窗口，但验证连按代际/最终归属）。
| 项 | 结果 | 关键读回 |
|---|---|---|
| B-01 | PASS | 达到最终态：`RetryButton.IsEnabled=True`；状态 OCR≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens ． 0 ms` |
| B-02 | PASS | 最终原文=`B-SECOND-FINAL 8642 wins`（长度 24），第一次 B1 未覆盖 |
| B-03 | PASS | 最终译文=`【译】B-SECOND-FINAL 8642 wins`，不含 `B-FIRST-REQUEST` |
| B-04 | PASS | 未出现异常/翻译失败/已取消；译文非空 |

读回：`runs/r11-final/B-double-f9-state.json`，截图 `B-double-f9-result.png`。

### C) F8 真实热键 + 真实鼠标拖选白底测试窗 `2468`（6/6 PASS）
测试窗文本区域 `(1060,155,820×280)`，实际拖选从右下到左上覆盖 `2468`。
| 项 | 结果 | 关键读回 |
|---|---|---|
| C-01 | PASS | 遮罩可见：Win32 标题 `GTBox · 框选取词区域`，UIA Name `GTBox 屏幕区域选择遮罩`，rect `(0,0,1920,1080)`；框选期间剪贴板浮窗隐藏；UIA 文本 `按住鼠标左键框选要取词翻译的屏幕区域 · Esc 取消`、提示 `拖动框选要翻译的区域 · 虚拟屏幕 1920×1080 DIP` |
| C-02 | PASS | 鼠标松开后遮罩关闭 |
| C-03 | PASS | OCR 原文 UIA=`2468`，`SourceBox.IsReadOnly=False`（可编辑） |
| C-04 | PASS | OCR 译文 UIA=`【译】2468` |
| C-05 | PASS | 状态行 OCR≈`完 成 ． OCR en-US · Oms ． 识 别 284ms · 译 lms ． 本 地 测 试 〈 回 显 ） ． 0 tokens`（完成 · OCR en-US · 截图/识别/翻译耗时 · 本地测试（回显） · 0 tokens） |
| C-06 | PASS | `sourceReadOnly=False`、`retryEnabled=True`、`copyEnabled=True` |

截图：`docs/evidence/ui-lifecycle-C-overlay-fullscreen.png`、`ui-lifecycle-C-ocr-result.png`；读回：`runs/r11-final/C-ocr-state.json`、`C-overlay-window.json`。

### D) 真实修改 OCR 原文 → 真实点击「重新翻译」（5/5 PASS）
用真实鼠标点击 `SourceBox` 中心，再 `Ctrl+A`、剪贴板写入 `Edited OCR source 8642`、`Ctrl+V`，随后真实鼠标点击 `RetryButton` 中心（不是 UIA Invoke）。
| 项 | 结果 | 关键读回 |
|---|---|---|
| D-01 | PASS | UIA 原文变为 `Edited OCR source 8642`（与期望一致，且仍 `IsReadOnly=False`） |
| D-02 | PASS | `clicked=True`、`settled=True`；截图状态行 OCR≈`已 完 成 （ 里 译 修 改 后 的 原 戈 ） ． 本 地 测 试 （ 回 显 ） 司 tokens ． 0 ms`，即实际状态为「已完成（重译修改后的原文）· 本地测试（回显）· 0 tokens · 0 ms」；个别字为 OCR 误识，不影响结论 |
| D-03 | PASS | UIA 译文=`【译】Edited OCR source 8642`（含 8642，不含旧 `2468`） |
| D-04 | PASS | UIA 原文仍=`Edited OCR source 8642`，未回退 OCR 原始 `2468` |
| D-05 | PASS | 整个重译过程未弹出遮罩（`overlaySeenDuringRetranslate=False`） |

截图：`docs/evidence/ui-lifecycle-D-retranslated-result.png`；读回：`runs/r11-final/D-edited-source-state.json`、`D-retranslated-state.json`。

### E) 错误态重试：空白区域 F8 → 无文字错误态 → 点「重新翻译」应重新出现遮罩 → Esc（7/7 PASS）
拖选白底测试窗下半部纯白区域 `(1110,480,720×150)`（探针实测该区域像素 min=max=255 纯白，三种 OCR 语言均读空）。
| 项 | 结果 | 关键读回 |
|---|---|---|
| E-01 | PASS | F8 后遮罩出现，旧 OCR 浮窗被隐藏（`oldWindowVisible=False`） |
| E-02 | PASS | 空白区域 OCR 后最终态：UIA `source=«»`、`target=«»`；状态行 OCR≈`没 有 识 别 到 文 字 (OCR 语 言 en-US) 。 可 放 大 文 字 、 换 区 域 或 换 语 言 后 重 试 (CtrI+AIt+Shift+F8) 。`，即「没有识别到文字（OCR 语言 en-US）…」，非异常/崩溃 |
| E-03 | PASS | 错误态：`SourceBox.IsReadOnly=True`、`copyEnabled=False`、`retryEnabled=True` |
| E-04 | PASS | 真实鼠标点击「重新翻译」后，5s 内重新出现全屏遮罩 `GTBox · 框选取词区域` rect `(0,0,1920,1080)`；**没有**变成“原文为空，请修改或粘贴…”提示 |
| E-05 | PASS | 重新框选遮罩期间旧错误浮窗保持隐藏（`visibleClipWindow=False`），无新提示浮窗 |
| E-06 | PASS | 真实 `Esc` 取消：遮罩关闭 |
| E-07 | PASS | 恢复原无文字错误浮窗：状态行 OCR 仍为「没有识别到文字（OCR 语言 en-US）…」，`source=«»`、`target=«»`，未被“原文为空”覆盖 |

截图：`docs/evidence/ui-lifecycle-E-blank-error.png`、`ui-lifecycle-E-retry-overlay-fullscreen.png`、`ui-lifecycle-E-after-retry-esc.png`；读回：`runs/r11-final/E-blank-error-state.json`、`E-retry-overlay-window.json`、`E-after-retry-esc-state.json`。

### F) 取消框选恢复旧剪贴板译文浮窗（10/10 PASS）
先 F9 得到旧剪贴板译文浮窗（hwnd `0x1209A0`）：原文 `F old clipboard result 9753 stays intact.`，译文 `【译】F old clipboard result 9753 stays intact.`，状态 OCR≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens ． 0 ms`。
| 项 | 结果 | 关键读回 |
|---|---|---|
| F-01 | PASS | 前置旧浮窗可见，UIA 原文/译文正确，`retryEnabled=True` |
| F-02 | PASS | F8 后遮罩可见（`GTBox · 框选取词区域`），旧剪贴板浮窗隐藏（`oldClipVisible=False`） |
| F-03 | PASS | 真实 `Esc` 取消：遮罩关闭，旧浮窗重新可见，hwnd 仍 `0x1209A0` |
| F-04 | PASS | 恢复后 UIA 原文/译文与旧值**字符串完全相等**；状态行 OCR 与旧状态完全一致；复制/重试均可用 |
| F-05 | PASS | 第二次 F8 遮罩可见且旧浮窗隐藏 |
| F-06 | PASS | 真实右键取消：遮罩关闭，旧浮窗重新可见 |
| F-07 | PASS | 右键取消恢复后 UIA 原文/译文与旧值完全相等，状态行 OCR 与旧状态完全一致，按钮可用 |
| F-08 | PASS | F8 遮罩期间按 F9：600ms 后遮罩仍在、剪贴板浮窗未抢出、内容未改写 |
| F-09 | PASS | 真实 Esc 取消后旧浮窗恢复，仍是旧 `9753` 内容，不含期间剪贴板里的 `1357` |
| F-10 | PASS | 用 Esc 关闭旧浮窗后，F8→Esc：遮罩关闭且不产生新的空浮窗/异常窗口 |

截图：`docs/evidence/ui-lifecycle-F-f8-overlay-fullscreen.png`、`ui-lifecycle-F-after-esc-restored.png`、`ui-lifecycle-F-after-rightclick-restored.png`；读回：`runs/r11-final/F-old-clipboard-state.json`、`F-after-esc-state.json`、`F-after-rightclick-state.json`、`F-after-f8-f9-esc-state.json`。

### G) 假慢 Provider（3500ms）F9 在途 Esc / F8 / 取消恢复与重试（8/8 PASS，G-07 已修复）
仅工具目录 `fake-openai` 副本编译运行；监听 `127.0.0.1:59873`，服务日志显示 3 次真实 POST `/v1/chat/completions` 各耗时约 3.5–3.6s 并各返回 165 tokens（`audit\out\fake-openai-slow.log`：seq1=直接 Esc 关闭的首次请求，seq2=F8 取消的第二次请求，seq3=G-08 点击 Retry 重新发起的第三次请求）。
| 项 | 结果 | 关键读回 |
|---|---|---|
| G-01 | PASS | 慢会话 `S2-slow` 隔离数据启动成功，`pid=26780` |
| G-02 | PASS | F9 在途：浮窗可见；`RetryButton.IsEnabled=False`、`CopyButton.IsEnabled=False`、`target=«»`；状态行 OCR≈`正 在 译 剪 身 文 本 “ ． （ 复 用 当 前 引 / 术 语 / 还 存 / 预 算 ）`，对应「正在翻译剪贴板文本…（复用当前引擎/术语/缓存/预算）」 |
| G-03 | PASS | 在途真实 `Esc`：浮窗立即关闭（`clipWindowVisible=False`） |
| G-04 | PASS | 关闭后等待 4.8s（>3.5s 延迟）：旧回调未重新弹窗，无任何“异常”或其它可见非主窗口 |
| G-05 | PASS | 进程存活、未崩溃（`pid=26780 alive=True`） |
| G-06 | PASS | 第二次慢 F9 在途（`loadingBeforeF8=True`）按 F8：出现全屏遮罩且加载浮窗隐藏 |
| G-07 | PASS | 随后实际 Esc 取消：遮罩关闭（`overlayGone=True`）；再等 4.2s（>3.5s 延迟）复核恢复旧窗：`retryEnabled=True`、`copyEnabled=False`、`target=«»`、`SourceBox` 仍为 `G slow request: inflight then F8 overlay 7777`（原文保留）；进程存活（`pid=26780`）、无“异常”浮窗。状态行 OCR 原始≈`已 椒 消 正 旺 进 行 的 剪 - 译 · 原 戈 俣 留 ； 可 ， 新 译 “ 或 按 CtrI+AIt+Shift+F9 再 试 ·`（本机 OCR 个别汉字误识，可辨认「…或按 Ctrl+Alt+Shift+F9 再试」；实际文案由源码为「已取消正在进行的剪贴板翻译。原文保留；可点‘重新翻译’或按 Ctrl+Alt+Shift+F9 再试。」）；**不再停在加载态**，Retry 立即可用 |
| G-08 | PASS | 在 G-07 恢复的旧窗上真实鼠标点击 `RetryButton` 中心：立即重新进入加载（`reenterLoading=True`，`retryEnabled=False`），3.5s 后完成：UIA `SourceBox=«G slow request: inflight then F8 overlay 7777»`、`TargetBox=«【译】G slow request: inflight then F8 overlay 7777»`、`retryEnabled=True`；状态行 OCR≈`完 成 ． OpenAl 莪 容 接 囗 （ 推 荐 ） ． 165 tokens ． 3557 ms`（完成 · OpenAI 兼容接口（推荐） · 165 tokens · 3557 ms）；假服务日志 `seq=3` 对应新请求 3501ms 返回 165 tokens，证明 Retry 真实发起了新请求并成功 |

截图：`docs/evidence/ui-lifecycle-G-f9-inflight-loading.png`、`ui-lifecycle-G-after-inflight-f8-esc-cancelled-retryable.png`、`ui-lifecycle-G-08-retry-completed.png`；读回：`runs/r11-final/G-f9-inflight-loading-state.json`、`G-after-inflight-f8-esc-state.json`、`G-08-retry-completed-state.json`。

## 3. 中间轮次与脚本问题（均非最终产品失败）

- `runs/r1-core`、`r2-core`：脚本 UIA 枚举误写 `Automation.Scopes`（应为 `TreeScope`），加上当时 exe 处于其它代理重建/未修复状态，A–C 未触发有效检查。
- `runs/r3-core-1874`（exe 04:57:05 `1.87.4` 含生命周期重写但尚无首显修复）：A 超时，B/C 连带失败——真实命中首显 bug，见 §4。
- `runs/r4-core-1874fix`（exe 05:08:34 修复 `ShowIfHidden`）：A/B 通过；C 未检出遮罩是脚本 `Wait-Overlay` 局部变量闭包未回传，独立探针证明产品遮罩正常（rect 0,0,1920,1080、亮度 21）；状态文本 UIA 只读固定标签导致 A-04 误判，改用 OCR 旁证。
- `runs/r5-final`：修正遮罩检测后 C 遮罩与拖选成功，但 OCR 无文字——根因是默认 OCR 语言 `ja-JP` 对本机 Arial 数字 `2468` 返回空；同时审计 `out\` 目录被清理后未重建导致测试窗/假服务就绪文件写不出。E/F 在 r5 已通过。
- `runs/r6-final`：测试脚本误将白底测试窗设为 `TopMost=true`，与半透明遮罩/浮窗同属置顶层互相抢焦点，拖动与点击不可靠（非产品问题）；同时 D/E 级联。改回非置顶 + 真实 UI 选择 `en-US`。
- `runs/r7-final`：检测到 lead 的 `GTBox.exe --selftest` 正在运行，脚本主动退出避免干扰。
- `runs/r8-final`（同一 05:38:55 构建）：45 PASS / 2 FAIL，2 项均为 Windows OCR 对中文状态的个别字误识（D-02「重译→里译、原文→原戈」；G-02「翻译剪贴板→译剪身」），实际 UIA 值与加载禁用态均正确；`r9-final` 调整 OCR 关键词断言并保留原始读数，47/47 PASS。
- `r9-final` 运行时 `S1` 与 `S2` 均以正常关闭主窗口退出（此前部分运行 5s 内未退出时仅强杀本次启动的 PID；不作为产品缺陷判定）。
- `runs/r10-final`（1.87.5 重建 05:53:46，含 G-07 `IsBusy` 修复）：47 PASS / 1 FAIL；**G-07 产品行为已修复**（`retryEnabled=True`、`copyEnabled=False`、原文保留、target 空、状态行显示取消提示、G-08 真实点击 Retry 重试成功），唯一 FAIL 是脚本仍要求 OCR 精确识别「已取消/重新翻译」，而 13px 状态行被本机 OCR 误识为「已椒消/，新译」；G-08 已 PASS。
- `runs/r11-final`（同一 1.87.5 重建 05:53:46）：G-07 改为稳定关键词（「再试」/「F9」)+行为断言并保留 OCR 原始误识读数，**48 / 48 PASS**，作为报告最终结果。

## 4. 本轮发现并已由 lead 修复的产品 bug（重要）

**首次 F9/F8 浮窗不显示（`ShowIfHidden` 判断错误）**
- 定位：`src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs` 的 `ShowIfHidden` 在 1.87.3 生命周期重写中写成 `if (win.IsLoaded && !win.IsVisible) win.Show();`；新建 `ClipboardTranslateWindow`/`RegionSelectOverlay` 首次 `Show()` 前 `IsLoaded=false`，导致第一次 F9/F8 窗口永不显示；后续调用因为窗口从未创建/加载同样失败。
- 本回归证据：`runs/r3-core-1874/run.log`（exe 04:57:05，A 20s 超时、B/C 失败、无任何剪贴板/遮罩窗口）；`runs/r1-core`、`r2-core` 受构建交叠影响未形成有效结论。
- 修复后验证：lead 05:08 重建后 `r4-core-1874fix` A/B 通过、C 遮罩独立探针可见、E/F 在 `r5-final` 通过；最终 `r9-final`（05:38:55 构建）A–G 全通过，且同版本包含 F-07 tokens 改为「共 tokens（含回退尝试）」的展示改动（本轮 echo/慢 openai 无回退链，未单独验证 F-07 回退计数展示，归未验证）。

## 5. G-07 遗留问题（1.87.4 观察）与 1.87.5 修复验证

**1.87.4（`r9-final`）的观察项**：F9 在途被 F8 取代后，Esc 取消框选恢复的是已取消请求的加载浮窗，且一直停在加载态（`runs/r9-final/G-after-inflight-f8-esc-state.json`：`retryEnabled=False`、`copyEnabled=False`、`target=«»`、状态 OCR 为「正在翻译剪贴板文本…」，等待 4.2s 不变；无异常、无崩溃）。当时作为 UX 观察交 lead 判断，不计 FAIL。

**lead 修复（1.87.5 候选，exe mtime 05:53:46）**：`ClipboardTranslateWindow` 新增 `IsBusy`（`ShowLoading`/`ShowOcrLoading`/`ShowOcrBusy` 置 `true`，结果/错误置 `false`）；`TriggerScreenshotOcrAsync` 在取消框选恢复旧窗前若 `win.IsBusy`：
- F9 剪贴板加载态 → `win.ShowResult(win.SourceText, "", "已取消正在进行的剪贴板翻译。原文保留；可点“重新翻译”或按 Ctrl+Alt+Shift+F9 再试。")`；
- OCR 加载态 → `win.ShowOcrResult(win.SourceText, "", "已取消正在进行的 OCR 翻译。可重新框选（点“重新翻译”）或按 Ctrl+Alt+Shift+F8 再试。", canRetranslate: !string.IsNullOrWhiteSpace(win.SourceText))`。

**本回归验证（`runs/r10-final`、`runs/r11-final`，同 05:53:46 构建）**：
- **不再停在僵尸加载窗**：G-07 实际 `Esc` 取消后等 4.2s 复核，`runs/r11-final/G-after-inflight-f8-esc-state.json`：`source=«G slow request: inflight then F8 overlay 7777»`（原文保留）、`target=«»`、`SourceBox.IsReadOnly=True`、`retryEnabled=True`、`copyEnabled=False`；进程存活、无“异常”浮窗。
- **提示已取消/可重试**：状态行 OCR 原始≈`已 椒 消 正 旺 进 行 的 剪 - 译 · 原 戈 俣 留 ； 可 ， 新 译 “ 或 按 CtrI+AIt+Shift+F9 再 试 ·`（13px 小字将「已取消/正在/剪贴板/原文保留/重新翻译」个别字误识，结尾「或按 Ctrl+Alt+Shift+F9 再试」可辨认；更大倍率 4x 裁剪另可读到「…重新翻译…或按 Ctrl+Alt+Shift+F9 再试」）。产品实际文案与源码 `ShowResult` 的已取消提示一致；UIA 仍只能读固定标签「剪贴板翻译状态」这一已知限制不变。
- **Retry 真实可用（G-08）**：恢复后在 `RetryButton` 中心做真实鼠标点击 → 立刻重新进入加载态（`retryEnabled=False`）→ 约 3.5s 后完成：UIA `target=«【译】G slow request: inflight then F8 overlay 7777»`、`retryEnabled=True`、状态行 OCR≈`完 成 ． OpenAl 莪 容 接 囗 （ 推 荐 ） ． 165 tokens ． 3557 ms`；假服务日志新增 `seq=3` POST（3501ms、165 tokens）证明是真实新请求成功，而非旧回调回填。
- **未直接实测的对称分支**：OCR 加载态（`IsOcrMode && IsBusy`）下被 F8→Esc 取消恢复的分支未在真实 UI 中稳定构造——本机 OCR 识别仅约 0.3s，难以在 OCR 加载窗口内及时按下第二次 F8；该分支仅做源码走查与 `IsBusy` 状态转换核对，列为未验证，不宣称实测通过。F9 剪贴板在途分支已由 G-07/G-08 真实 UI 覆盖。

## 6. 复现方式

```powershell
# 先决条件（已构建产物随 tools/ui-lifecycle-regression 保留；如清理 bin 需重建）
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\ocr-read\OcrRead.csproj -c Debug
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\fake-openai\FakeOpenAi.csproj -c Debug

# 运行（Windows PowerShell 5.1，必须 -STA；约 2 分钟；运行前关闭其它 GTBox 实例/UI 自动化）
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\run-ui-lifecycle.ps1 -Stamp r11-final
# 可选参数：-SkipSlow 跳过 G；-ExePath <新构建 exe>；-AuditRoot 仅允许 gtbox-audit-* 下
```
脚本自动重建审计根下 `data`/`data-slow`/`games/DemoMv-Lifecycle`/`out` 与证据目录 `tools/ui-lifecycle-regression/runs/<Stamp>`；退出码 0=全 PASS、1=有 FAIL、2=致命异常。回归脚本只写审计根与自身 `runs/`，不写产品源码。

## 7. 限制与未验证清单

- **已验证 1.87.5 候选构建**：`FileVersion=1.87.5.0`、ProductVersion `1.87.5+8054f3ee…`、mtime `2026-12-20 05:53:46`、SHA-256 `1df1d7ab…f086`，`runs/r11-final` 48/48 PASS；更晚的构建需按 §6 复跑。
- **未直接实测 OCR 加载态被 F8→Esc 取消恢复**：本机 OCR 约 0.3s 完成，无法稳定在 OCR 加载窗口内二次按 F8；`IsOcrMode && IsBusy` 的 `ShowOcrResult(..., "已取消正在进行的 OCR 翻译。…", canRetranslate: source 非空)` 分支仅源码走查，未在真实 UI 中构造；F9 剪贴板在途分支已 G-07/G-08 实测。
- **未验证 F-07 回退 tokens 展示**：本轮主链路 echo/慢 openai 单次成功，未构建失败→回退链，状态行仅观察正常 token 文案。
- **未验证日文实拍 OCR / 多屏 / 非 100% DPI / 真实网络或付费 Provider**：本机该会话 OCR 实测 `ja` 引擎对白底 Arial 数字返回空，故通过真实 UI 选 `en-US` 验证生命周期；日文 OCR 自身识别质量不属本轮结论。多屏坐标/高 DPI 未覆盖。
- **未验证 H) 长更新通知 ThemedDialog 复测**：本轮聚焦剪贴板/OCR 生命周期，未重跑；沿用前轮 1.87.4 证据，不构成本轮新结论。
- **未验证真实游戏进程中的 OCR 截图遮挡**：测试用独立白底窗；浮窗隐藏/恢复与遮罩坐标已在 1920×1080 单屏实测。
- 状态行文字为截图 OCR 旁证，个别字存在误识；原文/译文/只读/按钮启用均来自 UIA，完成态经 UIA 框值 + 可见状态关键词双重核对。
- 本轮真实点击「重新翻译」使用 `mouse_event` 在 RetryButton UIA 中心坐标点击；「复制译文」按钮启用态已 UIA 读回，但未额外点击验证系统剪贴板写回。

## 8. 关键交付物

- 工具：`tools\ui-lifecycle-regression\run-ui-lifecycle.ps1`、`ocr-test-window.ps1`、`ocr-read\`、`fake-openai\`（工具目录副本）。
- 最终证据目录：`tools\ui-lifecycle-regression\runs\r11-final\`（`checks.json` 48 项、`run.log`、各状态/窗口 JSON、窗口与全屏截图、状态行 OCR 裁剪图；1.87.4 上一版 47 项证据保留在 `runs\r9-final\`，G-07 观察项原始证据在 `runs\r9-final\G-after-inflight-f8-esc-state.json`）。
- 文档截图（14 张）：`docs\evidence\ui-lifecycle-A-f9-result.png`、`ui-lifecycle-C-overlay-fullscreen.png`、`ui-lifecycle-C-ocr-result.png`、`ui-lifecycle-D-retranslated-result.png`、`ui-lifecycle-E-blank-error.png`、`ui-lifecycle-E-retry-overlay-fullscreen.png`、`ui-lifecycle-E-after-retry-esc.png`、`ui-lifecycle-F-f8-overlay-fullscreen.png`、`ui-lifecycle-F-after-esc-restored.png`、`ui-lifecycle-F-after-rightclick-restored.png`、`ui-lifecycle-G-f9-inflight-loading.png`、`ui-lifecycle-G-after-inflight-f8-esc-cancelled-retryable.png`（1.87.5 修复后取消恢复：提示可重试）、`ui-lifecycle-G-07-cancel-status-x4.png`（G-07 状态行 4x OCR 裁剪）、`ui-lifecycle-G-08-retry-completed.png`（点击 Retry 重试完成）；过时的 `ui-lifecycle-G-after-inflight-f8-esc-stuck-loading.png` 已移除。
- 历史轮次证据：`runs/r1-core`…`runs/r10-final`（含首显 bug 命中的 `r3-core-1874`、`r4-core-1874fix`，1.87.4 通过轮 `r9-final`，1.87.5 修复验证 `r10-final` 与最终 `r11-final`）。
