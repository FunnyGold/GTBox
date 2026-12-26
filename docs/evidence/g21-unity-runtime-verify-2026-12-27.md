# G2.1 Bastion（Unity 2021.3 Mono）xunity 运行时验证：仅完成副本工程与静态导出，运行时未验（2026-12-27）

> 结论先行：**G2.1 Mono 端到端运行可行性本轮未验证**。已真实完成：只在审计副本工程给 19 条菜单填写中文测试译文（Revision 2→3）、用安装版 H1.87.89 `xunity --export auto` 导出成功（exit 0，16 条，目标 `BepInEx\Translation\zh\Text\GTBox.txt` 为 782 字节）。未启动 `xunity-serve`，未启动 `Bastion.exe`，因此没有 `LogOutput.log`、CustomTranslate 命中数、延迟、截图/OCR 或中文显示证据。原因：Lead 在准备启动前明确收口“不再启动/测试、不要改真实 LocalLow/原游戏”。全程未改产品源码、未 commit/push、未改原件、未写真实 LocalLow/注册表、未创建临时账号。

## 1. 范围与隔离实况

- 唯一测试副本：`H:\File\DeepSeek\gtbox-audit-20261224\r127-unity\copies\bastion-run`（沿用已有，未新建/复制游戏）。
- 安装版 CLI：`H:\Game\Other\GTBox\gtbox-cli.exe`，`--version` 输出 `GTBox CLI 1.87.89`。本轮只读调用它做了一次 `xunity --export auto`。
- 隔离数据目录：`GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261224\r127-unity\env\data-runtime`（导出时设置；未启动后端）。
- 真实用户数据只读观察（启动前/收口时）：`C:\Users\Administrator\AppData\LocalLow\Impy\Bastion` 为普通目录（非 junction），内有既有 `awards.sav`(49B, 2026-12-22 00:14:57)、`settings.sav`(50B, 2026-12-23 07:50:22)、`Player.log`(16392B, 2026-12-23 07:51:21)、`Player-prev.log`(15757B, 2026-12-23 07:49:29)；`HKCU\Software\Impy\Bastion` 存在且有 14 个 Screenmanager/session 值。**本轮对二者只读取，从未改名、删除、写入或设 junction。**
- 未创建任何临时本地用户；未实际执行任何注册表备份/删除/恢复或 LocalLow 备份/改名/junction 动作。真实数据的时间戳、文件长度、SHA-256 前缀与只读检查均保持原样（见 §4）。

## 2. 已完成的静态步骤与实测结果

| 步骤 | 实测结果 | 证据 |
|---|---|---|
| 改前工程快照 | 226 条，Revision=2，仅第 0 条 `-Relaxation in the` 有测试译文 `【GT路由测试】中文译文`，SHA-256 `65c9a0ec26da7720486dfe9322d4b9fd33571e9523ce067520488f9d6dc01182` | `r127-unity\evidence\runtime-verify-project-before.json` |
| 只在副本工程填菜单测试译文 | `fill_menu_translations.py` 执行成功；新增 19 条（已有 1 条 + 新增 19 条 = 20 条非空译文），Revision=3，UpdatedAt `1798304529661 → 1798312027567`，226 条不变；写后快照哈希 `fdd61f1eb9242fb3a10b6af30010e7eb4929369af5012e3f34e2625591ea1865` | `r127-unity\evidence\runtime-verify-fill.json`；`tools/compat-unity-r127/evidence/runtime-verify-fill.json` |
| 逐字段只读核对改动 | `verify_menu_diff.py` 对比改前快照与当前工程：只读核对通过；变化仅为 19 个选中片段的 `Translated`（空→非空）和其中 4 条的 `Excluded`（false→true）；第 0 条逐字段未动；其余 206 段逐字段相等；顶层除 Revision/UpdatedAt/Segments 外无变化 | `tools/compat-unity-r127/verify_menu_diff.py`、`runtime-verify-fill.json` |
| 安装版 H1.87.89 导出 | `GTBOX_DATA_DIR=<...>\env\data-runtime` 下执行 `gtbox-cli.exe --cli xunity --export auto --game <副本>` → **exit 0**；输出“已导出 16 条译文 → `<副本>\BepInEx\Translation\zh\Text\GTBox.txt`”；文件 782 字节、写出时间 2026-12-27 03:08；安装版 CLI 路由读取到 `bastion-run.zh-CN.gtbproj` 并写入要求位置 | `r127-unity\evidence\runtime-verify-export.log`（PowerShell 原始 UTF-16LE）、`runtime-verify-export.utf8.log`；`tools/compat-unity-r127/evidence/runtime-verify-export.log`、`GTBox.exported.txt`、`GTBox.txt` |
| XUnity 配置（先前安装产物，本轮只读备份） | `[Service] Endpoint=CustomTranslate`、`FallbackEndpoint=`；`[General] Language=zh`、`FromLanguage=en`；`[Google] ServiceUrl=http://127.0.0.1:18791/`；`[Custom] Url=http://127.0.0.1:18791/`；`OverrideFont/FallbackFont=Microsoft YaHei`。本轮未改 INI/端口 | `r127-unity\copies\bastion-run\BepInEx\config\AutoTranslatorConfig.ini`；轻副本 `tools/compat-unity-r127/evidence/AutoTranslatorConfig.ini` |

### 2.1 写入副本工程的 19 条菜单/UI 测试译文

| 片段 index | 原文 | 中文测试译文 | Excluded（测试路由） |
|---:|---|---|---|
| 129 | `Continue` | 继续游戏 | true |
| 143 | `Quit` | 退出 | true |
| 127 | `High Scores` | 高分榜 | true |
| 130 | `Gallery` | 画廊 | true |
| 121 | `New Game` | 新游戏 | false |
| 133 | `Credits` | 制作人员 | false |
| 114 | `Full Window` | 全屏窗口 | false |
| 115 | `Display Mode:` | 显示模式： | false |
| 137 | `Fullscreen` | 全屏 | false |
| 156 | `Exit` | 退出 | false |
| 195 | `Main Menu` | 主菜单 | false |
| 188 | `Accept and Continue` | 接受并继续 | false |
| 73 | `Save` | 保存 | false |
| 74 | `Start` | 开始 | false |
| 117 | `Cancel` | 取消 | false |
| 116 | `Submit` | 提交 | false |
| 212 | `Reset` | 重置 | false |
| 192 | `Skip` | 跳过 | false |
| 194 | `Enter` | 进入 | false |

说明：`SETTINGS`/`设置` 不在本副本提取出的 226 条原文中，故未编造该键。4 条 `Excluded=true` 是沿用历史测试路由思路（为让 `xunity-serve` 的 CustomTranslate 后端有可命中的非静态键）；`xunity-serve` 的 map 会收录全部非空译文、不受 Excluded 影响（源码阅读 `XunityServeCommand.cs` L82–88），导出则只写入 15 条新增静态键 + 原第 0 条 = 16 条。GTBox.txt 中实际含：`-Relaxation in the=【GT路由测试】中文译文`、`Credits=制作人员`、`New Game=新游戏`、`Display Mode:=显示模式：`、`Full Window=全屏窗口`、`Exit=退出`、`Main Menu=主菜单`、`Accept and Continue=接受并继续`、`Fullscreen=全屏`、`Save=保存`、`Start=开始`、`Cancel=取消`、`Submit=提交`、`Skip=跳过`、`Enter=进入`、`Reset=重置`。`Continue`/`Quit`/`Gallery`/`High Scores` 按设计不在静态表中，预期由后端供译——**该预期本轮未运行验证**。

## 3. 未验证边界（不得外推为端到端成功）

以下全部 **未执行/未知**：

1. `xunity --export auto` 只证明当前安装版 H1.87.89 能定位并导出该副本工程；未验证回写（Unity 本就只读）。
2. 未启动 `gtbox-cli --cli xunity-serve --game <副本> --port 18791`；未验证端口监听、载入 20 条可用译文、HTTP 命中或任何延迟。历史源码显示 serve stdout 的 `命中 … [hits/misses]` 为每 500ms 轮询输出，不是单请求精确延迟。
3. 未启动副本 `Bastion.exe`；未验证 BepInEx 5 / XUnity 5.6.1 是否加载、`BepInEx\LogOutput.log` 是否存在、是否出现插件错误、字体是否正常、菜单是否实际显示中文。
4. 未产生任何本轮游戏截图或 zh-Hans-CN/en-US OCR 文本；无 `新建/继续/退出` 等菜单位置与视觉证据。轻证据目录不含截图/LogOutput.log（因为不存在）。
5. 未验证 CustomTranslate 是否真实命中 GTBox 后端、命中数、未命中数、1/2 条动态路由、任何毫秒数或黑屏/启动失败根因。
6. 不能将本轮表述为“G2.1 Mono 端到端可行”；目前证据只到“静态工程可改、安装版 CLI 可导出到 XUnity 表”。

**为何未启动**：历史证据（`new-unity-xunity-2026-12-21.md`、`bastion-xunity-remaining-2026-12-21.md` 等）表明该 Unity 游戏 `Application.persistentDataPath` 实际写入真实 `C:\Users\Administrator\AppData\LocalLow\Impy\Bastion`，且会写 `HKCU\Software\Impy\Bastion`；仅改 `APPDATA/LOCALAPPDATA/TEMP/USERPROFILE` 不足以保证真实目录不被写。改前发现真实目录已有监控/审计留下的 `awards.sav`、`settings.sav`、`Player.log`，注册表已有 14 个值。原任务允许“只能写真实 LocalLow 时先备份到游戏文件夹或不要启动”；本代理曾准备过隔离草稿，但 Lead 在 03:18 左右明确改为“请立即收口：不再启动/测试；不要改真实 LocalLow/原游戏”。因此遵守最新指令，**没有执行备份/改名/junction/注册表切换，没有创建临时用户或启动游戏**，未用真实数据冒任何写入风险。

## 4. 收口检查与残留

- 最终 `Get-Process` 未发现 `Bastion`、`gtbox-cli`、`UnityCrashHandler64`、`OcrRead` 运行；本轮未启动持久进程/PID，因此没有自有运行 PID 需要清理。唯一临时后台 PowerShell 搜索任务已 `job_kill` 取消；`Get-Job` 为空。
- 未创建临时本地账号；真实 `LocalLow\Impy\Bastion` 仍为普通目录、四个既有文件长度/mtime 与启动前一致（`awards.sav` 49B 2026-12-22 00:14:57；`settings.sav` 50B 2026-12-23 07:50:22；`Player.log` 16392B 2026-12-23 07:51:21；`Player-prev.log` 15757B 2026-12-23 07:49:29），注册表键仍在且有 14 个值。
- 未产生 `BepInEx\LogOutput.log`、`_AutoGeneratedTranslations.txt` 或任何本轮截图/OCR；未启动进程所以无 pid 可列。`r127-unity\logs\` 仍为空。
- 本代理只写：副本 `bastion-run.zh-CN.gtbproj`（19 条菜单译文+Revision/UpdatedAt+4 个 Excluded 标记）、副本 `BepInEx\Translation\zh\Text\GTBox.txt`（安装版 CLI 导出）、`r127-unity\evidence\` 新快照/日志、`tools/compat-unity-r127\` 脚本与轻证据、本报告。未改任何 `src\` 产品源码、未改 `Bastion.exe`/`Assembly-CSharp.dll`/原件、未 commit/push。
- 工具状态说明：`tools/compat-unity-r127/fill_menu_translations.py` 已真实执行；`verify_menu_diff.py` 只读核对已执行；`tools/compat-unity-r127/runtime_verify.py` 是**未完成、未执行**的运行草稿。发现另一代理在 2026-12-27 03:18:45 的提交 `040aca05` 把该草稿纳入 Git（非本代理提交）；为不留下意外删除，本代理已从 HEAD 恢复该文件并在 `main()` 首行、文档头加“REFUSED 禁止运行”护栏（临时用户分支未接入 argparse/start_game，默认旧分支会写真实 LocalLow/注册表，**绝对不要执行**）。若后续继续，建议把该草稿移出提交/改写后再用。

## 5. 证据索引

- 工程：`H:\File\DeepSeek\gtbox-audit-20261224\r127-unity\copies\bastion-run\bastion-run.zh-CN.gtbproj`（最终 Revision=3，226 条）
- 静态译文表：`H:\File\DeepSeek\gtbox-audit-20261224\r127-unity\copies\bastion-run\BepInEx\Translation\zh\Text\GTBox.txt`（782B，16 条）
- 导出日志：`H:\File\DeepSeek\gtbox-audit-20261224\r127-unity\evidence\runtime-verify-export.log`（UTF-16 原文）、`runtime-verify-export.utf8.log`
- 改前/改后核对：`r127-unity\evidence\runtime-verify-project-before.json`、`runtime-verify-fill.json`
- 轻证据仓库：`H:\File\DeepSeek\GTBox\tools\compat-unity-r127\evidence\{runtime-verify-fill.json,runtime-verify-export.log,GTBox.txt,GTBox.exported.txt,AutoTranslatorConfig.ini}`；脚本 `fill_menu_translations.py`、`verify_menu_diff.py`、`runtime_verify.py`（草稿，禁止运行）
- 历史对照（只读）：`docs/evidence/new-unity-xunity-2026-12-21.md`、`docs/evidence/g21-unity-oneclick-audit-2026-12-27.md`、`docs/evidence/bastion-xunity-remaining-2026-12-21.md`；审计旧日志 `r127-unity\evidence\01-info.log` … `06-export-auto.log`（06 为修复前旧失败，不是本轮结果）

## 6. 下一步（若要真正完成 G2.1 端到端）

须在严格隔离且经 Lead 批准的方式下补做：① 在全新临时 Windows 用户（全新 `HKCU` 与 `UserProfile\AppData\LocalLow`，不触碰真实 Administrator 数据）或等效沙箱中，用副本 `Bastion.exe` 以窗口方式启动；② 先起 H1.87.89 `xunity-serve --game <副本> --port 18791 --miss-status 200`，确认 stdout 载入“226 条、可用译文 20 条”与端口就绪；③ 菜单出现后保存 PNG，用 `OcrRead.exe <png> zh-Hans-CN` 识别，核对实际中文与 `BepInEx\LogOutput.log` 的 XUnity 5.6.1/Mono 加载、后端 stdout 命中行与直连本地延迟；④ 记录无法隔离或启动失败/黑屏的日志根因，精确清理自有 PID 后才算收口。本轮未走到该阶段。
