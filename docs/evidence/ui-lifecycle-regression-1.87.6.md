# GTBox 1.87.6 真实 UI 生命周期回归报告（A–G 48 项 + F22 OCR 语言切换同步重译源语言）

## 0. 结论

- **最终结果：56 / 56 项 PASS（0 FAIL）**，最终运行目录 [`runs/r12-1876-final`](../tools/ui-lifecycle-regression/runs/r12-1876-final/)：
  - 原 A–G 回归 **48 / 48 PASS**（ENV 3 + A 5 + B 4 + C 6 + D 5 + E 7 + F 10 + G 8），无回归。
  - 新增 **F22 场景 8 / 8 PASS**（`F22-01`–`F22-08`）。
  - 运行时间：`2026-12-20 09:12:22`–`09:15:08`（Windows PowerShell 5.1 `-STA`；真实键盘热键、真实鼠标拖选/点击、真实剪贴板、UIA 读回、窗口截图 + 本机 OCR 状态行旁证）。
- **被测构建**：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`
  - `FileVersion=1.87.6.0`，`ProductVersion=1.87.6+6fd98c5a31f68be4420f0c273f271339675652ec`，HEAD `6fd98c5`。
  - 最终运行实际使用 `mtime=2026-12-20 09:03:52 +08:00` 的 Debug 输出；`GTBox.exe` SHA-256 `f62265f9e0240ef0c5d298edff8469c9dd59dcba81fb36b0ff94d4695c3f2e13`；`GTBox.dll` SHA-256 `6b4f4fef33c971f50395f29cf36b3ba5a1dd10f9f26cc48657fb152e977cfb2e`（mtime 同为 `09:03:52`）。
  - **并发构建说明（已按要求先告知 lead）**：本子智能体开始于约 08:43（当时 exe 为 08:22:43 构建），准备最终运行时其他 agent 于 `09:03:52` 重新构建了 Debug 输出。`GTBox.exe` 字节未变（仍是 `f62265f9…`），但 `GTBox.dll` 已被更新（`6b4f4fef…`）；最终运行前后（09:12–09:15）exe/dll 的 mtime、SHA-256 完全一致，运行期间未被再次替换；启动前/结束后均无 GTBox 残留进程。报告定稿复核时（约 `09:20:25`）其他 agent 又刷新了一次 Debug 输出 mtime，但复核 SHA-256 仍为 exe `f62265f9…` / dll `6b4f4fef…`，**被测字节与最终运行完全一致**。工作树存在其他 agent 未提交改动。**本报告结果对应 `f62265f9…` + `6b4f4fef…` 的 1.87.6 Debug 输出（09:03:52 构建，09:20:25 同字节重建）**；若需要严格限定为 08:22 的原始构建，请用 §6 命令对固定构建复跑。
- **F22 结论**：OCR 结果浮窗打开时，经真实 UI 下拉切换 OCR 语言会同步 `Settings.SourceLang` 并落盘，随后真实点击「重新翻译」使用新源语言；未发现回归或产品缺陷。直接证据：隔离 `settings.json` 读回 + 假 OpenAI 服务记录的请求提示语 `源语言：英语/日语；目标语言：简体中文` 随下拉变化 + 切到 `zh-CN`（=目标语言）时 UI 命中「源语言与目标语言同为 zh-CN，未调用翻译」且无新请求。详见 §3。
- 本子智能体**未修改任何产品源码/版本号**，未 commit/push/Release/签名；仅改 `tools\ui-lifecycle-regression\` 下脚本与假服务日志，并新增本报告及 `docs\evidence\ui-lifecycle-1876-*.png`。旧 `runs\r11-final` 未动（仍为 75 个文件、`checks.json` mtime `06:05:58`）。

## 1. 隔离、工具与脚本改动

- 隔离审计根：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r12-1876-final2\`（新目录，未覆盖旧审计数据）：
  - `data\`：仅取模板 `settings.json` 净化（Provider=`echo`、清空 API Key、关闭其它 Provider/回退/更新检查/缓存/术语），空项目/术语；`library.json` 仅含 `DemoMv` 夹具隔离副本。用于 ENV/A–F 与 F22 前半段。
  - `data-slow\`：Provider=`openai` 指向本机 `127.0.0.1:59873` 的假慢服务（延迟 3500ms，仅工具目录内副本，不联网），用于 G 与 F22。
  - 未触碰 `data-wiring-visual` 或任何 H 盘/真实样本。
- 真实输入：`keybd_event` 发 `Ctrl+Alt+Shift+F9/F8`、`Esc`、`Ctrl+A/Ctrl+V`；`mouse_event/SetCursorPos` 真实点击「重新翻译」、右键取消与拖选白底测试窗 `2468`。白底 OCR 窗仍为 `tools\ui-lifecycle-regression\ocr-test-window.ps1`。
- **脚本改动（仅工具目录，保留 1.87.3–1.87.5 兼容）**：
  1. `tools\ui-lifecycle-regression\run-ui-lifecycle.ps1`：`ENV-01` 版本正则由 `^1\.87\.[345]\.0$` 放开为 `^1\.87\.[3456]\.0$`；新增 F22 段与 4 个辅助函数（`Get-IsolatedSettingsSnapshot`、`Wait-IsolatedSourceLang`、`Get-FakeOpenAiRequests`、`Get-AllCombosEvidence`）；重跑后脚本保持 UTF-8 BOM（Windows PowerShell 5.1 解析中文必需）。
  2. `tools\ui-lifecycle-regression\fake-openai\Program.cs`：请求日志新增 `langLine`（从发给模型的用户提示中提取 `源语言：…；目标语言：…` 行），用于直接观察翻译请求方向；回复内容、延迟、`texts` 字段保持原行为。
  3. `OcrRead.dll` 原先缺失（`ocr-read\bin` 不存在），已用 `dotnet build tools\ui-lifecycle-regression\ocr-read\OcrRead.csproj -c Debug` 重建；`FakeOpenAi.dll` 已用新日志逻辑重建。二者均在工具目录内。
- 动态状态行读取限制沿用旧结论：`ClipboardTranslateWindow` 的 `StatusText` 固定 `AutomationProperties.Name="剪贴板翻译状态"`，UIA 读不到动态正文；原文/译文/只读性/按钮启用态全部来自 UIA `ValuePattern`/`IsEnabled`，可见状态行以截图裁剪 3 倍放大后本机 Windows OCR 作旁证。OCR 对个别汉字会误读（如「重译修改后的原文」→「里译修改后的原戈」、「目标语言」→「目吾言」），报告保留原始读数并只用稳定关键词断言。

### 1.1 中间轮次（均为工具/脚本问题，非产品失败）

| 轮次 / 归档目录 | 结果 | 原因与处置 |
|---|---|---|
| `r12-1876-initial-ocr-reader-missing`（08:57） | 40 PASS / 8 FAIL（A-04、C-05、D-02、E-02、E-07、G-02、G-07、G-08） | 8 项全部因 `OcrRead.dll` 不存在导致状态 OCR 恒为空串；全部原文/译文/按钮/遮罩/进程行为已通过。重建读取器后消失。 |
| `r12-1876-run2-f22-pretranslate-state`（09:08–09:10） | 55 PASS / 1 FAIL（仅 F22-03） | 新增 F22 的等待条件只要求 `retryEnabled=True` 且原文含 `2468`；WPF 在 OCR 识别完成后、慢翻译仍进行时已调用 `ShowOcrResult(rendered,"", "识别完成…正在翻译")` 将 Retry 置为可用，脚本提前读回空译文误报。把前置等待改为同时要求译文含 `【译】2468` 后，最终轮 56/56 PASS。产品行为正常（慢翻译随后完成）。 |
| `r12-1876-final`（09:12–09:15） | **56 / 56 PASS** | 本报告最终证据。 |

## 2. 最终逐项结果（`runs/r12-1876-final/checks.json`）

### ENV 环境（3/3 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| ENV-01 | PASS | `FileVersion=1.87.6.0`；`ProductVersion=1.87.6+6fd98c5…`；mtime `2026-12-20 09:03:52`；SHA-256 `f62265f9…` |
| ENV-02 | PASS | 主窗口 `GTBox — 游戏翻译工作台`，主界面按钮就绪（S1 pid=36432） |
| ENV-03 | PASS | 真实 UI 下拉选择 `英语 en-US`；候选 `日语 ja-JP \| 英语 en-US \| 中文 zh-CN` |

### A) F9 真实热键 → 剪贴板英文 → 浮窗（5/5 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| A-01 | PASS | 浮窗可见：Win32 标题 `GTBox · 剪贴板翻译`，UIA Name `GTBox 剪贴板翻译浮窗`，hwnd `0x990956` |
| A-02 | PASS | `SourceBox=Lifecycle A: Hello from clipboard 2468.`，`IsReadOnly=True` |
| A-03 | PASS | `TargetBox=【译】Lifecycle A: Hello from clipboard 2468.` |
| A-04 | PASS | 状态行 OCR≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens ． 141 ms`（固定标签「剪贴板翻译状态」） |
| A-05 | PASS | `CopyButton.IsEnabled=True`，`RetryButton.IsEnabled=True` |

截图：[A-f9-result](ui-lifecycle-1876-A-f9-result.png)。

### B) 快速连续两次 F9（4/4 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| B-01 | PASS | 达到最终态：`retryEnabled=True`；OCR≈`完成 · 本地测试（回显） · 0 tokens · 0 ms` |
| B-02 | PASS | 最终原文 `B-SECOND-FINAL 8642 wins`（长度 24），未被第一次 B1 覆盖 |
| B-03 | PASS | 最终译文 `【译】B-SECOND-FINAL 8642 wins`，不含 `B-FIRST-REQUEST` |
| B-04 | PASS | 无异常/翻译失败/已取消；译文非空 |

### C) F8 遮罩 + 真实鼠标拖选白底窗 `2468`（6/6 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| C-01 | PASS | 全屏遮罩 `GTBox · 框选取词区域` rect `(0,0,1920,1080)`；旧浮窗 `clipWindowVisible=False` |
| C-02 | PASS | 拖选后 `overlayGone=True` |
| C-03 | PASS | OCR 原文 `2468`，`sourceReadOnly=False` |
| C-04 | PASS | 译文 `【译】2468`（echo） |
| C-05 | PASS | 状态行 OCR≈`完 成 ． OCR en-US ． Oms ． 识 别 301 ms · 译 lms ． 本 地 测 试 〈 回 显 ） ． 0 tokens` |
| C-06 | PASS | 原文可编辑；`retryEnabled=True`、`copyEnabled=True` |

截图：[C-ocr-result](ui-lifecycle-1876-C-ocr-result.png)、[C-overlay-fullscreen](ui-lifecycle-1876-C-overlay-fullscreen.png)。

### D) 真实修改 OCR 原文 → 真实点击「重新翻译」（5/5 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| D-01 | PASS | 真实点击原文框 + Ctrl+A/Ctrl+V 后 `source=Edited OCR source 8642` |
| D-02 | PASS | `clicked=True`、`settled=True`；OCR≈`已完成（重译修改后的原文）· 本地测试（回显）· 0 tokens · 0 ms`（个别字误读见 §1） |
| D-03 | PASS | 译文 `【译】Edited OCR source 8642`（含【译】与 8642，不再含 2468） |
| D-04 | PASS | 保留编辑后原文 `Edited OCR source 8642` |
| D-05 | PASS | 重译期间未弹出框选遮罩（`overlaySeenDuringRetranslate=False`） |

截图：[D-retranslated-result](ui-lifecycle-1876-D-retranslated-result.png)。

### E) 空白区无文字错误态 → 点重新翻译重新出现遮罩 → Esc 恢复（7/7 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| E-01 | PASS | F8 遮罩出现时旧 OCR 浮窗隐藏（`oldWindowVisible=False`） |
| E-02 | PASS | 状态行 OCR≈`没有识别到文字(OCR 语言 en-US)。可放大文字、换区域或换语言后重试(Ctrl+Alt+Shift+F8)。`；`source=`/`target=` 均为空 |
| E-03 | PASS | 错误态：`sourceReadOnly=True`、`copyEnabled=False`、`retryEnabled=True` |
| E-04 | PASS | 真实点击「重新翻译」后重新出现全屏遮罩 rect `(0,0,1920,1080)`（非「原文为空」） |
| E-05 | PASS | 遮罩期间旧错误浮窗保持隐藏（`visibleClipWindow=False`） |
| E-06 | PASS | Esc 后 `overlayGone=True` |
| E-07 | PASS | 恢复原错误态，状态仍为「没有识别到文字…」、不含「原文为空」，source/target 为空 |

截图：[E-blank-error](ui-lifecycle-1876-E-blank-error.png)、[E-retry-overlay-fullscreen](ui-lifecycle-1876-E-retry-overlay-fullscreen.png)。

### F) 旧 F9 浮窗 → F8 隐藏 → Esc / 右键取消恢复同 HWND 同内容；F8 期间 F9 不抢出（10/10 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| F-01 | PASS | 旧剪贴板浮窗可见，hwnd `0x990956`；source=`F old clipboard result 9753 stays intact.`；target=`【译】F old clipboard result 9753 stays intact.`；OCR 状态≈`完成 · 本地测试（回显） · 0 tokens · 0 ms`；`retryEnabled=True` |
| F-02 | PASS | F8 遮罩 `GTBox · 框选取词区域` 可见，旧剪贴板浮窗隐藏（`oldClipVisible=False`） |
| F-03 | PASS | Esc 取消：`overlayGone=True`，旧窗重新可见（hwnd `0x990956`） |
| F-04 | PASS | `sameHwnd=True`；source/target/状态 OCR 与旧窗逐字一致；Retry/Copy 均可用 |
| F-05 | PASS | 第二次 F8 遮罩可见；右键前记录 `hiddenF2=True`（旧浮窗隐藏，作为断言依据）；详情中的 `oldClipVisible=True` 是右键后已恢复的复核值 |
| F-06 | PASS | 真实右键取消：遮罩关闭，旧浮窗重新可见 |
| F-07 | PASS | `sameHwnd=True`；source/target/状态 OCR 与旧窗完全一致；Retry/Copy 均可用 |
| F-08 | PASS | F8 遮罩期间按 F9：`overlayStillVisible=True`、`clipWindowVisible=False`，未抢出/改写 |
| F-09 | PASS | 随后 Esc：旧窗恢复且仍是旧内容（不含 1357） |
| F-10 | PASS | 无旧浮窗时 F8→Esc：`overlayGone=True`，无僵尸/空浮窗 |

截图：[F-after-esc-restored](ui-lifecycle-1876-F-after-esc-restored.png)。

### G) 假慢 Provider（3500ms）：F9 在途 Esc / F8→Esc 取消恢复可重试 + 点击重译（8/8 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| G-01 | PASS | 慢隔离会话启动成功：pid=376；port=59873；delay=3500ms |
| G-02 | PASS | F9 在途：浮窗可见、`retryEnabled=False`；状态行 OCR≈`正在翻译剪贴板文本…（复用当前引擎/术语/缓存/预算）`（个别字误读，保留原文） |
| G-03 | PASS | 在途按 Esc：`clipWindowVisible=False` 立即关闭 |
| G-04 | PASS | 等待 4.8s（>3.5s）后旧回调不重弹窗、无「异常」浮窗，可见非主窗数量 0 |
| G-05 | PASS | `pid=376 alive=True`，未崩溃 |
| G-06 | PASS | 在途按 F8：`loadingBeforeF8=True`，遮罩 `GTBox · 框选取词区域` 可见，加载浮窗隐藏（`clipVisibleDuringOverlay=False`） |
| G-07 | PASS | F8→Esc 取消后恢复旧窗：`alive=True`、`overlayGone=True`、`retryEnabled=True`、`copyEnabled=False`、原文保留、`target=` 空；状态 OCR≈`已取消正在进行的剪贴板翻译。原文保留；可点重新翻译，或按 Ctrl+Alt+Shift+F9 再试。`（OCR 个别字误读），无「异常/正在翻译」 |
| G-08 | PASS | 真实点击「重新翻译」：`clicked=True`、`reenterLoading=True`、`settled=True`；source=`G slow request: inflight then F8 overlay 7777`；target=`【译】G slow request: inflight then F8 overlay 7777`；状态 OCR≈`完成 · OpenAI 兼容接口（推荐） · 165 tokens · 3555 ms` |

截图：[G-07-cancelled-retryable](ui-lifecycle-1876-G-07-cancelled-retryable.png)、[G-07-status-x3](ui-lifecycle-1876-G-07-status-x3.png)、[G-08-retry-completed](ui-lifecycle-1876-G-08-retry-completed.png)。

## 3. 新增 F22：OCR 结果浮窗打开时切换 OCR 语言 → 重新翻译，源语言同步（8/8 PASS）

**场景设计**：F22 在 G 之后的 S2 慢会话（假 OpenAI，3500ms）执行，便于直接读取实际发往翻译引擎的请求提示语。初始 `Settings.SourceLang=ja / TargetLang=zh-CN`，OCR 下拉默认 `ja-JP`。真实 UI 下拉选择 `en-US` 后 F8 拖选白底窗 `2468` 得到 OCR 结果浮窗；随后在**浮窗保持打开（同一 HWND）**时依次真实下拉切换 `en-US → ja-JP → zh-CN → en-US`，每次切换后读隔离 `settings.json` 的 `SourceLang/TargetLang`，再真实点击浮窗「重新翻译」，读回 UIA 原文/译文/按钮、状态行 OCR 及假服务请求日志。

| 项 | 结果 | 关键读回 |
|---|---|---|
| F22-01 | PASS | 前置：慢会话初始 `settings.SourceLang=ja`、`TargetLang=zh-CN`（Provider=`openai`）；已有 G 请求 3 条（均 `源语言：日语；目标语言：简体中文`） |
| F22-02 | PASS | 此时仅有剪贴板(F9)模式旧浮窗；真实下拉选 `英语 en-US` 成功，但按 F-22 设计**不误改**源语言：等待后 `settings.SourceLang=ja`、`TargetLang=zh-CN`。主窗 UIA 仅 1 个 ComboBox（`OcrLanguageCombo / 截图OCR语言`，选中 `日语 ja-JP`），见 `F22-01-main-combos-before.json` |
| F22-03 | PASS | F8 框选 → OCR 结果浮窗（hwnd `0x4F0990`）：`source=2468`、`sourceReadOnly=False`、`target=【译】2468`、`retryEnabled=True`、`copyEnabled=True`；状态 OCR≈`完成 · OCR en-US · 0ms · 识别 311ms · 译 3508ms · OpenAI 兼容接口（推荐） · 165 tokens` |
| F22-04 | PASS | OCR 成功(en-US)后 `settings.SourceLang=en`、`TargetLang=zh-CN` 已落盘；假服务新增请求 `seq=4`，`texts=["2468"]`，`langLine="源语言：英语；目标语言：简体中文"` |
| F22-05 | PASS | 浮窗打开时真实下拉 `en-US→ja-JP`：`chosen=日语 ja-JP`；`settings.SourceLang=ja`、`TargetLang=zh-CN` 落盘；`sameHwnd=True`（浮窗未换/未关）；请求数 `4→4`（仅切下拉尚未发请求，浮窗仍显示旧译文 `【译】2468`） |
| F22-06 | PASS | 在 ja-JP 下真实点击「重新翻译」：`clicked=True`、`reenterLoading=True`、`settled=True`；`source=2468`、`target=【译】2468`；状态 OCR≈`已完成（重译修改后的原文）· OpenAI 兼容接口（推荐） · 165 tokens · 3513 ms`（个别字误读）；假服务新增请求 `seq=5`，`texts=["2468"]`，`langLine="源语言：日语；目标语言：简体中文"`；`settings.SourceLang=ja` |
| F22-07 | PASS | 浮窗打开时真实下拉 `ja-JP→zh-CN`（=TargetLang）：`chosen=中文 zh-CN`；`settings.SourceLang=zh-CN`、`TargetLang=zh-CN` 落盘；真实点击「重新翻译」后 `source=2468` 保留、`target=` 清空、`retryEnabled=True`、`copyEnabled=False`；状态 OCR 归一化后≈`OCR识别完成(zh-CN)。当前源语言与目标语言同为zh-CN，未调用翻译；请到设置切换目标语言后点“重新翻译”，或选择其它OCR语言。`（原始读数中「目标语言」误识为「目吾言」等）；请求数 `5→5` **无新增翻译请求**；重译后 `SourceLang` 仍为 `zh-CN` |
| F22-08 | PASS | 再真实下拉 `zh-CN→en-US`：`chosen=英语 en-US`；`settings.SourceLang=en`、`TargetLang=zh-CN`；真实点击「重新翻译」后 `clicked=True`、`reenterLoading=True`、`settled=True`；`source=2468`、`target=【译】2468`；状态 OCR≈`已完成（重译修改后的原文）· OpenAI 兼容接口（推荐） · 165 tokens · 35 ms`；假服务新增请求 `seq=6`，`texts=["2468"]`，`langLine="源语言：英语；目标语言：简体中文"`；最终 `settings.SourceLang=en`、`TargetLang=zh-CN`（目标语言全程未被改写） |

**设置落盘时间线**（均读自 `r12-1876-final2\data-slow\settings.json`，证据在 `runs/r12-1876-final/F22-*-settings*.json`）：

| 节点 | SourceLang | TargetLang |
|---|---|---|
| F22 前（初始） | `ja` | `zh-CN` |
| 剪贴板旧浮窗存在时下拉选 en-US（未同步，符合设计） | `ja` | `zh-CN` |
| OCR(en-US) 成功并翻译完成 | `en` | `zh-CN` |
| 浮窗打开时下拉切 ja-JP | `ja` | `zh-CN` |
| ja-JP 下重译完成 | `ja` | `zh-CN` |
| 浮窗打开时下拉切 zh-CN | `zh-CN` | `zh-CN` |
| zh-CN 下点重译（源=目标，未调用翻译） | `zh-CN` | `zh-CN` |
| 浮窗打开时下拉切回 en-US | `en` | `zh-CN` |
| en-US 下重译完成（最终） | `en` | `zh-CN` |

**代码行为佐证（只读核对，未修改；行号按最终核对时的工作副本，其他 agent 并发改动使 Clipboard.cs 行号较 08:43 初读后移约 16 行，逻辑未变）**：
- `src\GTBox.App\Views\ConstructivistShellWindow.Clipboard.cs:250-267` `OnOcrLanguageSelectionChanged`：仅当 `_clipboardTranslateWindow is { IsLoaded: true, IsOcrMode: true } && !_clipboardTranslateWindowClosed` 时执行 `var lang = SelectedOcrLanguage(); _lastOcrLang = lang; SyncOcrSourceLanguage(lang)`；剪贴板(F9)模式不改写用户源语言（对应 F22-02）。
- 同文件 `:380-386` `SyncOcrSourceLanguage`：`en-US→en`、`zh-CN→zh-CN`、其它→`ja`；仅当设置值不同才写 `_vm.SelectedSourceLang = opt`。`MainViewModel.cs:863-872` 的 setter 写 `Settings.SourceLang = value.Code` 并 `SaveSettingsDebounced()`；`:1489-1505` 为 450ms `DispatcherTimer` 防抖落盘 `SettingsStore.Save(Settings)`（对应各节点 `settings.json` 读回）。
- 同文件 `:501-506`：OCR 成功后以当前下拉 `SelectedOcrLanguage()` 兜底同步；`:561-585` `RetranslateEditedOcrAsync`：重译前再次 `var ocrLang = SelectedOcrLanguage(); _lastOcrLang = ocrLang; SyncOcrSourceLanguage(ocrLang);`（`:574-576`），若 `Settings.SourceLang == Settings.TargetLang` 则直接显示「当前源语言与目标语言同为 …，未调用翻译」并 `return`（`:577-584`），在 `BeginClipboardOperation/TranslateClipboardTextAsync`（`:585-589`）之前（对应 F22-07 无新请求）。
- `MainViewModel.Clipboard.cs:89-90`：翻译调用前快照 `var from = Settings.SourceLang; var to = Settings.TargetLang;` 并传入 `LocalTranslationServer.TranslateOneWithUsageAsync(sourceText, from, to, …)`（`:129`）；`GTBox.Core\Translation\Providers.cs:200-211` OpenAI 兼容 Provider 将 `源语言：{NativeName(source)}；目标语言：{NativeName(target)}` 写入用户提示（`:201-202`）；`Languages.cs:57` 起 `NativeName` 映射 `en→英语`、`ja→日语`、`zh-CN→简体中文`。因此假服务记录的 `langLine` 变化直接对应翻译请求源语言方向变化（`seq=4 英语 → seq=5 日语 → seq=6 英语`，全部目标 `简体中文`），而不仅是间接推断。

**F22 截图证据**：[en-US OCR 结果](ui-lifecycle-1876-F22-en-ocr-result.png)、[切到 ja-JP 后浮窗仍显示旧译文（同窗）](ui-lifecycle-1876-F22-switched-to-ja.png)、[ja-JP 重译完成](ui-lifecycle-1876-F22-retranslate-ja-completed.png) 与 [状态行 3× OCR 原图](ui-lifecycle-1876-F22-status-ja-x3.png)、[zh-CN 同源同目标未调用翻译](ui-lifecycle-1876-F22-retranslate-zh-same-language.png) 与 [状态行 3× 原图](ui-lifecycle-1876-F22-status-zh-x3.png)、[切回 en-US 重译完成](ui-lifecycle-1876-F22-back-en-completed.png) 与 [状态行 3× 原图](ui-lifecycle-1876-F22-status-en-x3.png)。

## 4. 缺陷与未直接验证项

- **未发现产品缺陷/回归**：最终轮 56/56 通过；中间失败分别归因于 OCR 读取器缺失与脚本等待条件过早，均非产品问题。未向 lead 报告产品 bug。
- **未直接验证 / 限制**：
  1. **独立的可见「源语言」选择控件读回未直接验证**：本构建主窗 UIA 仅暴露 1 个 ComboBox（`OcrLanguageCombo`），`SelectedSourceLang` 未发现绑定到可见 XAML 控件；因此无法从另一个可见下拉读回源语言。已改为直接验证持久化 `Settings.SourceLang`、UI 源=目标分支行为及实际翻译请求提示语方向（强于设置文件间接证据），不把未读回的控制项宣称为已验证。
  2. A–G 的 echo 引擎本身不在译文/状态中体现源→目标方向；F22 改用假 OpenAI 的请求提示语直接观测方向，但仍是本地假服务，**未调用真实 OpenAI/DeepSeek 网络**。
  3. OCR 仅用白底 Arial `2468` 验证 `en-US`（及 E 空白区无文字）；**未验证日文/中文实际图片 OCR 准确率**，F22 切到 `ja-JP`/`zh-CN` 后只是对既有 OCR 原文 `2468` 重新翻译，不重新识别。
  4. 状态行动态文本只能靠 Windows OCR 旁证，个别字符会误识；结论以 UIA 原文/译文/按钮、设置文件、请求日志等硬证据为主。
  5. Debug 构建 + 隔离数据 + 本机 `1920×1080` 主屏；未做 Release/签名/发布验证。
  6. 构建并发：最终结果基于 09:03:52 重建的 Debug 输出（包含当时工作树其他 agent 的未提交改动；exe 字节与 08:22 一致，dll 哈希不同）。无法把结果排他地归因于 pure HEAD `6fd98c5` 源码；如发布验证需要请固定构建后复跑。
  7. `.ocr-read`/`fake-openai` 的 `bin` 属构建产物；若被清理需按 §5 重建，否则状态行 OCR 证据会缺失（首轮 8 个误报即此原因）。

## 5. 复现方式

```powershell
# 1) 前置：关闭其它 GTBox 进程/UI 自动化；确认当前 Debug 构建
Get-Item E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe |
  Select-Object LastWriteTime,@{n='Version';e={$_.VersionInfo.ProductVersion}},
                @{n='Sha256';e={(Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}}

# 2) 若工具 bin 被清理，先重建（仅工具目录）
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\ocr-read\OcrRead.csproj -c Debug
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\fake-openai\FakeOpenAi.csproj -c Debug

# 3) Windows PowerShell 5.1，必须 -STA；约 2 分 45 秒；-AuditRoot 用新的 gtbox-audit-* 子目录，-Stamp 用新的 runs 名
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass `
  -File E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\run-ui-lifecycle.ps1 `
  -RepoRoot E:\Downloads\DeepSeek\GTBox `
  -AuditRoot E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r12-1876-rerun `
  -Stamp r12-1876-rerun
# 读取 tools\ui-lifecycle-regression\runs\<Stamp>\checks.json 与 run.log
```

脚本可选 `-SkipSlow`（跳过 G/F22，二者依赖假慢服务）；`-ExePath <exe>` 可指定固定构建；不得在非 `gtbox-audit-*` 根运行（脚本拒绝）。

## 6. 关键交付物

| 交付物 | 路径 |
|---|---|
| 本报告 | [docs/evidence/ui-lifecycle-regression-1.87.6.md](ui-lifecycle-regression-1.87.6.md) |
| 最终逐项结果/时间线/版本哈希 | [runs/r12-1876-final/checks.json](../tools/ui-lifecycle-regression/runs/r12-1876-final/checks.json)、[run.log](../tools/ui-lifecycle-regression/runs/r12-1876-final/run.log) |
| F22 状态/设置快照/请求日志 | `runs/r12-1876-final/F22-00-*.json` … `F22-08-*.json`（含 `F22-02-ocr-en-new-requests.json`、`F22-06-retranslate-ja-new-requests.json`、`F22-08-back-en-new-requests.json`、各 `F22-*-settings*.json`） |
| 最终运行全量截图与 OCR 裁剪 | `tools/ui-lifecycle-regression/runs/r12-1876-final/*.png`、`*.ui.json`、`*.windows.json` |
| 归档中间轮次（非产品失败） | `runs/r12-1876-initial-ocr-reader-missing/`、`runs/r12-1876-run2-f22-pretranslate-state/` |
| 交付截图（docs/evidence） | `docs/evidence/ui-lifecycle-1876-A-f9-result.png`、`…-C-ocr-result.png`、`…-C-overlay-fullscreen.png`、`…-D-retranslated-result.png`、`…-E-blank-error.png`、`…-E-retry-overlay-fullscreen.png`、`…-F-after-esc-restored.png`、`…-G-07-cancelled-retryable.png`、`…-G-07-status-x3.png`、`…-G-08-retry-completed.png`、`…-F22-*.png`（共 18 张） |
| 回归工具（已扩展，保留旧版本兼容） | [run-ui-lifecycle.ps1](../tools/ui-lifecycle-regression/run-ui-lifecycle.ps1)、[fake-openai/Program.cs](../tools/ui-lifecycle-regression/fake-openai/Program.cs) |
| 旧基线（未修改） | `tools/ui-lifecycle-regression/runs/r11-final/`（1.87.5，48/48）与 [ui-lifecycle-regression-2026-12-20.md](ui-lifecycle-regression-2026-12-20.md) |
