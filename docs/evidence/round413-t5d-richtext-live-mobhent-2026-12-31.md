# Round313 证据：Mobhent 4.7.2 RichTextLabel 触发尝试与「样本不使用 RichTextLabel」静态/动态判定

日期：2026-12-31；轮次：Round313；产品/H **1.89.8**（源码 `6a6e3286…`，本轮无产品改动）；T5-D 2.2 原生桥（非作弊 UI 验收）；审计 `r413-rt47-live-mobhent`。

## 1. 目标与运行条件
- 沿用 Round312 方法：H1.89.8 CLI `godotnative --run` + 新 native（injector `BE15C426…38B8` / DLL `B7C37CA4…046A`），Mobhent 4.7.2 隔离副本，APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向，map=`SYSTEM=>【中】汉化测试文本：SYSTEM`（45B），`--observe-ms 65000`。
- 目标窗口 class `Engine`；置前并核验 `GetForegroundWindow()==hwnd`；OCR（英文界面最终用 en-US）定位按钮并真实点击。**Mobhent 启动后窗口从记录时的 1040×615 变为 1616×939，必须在每次点击前重新 `GetWindowRect`**。

## 2. 尝试记录（7 个 run；均 exit0、page unload 三字段 true、无残留）
- run1：初始 18+ 年龄门（OCR 识别到 `I am 18 or older — continue` 按钮），脚本用中文 OCR/中心点击/Enter，未能通过；Label 捕获222、RT0。
- run2/run3：中文 OCR 模型未返回年龄按钮框（run3 曾尝试 en-US 但脚本替换未生效，仍 zh-Hans-CN）；未通过；各 Label222、RT0。
- run4：真正 en-US OCR 识别年龄按钮框 (696,717,224,13)，但用启动时旧窗口 rect(440,221,1480,836) 点击 (1248,944.5)，未命中（此时窗口已变为 1616×939，rect 152,59,1768,998）；Label222、RT0。
- run5：每次点击前取最新 `GetWindowRect`；点击年龄按钮于 (960,782.5)（rect 152,59..1768,998）→ 成功进入手机锁屏 `08:00 Monday, 1 September • morning Tap anywhere or pull the bar up`；再点屏幕中心解锁 → 教程页 `CHAT 4G GALLERY Time moves in parts...`；中心/Enter 未能关闭教程；Label126、RT0。
- run6：尝试年龄后直接找 Skip/CHAT，但锁屏需先点一下才到教程页，未命中；Label126、RT0。
- run7：年龄→锁屏中心点击解锁→OCR 发现教程 `Skip`(791,625) 与 `CHAT` 等 → 点击 Skip(960,692) → 进入手机主界面（`CHAT CHAPTERS SHOPPING RELATIONS GALLERY SAVES ... FEED COMMUNITY GAMES`）→ 点击 CHAT(800.5,326.5) → 后续进入 Notes/Plans 页面（`Notes Plans Nothing planned... Rent $200 every Friday morning...`）；Label150、RT0、applied Label1（SYSTEM map 命中）；三卸载 true、drop0、exit0、无残留。
- 7 个 run 的 `capture_hooks` 全部只有 `Label::set_text`（222/222/222/222/126/126/150），**RichTextLabel 三方法调用总数 0**；`hooks_installed` 均含 rich_add0x1969900 / rich_set0x1974550 / rich_append0x196a550，`hooks_skipped=[]`。

## 3. 静态判定：Mobhent 样本本身不使用 RichTextLabel
- 扫描 Mobhent.exe（477,538,104B，内嵌 PCK）全部 `RichTextLabel` 出现（**94 处**）：均为引擎内建字符串——类名列表、`_bind_methods` lambda、`MethodBindT<...RichTextLabel...>`、`RichTextLabel::Item*` 类型、RTTI/类型表；**没有游戏场景/资源式使用线索**。
- 对照：Justan exe 引擎本身也是 **94 处**引擎内建引用，但 Justan 的外部 PCK 另有 **15 处游戏引用**（上下文含 `Reactions/Likes/Hooray/Laugh/Heart/Rocket/Eyes/Confused/ReadFull`，即其社交媒体/反应 UI），这也解释了 Round312 Justan 序章为何能触发 RT47；Mobhent exe 总数仅 94（无额外游戏引用）。
- 结论：Mobhent 4.7.2 的 RichTextLabel 钩子安装/不崩/安全卸载已由 Round311/本轮反复验证；**Mobhent 样本未见 RichTextLabel 使用，30s 基线与手机 UI 流程均 0 调用**，因此无法在本样本取得 RT 捕获/applied 命中，属于样本属性而非钩子失败（静态强证据+动态一致）。

## 4. 数据/边界
- r413 保留 run1–run7 脚本、输出、截图、OCR 与 `state-artifacts`；`live-result-summary.json` 汇总；`work/appdata/localappdata/gtbox-data/LocalLow` 已清理；真实 APPDATA 最新写入仍 2026-12-30 17:55；无残留；manifest 133 文件。
- 至此 T5-D 2.2 4.7.x 样本结论：Justan 4.7.0 RT 三钩子真实捕获+add_text 回填闭环（Round312）；Mobhent 4.7.2 无 RT 使用样本、钩子休眠安装安全。未做：Mobhent 全流程逐场景排查（仅 18+→手机主页/Notes）；RT set_text/append_text 回填未单独验证；未修改 Mobhent 游戏/存档。
- 本轮无产品/版本改动；未push（领先12，下一节点Round315）。
