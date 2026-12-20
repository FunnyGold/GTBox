# GTBox 1.87.9 真实 UI 生命周期回归报告（A–G 48 项 + F22 8 项 + F28 最小 UIA 10 项）

## 0. 结论

- **生命周期回归最终结果：56 / 56 项 PASS（0 FAIL）**；证据目录 [`runs/r14-1879-final`](../../tools/ui-lifecycle-regression/runs/r14-1879-final/)：
  - 原 A–G 回归 **48 / 48 PASS**（ENV 3 + A 5 + B 4 + C 6 + D 5 + E 7 + F 10 + G 8），未发现回归。
  - **F22 场景 8 / 8 PASS**（`F22-01`–`F22-08`）。
  - 运行时间：`2026-12-20 11:59:49.437`–`12:01:15.088`（`run.log` 首尾；`checks.json` 首项 `11:59:49.795`、末项 `12:01:14.664`；约 **1 分 26 秒**；Windows PowerShell 5.1 `-STA`；真实全局热键、真实鼠标拖选/点击/右键、真实剪贴板、UIA 读回、窗口截图 + 本机 Windows OCR 状态行旁证）。
  - 本次仅运行一轮即 56/56 全过，无首轮失败、无需重试。
- **F28 最小真实 UIA 核对最终结果：10 / 10 项 PASS（0 FAIL）**；逐字证据见 [`f28-uia.txt`](f28-uia.txt) 与 `tools\ui-lifecycle-regression\runs\r14-1879-f28-uia\`：
  - 主界面（隔离 Debug，`GTBOX_NEWFRONT_PAGE=1`）找到新增 `GamePatchExactOnlyCheckBox`：可见、`IsEnabled=True`、`IsOffscreen=False`、初始 `ToggleState=Off`（默认未勾选）。
  - `TogglePattern.Toggle()` → 立即/轮询/+450ms 稳定读回均为 **On**；再次 `Toggle()` → 立即/轮询/+450ms 稳定读回均为 **Off**；期间进程存活、正常关闭、无文件对话框/未执行导入。
  - 工具栏布局：主窗 **38 个 Button + 2 个 CheckBox 全部可见且位于主窗矩形内**；新增 CheckBox 与其他所有按钮/复选框的矩形**正面积交叠数 = 0**，不遮挡关键按钮；勾选/取消前后相邻控件无位移。
  - 截图旁证（像素差分）：未勾选→已勾选整窗仅 **42 个像素**变化，全部位于窗口相对坐标 `(265,287)–(270,293)`（CheckBox 方框字形区，控件屏幕 rect 换算到窗口为 `(260,282,98,16)`）；文本区与其余区域 0 变化；取消勾选后与初始未勾选截图**整窗 0 像素差异**，实际勾号确实绘制并恢复原样。
  - **一个非功能性核对差异**：CheckBox 的 UIA `Name` 为 **「汉化补丁导入仅精确匹配」**（产品 XAML 的 `AutomationProperties.Name`），不含任务表述要求的连续字面「补丁仅精确匹配」；可见文本节点为「补丁仅精确匹配」（`TextBlock`，`IsOffscreen=False`，rect `604,393 74×14` 完全位于 CheckBox rect 内）。按稳定的 `AutomationId=GamePatchExactOnlyCheckBox` 定位并通过语义/可见文本核对；**不是功能 bug**，但若验收脚本严格按 `Name -like '*补丁仅精确匹配*'` 断言则不会命中，见 §4.2。
- **被测构建（固定 Debug 输出，运行前后逐字节一致）**：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`
  - `FileVersion=1.87.9.0`；`ProductVersion=1.87.9+ad4f035c6158a7785726e4d27565e9b7ab3ca082`（对应 `main` HEAD `ad4f035` + 未提交 F28/版本改动）。
  - `GTBox.exe`：大小 `195072` 字节，`mtime=2026-12-20 11:55:03.5275644 +08:00`，SHA-256 `dc1c0d26f32495a9b46ffaed1da23f47f429234e170103bb2e217b06661f6570`。
  - `GTBox.dll`：大小 `2232320` 字节，`mtime=2026-12-20 11:55:03.5187803 +08:00`，SHA-256 `43bf841515635bdf41a47df583b173a2c20295e63452295edc375c538d84d880`。
  - 生命周期回归运行前（工具准备阶段，约 `11:56`–`11:58`）、最终轮结束后，以及 F28 UIA 运行前后（`12:12:10`–`12:12:18`）分别复核：exe/dll 的 `mtime`、大小、SHA-256 **完全一致**；结束后无 GTBox / FakeOpenAi 残留进程。
- 本子智能体**未修改任何产品源码/版本号**，未 commit/push/Release/签名；改动仅限 `tools\ui-lifecycle-regression\`（既有脚本版本正则/默认 Stamp + 新增 F28 UIA 脚本/工具构建输出）与 `docs\evidence\f28-uia.txt`、`docs\evidence\ui-lifecycle-regression-1.87.9.md`、`docs\evidence\ui-lifecycle-1879-*.png`（23 张）。旧 `runs\r11-final`、`r12-1876-*`、`r13-1877-*` 等证据全部保留未动。

## 1. 隔离、工具与脚本改动

- 隔离审计根（新目录，未覆盖旧审计数据）：
  - 生命周期：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r14-1879-final\`（`data\`：模板 `settings.json` 净化，Provider=`echo`、空 API Key、关闭更新/缓存/术语；`library.json` 仅含 `DemoMv` 夹具隔离副本；`data-slow\`：Provider=`openai` 指向本机 `127.0.0.1:59873` 假慢服务延迟 3500ms，仅工具目录内副本，不联网）。
  - F28 UIA：`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r14-1879-f28-uia\`（`data\`：Provider=`echo`、空 API Key、独立 DemoMv 夹具副本；未触碰真实 `data-wiring-visual` 或任何真实项目/设置）。
- 真实输入沿用旧脚本：`keybd_event` 发 `Ctrl+Alt+Shift+F9/F8`、`Esc`、`Ctrl+A/Ctrl+V`；`mouse_event/SetCursorPos` 真实点击「重新翻译」、右键取消与拖选白底测试窗 `2468`。白底 OCR 窗仍为 `tools\ui-lifecycle-regression\ocr-test-window.ps1`。
- **工具准备**：开始时 `ocr-read\bin`、`fake-openai\bin` 不存在（被清理），已用 `dotnet build ... -c Debug -m:1 -nodeReuse:false -v:minimal` 仅重建工具目录内的 `FakeOpenAi.dll`、`OcrRead.dll`（0 警告 0 错误；源码未改；未触碰产品 Debug 输出）。
- **既有回归脚本改动（仅工具目录，保留 UTF-8 BOM 与旧版本兼容）**：
  1. `tools\ui-lifecycle-regression\run-ui-lifecycle.ps1`：`-Stamp` 默认值由 `r13-1877-final` 改为 **`r14-1879-final`**；`ENV-01` 版本正则由 `^1\.87\.[34567]\.0$` 放开为 **`^1\.87\.[345679]\.0$`**。其余逻辑未改，F22-03 的 OCR 状态容错沿用 1.87.7 版本。
  2. 新增 `tools\ui-lifecycle-regression\f28-uia-check.ps1`（仅自动化核对脚本，不复用主回归的热键/鼠标；只启动/关闭本次隔离主界面并保存 UIA 快照/截图/`f28-uia.txt`）。
- 动态状态行读取限制沿用旧结论：`ClipboardTranslateWindow` 的 `StatusText` 固定 `AutomationProperties.Name="剪贴板翻译状态"`，UIA 读不到动态正文；原文/译文/只读性/按钮启用态全部来自 UIA `ValuePattern`/`IsEnabled`，可见状态行以截图裁剪 3 倍放大后本机 Windows OCR 作旁证。OCR 对个别汉字会误读（如「重新翻译」→「里译」等），报告保留原始读数，仅用稳定关键词/硬证据断言。
- **F28 脚本首轮问题（脚本自身，非产品；最终已修正并 10/10）**：
  1. `F28-05`：`Get-Patterns` 旧正则未剥掉 `TogglePatternIdentifiers` 后缀，实际支持列表含 Toggle 但断言 `-contains 'Toggle'` 假阴性；控件本身初始 `ToggleState=Off`。修正剥除规则后输出 `patterns=SynchronizedInput,Toggle`。
  2. `F28-07/08`：旧写法在 `Wait-Until` 脚本块内给 `$script:OnSeen/$script:OffSeen` 捕获 `Read-State` 结果得到空对象，导致详情里的“轮询读回”为空；而独立的 `+400ms` 稳定读回首轮实际已是 `On`/`Off`。改为主流程直接轮询并保留 `+450ms` 稳定读回后，立即/轮询/+450ms 分别一致读回 `On`/`Off`。
  3. 首轮局部放大裁剪按压在「上一行导入按钮→同行后邻」的横向区间计算，因 WrapPanel 换行得到负宽度而报 `Parameter is not valid`；改为只截目标所在行（`x=552 y=366 w=247 h=68` ×2 → 494×136）后成功。
  - 首轮 JSON 快照归档于 [`runs/r14-1879-f28-uia-run1-script-issues/`](../../tools/ui-lifecycle-regression/runs/r14-1879-f28-uia-run1-script-issues/)；最终 `f28-uia.txt` 与最终轮截图覆盖为首轮后重跑结果。归档内仅首轮 JSON（未含首轮文本报告/截图）。

## 2. 被测构建与固定字节记录

| 文件 | 大小（字节） | mtime（+08:00） | FileVersion / ProductVersion | SHA-256（运行前后一致） |
|---|---:|---|---|---|
| `GTBox.exe` | 195072 | `2026-12-20 11:55:03.5275644` | `1.87.9.0` / `1.87.9+ad4f035c6158a7785726e4d27565e9b7ab3ca082` | `dc1c0d26f32495a9b46ffaed1da23f47f429234e170103bb2e217b06661f6570` |
| `GTBox.dll` | 2232320 | `2026-12-20 11:55:03.5187803` | `1.87.9.0` / `1.87.9+ad4f035c6158a7785726e4d27565e9b7ab3ca082` | `43bf841515635bdf41a47df583b173a2c20295e63452295edc375c538d84d880` |

- 生命周期 `checks.json` 的 `exeSha256=dc1c0d26…6570`、`exeMtime=2026-12-20T11:55:03.5275644+08:00` 与运行后复核一致。
- F28 `f28-uia.txt` 含运行前/运行后 exe 与 dll 的 size、mtime、SHA-256，全部“一致=True”；无残留进程。
- 说明：本报告结论对应上述 `11:55:03` 固定 Debug 二进制；期间工作树存在其他 F28/H2 改动与其他 agent 的发布操作，但本回归未重新构建产品，Debug 输出未被替换。

## 3. 生命周期回归结果：56 / 56 PASS

分组计数（来自 `checks.json`）：**ENV 3/3、A 5/5、B 4/4、C 6/6、D 5/5、E 7/7、F 10/10、G 8/8、F22 8/8**。

### 3.1 各组关键读回

| 组 | 结果 | 关键读回（摘要；完整逐字读回见 `checks.json`） |
|---|---|---|
| ENV（3） | PASS | `ENV-01` 版本/哈希/隔离记录见 §2；`ENV-02` 隔离会话 pid `32916`，主窗 `GTBox — 游戏翻译工作台`；`ENV-03` 真实下拉选 `英语 en-US`（候选 `日语 ja-JP \| 英语 en-US \| 中文 zh-CN`）。 |
| A F9 剪贴板浮窗（5） | PASS | `A-02` source=`Lifecycle A: Hello from clipboard 2468.`、`IsReadOnly=True`；`A-03` target=`【译】Lifecycle A: Hello from clipboard 2468.`；`A-04` 状态行 OCR≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens 巧 3 ms`；`A-05` Copy/Retry 可用。截图 [A-f9-result](ui-lifecycle-1879-A-f9-result.png)。 |
| B 快速连续两次 F9（4） | PASS | `B-02` 最终原文=`B-SECOND-FINAL 8642 wins`（长度 24，属于第二次）；`B-03` 译文=`【译】B-SECOND-FINAL 8642 wins`（不含 B1 标记）；`B-04` 无失败/异常误报。 |
| C F8 遮罩 + 拖选白底 `2468`（6） | PASS | `C-01` 全屏遮罩 `GTBox · 框选取词区域` rect `(0,0,1920,1080)`，旧浮窗隐藏；`C-03` OCR 原文 `2468`、`readOnly=False`；`C-04` 译文 `【译】2468`；`C-05` 状态行 OCR≈`完 成 ． OCR en-US · Oms ． 识 别 102ms · 译 Oms ． 本 地 测 试 〈 回 显 ） ． 0 tokens`；`C-06` 原文可编辑、Retry/Copy 可用。截图 [C-ocr-result](ui-lifecycle-1879-C-ocr-result.png)、[C-overlay-fullscreen](ui-lifecycle-1879-C-overlay-fullscreen.png)。 |
| D 修改 OCR 原文→真实点击重译（5） | PASS | `D-01` 真实鼠标聚焦 + Ctrl+A/Ctrl+V 后原文=`Edited OCR source 8642`；`D-03` 译文=`【译】Edited OCR source 8642`（不再含 2468）；`D-04` 保留编辑后原文；`D-05` 重译未再出现全屏遮罩。截图 [D-retranslated-result](ui-lifecycle-1879-D-retranslated-result.png)。 |
| E 空白错误态→点重译再出遮罩→Esc 恢复（7） | PASS | `E-02` 状态 OCR≈`没 有 识 别 到 文 字 (OCR 语 言 en-US) 。 可 放 大 文 字 、 换 区 域 或 换 语 言 后 重 试 (CtrI+AIt+Shift+F8) 。`、source/target 为空；错误态只读、Copy 禁用、Retry 可用；`E-04` 真实点击后重新出现全屏遮罩 rect `(0,0,1920,1080)`；`E-07` Esc 后恢复原错误态。截图 [E-blank-error](ui-lifecycle-1879-E-blank-error.png)、[E-retry-overlay-fullscreen](ui-lifecycle-1879-E-retry-overlay-fullscreen.png)。 |
| F 旧浮窗隐藏→Esc/右键恢复同 HWND 同内容；F8 期间 F9 不抢出（10） | PASS | `F-01` 旧浮窗 hwnd `0xB50A40`、source=`F old clipboard result 9753 stays intact.`、target=`【译】F old clipboard result 9753 stays intact.`、OCR 状态≈`完 成 ． 本 地 测 试 〈 回 显 ） ． 0 tokens ． 0 ms`；`F-03/F-04` Esc 后 `sameHwnd=True`，原文/译文/状态 OCR 逐字一致；`F-06/F-07` 真实右键取消后同样 `sameHwnd=True` 且内容一致；`F-08` F8 遮罩期间按 F9：`overlayStillVisible=True`、`clipWindowVisible=False`；`F-09` Esc 恢复旧内容；`F-10` 无旧窗时 F8→Esc 后 `overlayGone=True`、`clipWindowVisible=False`，无僵尸浮窗。截图 [F-after-esc-restored](ui-lifecycle-1879-F-after-esc-restored.png)。 |
| G 假慢 Provider 3500ms：F9 在途 Esc / F8→Esc 取消重试（8） | PASS | `G-01` 慢隔离 pid `42092`、假服务 port `59873`、delay `3500ms`；`G-02` 在途浮窗可见、Retry 禁用、状态 OCR≈`正 在 译 剪 身 文 本 “ ． （ 复 用 当 前 引 / 术 语 / 还 存 / 预 算 ）`（个别字误读）；`G-07` F8→Esc 后 `alive=True`、`overlayGone=True`、`retryEnabled=True`、`copyEnabled=False`、原文保留、target 为空、状态提示已取消/可重试（OCR 个别字误读，无“异常”）；`G-08` 真实点击重试 `clicked=True`、`reenterLoading=True`、`settled=True`，source=`G slow request: inflight then F8 overlay 7777`、target=`【译】G slow request: inflight then F8 overlay 7777`、状态 OCR≈`完 成 ． OpenAl 莪 容 接 囗 （ 推 荐 ） ． 165 tokens ． 3520 ms`。截图 [G-07-cancelled-retryable](ui-lifecycle-1879-G-07-cancelled-retryable.png)、[G-07-status-x3](ui-lifecycle-1879-G-07-status-x3.png)、[G-08-retry-completed](ui-lifecycle-1879-G-08-retry-completed.png)。 |

### 3.2 F22：OCR 结果浮窗打开时切换 OCR 语言 → 重译，源语言同步（8 / 8 PASS）

**场景**：在 G 之后的 S2 慢会话（假 OpenAI `127.0.0.1:59873`，延迟 3500ms）执行；初始 `SourceLang=ja / TargetLang=zh-CN`；真实下拉选 `en-US` 后 F8 拖选 `2468` 得 OCR 浮窗；在**浮窗保持打开（同一 HWND）**时依次真实下拉切换 `en-US → ja-JP → zh-CN → en-US`，每次读隔离 `settings.json`、假服务请求日志并真实点击「重新翻译」，再读回 UIA 原文/译文/按钮及状态行 OCR。

| 项 | 结果 | 关键读回 |
|---|---|---|
| F22-01 | PASS | 前置 `SourceLang=ja`、`TargetLang=zh-CN`，既有请求 3 条（seq=1–3 日语→简体中文）。 |
| F22-02 | PASS | 仅剪贴板旧浮窗时真实下拉选 `英语 en-US` 成功；此时不误改 `SourceLang`（仍 `ja`）；主窗 ComboBox 数=1。 |
| F22-03 | PASS | F8 框选后 OCR 结果浮窗（en-US）：`overlayGone=True`、`source=«2468»`、`readOnly=False`、`target=«【译】2468»`；状态 OCR≈`完 成 ． OCR en-lJS · Oms · 识 别 101ms · 译 3502ms · OpenAl 莪 容 接 囗 （ 推 荐 ） ． 165 tokens`。 |
| F22-04 | PASS | OCR 成功(en-US)后 `Settings.SourceLang` 同步为 `en` 并落盘；新增请求 seq=4，`langLine=«源语言：英语；目标语言：简体中文»`。 |
| F22-05 | PASS | 浮窗保持打开，真实下拉 `en-US→ja-JP`：`SourceLang` 立即同步为 `ja` 并落盘；`TargetLang=zh-CN`；`sameHwnd=True`；仅切语言请求数 4→4。 |
| F22-06 | PASS | 真实点击重译进入加载并完成：`target=«【译】2468»`、`SourceLang` 保持 `ja`；新增请求 seq=5，`langLine=«源语言：日语；目标语言：简体中文»`；状态 OCR 含完成/`165 tokens`/`3502 ms`。 |
| F22-07 | PASS | 真实下拉切 `zh-CN`（=目标语言）：`SourceLang=zh-CN`、`TargetLang=zh-CN`；点击重译 `clicked=True`、`source=«2468»`、`target=«»`、`retryEnabled=True`；状态 OCR 含「当前源语言与目标语言同为 zh-CN，未调用翻译」；请求数 5→5 无新增。 |
| F22-08 | PASS | 再切回 `en-US` 后点击重译进入加载并完成：`target=«【译】2468»`；新增请求 seq=6，`langLine=«源语言：英语；目标语言：简体中文»`；最终 `Settings.SourceLang=en`、`TargetLang=zh-CN` 全程未被改写。 |

**F22 截图**：[en-US OCR 结果](ui-lifecycle-1879-F22-en-ocr-result.png)、[切到 ja-JP 后浮窗仍显示旧译文（同窗）](ui-lifecycle-1879-F22-switched-to-ja.png)、[ja-JP 重译完成](ui-lifecycle-1879-F22-retranslate-ja-completed.png) 与 [状态行 3× OCR 原图](ui-lifecycle-1879-F22-status-ja-x3.png)、[zh-CN 同源同目标未调用翻译](ui-lifecycle-1879-F22-retranslate-zh-same-language.png) 与 [状态行 3× 原图](ui-lifecycle-1879-F22-status-zh-x3.png)、[切回 en-US 重译完成](ui-lifecycle-1879-F22-back-en-completed.png) 与 [状态行 3× 原图](ui-lifecycle-1879-F22-status-en-x3.png)。

## 4. F28 最小真实 UIA 核对（10 / 10 PASS）

**范围**：仅启动隔离 Debug 主界面（`GTBOX_DATA_DIR=<隔离>`、`GTBOX_NEWFRONT_PAGE=1`），核对新增 CheckBox 的可见/启用/默认未勾选/TogglePattern 勾选取消读回/不遮挡；**不打开文件对话框、不做真实导入、不改产品源码、不触碰真实数据**。对应脚本 [`tools/ui-lifecycle-regression/f28-uia-check.ps1`](../../tools/ui-lifecycle-regression/f28-uia-check.ps1)，原始逐字证据 [`f28-uia.txt`](f28-uia.txt)，结构化快照 `runs\r14-1879-f28-uia\{before-toolbar.json,before-checkboxes.json,after-toggle-on-toolbar.json,final-checkboxes.json,snapshots.json,run.log}`。

**执行环境**：Windows PowerShell 5.1 `-STA`；最终轮 `12:12:10.827`–`12:12:18.972`（约 8.1 秒）；主窗 `GTBox — 游戏翻译工作台`，pid `29460`，hwnd `0xBA08D0`；Win32 主窗 rect `x=320 y=110 w=1280 h=860`；`Provider=echo`、空 API Key、DemoMv 夹具隔离副本。

### 4.1 逐项结果

| 项 | 结果 | 关键读回 |
|---|---|---|
| F28-01 | PASS | 隔离 Debug 主界面 page1 启动成功；pid `29460`；`写回游戏文件` 就绪=True；Windows 可见=True。 |
| F28-02 | PASS | 主界面定位到 `ControlType.CheckBox`：`AutomationId=GamePatchExactOnlyCheckBox`；`Name=汉化补丁导入仅精确匹配`；`HelpText` 完整包含「默认不勾选…勾选后仅精确匹配（File+Locator）…仅本次会话有效，重启默认关闭」。 |
| F28-03 | PASS（附命名差异） | 可见文本节点 `TextBlock`：Name/Text=`补丁仅精确匹配`、可见、rect `604,393 74×14` 完全在 CheckBox rect 内；但 CheckBox 的 UIA `Name` 是 `汉化补丁导入仅精确匹配`，不含连续字面 `补丁仅精确匹配`；按字面 Name 匹配的 CheckBox 数=0，按自动化 ID 唯一命中。 |
| F28-04 | PASS | `IsOffscreen=False`；`IsEnabled=True`；`IsKeyboardFocusable=True`；屏幕 rect `(580,392) 98×16` 位于主窗 rect 内=True。 |
| F28-05 | PASS | 初始 `ToggleState=Off`（默认未勾选）；支持模式 `SynchronizedInput,Toggle`；TogglePattern 可用。 |
| F28-06 | PASS | 38 Button 全部 `IsOffscreen=False` 且 rect 有效、越出主窗=0；2 CheckBox 均在窗内；新 CheckBox 与其他按钮/复选框正面积交叠数=0；关键控件找到 8/8。WrapPanel 布局见 §4.3。 |
| F28-07 | PASS | 初始 `Off` → `TogglePattern.Toggle()` → 立即读回 `On`、轮询读回 `On`、`+450ms` 稳定读回 `On`；`enabled=True`、`offscreen=False`、rect 不变；Toggle 后相邻控件 rect 位移：无。 |
| F28-08 | PASS | `On` → 再次 `Toggle()` → 立即读回 `Off`、轮询读回 `Off`、`+450ms` 稳定读回 `Off`；`enabled=True`、`offscreen=False`、rect 不变；恢复默认未勾选。 |
| F28-09 | PASS | 两次切换期间/之后 pid `29460` 存活、主窗可见；未出现文件对话框/未执行导入；`CloseMainWindow` 正常退出 `exitCode=0`。 |
| F28-10 | PASS | 运行前后 `GTBox.exe`、`GTBox.dll` 的 SHA-256、mtime、size 全一致；结束后残留 GTBox 进程：无。 |

### 4.2 命名差异（如实记录，不是功能 bug）

- 任务描述预期：找 **CheckBox 名称含「补丁仅精确匹配」**。
- 实际 UIA：`Name = 汉化补丁导入仅精确匹配`，`AutomationId = GamePatchExactOnlyCheckBox`，`ControlType = ControlType.CheckBox`。原因见产品 XAML（只读核对）：`AutomationProperties.Name="汉化补丁导入仅精确匹配"` 覆盖了 WPF 由内部 TextBlock 自动合成的可访问名称；可见 TextBlock 文本为「补丁仅精确匹配」。
- 核对结论：可见文字正确、控件语义更完整、自动化 ID 唯一稳定，功能与 UIA 切换均正常；**不建议**把它列为功能缺陷。唯一影响是若某验收脚本/辅助技术按 Name 子串 `补丁仅精确匹配` 查找会找不到，建议脚本按 `AutomationId` 或 `Name -like '*补丁*精确匹配*'` 匹配；是否统一 Name 与可见文本由 lead 决定，本子智能体未改产品。

### 4.3 可见性与不遮挡证据

- 初始两个 CheckBox（UIA）：
  - 目标：Name `汉化补丁导入仅精确匹配`，`ToggleState=Off`，rect `580,392 98×16`，`IsEnabled=True`，`IsOffscreen=False`。
  - 后邻：Name `启用翻译记忆`，`ToggleState=On`（既有控件，本次隔离会话实测为 On），rect `688,392 87×16`，`IsEnabled=True`，`IsOffscreen=False`。
- 布局关系：工具栏为 `WrapPanel` 自动换行；「导入汉化补丁…」按钮 rect `1453,356 97×34` 位于上一行；新增 CheckBox 换行到下一行行首 `580,392`，不压住任何上一行按钮；同行后邻「启用翻译记忆」左边界 `688` 与目标右边界 `678` 之间留 **10px** 间隙。可见文本 rect `604,393 74×14` 完全位于 CheckBox 控件 rect 内。勾选/取消后目标及相邻控件 rect 均无变化。
- 全量矩形核对：主窗内 38 个可见 Button（其中「导入可分享汉化补丁包」「导入汉化补丁…」等在本次隔离会话中 `IsEnabled=False`，这是控件可用态，不是 `IsOffscreen`/遮挡；本项不对其可用性作断言；所有 38 个均 `IsOffscreen=False` 且 rect 在主窗内）+ 2 个 CheckBox 中，与目标 CheckBox 正面积交叠的控件数 = **0**。目标与任何按钮/复选框都不重叠，因此不遮挡关键按钮。逐项坐标见 `f28-uia.txt` 与 `before-toolbar.json`。
- 截图（真实窗口 `CopyFromScreen`，全窗 1280×860）：
  - [未勾选主窗](ui-lifecycle-1879-f28-unchecked.png)（初始默认）；
  - [已勾选主窗](ui-lifecycle-1879-f28-checked.png)（第一次 `Toggle()` 后）；
  - [取消勾选恢复主窗](ui-lifecycle-1879-f28-restored-unchecked.png)；
  - 局部放大 ×2：[未勾选工具栏](ui-lifecycle-1879-f28-toolbar-x2.png) / [已勾选工具栏](ui-lifecycle-1879-f28-toolbar-checked-x2.png)（区域 `x=552 y=366 w=247 h=68`，含目标与后邻「启用翻译记忆」）。
- 像素差分旁证（用 `System.Drawing.Bitmap.GetPixel` 对 PNG 逐像素比对，全窗 1280×860）：
  - 未勾选 vs 已勾选：**整窗仅 42 个像素变化**，变化 bbox `(265,287)–(270,293)`（窗口相对坐标），全部在 CheckBox 方框字形区内；文本区 `(284,282,74,16)` 变化 0；其余区域变化 0 → 勾选后确实绘制了勾号且只改变该控件字形。
  - 未勾选 vs 取消勾选恢复：**整窗 0 个像素变化** → 取消后完整恢复原视觉。
  - 限制：本子智能体模型不支持图像输入、本机 modlens 无可用 vision provider，故未做人工目视/视觉模型判读；以上可见性结论来自 UIA `IsOffscreen=False` + 真实窗口截图 + 像素差分，本机 Windows OCR 对 ×2 小字号工具栏裁剪无输出（空结果，不作为正向证据）。未使用真实鼠标点击复选框本体，只按任务要求使用 `TogglePattern`（辅助技术/自动化路径）。

### 4.4 F28 验证边界

- 仅验证：CheckBox 在真实主界面可见、启用、默认未勾选，`TogglePattern` 可真实勾选/取消并由 UIA 读回 `ToggleState`，不遮挡、不崩溃、不改二进制。
- **未由本次 UIA 验证**：真实文件对话框导入 `.gtboxpatch` 后 VM 的 `GamePatchExactOnly` 如何影响预览/回填（本次只验证 UIA ToggleState 读回；未跨进程反射读取 VM 私有字段，也未落盘持久化；按产品注释该开关仅本次会话有效、重启默认关闭）。该导入语义由 F28 专项 harness 覆盖（任务背景：`f28-exact` harness 41/41 覆盖，非本子智能体本次重跑）；因此不要把本节的 10/10 解读成导入流程端到端重测。
- 未验证 Tooltip 悬停是否弹出（`HelpText` 已由 UIA 读到完整文案）、未验证键盘 Space 切换、未验证重启后状态（按 XAML/VM 默认仍应为 Off；本次只观测到新启动会话初始 Off）。未做真实网络请求/真实 Release/签名发布验证。

## 5. 缺陷与未直接验证项

- **未发现产品功能缺陷/回归**：生命周期最终轮 56/56 PASS；F28 UIA 最终轮 10/10 PASS。发现 1 处可访问名称与可见文本字面不一致（`汉化补丁导入仅精确匹配` vs 可见「补丁仅精确匹配」），属命名/自动化选择器兼容性提示，非功能 bug；已在 §4.2 明确告知 lead。
- **未直接验证 / 限制（沿用旧基线范围）**：
  1. **F23 真实关窗慢在途取消/有界等待 gate** 未由本脚本覆盖（本回归只覆盖 F9 在途 Esc、F9 在途 F8→Esc、重译等待及 F22，未真实点击主窗关闭按钮）。
  2. **H2 宿主接线 / F35 全候选密钥脱敏 / 设置页新增开关与隐私说明 / Server 启停同步** 未在本 UI 生命周期脚本内直接断言；本次只说明这些改动未破坏既有 56 项真实 UI 生命周期路径，不等同于 H2 端到端、脱敏覆盖或设置页专项验收。
  3. 主窗 UIA 仅暴露 1 个 ComboBox（`OcrLanguageCombo`），未发现绑定到可见控件的独立「源语言」下拉；源语言同步通过持久化 `Settings.SourceLang`、UI 源=目标分支行为及实际翻译请求提示语方向三重验证。
  4. A–G 的 echo 引擎不在译文/状态中体现源→目标方向；F22 使用本地假 OpenAI 的请求 `langLine` 直接观测方向，**未调用真实 OpenAI/DeepSeek 网络**。
  5. OCR 仅用白底 Arial `2468` 验证 `en-US` 及 E 空白区无文字；**未验证日文/中文实际图片 OCR 准确率**；F22 切 `ja-JP`/`zh-CN` 后只是对既有原文 `2468` 重译，不重新识别。
  6. 状态行动态文本只能靠 Windows OCR 旁证，个别字符会误识；结论以 UIA 原文/译文/按钮、设置文件、请求日志等硬证据为主。
  7. Debug 构建 + 隔离数据 + 本机 `1920×1080` 主屏；未做 Release/签名/发布验证。
  8. 回归与 F28 UIA 均未修改产品源码，不覆盖针对上述固定 Debug 字节之外后续重建的构建。
  9. `ocr-read`/`fake-openai` 的 `bin` 属工具构建产物；若后续被清理需按 §6 重建，否则状态行 OCR 证据缺失或假服务无法启动。

## 6. 复现方式

```powershell
# 1) 前置：关闭其它 GTBox / UI 自动化；确认当前 Debug 构建哈希
Get-Item E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe |
  Select-Object LastWriteTime,Length,@{n='Version';e={$_.VersionInfo.ProductVersion}},
                @{n='Sha256';e={(Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}}
Get-FileHash E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.dll -Algorithm SHA256

# 2) 若工具 bin 被清理，仅重建工具目录输出（不改产品）
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\fake-openai\FakeOpenAi.csproj -c Debug -m:1 -nodeReuse:false -v:minimal
dotnet build E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\ocr-read\OcrRead.csproj -c Debug -m:1 -nodeReuse:false -v:minimal

# 3) 生命周期 56 项（Windows PowerShell 5.1，必须 -STA；约 1.5 分钟；不传 -Stamp 默认写入 runs\r14-1879-final）
#    重跑请换新的 -AuditRoot；旧 runs 不会被本脚本删除。
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass `
  -File E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\run-ui-lifecycle.ps1 `
  -RepoRoot E:\Downloads\DeepSeek\GTBox `
  -AuditRoot E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r14-1879-final

# 4) F28 最小 UIA（在生命周期运行完毕之后单独执行；约 8 秒；输出 docs\evidence\f28-uia.txt + 截图）
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass `
  -File E:\Downloads\DeepSeek\GTBox\tools\ui-lifecycle-regression\f28-uia-check.ps1 `
  -RepoRoot E:\Downloads\DeepSeek\GTBox `
  -AuditRoot E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r14-1879-f28-uia
```

脚本可选 `-SkipSlow`（跳过 G/F22，二者依赖假慢服务）；`-ExePath <exe>` 可指定固定构建；不得在非 `gtbox-audit-*` 根运行（脚本拒绝）。F28 脚本 `-ReuseData` 可复用已建隔离数据，`-OutTxt`/`-ShotPrefix` 可改输出位置/前缀。

## 7. 关键交付物

| 交付物 | 路径 |
|---|---|
| 本报告 | [docs/evidence/ui-lifecycle-regression-1.87.9.md](ui-lifecycle-regression-1.87.9.md) |
| 56 项逐项结果/时间线/版本哈希 | [runs/r14-1879-final/checks.json](../../tools/ui-lifecycle-regression/runs/r14-1879-final/checks.json)、[run.log](../../tools/ui-lifecycle-regression/runs/r14-1879-final/run.log)、[run-console.log](../../tools/ui-lifecycle-regression/runs/r14-1879-final/run-console.log) |
| 生命周期全量运行证据 | `tools/ui-lifecycle-regression/runs/r14-1879-final/`（114 个文件，含 38 张 PNG、`*.ui.json`、F22 设置快照/请求日志、`F22-02-ocr-en-new-requests.json`、`F22-06-retranslate-ja-new-requests.json`、`F22-08-back-en-new-requests.json` 等） |
| F28 UIA 原始文本证据 | [docs/evidence/f28-uia.txt](f28-uia.txt) |
| F28 UIA 结构化证据 | `tools/ui-lifecycle-regression/runs/r14-1879-f28-uia/`（`snapshots.json`、`before-toolbar.json`、`before-checkboxes.json`、`after-toggle-on-toolbar.json`、`final-checkboxes.json`、`run.log`） |
| F28 UIA 首轮脚本问题归档（非产品失败） | `tools/ui-lifecycle-regression/runs/r14-1879-f28-uia-run1-script-issues/`（首轮 JSON 快照） |
| 交付截图（docs/evidence，共 23 张） | 本轮 `ui-lifecycle-1879-*.png`：生命周期 18 张（A/B/C/D/E/F/G/F22 关键截图与状态行 OCR ×3）+ F28 5 张（unchecked、checked、restored-unchecked、toolbar-x2、toolbar-checked-x2） |
| 回归工具改动（仅工具目录） | [run-ui-lifecycle.ps1](../../tools/ui-lifecycle-regression/run-ui-lifecycle.ps1)（默认 Stamp `r14-1879-final`、版本正则 `^1\.87\.[345679]\.0$`）、[f28-uia-check.ps1](../../tools/ui-lifecycle-regression/f28-uia-check.ps1)（新增） |
| 旧基线（未修改保留） | `runs/r13-1877-final/`（1.87.7，56/56）、[ui-lifecycle-regression-1.87.7.md](ui-lifecycle-regression-1.87.7.md) 等 |

## 附录 A：56 项逐项断言清单（来自 `runs/r14-1879-final/checks.json`）


### ENV（3/3 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| ENV-01 | PASS | 被测 exe 版本/哈希与隔离数据已记录 |
| ENV-02 | PASS | GTBox 隔离数据启动成功，主窗口可用 |
| ENV-03 | PASS | 通过真实 UI 下拉选择 OCR 语言为 en-US（或 zh-CN），用于识别白底窗 2468 |

### A（5/5 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| A-01 | PASS | F9 后出现剪贴板译文浮窗（可见） |
| A-02 | PASS | 原文框显示剪贴板英文（只读） |
| A-03 | PASS | 译文框显示 echo 译文且含【译】 |
| A-04 | PASS | 可见状态行为完成并标明本地测试（回显）引擎 |
| A-05 | PASS | 最终态按钮：复制可用、重新翻译可用 |

### B（4/4 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| B-01 | PASS | 连续两次 F9 后浮窗达到最终态（不卡在加载/异常） |
| B-02 | PASS | 最终原文属于最后一次 F9（B2），未被第一次 B1 覆盖 |
| B-03 | PASS | 最终译文对应 B2（含【译】与 8642，不含 B1 标记） |
| B-04 | PASS | 未出现“剪贴板翻译异常/翻译失败”等误报 |

### C（6/6 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| C-01 | PASS | F8 后出现全屏框选遮罩（覆盖主屏且旧浮窗隐藏） |
| C-02 | PASS | 拖选后全屏遮罩关闭 |
| C-03 | PASS | OCR 原文识别出白底文字窗数字 2468 |
| C-04 | PASS | OCR 译文含【译】及 2468（echo） |
| C-05 | PASS | OCR 可见状态行为完成并含 OCR/耗时/本地测试（回显） |
| C-06 | PASS | OCR 结果原文框可编辑（非只读）且重新翻译可用 |

### D（5/5 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| D-01 | PASS | 真实鼠标聚焦原文框 + Ctrl+A/Ctrl+V 成功替换为编辑后的原文 |
| D-02 | PASS | 真实点击“重新翻译”后进入重译并完成（可见状态含“已完成…修改后的原文”） |
| D-03 | PASS | 重译译文对应修改后的原文（含【译】与 8642，不再是旧 OCR 文本） |
| D-04 | PASS | 重译保留编辑后的原文且不回退为 OCR 原文 |
| D-05 | PASS | 重译过程未错误弹出全屏框选遮罩 |

### E（7/7 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| E-01 | PASS | F8 遮罩出现时旧 OCR 浮窗被隐藏（避免盖住待截区域） |
| E-02 | PASS | 空白区域 OCR 显示无文字错误态（可见状态含“没有识别到文字”），不是异常/崩溃 |
| E-03 | PASS | 无文字错误态原文框只读、复制禁用、重新翻译可用 |
| E-04 | PASS | 点击“重新翻译”重新出现全屏遮罩（非只提示原文为空） |
| E-05 | PASS | 重新框选遮罩显示期间旧错误浮窗保持隐藏，无“原文为空”新提示窗口 |
| E-06 | PASS | 重新框选后按 Esc 取消：遮罩关闭 |
| E-07 | PASS | Esc 取消后恢复原无文字错误浮窗，状态未被“原文为空”覆盖 |

### F（10/10 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| F-01 | PASS | 前置：剪贴板译文浮窗可见且内容正确 |
| F-02 | PASS | F8 进入框选：全屏遮罩可见，旧剪贴板浮窗暂时隐藏 |
| F-03 | PASS | Esc 取消框选：遮罩关闭，旧剪贴板浮窗重新可见 |
| F-04 | PASS | Esc 取消恢复后：原文/译文/可见状态与旧浮窗完全一致 |
| F-05 | PASS | 第二次 F8 遮罩可见且旧浮窗隐藏 |
| F-06 | PASS | 右键取消框选：遮罩关闭，旧剪贴板浮窗重新可见 |
| F-07 | PASS | 右键取消恢复后：原文/译文/可见状态与旧浮窗完全一致 |
| F-08 | PASS | F8 框选遮罩期间按 F9：遮罩仍在，剪贴板浮窗未抢出/内容未被改写 |
| F-09 | PASS | F8+F9 交错后 Esc 取消：旧剪贴板浮窗恢复且仍是旧内容（不含 1357） |
| F-10 | PASS | 无旧浮窗时 F8 -> Esc：遮罩关闭且不产生新的空浮窗/异常窗口 |

### G（8/8 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| G-01 | PASS | 慢 Provider 隔离会话启动成功（本地 127.0.0.1 假慢服务） |
| G-02 | PASS | F9 在途：浮窗可见、重新翻译禁用，可见状态行为“正在翻译剪贴板文本…”加载态 |
| G-03 | PASS | F9 在途时按 Esc：浮窗立即关闭 |
| G-04 | PASS | Esc 关闭在途浮窗后等待 4.8s（>3.5s 延迟）：旧回调不重新弹窗、不出现“异常”浮窗 |
| G-05 | PASS | 在途 Esc 关闭后 GTBox 进程存活、未崩溃 |
| G-06 | PASS | F9 在途时按 F8：进入框选遮罩并隐藏在途加载浮窗 |
| G-07 | PASS | F9 在途时 F8→Esc 取消：恢复旧窗已退出加载态（取消/重试提示含“再试…F9”，原文保留，Retry 可用，无异常，进程存活） |
| G-08 | PASS | G-07 恢复后可重试：真实点击“重新翻译”重新进入加载并完成（译文含【译】与 7777，状态含完成） |

### F22（8/8 PASS）

| ID | 结果 | 断言 |
|---|---|---|
| F22-01 | PASS | F22 前置：慢会话初始 Settings.SourceLang=ja、TargetLang=zh-CN（OCR 下拉默认 ja-JP，剪贴板模式旧浮窗仍在） |
| F22-02 | PASS | F22 前置：真实下拉选 en-US 成功；此时仅剪贴板旧浮窗，不误改 Settings.SourceLang（仍为 ja） |
| F22-03 | PASS | F22 前置：F8 框选 → OCR 结果浮窗（en-US，原文 2468 可编辑，译文【译】2468，慢服务完成） |
| F22-04 | PASS | OCR 成功(en-US)后 Settings.SourceLang 已同步为 en 并落盘；实际翻译请求提示语为「源语言：英语；目标语言：简体中文」 |
| F22-05 | PASS | OCR 结果浮窗打开时真实 UI 下拉 en-US→ja-JP：Settings.SourceLang 立即同步为 ja 并落盘；浮窗/Settings.TargetLang 仍为 zh-CN；仅切语言尚未发请求 |
| F22-06 | PASS | 切到 ja-JP 后真实点击“重新翻译”：进入加载并完成（【译】2468，状态含完成）；实际翻译请求提示语变为「源语言：日语；目标语言：简体中文」，Settings.SourceLang 保持 ja |
| F22-07 | PASS | 切到 zh-CN（=目标语言）后 Settings.SourceLang 落盘为 zh-CN；真实点击“重新翻译”命中“源语言与目标语言同为 zh-CN，未调用翻译”，原文保留、译文清空、无新增翻译请求 |
| F22-08 | PASS | 再切回 en-US：真实点击“重新翻译”进入加载并完成；实际翻译请求方向回到「源语言：英语；目标语言：简体中文」，最终 Settings.SourceLang=en、TargetLang=zh-CN 全程未被改写 |

> 每项的完整逐字读回、时间戳与 `at` 字段见 [`checks.json`](../../tools/ui-lifecycle-regression/runs/r14-1879-final/checks.json)；F28 的完整逐字读回见 [`f28-uia.txt`](f28-uia.txt)。
