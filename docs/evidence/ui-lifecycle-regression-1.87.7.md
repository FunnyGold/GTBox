# GTBox 1.87.7 真实 UI 生命周期回归报告（A–G 48 项 + F22 8 项）

## 0. 结论

- **最终结果：56 / 56 项 PASS（0 FAIL）**，最终运行目录 [`runs/r13-1877-final`](../tools/ui-lifecycle-regression/runs/r13-1877-final/)：
  - 原 A–G 回归 **48 / 48 PASS**（ENV 3 + A 5 + B 4 + C 6 + D 5 + E 7 + F 10 + G 8），未发现回归。
  - **F22 场景 8 / 8 PASS**（`F22-01`–`F22-08`）。
  - 最终轮运行时间：`2026-12-20 10:29:45`–`10:32:29`（Windows PowerShell 5.1 `-STA`；约 2 分 43 秒；真实全局热键、真实鼠标拖选/点击、真实剪贴板、UIA 读回、窗口截图 + 本机 Windows OCR 状态行旁证）。
- **被测构建（固定 Debug 输出，本次运行前后逐字节一致）**：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`
  - `FileVersion=1.87.7.0`；`ProductVersion=1.87.7+4b63c26a1cf2919f61fbe7eb04dfd76f0cfb163e`；对应 `main` HEAD `4b63c26`。
  - `GTBox.exe`：大小 `195072` 字节，`mtime=2026-12-20 10:17:38 +08:00`，SHA-256 `898112bcdd1df27a7276a3792714ca78e14834612032775c7f70e3ff7ffc6292`。
  - `GTBox.dll`：大小 `2229760` 字节，`mtime=2026-12-20 10:17:38 +08:00`，SHA-256 `4a1fe02b1ee437c491ed15183b6cc98d600b496d08decc2e89c1dbafba09762e`。
  - 运行前（约 `10:28:50`）与最终轮结束后复核：`GTBox.exe`/`GTBox.dll` 的 `mtime`、大小、SHA-256 **完全一致**，运行期间未被重建/替换；结束后无 GTBox / FakeOpenAi 残留进程。
  - 透明说明：开始时（约 `10:18`）`git status` 干净；准备/运行期间其他 agent 在工作树改动了 `src\GTBox.App\Views\ConstructivistShellWindow.xaml`（未提交，**不是本子智能体改动**），但 Debug 输出始终保持 `10:17:38` 的上述字节，未重新构建。因此本报告结论对应那组固定 Debug 二进制，不覆盖该 XAML 后续改动。
- **F22 结论**：OCR 结果浮窗打开时经真实下拉切换 OCR 语言，会同步 `Settings.SourceLang` 并落盘，随后真实点击「重新翻译」按新源语言发起请求；切到 `zh-CN`（=目标语言）时命中同语言分支、未调用翻译、无新增请求。假服务真实记录的请求提示语依次为 `英语→简体中文`（seq=4）、`日语→简体中文`（seq=5）、无新增请求（仍为 5 条）、`英语→简体中文`（seq=6）。详见 §3。
- 本子智能体**未修改任何产品源码/版本号**，未 commit/push/Release/签名；改动仅限 `tools\ui-lifecycle-regression\`（脚本与工具构建产物）并新增本报告与 `docs\evidence\ui-lifecycle-1877-*.png`（18 张）。旧 `runs\r11-final`、`runs\r12-1876-final` 等证据全部保留未动。

## 1. 隔离、工具与脚本改动

- 隔离审计根：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r13-1877-final2\`（新目录，未覆盖旧审计数据）：
  - `data\`：仅取模板 `settings.json` 净化（Provider=`echo`、清空 API Key、关闭其它 Provider/回退/更新检查/缓存/术语），空项目/术语；`library.json` 仅含 `DemoMv` 夹具隔离副本。用于 ENV/A–F 与 F22 前置前的 S1 会话。
  - `data-slow\`：Provider=`openai` 指向本机 `127.0.0.1:59873` 的假慢服务（延迟 3500ms，仅工具目录内副本，不联网），用于 G 与 F22。
  - 未触碰 `data-wiring-visual` 或任何 H 盘/真实样本。
- 真实输入沿用旧脚本：`keybd_event` 发 `Ctrl+Alt+Shift+F9/F8`、`Esc`、`Ctrl+A/Ctrl+V`；`mouse_event/SetCursorPos` 真实点击「重新翻译」、右键取消与拖选白底测试窗 `2468`。白底 OCR 窗仍为 `tools\ui-lifecycle-regression\ocr-test-window.ps1`。
- **工具准备**：开始时 `ocr-read\bin`、`fake-openai\bin` 不存在，已用 `dotnet build ... -c Debug` 仅重建工具目录内的 `OcrRead.dll` 与 `FakeOpenAi.dll`（源码未改），保证状态行 OCR 旁证与假服务 `langLine` 日志可用。
- **脚本改动（仅工具目录，保留 1.87.3–1.87.6 兼容，最终仍为 UTF-8 BOM）**：
  1. `tools\ui-lifecycle-regression\run-ui-lifecycle.ps1`：`-Stamp` 默认值改为 `r13-1877-final`；`ENV-01` 版本正则由 `^1\.87\.[3456]\.0$` 放开为 `^1\.87\.[34567]\.0$`。
  2. 首轮暴露 `F22-03` 对状态行 OCR 的「完成」二字过严后，把该前置断言调整为：状态 OCR 含完成标记（`完成` 或 `完` 后接 OCR 丢字形成的点号）**且**含 `OCR` **且**含 `tokens`；其余硬断言（原文 2468、可编辑、译文【译】2468、Retry 可用）不变。属于 OCR 旁证容错，不是产品改动。
- 动态状态行读取限制沿用旧结论：`ClipboardTranslateWindow` 的 `StatusText` 固定 `AutomationProperties.Name="剪贴板翻译状态"`，UIA 读不到动态正文；原文/译文/只读性/按钮启用态全部来自 UIA `ValuePattern`/`IsEnabled`，可见状态行以截图裁剪 3 倍放大后本机 Windows OCR 作旁证。OCR 对个别汉字会误读（如「重译修改后的原文」→「里译修改后的原戈」），报告保留原始读数，只用稳定关键词/硬证据断言。

### 1.1 中间轮次（脚本 OCR 断言问题，非产品失败）

| 轮次 / 归档目录 | 结果 | 原因与处置 |
|---|---|---|
| `r13-1877-run1-f22-ocr-variant`（10:24:22–10:27:14，真实 UI 首轮） | 55 PASS / **1 FAIL**（仅 F22-03） | 其余 55 项全过；F22-03 的 UIA 硬证据全部正常（`source=2468`、`readOnly=False`、`target=【译】2468`、`retryEnabled=True`、`overlayGone=True`），慢服务也已返回（状态行 OCR 显示 `OCR en-US`、`识别 275ms`、`译 3507ms`、`165 tokens`），仅 Windows OCR 把「完成」读成 `完 ．` 导致 `-match '完成'` 失败。判定为脚本 OCR 断言过脆，调整 F22-03 状态容错后重跑，产品行为正常。原始证据完整保留。 |
| `r13-1877-final`（10:29:45–10:32:29） | **56 / 56 PASS** | 本报告最终证据。 |

> 首轮使用的审计根为 `...\ui-lifecycle-regression\r13-1877-final\`（末级目录），最终轮审计根为 `...\r13-1877-final2\`；两轮运行目录分别归档在 `runs\r13-1877-run1-f22-ocr-variant\` 与 `runs\r13-1877-final\`。

## 2. 最终逐项结果（`runs/r13-1877-final/checks.json`，checks 首项 `10:29:46.974`，末项 `10:32:28.078`）

### ENV 环境（3/3 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| ENV-01 | PASS | `FileVersion=1.87.7.0`；`ProductVersion=1.87.7+4b63c26a1cf2919f61fbe7eb04dfd76f0cfb163e`；`mtime=2026-12-20 10:17:38`；SHA-256 `898112bc…6292` |
| ENV-02 | PASS | S1 主窗口 `GTBox — 游戏翻译工作台`，pid `35924`，主界面按钮就绪 |
| ENV-03 | PASS | 真实 UI 下拉选择 `英语 en-US`；候选 `日语 ja-JP \| 英语 en-US \| 中文 zh-CN`；主窗 ComboBox 数量 1（`OcrLanguageCombo`） |

### A) F9 真实热键 → 剪贴板英文 → 浮窗（5/5 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| A-01 | PASS | 浮窗可见：Win32 标题 `GTBox · 剪贴板翻译`，UIA Name `GTBox 剪贴板翻译浮窗`，hwnd `0x3E09A4` |
| A-02 | PASS | `SourceBox=«Lifecycle A: Hello from clipboard 2468.»`，`IsReadOnly=True` |
| A-03 | PASS | `TargetBox=«【译】Lifecycle A: Hello from clipboard 2468.»` |
| A-04 | PASS | 状态行 OCR≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens ． 135 ms`（固定标签「剪贴板翻译状态」） |
| A-05 | PASS | `CopyButton.IsEnabled=True`，`RetryButton.IsEnabled=True` |

截图：[A-f9-result](ui-lifecycle-1877-A-f9-result.png)。

### B) 快速连续两次 F9（4/4 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| B-01 | PASS | 达到最终态：`retryEnabled=True`；OCR≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens ． 0 ms` |
| B-02 | PASS | 最终原文 `B-SECOND-FINAL 8642 wins`（长度 24），未被第一次 B1 覆盖 |
| B-03 | PASS | 最终译文 `【译】B-SECOND-FINAL 8642 wins`，不含 `B-FIRST-REQUEST` |
| B-04 | PASS | 无「剪贴板翻译异常/翻译失败」等误报；状态行 OCR 只含完成/本地测试（回显） |

### C) F8 遮罩 + 真实鼠标拖选白底窗 `2468`（6/6 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| C-01 | PASS | 全屏遮罩 `GTBox · 框选取词区域` rect `(0,0,1920,1080)`；旧浮窗 `clipWindowVisible=False` |
| C-02 | PASS | 拖选后 `overlayGone=True` |
| C-03 | PASS | OCR 原文 `2468`，`sourceReadOnly=False` |
| C-04 | PASS | 译文 `【译】2468`（echo） |
| C-05 | PASS | 状态行 OCR≈`完 成 ． OCR en-US · Oms ． 识 别 263ms · 译 lms ． 本 地 测 试 〈 回 显 ） ． 0 tokens`（OCR 将 0ms 误识为 Oms、1ms 误识为 lms，仅作旁证） |
| C-06 | PASS | 原文可编辑；`retryEnabled=True`、`copyEnabled=True` |

截图：[C-ocr-result](ui-lifecycle-1877-C-ocr-result.png)、[C-overlay-fullscreen](ui-lifecycle-1877-C-overlay-fullscreen.png)。

### D) 真实修改 OCR 原文 → 真实点击「重新翻译」（5/5 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| D-01 | PASS | 真实点击原文框 + Ctrl+A/Ctrl+V 后 `source=«Edited OCR source 8642»`，`sourceReadOnly=False` |
| D-02 | PASS | `clicked=True`、`settled=True`；OCR≈`已 完 成 （ 里 译 修 改 后 的 原 戈 ） ． 本 地 测 试 （ 回 显 ） 司 tokens ． 0 ms`（个别字误读见 §1，原文/译文/完成状态以 UIA 为准） |
| D-03 | PASS | 译文 `【译】Edited OCR source 8642`（含【译】与 8642，不再含 2468） |
| D-04 | PASS | 保留编辑后原文 `Edited OCR source 8642`，未回退为 OCR 原文 |
| D-05 | PASS | 重译期间 `overlaySeenDuringRetranslate=False` |

截图：[D-retranslated-result](ui-lifecycle-1877-D-retranslated-result.png)。

### E) 空白区无文字错误态 → 点重新翻译重新出现遮罩 → Esc 恢复（7/7 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| E-01 | PASS | F8 遮罩出现时旧 OCR 浮窗隐藏（`oldWindowVisible=False`） |
| E-02 | PASS | 状态行 OCR≈`没 有 识 别 到 文 字 (OCR 语 言 en-US) 。 可 放 大 文 字 、 换 区 域 或 换 语 言 后 重 试 (CtrI+AIt+Shift+F8) 。`；`source=«»`、`target=«»` |
| E-03 | PASS | 错误态：`sourceReadOnly=True`、`copyEnabled=False`、`retryEnabled=True` |
| E-04 | PASS | 真实点击「重新翻译」后重新出现全屏遮罩 rect `(0,0,1920,1080)`（非只提示原文为空） |
| E-05 | PASS | 重新框选遮罩期间旧错误浮窗保持隐藏（`visibleClipWindow=False`） |
| E-06 | PASS | Esc 后 `overlayGone=True` |
| E-07 | PASS | 恢复原错误态：状态 OCR 仍为「没有识别到文字…」、不含「原文为空」，source/target 为空 |

截图：[E-blank-error](ui-lifecycle-1877-E-blank-error.png)、[E-retry-overlay-fullscreen](ui-lifecycle-1877-E-retry-overlay-fullscreen.png)。

### F) 旧 F9 浮窗 → F8 隐藏 → Esc / 右键取消恢复同 HWND 同内容；F8 期间 F9 不抢出（10/10 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| F-01 | PASS | 旧剪贴板浮窗可见，hwnd `0x3E09A4`；source=`F old clipboard result 9753 stays intact.`；target=`【译】F old clipboard result 9753 stays intact.`；OCR 状态≈`完成 · 本地测试（回显） · 0 tokens · 0 ms` |
| F-02 | PASS | F8 遮罩 `GTBox · 框选取词区域` 可见，旧剪贴板浮窗隐藏（`oldClipVisible=False`） |
| F-03 | PASS | Esc 取消：`overlayGone=True`，旧窗重新可见（hwnd `0x3E09A4`） |
| F-04 | PASS | `sameHwnd=True`；source/target/状态 OCR 与旧窗逐字一致；Retry/Copy 均可用 |
| F-05 | PASS | 第二次 F8 遮罩可见；右键前记录 `hiddenF2=True`（旧浮窗隐藏，作为断言依据）；详情中的 `oldClipVisible=True` 是右键后已恢复的复核值 |
| F-06 | PASS | 真实右键取消：遮罩关闭，旧浮窗重新可见 |
| F-07 | PASS | `sameHwnd=True`；source/target/状态 OCR 与旧窗完全一致；Retry/Copy 均可用 |
| F-08 | PASS | F8 遮罩期间按 F9：`overlayStillVisible=True`、`clipWindowVisible=False`，未抢出/改写 |
| F-09 | PASS | 随后 Esc：旧窗恢复且仍是旧内容（不含 1357）；source/target 与 F-01 一致 |
| F-10 | PASS | 无旧浮窗时 F8→Esc：`overlayGone=True`，`clipWindowVisible=False`，无僵尸/空浮窗 |

截图：[F-after-esc-restored](ui-lifecycle-1877-F-after-esc-restored.png)。

### G) 假慢 Provider（3500ms）：F9 在途 Esc / F8→Esc 取消恢复可重试 + 点击重译（8/8 PASS）
| 项 | 结果 | 关键读回 |
|---|---|---|
| G-01 | PASS | 慢隔离会话启动成功：pid `11344`；假服务 pid `32044`、port `59873`、delay `3500ms`；主窗 `GTBox — 游戏翻译工作台` |
| G-02 | PASS | F9 在途：浮窗可见、`retryEnabled=False`；状态行 OCR≈`正 在 译 剪 身 文 本 “ ． （ 复 用 当 前 引 / 术 语 / 还 存 / 预 算 ）`（「翻译剪贴板」等个别字误读，保留原文） |
| G-03 | PASS | 在途按 Esc：`clipWindowVisible=False` 立即关闭 |
| G-04 | PASS | 等待 4.8s（>3.5s）后旧回调不重弹窗、无「异常」浮窗，`可见非主窗数量=0` |
| G-05 | PASS | `pid=11344 alive=True`，未崩溃 |
| G-06 | PASS | 在途按 F8：`loadingBeforeF8=True`，遮罩 `GTBox · 框选取词区域` 可见，加载浮窗隐藏（`clipVisibleDuringOverlay=False`） |
| G-07 | PASS | F8→Esc 取消后恢复旧窗：`alive=True`、`overlayGone=True`、`retryEnabled=True`、`copyEnabled=False`、原文保留、`target=«»`；状态 OCR≈`已 椒 消 正 旺 进 行 的 剪 - 译 · 原 戈 俣 留 ； 可 ， 新 译 “ 或 按 CtrI+AIt+Shift+F9 再 试 ·`（个别字误读，无「异常」；Retry 立即可用并由 G-08 证实） |
| G-08 | PASS | 真实点击「重新翻译」：`clicked=True`、`reenterLoading=True`、`settled=True`；source=`G slow request: inflight then F8 overlay 7777`；target=`【译】G slow request: inflight then F8 overlay 7777`；状态 OCR≈`完 成 ． OpenAl 莪 容 接 囗 （ 推 荐 ） ． 165 tokens ． 3554 ms` |

截图：[G-07-cancelled-retryable](ui-lifecycle-1877-G-07-cancelled-retryable.png)、[G-07-status-x3](ui-lifecycle-1877-G-07-status-x3.png)、[G-08-retry-completed](ui-lifecycle-1877-G-08-retry-completed.png)。

## 3. F22：OCR 结果浮窗打开时切换 OCR 语言 → 重新翻译，源语言同步（8/8 PASS）

**场景设计**：F22 在 G 之后的 S2 慢会话（假 OpenAI `127.0.0.1:59873`，延迟 3500ms）执行，直接读取实际发往翻译引擎的请求提示语。初始 `Settings.SourceLang=ja / TargetLang=zh-CN`，OCR 下拉默认 `ja-JP`。真实 UI 下拉选 `en-US` 后 F8 拖选白底窗 `2468` 得到 OCR 结果浮窗；随后在**浮窗保持打开（同一 HWND）**时依次真实下拉切换 `en-US → ja-JP → zh-CN → en-US`，每次切换后读隔离 `settings.json` 与假服务请求日志，再真实点击浮窗「重新翻译」，读回 UIA 原文/译文/按钮及状态行 OCR。

| 项 | 结果 | 关键读回 |
|---|---|---|
| F22-01 | PASS | 前置：慢会话初始 `settings.SourceLang=ja`、`TargetLang=zh-CN`；既有 G 请求 3 条（seq=1–3，均 `源语言：日语；目标语言：简体中文`） |
| F22-02 | PASS | 此时仅有剪贴板(F9)模式旧浮窗；真实下拉选 `英语 en-US` 成功（主窗仅 1 个 ComboBox `OCR语言`，候选见 ENV-03），但按设计**不误改**源语言：等待后 `settings.SourceLang=ja`、`TargetLang=zh-CN` |
| F22-03 | PASS | F8 框选 → OCR 结果浮窗（hwnd `0xD909DA`）：`overlayGone=True`；`source=«2468»`、`readOnly=False`、`target=«【译】2468»`、`retryEnabled=True`、`copyEnabled=True`；状态 OCR≈`完 ． OC R en-lJS · Oms · 识 别 276ms · 译 3507ms · OpenAl 莪 容 接 囗 （ 推 荐 ） ． 165 tokens`（「完成」被 OCR 读成 `完 ．`，故脚本完成标记容错见 §1） |
| F22-04 | PASS | OCR 成功(en-US)后 `settings.SourceLang=en`、`TargetLang=zh-CN` 已落盘；假服务新增请求 `seq=4`，`texts=["2468"]`，`langLine="源语言：英语；目标语言：简体中文"` |
| F22-05 | PASS | 浮窗打开时真实下拉 `en-US→ja-JP`：`chosen=日语 ja-JP`；`settings.SourceLang=ja`、`TargetLang=zh-CN` 落盘；`sameHwnd=True`；请求数 `4→4`（仅切下拉尚未发请求，浮窗仍显示旧译文 `【译】2468`） |
| F22-06 | PASS | 在 ja-JP 下真实点击「重新翻译」：`clicked=True`、`reenterLoading=True`、`settled=True`；`source=2468`、`target=【译】2468`；状态 OCR≈`已完成（里译修改后的原戈）· 0penAI 兼容接口（推荐）· 165 tokens · 35 ms`（个别字误读）；假服务新增请求 `seq=5`，`texts=["2468"]`，`langLine="源语言：日语；目标语言：简体中文"`；`settings.SourceLang=ja` |
| F22-07 | PASS | 浮窗打开时真实下拉 `ja-JP→zh-CN`（=TargetLang）：`chosen=中文 zh-CN`；`settings.SourceLang=zh-CN`、`TargetLang=zh-CN` 落盘；真实点击「重新翻译」后 `source=2468` 保留、`target=«»` 清空、`retryEnabled=True`、`copyEnabled=False`；状态 OCR≈`OCR识别完成(zh-CN)。当前源语言与目吾言同为zh-CN,未调用翻译；请到设置切换目标语言后，里新译“，或选择具它OCR语言`（个别字误读）；请求数 `5→5` **无新增翻译请求**；重译后 `SourceLang` 仍为 `zh-CN` |
| F22-08 | PASS | 再真实下拉 `zh-CN→en-US`：`chosen=英语 en-US`；`settings.SourceLang=en`、`TargetLang=zh-CN`；真实点击「重新翻译」后 `clicked=True`、`reenterLoading=True`、`settled=True`；`source=2468`、`target=【译】2468`；状态 OCR≈`已完成（里译修改后的原戈）· 0penAI 兼容接口（推荐）· 165 tokens · 35 ms`；假服务新增请求 `seq=6`，`texts=["2468"]`，`langLine="源语言：英语；目标语言：简体中文"`；最终 `settings.SourceLang=en`、`TargetLang=zh-CN`（目标语言全程未被改写） |

**F22 实际请求 `langLine` 硬证据**（读自 `runs/r13-1877-final/F22-*-requests.json` 与最终审计根 `r13-1877-final2\out\fake-openai-slow.log`）：

| 请求 seq | 对应动作 | `texts` | 假服务记录的 `langLine` |
|---|---|---|---|
| 1–3 | G 阶段慢请求（前置背景） | `G slow request: ...` | `源语言：日语；目标语言：简体中文` |
| 4 | F22：en-US OCR 成功后的首次翻译（F22-04） | `["2468"]` | `源语言：英语；目标语言：简体中文` |
| 5 | 浮窗内切 ja-JP 后点击「重新翻译」（F22-06） | `["2468"]` | `源语言：日语；目标语言：简体中文` |
| —（无新增） | 浮窗内切 zh-CN 后点击「重新翻译」（F22-07） | 请求总数 `5→5` | 无请求（源=目标，未调用翻译） |
| 6 | 切回 en-US 后点击「重新翻译」（F22-08） | `["2468"]` | `源语言：英语；目标语言：简体中文` |

**设置落盘时间线**（读自 `r13-1877-final` 的 `F22-*settings*.json`）：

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

**F22 截图证据**：[en-US OCR 结果](ui-lifecycle-1877-F22-en-ocr-result.png)、[切到 ja-JP 后浮窗仍显示旧译文（同窗）](ui-lifecycle-1877-F22-switched-to-ja.png)、[ja-JP 重译完成](ui-lifecycle-1877-F22-retranslate-ja-completed.png) 与 [状态行 3× OCR 原图](ui-lifecycle-1877-F22-status-ja-x3.png)、[zh-CN 同源同目标未调用翻译](ui-lifecycle-1877-F22-retranslate-zh-same-language.png) 与 [状态行 3× 原图](ui-lifecycle-1877-F22-status-zh-x3.png)、[切回 en-US 重译完成](ui-lifecycle-1877-F22-back-en-completed.png) 与 [状态行 3× 原图](ui-lifecycle-1877-F22-status-en-x3.png)。

## 4. 缺陷与未直接验证项

- **未发现产品缺陷/回归**：最终轮 56/56 PASS；首轮唯一失败 `F22-03` 已定位为本机 OCR 把「完成」读成 `完 ．` 的旁证波动，UIA 硬证据、慢服务返回与后续 F22-04–08 全部正常，属脚本断言过严，非产品问题；未向 lead 报告产品 bug。
- **未直接验证 / 限制**：
  1. **F23 真实关窗慢在途取消/有界等待 gate 未由本脚本覆盖**：本回归只覆盖 F9 在途 Esc、F9 在途 F8→Esc、重译等待及 F22；没有真实点击主窗关闭按钮（`Closing`）在慢请求/翻译在途时取消并等待 gate 的端到端场景，需由 F23 专项或后续补充脚本验证。
  2. **H2 宿主接线 / F35 全候选密钥脱敏 / 设置页新增开关与隐私说明 / Server 启停同步未在本 UI 生命周期脚本内直接断言**：本次结果只能说明这些改动未破坏既有 56 项真实 UI 生命周期路径；不等同于 H2 端到端、脱敏覆盖或设置页新控件的专项验收。
  3. 主窗 UIA 仅暴露 1 个 ComboBox（`OcrLanguageCombo`），未发现绑定到可见控件的独立「源语言」下拉；因此源语言同步通过持久化 `Settings.SourceLang`、UI 源=目标分支行为及实际翻译请求提示语方向三重验证，不宣称读回了不存在的控件。
  4. A–G 的 echo 引擎不在译文/状态中体现源→目标方向；F22 使用本地假 OpenAI 的请求 `langLine` 直接观测方向，但**未调用真实 OpenAI/DeepSeek 网络**。
  5. OCR 仅用白底 Arial `2468` 验证 `en-US`（及 E 空白区无文字）；**未验证日文/中文实际图片 OCR 准确率**，F22 切到 `ja-JP`/`zh-CN` 后只是对既有 OCR 原文 `2468` 重新翻译，不重新识别。
  6. 状态行动态文本只能靠 Windows OCR 旁证，个别字符会误识；结论以 UIA 原文/译文/按钮、设置文件、请求日志等硬证据为主。
  7. Debug 构建 + 隔离数据 + 本机 `1920×1080` 主屏；未做 Release/签名/发布验证。
  8. Debug 字节固定为 `10:17:38` 的 `898112bc…` + `4a1fe02b…`；工作树中其他 agent 并发修改的 `ConstructivistShellWindow.xaml` 未包含在这组二进制中，故本结果不能排他归因于其后工作树内容。
  9. `.ocr-read`/`fake-openai` 的 `bin` 属工具构建产物；若被清理需按 §5 重建，否则状态行 OCR 证据缺失或假服务无法启动。

## 5. 复现方式

```powershell
# 1) 前置：关闭其它 GTBox 进程/UI 自动化；确认当前 Debug 构建
Get-Item E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe |
  Select-Object LastWriteTime,Length,@{n='Version';e={$_.VersionInfo.ProductVersion}},
                @{n='Sha256';e={(Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}}
Get-FileHash E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.dll -Algorithm SHA256

# 2) 若工具 bin 被清理，先重建（仅工具目录；不会改产品）
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\ocr-read\OcrRead.csproj -c Debug
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\fake-openai\FakeOpenAi.csproj -c Debug

# 3) Windows PowerShell 5.1，必须 -STA；约 2 分 45 秒；不传 -Stamp 时默认写入 runs\r13-1877-final（会覆盖同名运行目录，重跑请用新 -AuditRoot/-Stamp）
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass `
  -File E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\run-ui-lifecycle.ps1 `
  -RepoRoot E:\Downloads\DeepSeek\GTBox `
  -AuditRoot E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r13-1877-final2
# 读取 tools\ui-lifecycle-regression\runs\r13-1877-final\checks.json 与 run.log
```

脚本可选 `-SkipSlow`（跳过 G/F22，二者依赖假慢服务）；`-ExePath <exe>` 可指定固定构建；不得在非 `gtbox-audit-*` 根运行（脚本拒绝）。

## 6. 关键交付物

| 交付物 | 路径 |
|---|---|
| 本报告 | [docs/evidence/ui-lifecycle-regression-1.87.7.md](ui-lifecycle-regression-1.87.7.md) |
| 最终逐项结果/时间线/版本哈希 | [runs/r13-1877-final/checks.json](../tools/ui-lifecycle-regression/runs/r13-1877-final/checks.json)、[run.log](../tools/ui-lifecycle-regression/runs/r13-1877-final/run.log) |
| F22 设置快照/请求日志/状态读回 | `runs/r13-1877-final/F22-00-before-settings.json` … `F22-08-settings-final.json`（含 `F22-02-ocr-en-new-requests.json`、`F22-06-retranslate-ja-new-requests.json`、`F22-08-back-en-new-requests.json`、`F22-02-ocr-en-state.json`、`F22-06-retranslate-ja-state.json`、`F22-07-retranslate-zh-state.json`、`F22-08-back-en-state.json`） |
| 最终运行全量截图与 OCR 裁剪 | `tools/ui-lifecycle-regression/runs/r13-1877-final/*.png`（113 个证据文件）、`*.ui.json` |
| 首轮 OCR 断言波动归档（非产品失败） | [runs/r13-1877-run1-f22-ocr-variant/checks.json](../tools/ui-lifecycle-regression/runs/r13-1877-run1-f22-ocr-variant/checks.json) |
| 交付截图（docs/evidence） | `docs/evidence/ui-lifecycle-1877-*.png`（共 18 张，见 §2/§3 各图链接） |
| 回归工具（仅工具目录） | [run-ui-lifecycle.ps1](../tools/ui-lifecycle-regression/run-ui-lifecycle.ps1)（版本正则/默认 Stamp/F22-03 OCR 完成容错） |
| 旧基线（未修改保留） | `runs/r11-final/`（1.87.5，48/48）、`runs/r12-1876-final/`（1.87.6，56/56）、[ui-lifecycle-regression-1.87.6.md](ui-lifecycle-regression-1.87.6.md) |
