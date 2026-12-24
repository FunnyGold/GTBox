# Round87 H1.87.68 真机验收：Going Flat Godot 嵌入启动成功；overlay日志tab真实显示新增「英文内置/默认英文仍原文/Settings→Language选简体中文/--language不会自动切换」警告；首屏OCR默认英文原文，未切语言未证实译文

## 0. 结论（H1.87.68真机GUI成功触发/嵌入/截图OCR；警告已真实显示；不冒充默认画面中文）

- 被测 **H1.87.68**：FileVersion **1.87.68.0**，ProductVersion **1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1**，mtime 2026-12-24 19:52:10，SHA256 `31298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；not改源码/not commit/push；独立audit seeded Hdata（`r84-godot-translation\work\Hdata`：library仅Going Flat条目Id2666、项目2666有22204条合成`【译】原文`；H真实data未动）；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE audit隔离；真实Going Flat和其gtbox_overlay.pck。
- **有效轮（20:02:03–20:03:03，约60s）**：
  - H PID**22252** main`0x4A0C46`；UIA主窗names含 `Going Flat`、`可运行`、`注入运行`（2个），**按钮`注入运行` enabled=True rect695,574,80×36**；真实RealClick点击成功（不是上次runner未点）。
  - H日志 `[20:02:13] 启动加载窗已启用：Topmost=True，全局Esc热键注册=True`。
  - **loading首见 ms=937** title`GTBox · 启动加载` rect720,416,480×248；uia-loading包含`正在准备运行时与游戏窗口…`/`取消启动`。
  - **GoingFlat进程首见 ms=22234 PID34252**；Godot Engine v4.4.1/OpenGL banner日志出现；H先完成覆盖包生成/更新（约21s从点击到进程）。
  - **host首上屏 ms=37950** title`GTBox · Going Flat` rect320,110,1280×860；**overlay首见 ms=37954** title`GTBox 覆盖层` rect1514,194,64×44；H日志 `[20:02:50] 启动加载完成：宿主已显示（Going Flat，窗口1280×860 DIP，位置320,110）`。
  - **overlay names（展开后）**：`GTBOX · 运行覆盖层 | Going Flat | 原生嵌入 · Godot | 关闭 × | 运行 | 状态 | 修改 | 日志 | 应用译文 | 还原最近备份 | 重新嵌入 | 对齐游戏分辨率 | 跟随宿主面板 | 脱离窗口 | 强制重排 | 截图 | 结束游戏 | 关闭宿主 | …`→**原生嵌入 Godot 成功、overlay可用**。
- **关键新增切语言警告：已在H真实GUI overlay日志tab读到（精确原文）**
  - `[20:02:34] 翻译准备：Godot：已生成覆盖包（原文件不动），启动时带 --main-pack；注意：该游戏英文为内置，默认英文界面仍显示原文；请进入游戏 Settings → Language 选择简体中文后再显示译文；启动参数 --language 不会自动切换此游戏。`
  - `[20:02:34]   → 进入游戏后请打开 Settings → Language 选择简体中文（默认英文仍显示原文，启动参数 --language 不会自动切换此游戏；切换后核对画面）。`
  - `[20:02:34] 语言提示：注意：Godot 覆盖包已生成，但该游戏英文为内置，默认英文界面仍显示原文；请进入游戏 Settings → Language 选择简体中文后再显示译文；启动参数 --language 不会自动切换此游戏。`
  - 同日志还有 `[20:02:40] 游戏主窗口 HWND=0x810B0A`、`[20:02:47] 已嵌入游戏窗口`、`[20:02:49] 自动重排完成：发了 4 次尺寸变化。`等；完整在`uia-overlay-log.txt`/`summary.json.logTabNames`。
  - 说明：警告在**overlay日志tab**中逐条出现；本轮未另读取InfoText/边界提示弹窗（未出现/未点），不冒充其它UI；overlay初始仅显示compact 64×44，展开后读取names并点日志tab。
- **首屏截图/OCR：默认英文原文（未切语言；未冒充中文译文）**：
  - 桌面截图 `desktop-after.png`（474,076B，外部audit保留）+ Windows OCR `ocr-desktop-after-en-US.txt`/`ocr-desktop-after-zh-Hans-CN.txt`。
  - OCR英文可读：**`Going Flat / Are you 18 or older? / Going Flat is an adult story with content. / Yes, I'm 18 or older`**；中文OCR同样识别该英文门槛页（没有`【译】`前缀/中文译文）。overlay/H日志窗口亦在截图右侧（OCR混有部分日志中文）。
  - **判读：默认启动语言仍是英文原文，覆盖包/新警告没有自动切中文；本轮仅验证“默认英文画面 + H警告已真实显示”，未在游戏内 Settings→Language 切简体中文后再截图验证译文，故不声称译文已显示/生效。**
  - 覆盖包实际 `E:\Other\Game\F95Zon\完结\Going Flat\gtbox_overlay.pck`：H真实重建/更新后 **mtime 2026-12-24 20:02:34，长度584,895,520B，SHA256 `6366457447448E3EBA2F8853C076CE443E23214B330A943DB7B0A52A5E813C47`**（内容hash与R84 CLI构建一致）；保留游戏目录；原GoingFlat.exe未改。
- **清理**：真实WM_CLOSE关闭host与H main；20:03:03日志`final GTBox=0 GoingFlat=0`；本代理自有H PID22252/GoingFlat PID34252退出。20:04:41另有外部/并发GTBox PID27036启动（非本测试进程，不处理）；本代理结束后自有残0。
- 过程如实：首轮20:01:02我driver已点中H并触发loading（955ms）但脚本把加载期hidden host(-32000,-32000)误判为上屏，7.1s提前关闭未等到build/启动；修正host只算onscreen并等满90s后有效轮成功。窗口捕获OCR默认英文为客观证据；未做切简体中文后续步骤（8min内）；未改产品/未改H真实data/未commit/push/Release。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.68.0 / prod1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1 / SHA31298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E；mtime2026-12-24 19:52:10 |
| 样本/隔离 | 真实GoingFlat.exe；独立audit seeded Hdata（r84 work\Hdata，library仅Id2666、project2666 22204段合成译）；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE=r87 work\home audit；无副本/未改原游戏文件；overlay生成/更新留在真实游戏目录 |
| 脚本 | 外部`r87-h18768-godot-advisory\run-r87-advisory.ps1`（自写UIA driver：Start-H isolated→读主窗UIA/RealClick注入运行→轮询loading/onscreen host/overlay/GoingFlat进程→点日志tab读UIA原文→桌面截图+Windows OCR→WM_CLOSE host/H→仅清自有）；repo副本`tools\compat-godot-translation\r87-run-h-godot-advisory.ps1` |
| 轻证据（repo，10文件/37,073B，无PNG/work） | `tools\compat-godot-translation\evidence\library-r87\`：`H18768-Godot-Advisory\`（events.log、summary.json、uia-main.txt、uia-loading.txt、uia-overlay.txt、uia-overlay-log.txt、hostlog.txt、ocr-desktop-after-en-US.txt、ocr-desktop-after-zh-Hans-CN.txt）；根`run-r87-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r87-h18768-godot-advisory\`（含desktop-after.png、console、evidence/work隔离home；当前另有外部GTBox非本代理） |

## 2. 未验/限制（如实）

- **默认英文首屏OCR只证明默认仍原文；未在游戏内切Settings→Language简体中文，故翻译覆盖表是否实际显示中文未验证**；不把覆盖包生成/警告显示当作中文译文生效。
- 警告本轮真实读自**overlay日志tab**；未另测/读取InfoText/边界提示弹窗（未发现/未点，不冒充）；overlay初始compact，展开后日志tab可读；H日志 `翻译准备`/`语言提示`与overlay日志同原文。
- 仅1有效轮（首轮因脚本hidden-host误判提前关闭，未为产品结论）；约60s流程，未试更多游戏/附加Electron；H GUI点击成功/进入真实GoingFlat/嵌入/overlay已证实（区别于R84 runner未触发）；当前测试自有进程已清理；报告提到20:04:41外部GTBox非本代理，不归本测试。
- 未改产品源码、未commit/push/Release；未改H真实data；未改游戏原文件；覆盖包保留并记hash。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\godot-overlay-language-advisory-h18768-2026-12-24.md`；外部audit同副本`...\r87-h18768-godot-advisory\godot-overlay-language-advisory-h18768-2026-12-24.md` |
| 轻证据（repo，10文件/37,073B） | `tools\compat-godot-translation\evidence\library-r87\H18768-Godot-Advisory\`+根`run-r87-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r87-h18768-godot-advisory\`（含desktop-after.png） |
| 相关前序 | `docs\evidence\godot-translation-repro-r84-2026-12-24.md`（R84 Hadal gate/GoingFlat构建）；`docs\evidence\utw-loading-cancel-2026-12-24.md`等 |
| H版本 | FileVersion1.87.68.0；ProductVersion1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1；SHA25631298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E |
