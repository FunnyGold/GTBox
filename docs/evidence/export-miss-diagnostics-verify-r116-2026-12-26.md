# Round116 真机验证：H 1.87.83 覆盖层“导出漏译诊断”按钮实际落盘 JSON（PASS；含状态页滚动定位与 UX 风险）

- 验证时间：2026-12-26 01:41–02:03（+08:00）；隔离 H 实际运行窗口 01:52:14–02:03:20。
- 被测安装版：`H:\Game\Other\GTBox\GTBox.exe`，Product `1.87.83+85fa3134358ade47257f7606035d47d55c9b2fae`，File `1.87.83.0`，SHA256 `237DE0CAFB7756BBD44591CB474122374799CB2CC7BDC681113BCD854E237BDB`。
- 本地仓库只读基线：`H:\File\DeepSeek\GTBox` HEAD `777c05d2bf15763392a1ed50a22622f2bad8bd02`；本轮未改产品源码、未 bump/commit/push，只新增本报告与轻证据文件。
- **结论：真机按钮导出 PASS。** 在已安装 H 1.87.83 隔离实例中，真实点击附着的 Sunmeadow 工具栏→状态页→真实滚轮滚动使按钮进入可见区→真实鼠标点击 `ExportMissDiagnosticsButton`（“导出漏译诊断”）；**628 ms 后新 JSON 落盘**，覆盖层 Toast 与会话日志同步给出同一路径与 `missTotal=95、样本 8 条`。导出文件内容与点击时覆盖层 UIA 中实时 `统计：{...}` 回执逐项一致。**未直接调用内部导出 API，未手写假 JSON。**

> 关键真机发现（UX 风险，非阻断）：状态页文字很长时，`_stateText`（UIA 高度 1216）把 `ExportMissDiagnosticsButton` 排到覆盖层小窗外（UIA `rect=1330,1576,96x22`，而覆盖层窗口 `rect=1308,175,430,560`，底边 y=735）。此时直接去点该坐标**点不到**：01:59:12 首次尝试点在 (1378,1587)，没有生成 `diagnostics` 目录或文件。状态页支持真实滚轮滚动；下滚 20 步（每步 -360）后按钮移到 `rect=1330,666,96x22`，完全进入窗口，再真实点击才成功。即 **M3 按钮功能在安装版真实可落盘，但在多统计样本/长诊断时入口默认在视野外，需要向下滚很多才能看见/点到**。

## 1. 隔离环境与数据边界

| 项 | 本轮实际值 |
|---|---|
| 审计根 | `H:\File\DeepSeek\gtbox-audit-20261224\r116-export-diag`（新建） |
| 隔离数据 `GTBOX_DATA_DIR` | `…\r116-export-diag\work\data`（从 `r110-sunmeadow-english\data` 复制）。导出目标实际解析到 `…\work\data\diagnostics` |
| 隔离 home | `APPDATA=…\work\home\AppData\Roaming`、`LOCALAPPDATA=…\work\home\AppData\Local`、`TEMP/TMP=…\work\home\Temp`、`USERPROFILE=…\work\home`（从 r110 `home` 复制） |
| 启动环境 | `GTBOX_DATA_DIR=…\work\data`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；未使用 `GTBOX_NEW_OVERLAY_OPEN`/`TAB` 预开面板；未把真实 H data 或用户 APPDATA 传入 |
| 审计副本设置 | 复制来的 `work\data\settings.json` 保留 `CacheStorageMode=appdata`、`TmStorageMode=appdata`、`BackupStorageMode=off`；`library.json` 仅 Sunmeadow 只读条目 |
| 真实游戏目录 | `E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64`，只读使用；未修改、未把 H 指向真实数据；未测“魔女的侵袭” |
| 真实 H/APPDATA | 未被本 audit 以 `GTBOX_DATA_DIR`/`APPDATA` 指向；清理由本 audit 自身 PID 树完成 |

说明：H 主窗加载项目时显示 `自动读取：Sunmeadow Ranch-win32-x64.zh-CN.gtbproj · 16788/16788`（项目为游戏目录旁真实 `.gtbproj` 只读自动读取，文件在本轮启动前已是 9961333 B / mtime 00:33:24，本轮前后哈希不变）；运行时注入实际词典 `dictEntries=4975`、`templateRules=260`、`rejectedTemplates=0`。项目总条数与运行时词典数是两个口径，未混写。

## 2. 真实 UI 路径与时间线（全部为 Win32 真实鼠标/滚轮 + UIA 观测）

1. **01:52:14 启动隔离 H**：PID `22312`；01:52:18 主窗 `GTBox — 游戏翻译工作台`，hwnd `0x5110C`，`rect=320,110,1280,860`。启动日志见 `…\r116-export-diag\library\events.log`。
2. **01:53 主窗 UIA 盘点**：共 97 个元素；`LibraryTranslationFileStatusText` 文本 `自动读取：Sunmeadow Ranch-win32-x64.zh-CN.gtbproj · 16788/16788`；`RunModeButton`（“运行方式…”）`enabled=True rect=700,651,75x36`；卡片标题 `Sunmeadow Ranch-win32-x64` `rect=662,434,245x21`。保存为 `library\uia-main-initial.json`。
3. **真实点击游戏条目** `(662+122,434+10)` 后状态仍为 `自动读取：… · 16788/16788`；重新读 UIA 保存 `library\uia-main-after-select.json`。
4. **真实点击 `RunModeButton`（运行方式…）** 中心约 `(737,669)` → 对话框出现：hwnd `0x91120`，标题 `选择运行方式 · Sunmeadow Ranch-win32-x64`，`rect=540,175,840,730`，25 个 UIA 元素（`library\uia-runmode-dialog.json`）。
   - `RadioButton aid=RunModeEmbedButton`（嵌入模式）禁用；`RunModeLaunchAttachButton` 文本“启动游戏后附加运行”启用 `rect=608,500,690x40`；`RunModeLaunchOnlyButton`（仅打开游戏（无注入））；`Button aid=RunModeAttachExistingButton`“附加到已打开的游戏…”；`RunModeConfirmButton`“以所选方式运行”`rect=1187,818,138x40`。
   - 读取 `SelectionItemPattern.Current.IsSelected`：真实点击前即 `LaunchAttach IsSelected=True`、`LaunchOnly=False`；真实点击 `RunModeLaunchAttachButton` 中心 `(953,520)` 后仍 `IsSelected=True`，随后真实点击 `RunModeConfirmButton` 中心 `(1256,838)`。
5. **01:54:56.963 H 自启真实 Sunmeadow**：PID `7280`，命令行 `"E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe" --remote-debugging-port=49218`；01:54:57.72 覆盖层窗口出现，标题 `GTBox 覆盖层`，hwnd `0x1F70C3C`，初始 `rect=1842,54,64,44`（随后随窗口定位到 `1674,175,64,44`）。日志：`[01:54:57] 已附加：app://game/game.html?campaign=sunmeadow-ranch（端口 49218）`、`[01:54:58] 注入完成（词典 4,975 条）`。此时在 title 屏，覆盖层状态回执 `statsCapturedAt` UI 显示 `01:54:58`，`hits=2, nodes=44, looked=3, missTotal=0, topMisses=[]`（**未导出**，仅作为导出前后实时统计对比）。
6. **约 01:55:43 真实点击覆盖层 `[GT]`**：点击前 `rect=1674,175,64,44`，点中心 `(1706,197)`；约 1.8 s 后面板 `rect=1308,175,430,560`，UIA 从 1 个 `Text(name=GT)` 变为 10 个元素（标题/`GTBOX · 运行覆盖层`/`Sunmeadow Ranch-win32-x64`/`Electron 独立窗口 · CDP 附加（不改游戏文件）`/标签 `运行`、`状态`、`修改`、`日志`/页脚）。等待刷新后再读为 15 个元素，运行页动作可见：`运行时翻译：开（点击关闭）`、`运行时统计`、`截图`、`结束游戏`、`关闭工具栏`（**运行页没有导出按钮**）。保存 `library\uia-overlay-open.json`、`library\uia-overlay-now.json`。
7. **约 01:57:54 状态页签真实点击**：首次脚本按标签排序取错，实际点中 `日志` 标签 `(1513,260)`，UIA 11 个元素显示日志 Pane/Text，三条启动日志如上（这是审计驱动脚本的选择问题，非产品 bug）。**日志页与运行页同样没有导出按钮**。
8. **01:59:10 修正后真实点击 `状态` 标签 `(1401,260)`**：约 1.4 s 后 UIA 21 个元素，含 `实时状态 / 诊断`、`复制诊断`、`打开日志目录`、`数据目录`、`游戏目录`、`截图目录`、长 `_stateText`、`ExportMissDiagnosticsButton`、`ScrollBar Vertical` 等（`library\uia-overlay-state-tab.json`）。
   - 其中 `Text aid=ExportMissDiagnosticsButton name=导出漏译诊断 enabled=True off=False rect=1330,1576,96x22`。覆盖层窗口底边 `175+560=735`；按钮 top=1576 远在窗口之外，UIA `off=False` 但物理坐标不可点。
   - 同一时刻 `_stateText` 显示完整实时状态：`hits=163, enNodes=206, enHits=129, uiHits=2, attrHits=46, looked=1771, templateMisses=1729, templateHits=0, missTotal=95, topMisses 8 条, nodes=961, canvasCalls=264, canvasMeasureHits=152, canvasMisses=75`，读取时间 `02:01:38`（详见 UIA 证据与摘要）。
9. **01:59:12 首次点击导出坐标（失败，仅作挫折证据）**：真实点击 `(1378,1587)`（按钮 UIA 中心），因该点远在覆盖层之外，未生成 `work\data\diagnostics` 目录、无文件、无 Toast/日志。记录于 `library\export-click.json`：`fileFound=false`。**此击不标成功，也未计入通过证据。**
10. **02:01:25–02:01:37 真实滚轮滚动状态页**：真实光标在覆盖层状态区域 `(1523,415)`，用 Win32 `mouse_event(MOUSEEVENTF_WHEEL)` 逐步下滚 20 步、每步 `wheelDelta=-360`。按钮 UIA 顶部逐步从 1576 → 1528（1 步）→ 1288（6 步）→ 1000（12 步）→ 856（15 步）→ 712（18 步）→ 666（20 步）。第 20 步后 `rect=1330,666,96x22`，底边 688 ≤ 735，完全进入可见窗口。证据：`library\uia-overlay-scrolled.json`、`events.log`。
11. **02:01:38.457 真实点击 `ExportMissDiagnosticsButton` 可见中心 `(1378,677)`**：`RealClick` 命中 `Text aid=ExportMissDiagnosticsButton name=导出漏译诊断 enabled=True`。02:01:39.097（点击后 **628 ms**）轮询发现新文件 `work\data\diagnostics\b07ed42e5377222ebb25b98a418a035c-miss-20261226-020138-881.json`（2415 B）。**成功。** 点击前后桌面截图：`library\desktop-before-export-visible.png`、`desktop-after-export-click.png`；面板打开截图 `desktop-overlay-open.png`。

### 源码只读对照（非触发手段）

- `src/GTBox.App/ElectronHostController.cs`：`BuildMissDiagnosticsReport(...)`（约 L324–L350）拼出版本 1 报告；`ExportMissDiagnosticsAsync()`（约 L352–L391）先 `RefreshStatsCoreAsync(session)` 强读页面真实 stats，再 `BuildMissDiagnostics()`，写 `Path.Combine(AppPaths.DataDir, "diagnostics")` 下 `{safeId}-miss-{yyyyMMdd-HHmmss-fff}.json`（UTF-8 无 BOM），设置 `_lastMissExportPath/Total/Samples`，调用 `Log("漏译诊断已导出：…")` 与 `_overlay.ShowToast("漏译诊断已导出：\n{file}\n未命中 …")`，最后 `RefreshOverlayIfOpen()`。
- 同文件 `BuildActions()`（约 L590–L591）注册动作 `Label="导出漏译诊断", Category="state", AutomationId="ExportMissDiagnosticsButton", Enabled=canUseSession, Execute=ExportMissDiagnosticsAsync`。
- `src/GTBox.App/Views/ConstructivistHostOverlayWindow.cs`：`RefreshActions()` 把 `Category=="state"` 动作放进 `_stateActions`（仅状态页可见）；`MakeActionTile()` 给 WPF `TextBlock` 与 `Border` 都设 `AutomationProperties.Name/AutomationId`（约 L1249–L1254）；`Loaded` 支持环境变量 `GTBOX_NEW_OVERLAY_OPEN/TAB`，本轮未依赖它们预开，只用于阅读对照。该文件与控制器在本轮**只读未改**。
- 即上述真实 UI 点击触发的是已安装二进制内置的 `Execute=ExportMissDiagnosticsAsync` 链路；未在任何脚本中调用 `BuildMissDiagnostics`/内部 API。

## 3. 落盘文件与 JSON 内容摘要

| 项 | 实际值 |
|---|---|
| 真机原路径 | `H:\File\DeepSeek\gtbox-audit-20261224\r116-export-diag\work\data\diagnostics\b07ed42e5377222ebb25b98a418a035c-miss-20261226-020138-881.json` |
| 仓库证据副本（字节一致） | `H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\evidence\r116-export-diag\b07ed42e5377222ebb25b98a418a035c-miss-20261226-020138-881.json` |
| 大小 / mtime | **2415 B** / `2026-12-26T02:01:38.9007743+08:00` |
| SHA256 | `BC4FC636C9F6F5BFD1D6F4DBE8EA328E2BA3BD548702E1368526644A16673CCE` |
| 编码/结尾 | UTF-8 无 BOM（首字节 `{` 0x7B），结尾 LF；`File.WriteAllText(..., UTF8Encoding(false))` |
| 命名核对 | 文件名 game id `b07ed42e5377222ebb25b98a418a035c` + `miss-` + 本地时间 `20261226-020138-881`，与 `time=2026-12-26T02:01:38.881+08:00`、点击时刻 02:01:38.457 一致 |

JSON 关键字段（全文件 14 个顶层键：`version,time,game,title,engine,engineId,dictEntries,templateRules,rejectedTemplates,statsAvailable,statsCapturedAt,missTotal,topMisses,note`）：

| 字段 | 值 |
|---|---|
| `version` | `1` |
| `time` | `2026-12-26T02:01:38.881+08:00` |
| `game` / `title` | `b07ed42e5377222ebb25b98a418a035c` / `Sunmeadow Ranch-win32-x64` |
| `engine` / `engineId` | `Electron` / `electron` |
| `dictEntries` | `4975` |
| `templateRules` / `rejectedTemplates` | `260` / `0`（空数组 `[]`） |
| `statsAvailable` | `true` |
| `statsCapturedAt` | `2026-12-26T02:01:38.880+08:00`（与 `time` 仅差 1 ms） |
| `missTotal` | **`95`** |
| `topMisses` | **8 条**；每条含 `text,count,source,sources`；`count` 之和 = **95**，与 `missTotal` 相等 |
| `note` | 317 字边界说明（见下，全文已保留在 JSON 副本） |

`topMisses` 实测样本（按文件原顺序）：

| # | `text` | `count` | `source` | `sources` |
|---|---|---|---:|---|---|
| 1 | `WASD` | 17 | `canvas-measure` | `canvas-measure`, `dom-text` |
| 2 | `Space` | 17 | `canvas-measure` | `canvas-measure`, `dom-text` |
| 3 | `Tab` | 17 | `canvas-measure` | `canvas-measure`, `dom-text` |
| 4 | `Esc` | 16 | `canvas-measure` | `canvas-measure`, `attr-aria-label` |
| 5 | `Shift` | 13 | `canvas-measure` | `canvas-measure`, `dom-text` |
| 6 | `17:12, Golden Hour` | 11 | `attr-aria-label` | `attr-aria-label` |
| 7 | `Hold` | 2 | `canvas-measure` | `canvas-measure` |
| 8 | `to skip` | 2 | `canvas-measure` | `canvas-measure` |

边界 `note` 要义（JSON 内为原文）：**只统计本次注入会话中运行时实际走到且全部翻译链未命中的可见英文文案：DOM 文本、`title/aria-label/placeholder/alt` 属性、Canvas2D `fillText/strokeText/measureText` 入参；不包含隐藏或尚未渲染的文本、图片/WebGL/Canvas 纹理里的文字，也不代表游戏全部英文。`missTotal` 为未命中事件总次数（去重表满 200 条后仍累计）；`topMisses` 只保留按次数降序（同次数先见）的前 50 条去重样本，`text` 截断至 160 字符；页面重新加载或重新注入后统计从 0 重新开始，未导出的旧数据不保留，建议在结束游玩前定期导出。**

### 与覆盖层实时回执的一致性与“来自真实 stats”核对

- 点击时覆盖层状态页 UIA 实时文本（导出后抓取 `uia-overlay-after-export-click.json`，`newUiaTexts[0]`）报告：`统计：{"installed":true,"enabled":true,"scriptVersion":"p0-3","hits":163,"sentenceHits":0,"subHits":0,"attrHits":46,"enNodes":206,"enHits":129,"uiHits":2,"decoratedHits":0,"fragmentHits":18,"templateHits":0,"templateMisses":1729,"looked":1771,"misses":1593,"missTotal":95,"topMisses":[{WASD 17…},{Space 17…},{Tab 17…},{Esc 16…},{Shift 13…},{"17:12, Golden Hour" 11…},{Hold 2…},{"to skip" 2…}],"nodes":961,...,"canvasHookInstalled":true,"canvasCalls":264,"canvasMisses":75,"canvasMeasureHits":152,...}`，并显示 `漏译诊断：未命中 95 次 · 去重样本 8 条（回执上限 50）· 读取于 02:01:38`。
- JSON 的 `missTotal=95`、8 条样本/topMisses 顺序、`count` 逐条（17,17,17,16,13,11,2,2）、`statsCapturedAt=02:01:38.880` 与上述页面回执一致；`topMisses` 源字段（`canvas-measure` 伴随 `dom-text` 或 `attr-aria-label`）亦逐条一致。
- 强证据：点击前较早的 title 屏回执在 01:54:58 为 `nodes=44, hits=2, missTotal=0, topMisses=[]`；点击时变为 `nodes=961, hits=163, missTotal=95, topMisses=8`，且 `statsCapturedAt=02:01:38.880` 与 `time=02:01:38.881` 只差 1 ms。即导出函数确实在点击时重新读取了运行中页面统计，而不是导出旧缓存或自造假数据。`CanvasMeasureHits=152` 与样本中 `[canvas-measure]` 主要来源吻合。
- 内容边界提示：样本包含 `WASD/Space/Tab/Esc/Shift/Hold/to skip` 等快捷键/操作提示与 `17:12, Golden Hour`（前半时间已译、后半环境短语仍英文）等；这些是“运行时统计口径下的未命中”，是否都应翻译属产品策略，本报告不据此宣称都是用户按语义理解的漏译；但文件确实包含实机采集的非零计数和真实文本，并非全 0。

## 4. Toast、会话日志与落盘日志

- 成功点击后覆盖层 UIA 出现 Toast（`export-click2.json.newUiaTexts[1]`，逐字）：
  ```
  漏译诊断已导出：
  H:\File\DeepSeek\gtbox-audit-20261224\r116-export-diag\work\data\diagnostics\b07ed42e5377222ebb25b98a418a035c-miss-20261226-020138-881.json
  未命中 95 次 · 样本 8 条（上限 50）
  ```
- 覆盖层状态页随后显示 `上次漏译诊断导出：…\...-miss-20261226-020138-881.json（missTotal=95，样本 8 条）`；同页“最近日志”及日志页出现：
  `[02:01:38] 漏译诊断已导出：H:\File\DeepSeek\gtbox-audit-20261224\r116-export-diag\work\data\diagnostics\b07ed42e5377222ebb25b98a418a035c-miss-20261226-020138-881.json（missTotal=95，样本 8 条）`。
- **落盘位置核对**：`work\data\logs\gtbox-20261226.log`（以及继承的 `gtbox-20261225.log`）只是应用 INFO 日志，尾部只有启动时列表提示（`[01:52:20] INFO 列表只显示前 3000 条（当前筛选共 16788 条）…`），**没有**上述导出会话日志行。导出操作日志是 H 覆盖层内存会话日志/UIA 可读、Toast 可见，并非写入该 `gtbox-*.log`。本报告不把不存在的落盘日志写作证据。
- 审计层真实动作时间线在 `r116-export-diag\library\events.log`；已摘录到证据目录 `events-excerpt.log`，Toast/会话日志摘录在 `h-log-excerpt.txt`。

## 5. 只读保护与清理

- **r110 原目录未写**：源 `r110-sunmeadow-english\data\settings.json` / `library.json` 前后 SHA256：`704E36AA5F90381C9DDF8FFBF6B9EEC1D5BE191E3056F83E3267F472F96F0251` / `C14191565136BCEFB38C68A0D73F1DA71A8F889C1460D1EB305AC2C50DDE846F`，前后一致；本轮只读复制到 `r116-export-diag\work`。
- **真实游戏目录只读**：`…\Sunmeadow Ranch-win32-x64.zh-CN.gtbproj`（9961333 B，mtime 2026-12-26 00:33:24，SHA256 `51D1D2EC4993B3B9D315648FE4EC15E4435656B2ADD156D88F20AC3BFC1CF4F5`）与 `.gtboxpatch`（376652 B，SHA256 `78E4194833A08801AC788E6CB084945128E4BBC77ABF2EB6291C64189F8AB056`）启动前/后大小、mtime、SHA256 全一致；游戏目录未见新建 `.gtbox*` 文件。真实 H 的 data/APPDATA 未被本 audit 使用。
- **进程清理**：02:03:20 左右只停止本 audit 进程树 `22312`（H `GTBox.exe`，已核验 installed exe）、`7280`（H 自启 Sunmeadow 游戏 PID）、其后代 `25744`（gpu）、`42196`（utility network）、`23724`（renderer，user-data-dir 指向 r116 隔离 home）；清点本 audit 进程为 0，其他会话/其他 agent 的 GTBox selftest 未动。`state.json` 保留本次隔离 host/game PID 等供溯源（其 `gameCmd` 文本因 PS5 对含中文路径的 WMI CommandLine 序列化转义损坏，已改为指向 `events.log`；PID/端口/覆盖层 hwnd 等仍可解析）。
- 未 commit/push/bump；产品源码未改。

## 6. 证据索引

**审计全量（含脚本、完整 UIA、原始日志、桌面截图）**：`H:\File\DeepSeek\gtbox-audit-20261224\r116-export-diag\`
- `scripts\01-launch-h.ps1`、`02-inspect-main.ps1`、`03-open-runmode.ps1`、`03b-dump-runmode.ps1`、`04-select-and-launch.ps1`、`05-open-overlay.ps1`、`06-dump-overlay.ps1`、`07-click-state-tab-and-export.ps1`（首次状态页转储/失败点击记录脚本）、`08-scroll-and-export.ps1`（真实滚轮+导出成功脚本）。
- `library\export-click.json`（首次点击未落盘 `fileFound=false`）、`library\export-click2.json`（成功点击及 Toast/状态文本原文）、`library\uia-overlay-state-tab.json`、`library\uia-overlay-scrolled.json`、`library\uia-overlay-after-export-click.json`、`library\events.log`、`library\desktop-overlay-open.png`、`desktop-before-export-visible.png`、`desktop-after-export-click.png`、`library\export-click2.json`。
- `work\data\diagnostics\...-miss-20261226-020138-881.json`（原始落盘）、`work\data\logs\gtbox-20261226.log`、`work\data\settings.json`、`work\data\library.json`。

**仓库轻证据（无密钥、总约 61 KB）**：`H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\evidence\r116-export-diag\`
- `b07ed42e5377222ebb25b98a418a035c-miss-20261226-020138-881.json`（与落盘原件字节一致，2415 B，SHA256 `BC4F…3CCE`）。
- `export-click-summary.json`（按钮/坐标/滚动步数/真实 stats/文件哈希摘要/Toast/会话日志行）、`json-summary.txt`（全部字段与 8 条样本）。
- `uia-overlay-state-tab.json`（滚前按钮 rect y=1576）、`uia-overlay-scrolled.json`（滚后 y=666）、`uia-overlay-after-export-click.json`（Toast、状态、最近日志）、`uia-runmode-dialog.json`。
- `events-excerpt.log`、`h-log-excerpt.txt`。

## 7. 未验/风险与建议

1. **状态页导出按钮默认在视野外（主要 UX 风险）**：需真实滚轮约 20 步才从 y=1576 滚到 y=666 可点；面板本身 430×560，无固定操作栏，用户很容易以为“状态页只有复制诊断/日志/目录，没有导出”。建议后续版本（另行授权改源时）把状态动作栏固定在可见区域/缩短 `_stateText` 最大高度/让导出入口在运行页也可发现，或至少保证按钮始终在可视区。本轮不改源码，仅如实记录。
2. 本轮成功路径使用鼠标滚轮滚动（真实 `mouse_event` wheel）+ 真实鼠标点击；未测触控板双指、拖动滚动条拇指、键盘 Tab/Enter 到导出等替代交互，也没有测重复点击/多个文件/50 条样本上限情形（本次完成单次按钮点击、单文件、8 条样本）。
3. 因本模型无图像输入且本机未配置 modlens 视觉提供者，桌面截图只落盘未被本 agent OCR/目视核读；结论依据 UIA 实读文本、真实点击坐标、文件系统出现新文件、文件内容/哈希和进程日志，均为可复核的硬证据。游戏在 01:54:58 为 title 屏，到 02:01 已是 `暖阳草甸牧场` 真实游戏主窗（清理前 `MainWindowTitle=暖阳草甸牧场`）且 stats 从 `nodes=44/hits=2` 变为 `nodes=961/hits=163`；本轮未用 CDP Input 或手工推进，故可证“游戏已从标题进入运行画面并产生真实玩法 stats”，但未另做 HUD 截图 OCR 标注具体界面。
4. 应用落盘日志 `gtbox-20261226.log` 不包含导出会话日志行（只有启动列表提示）；导出操作日志在覆盖层内存日志/Toast/状态页 UIA，若要事后审计仅靠磁盘 `gtbox-*.log` 是看不到的。这是日志持久化观察，不是导出失败。
5. 诊断样本含快捷键提示/环境短语等噪声（见 §3），M3 的“未命中=应翻译缺失”解释需产品进一步筛选；本报告仅确认真机按钮→真实 stats→JSON 落盘链路和字段一致性。
6. 已验证的是安装版 `H:\Game\Other\GTBox\GTBox.exe` 1.87.83；未重新构建仓库 Debug/Release，未验证其他安装版本或“魔女的侵袭”。
