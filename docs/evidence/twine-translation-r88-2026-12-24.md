# Round88 H1.87.68 其他引擎真实翻译缺失：Twine（Ashfall RPG v0.6.4，项目16838/16838真实中文译文）→ H运行时宿主/WebView2成功启动，但**运行时翻译未就绪/未注入，首屏OCR仍英文原文，项目真实译文未显示**

## 0. 结论（真实启动成功；运行时翻译未生效/未就绪——不是启动失败，不冒充已翻译）

- 被测 **H1.87.68**：FileVersion **1.87.68.0**，ProductVersion **1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1**，SHA256 `31298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实Ashfall HTML；不改源码/未commit/push；H真实data未动；独立audit data `r88-twine-translation\data`（复制H library/project，audit library仅保留Ashfall真实条目便于唯一选中，副本`library.full.json`保留全量；settings/glossary/tags同audit）；APPDATA/HOME/TEMP隔离。
- **H真实项目/样本**：
  - 项目 `H:\Game\Other\GTBox\data\projects\6491e4d96d1e22c555b4f48249b057c3.project.json`：字节6,244,032，SHA256 `8a584d32c4191a9e16ab4191735eeb23e937a4947ab65de7c06de3d31bae0d27`；GameId `6491e4d9…` EngineId `twine`；**Segments=16838，Kind=message 16838，Translated非空=16838/16838**（全部真实中文译文，不是合成）。
  - 样例真实译文（`project-samples.txt`）：`I am 18 or older, and I understand` → **`我18岁或以上，且理解`**（Id tw-js-4581208 Locator js:4581208:36）；`Barber's Corner` → **`理发店`**；`Who survived?` → **`谁活下来了？`**；`New Game` → **`新游戏`**。
  - 真实HTML `E:\Other\Game\F95Zon\未玩\Ashfall RPG v0.6.4\Ashfall RPG v0.6.4.html`（20,069,946B；原HTML中确有`I am 18 or older, and I understand`字符串）；未改原游戏文件。
- **H1.87.68真机GUI成功启动（两次重复一致；有效保留第二轮）**：
  - 主窗 UIA names含 `Ashfall RPG v0.6.4`、engine `Twine / SugarCube（HTML）`、`可运行`、`注入运行`；**按钮`注入运行` enabled=True rect695,574,80×36→RealClick成功**（H PID27916 main0xFD0C18；20:20:16–20:20:49）。
  - **WebView2进程首见 ms=896**（自有PID29660/33024）；**运行时宿主窗口首见 ms=1702**：title **`GTBox · Ashfall RPG v0.6.4`**，cls`HwndWrapper[GTBox;;…]`，rect320,110,1280×860；`uia-runtimehost`有 `Ashfall RPG - Web 内容`（WebView2）。
  - **overlay真实UIA原文**：`GTBOX · 运行覆盖层 | Ashfall RPG v0.6.4 | 运行时宿主 · Twine / SugarCube（HTML） · 单文件直开 | 关闭 × | 运行 | 状态 | 修改 | 日志 | 运行时翻译：尚未就绪 | 重新加载页面 | 截图 | 运行时统计 | 打开游戏目录 | 关闭宿主 | …`。**关键：`运行时翻译：尚未就绪`；工具只有重新加载页面/截图/统计/打开游戏目录/关闭宿主——没有`应用译文`/`重新注入`/翻译开关**。
  - **overlay日志tab真实原文（唯一日志）**：`[20:20:24] WebView2 159.0.4402.78` / `[20:20:24] 加载 file:///E:/Other/Game/F95Zon/%E6%9C%AA%E7%8E%A9/Ashfall%20RPG%20v0.6.4/Ashfall%20RPG%20v0.6.4.html` / `[20:20:25] 导航完成 success=True`。**没有任何译文准备/词典/注入/已应用日志**；H自身日志也只有`列表只显示前3000条（当前筛选共16838条）`，无翻译准备/注入行。
  - **判读：H把Twine当运行时宿主（RuntimeHostWindow/WebView2）启动成功，但直接加载原始file:// HTML，overlay显示运行时翻译尚未就绪，日志无注入动作，项目16838条真实译文未被应用。**
- **首屏OCR（真实WebView2窗口截图 `desktop-runtimehost.png`，712,165B/577,728B两轮，外部audit保留）**：
  - 英文OCR（保留第二轮）读到页面：**`ASHFALL / Ashfall RPG is a survival horror game for adults. It contains graphic violence and gore, body horror, death, disease, captivity, sexual content between adults, and references to sexual violence and pregnancy resulting from it. Nothing explicit is drawn, but the subject matter is seriously and without flinching. This is a work of fiction. Nothing here is advice, and nothing here is real.`**；中文OCR同样把该页识别为英文（仅混入右侧overlay日志中文）。
  - 首轮OCR还识别到页面底部英文按钮 `I AM 18 OR OLDER, AND I UNDERSTAND`（首轮OCR文件被第二轮同路径覆盖；两轮同一页面同一UI结构）。项目对应译文明确为`我18岁或以上，且理解`；**画面上未见中文/【译】译文，仍为英文原文**。
  - 说明：warning正文的`Ashfall RPG is a survival horror…`在H项目中没有对应翻译条目（搜索0命中）；但**成人确认按钮在项目有真实译文而首轮OCR仍英文**，且overlay/日志显示尚未就绪/无任何注入。**整体运行时译文未生效/未就绪，缺斤少两：所有正文/按钮/项目译文均未显示；不是仅个别字符串缺失。**
- **清理/残留**：真实WM_CLOSE关闭RuntimeHost与H main；自有WebView2进程随H退出（自有PID最终ownWebview=0）；`msedgewebview2`总数启动前后均6（原有其它WebView未动）；H/GoingFlat/Game当前0；只操作自有H/WebView；未改真实H data/游戏文件/产品源码；未commit/push/Release。

## 1. 证据/脚本

| 项 | 实际值 |
|---|---|
| H版本 | 1.87.68.0 / prod1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1 / SHA31298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E |
| 样本/隔离 | Ashfall真实HTML；audit data（H library/project复制；audit library仅Ashfall真实条目；完整library留library.full.json）；APPDATA/HOME/TEMP audit；H真实data未写 |
| 脚本 | 外部`r88-twine-translation\run-r88-twine.ps1`（自写UIA driver：隔离启动H→读主窗UIA/RealClick注入运行→等WebView2/RuntimeHost窗口→读RuntimeHost UIA→找GTBox覆盖层展开读names/点日志tab读译文状态日志→桌面截图+Windows OCR→WM_CLOSE清理）；repo副本`tools\compat-other-engine\r88-run-twine.ps1` |
| 轻证据（repo，12文件/25,410B，无PNG/work） | `tools\compat-other-engine\evidence\library-r88\`：`H18768-Twine-Runtime\`（events.log、summary.json、hostlog.txt、uia-main.txt、uia-runtimehost.txt、uia-overlay-twine.txt、uia-overlay-twine-log.txt、ocr-desktop-runtimehost-en-US.txt、ocr-desktop-runtimehost-zh-Hans-CN.txt、project-samples.txt共10）；根`seed-stats.json`、`run-r88-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r88-twine-translation\`（data独立副本、evidence含desktop-runtimehost.png、console、work隔离home） |

## 2. 未验/限制（如实）

- 未点击页面底部成人确认按钮继续进入后续游戏页；本轮只验证RuntimeHost启动/首屏warning页/overlay状态日志/OCR；从overlay`运行时翻译：尚未就绪`且日志仅WebView2加载原始file:// HTML/导航完成，可判定**运行时注入本身未启动/未就绪**；未验证后续页面是否有任何延迟翻译或手动重新加载后状态变化（工具无应用译文/注入按钮）。
- 未做WebView2 CDP DOM读取（未启用远程调试）；首屏可见文字由Windows.Media.Ocr+真实截图得出；英文OCR可能把个别词识别误差（原文正文与项目对照可辨）；中文OCR混有overlay日志中文，不代表游戏译文。
- H主日志无翻译准备行；只overlay日志tab有WebView2/导航记录；H日志中项目列表显示16838条说明项目已加载，但未转成运行时译文；未验证RuntimeHost是否另有隐藏注入入口（UI无应用译文按钮/日志无动作）。
- 本轮仅1有效轮（第二次补充overlay读取，同行同结果已合并）；未改产品/源码/真实data；当前自有残留0。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\twine-translation-r88-2026-12-24.md`；外部audit同副本`...\r88-twine-translation\twine-translation-r88-2026-12-24.md` |
| 轻证据（repo，12文件/25,410B） | `tools\compat-other-engine\evidence\library-r88\H18768-Twine-Runtime\`+根seed-stats.json/run-r88-console.txt |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r88-twine-translation\`（含desktop-runtimehost.png） |
| 相关前序 | `docs\evidence\godot-translation-repro-r84-2026-12-24.md`（Godot Hadal gate/GoingFlat构建）；`docs\evidence\godot-overlay-language-advisory-h18768-2026-12-24.md`（R87 GoingFlat默认英文/警告）；R88本报告Twine真实译文未生效 |
| H版本 | FileVersion1.87.68.0；ProductVersion1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1；SHA25631298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E |

---

## 重要更正（由 R89 长等待复核修订，2026-12-24 20:41）

**本报告 §0 中“运行时翻译尚未就绪/未注入、未生效”的初步结论已被 R89 更正。** R88 只观察到 Host 启动后约 11~20s 的页面状态（截图/读日志时注入尚未完成）；R89 将等待延长到 ≥130s 并持续轮询：H1.87.68 同一 audit data/Ashfall 项目在 WebView 导航后约 15~19s 真实完成注入，overlay 日志原文：`注入完成：回执 installed=true，翻译=开，DOM 文本翻译`；R89b 的 RuntimeHost 窗口 PrintWindow 截图 OCR 已读到已译成人确认按钮中文`我岁或以上，且理解`（对应项目`我18岁或以上，且理解`；OCR 漏掉数字18），而项目无译文的 warning 正文仍英文。故 Twine 运行时注入**实际有效但异步较慢（约15~19s）**，并非完全未注入；R88 观测到的是过早阶段（缺条目 warning 正文仍英文真实存在，属项目译条目覆盖，不是运行时注入完全失效）。详见 `docs\evidence\twine-translation-r89-longwait-2026-12-24.md` 与 `tools\compat-other-engine\evidence\library-r89`。