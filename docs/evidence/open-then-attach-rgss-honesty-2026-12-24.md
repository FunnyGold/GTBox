# Round48b：显式附加(adoptOnly) RGSS 能力诚实修正（方案 B，不改注入行为）

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `ff03c25a`（1.87.61）；**产品仅改 2 文件：`src\GTBox.App\NativeHostWindow.xaml.cs`（+64/-15）、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（+38），共 +87/-15**；未改 `InitRgssInjectionAsync`/`StartAdoptOnlyAsync`/`StartAsync`、未在 adoptOnly 新增 TryAttach/不改注入行为；未 commit/push/改版本。**产品已冻结供 lead commit/build H1.87.62**。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r48-rgss-adopt-honesty\chona\`（build-debug/runner/完整证据，repo 无 build）；轻证据 `tools\compat-open-attach\evidence\chona-r48\`（selftest-r48-debug.log、sayoko-r48-summary.json、uia-overlay-*-*.json、chona-r48-evidence.json、*-rgss-lines.txt）。

## 1. 问题 & 方案 B
- generic R48 只读发现：VX Ace + `GTBOX_RGSS_INJECT=1` + 未装作弊脚本 + 预启动后**显式「附加运行…」(adoptOnly)** 时 `StartAdoptOnlyAsync` 有意跳过 Prep/RGSS 初始化（不调用 `InitRgssInjectionAsync`），`_rgssInject` 永远 null；旧 `OverlayDetails`/`OverlayCheatText`/`SetupCheatPanel` 只按 env/IsInstalled 显示“运行时注入（等待游戏就绪）/等待注入就绪/已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待…约需30秒/就绪后 F8”，是永不兑现承诺。
- **方案 B（最小诚实保守）**：不改 adoptOnly 只接管语义、不在 adoptOnly 调 `InitRgssInjectionAsync`/TryAttach；只对 `_adoptOnly && VX Ace && !已装脚本` 的 Overlay 详情/作弊页/作弊面板文案改为明确不启用；**已装脚本优先照常**（已安装/F8/补丁脚本）；**普通自启（非 adoptOnly）逐字保留原文案**（optIn 等待/注入后已启用/无 optIn 默认关闭）。
- **`RgssAdoptHonesty` 纯 helper**（NativeHostWindow.xaml.cs 末尾，internal static；供 UI 与 selftest 共用）：
  - `AdoptCheatHint`：`RGSS VX Ace 显式附加模式仅接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8 修改器/实时地图需由 GTBox「注入运行」自启（在 GTBOX_RGSS_INJECT=1 opt-in 下完成运行时准备）或先安装下方作弊脚本并重启游戏。注意：显式附加不会加载运行时探针；若游戏仍在启动中，请等进入标题/主菜单后再附加。`
  - `AdoptOverlayCheatText`：`RGSS VX Ace：显式附加模式仅接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8 修改器/实时地图需由 GTBox「注入运行」自启（GTBOX_RGSS_INJECT=1 opt-in 后）或先安装下方“作弊脚本”并重启游戏。\n\n显式附加不会加载运行时探针，也不会启用 F8 或实时地图。`（无“正在等待/约30秒/等待注入就绪/已启用运行时注入”）。
  - `CheatHint(isVxAce, installed, adoptOnly)`：installed 优先返回原“已安装 RGSS 作弊脚本：游戏内按 F8 呼出…”；adoptOnly+VX Ace 未装→AdoptCheatHint；普通 VX Ace 未装→原默认关闭提示；非 VX Ace RGSS→原脚本提示。
  - `OverlayCapabilities(isVxAce, supportsRgss, installed, injected, optIn, adoptOnly, cheatVisible)`：adoptOnly+VX Ace+未装→ `("显式附加不启用RGSS运行时注入（需注入运行/装脚本）", "显式附加不启用RGSS运行时注入")`；其它走原逻辑（injected→“运行时注入 ✓（F8）/✓ RGSS 运行时注入”，optIn未注入→“运行时注入（等待游戏就绪）/等待注入就绪”，installed→“补丁脚本（F8）/✓ RGSS（补丁脚本）”，未装→“脚本（需安装）/需安装脚本”）。
  - `OverlayCheatTextVxAce(installed, injected, optIn, adoptOnly)`：installed→null（交回原“已安装”fallback 文案）；adoptOnly→AdoptOverlayCheatText；普通 injected/optIn/无optIn 逐字保留原三套文案。
- **接线**：`OverlayDetails` 用 `OverlayCapabilities(..., _adoptOnly, CheatInstallButton.Visibility==Visible)` 生成作弊/实时地图能力；`OverlayCheatText` 对 vxace 先调用 `OverlayCheatTextVxAce(..., _adoptOnly)`，null 时走原 fallback；`SetupCheatPanel` RGSS 分支用 `CheatHint(_game.EngineId=="vxace", installed, _adoptOnly)`；`_adoptOnly` 在 ctor 字段赋值后即用于 SetupCheatPanel（加载前就正确），显式附加 session 为 AdoptedExisting 且 `_adoptOnly=true`；普通 InjectRun 的隐式 adopted 仍走原 StartAsync（仍调用 InitRgssInjectionAsync）故保留原等待文案（准确）。已装脚本时三处均优先已装原文；未动 BuildOverlayActions 的 CheatInstall/Uninstall 按钮逻辑（已装禁用/未装可点安装，安装后需重启提示已明确）。
- **自检**：`SelfTest.EmbedDisplay.cs` 新增 4 条（Debug 基线1545→**1549**）：①adoptOnly未装+optIn：CheatHint/OverlayCheatText/OverlayCapabilities 含显式附加+不启用+需注入运行/装脚本，不含正在等待/等待注入就绪/约需30秒/约30秒/已启用运行时/F8承诺；②adoptOnly已装：CheatHint含“已安装 RGSS 作弊脚本”/F8，OverlayCheatTextVxAce返回null走已装，能力“补丁脚本（F8）/✓ RGSS（补丁脚本）”；③普通自启optIn未装：原文“已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）”、能力“运行时注入（等待游戏就绪）/等待注入就绪”、CheatHint原文；④普通无optIn/已注入：默认关闭/“运行时注入 ✓（F8）/✓ RGSS 运行时注入”原文。

## 2. 编译与自检
- 外部audit构建 `dotnet build ... -c Debug -o <外部>\build-debug`：**0 错误**（repo 无 build-debug/work；外部 tests junction 供完整 selftest fixtures）。
- 隔离完整 selftest：**1549 / 1549 PASS**（exit=0；基线1545+4；日志 `tools\compat-open-attach\evidence\chona-r48\selftest-r48-debug.log` 源 selftest-20261224-062721.log，06:27:21）。4条新断言：RGSS显式附加诚实（含不承诺等待/约30秒）、已装照常、普通opt-in保留等待原文、普通无/已注入保留原文——全 PASS。

## 3. 真实 Debug 真机：VX Ace sayoko（预启动 + GTBOX_RGSS_INJECT=1 + 隔离 data/home + 未装脚本）
- 环境：真实 `E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe`（预启动 RGSS Player，不复制/无额外备份）；H Debug 外部构建（R48b代码）；**H进程环境 `GTBOX_RGSS_INJECT=1`**；隔离 `data/home` 含 vxace sayoko 库项（未安装任何作弊脚本，未改真实库/游戏文件）；100% DPI；无并发（等待空档后启动）。
- 结果 **5/5 checks True**（外部 `r48-rgss-adopt-honesty\chona\evidence\sayoko-r48\summary.json`；轻证据同名 summary/UIA JSON/compact；runner `run-vxace-r48.ps1`）：
  - 预启动 sayoko **PID9204**、窗口 hwnd `0x3909DA`、title `Sayoko ~ The Summer we Wished Upon the Stars ~`、cls `RGSS Player`、rect `685,317,550×445`。
  - H Debug **PID18156** 主窗 `0x4506C2`；卡片真实点击「附加运行…」→确认框含 `PID 9204` 与“不保证注入译文”→点确定→host `0x1E0AC4` rect `320,110,1280×860`，嵌入 child **`0x3909DA` PID9204**（samePid=True；原游戏同PID/HWND；`attach-same-pid=True`）。
  - **overlay作弊页（点击“修改”页真实UIA读取）实际文本**：`RGSS VX Ace：显式附加模式仅接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8 修改器/实时地图需由 GTBox「注入运行」自启（GTBOX_RGSS_INJECT=1 opt-in 后）或先安装下方“作弊脚本”并重启游戏。 显式附加不会加载运行时探针，也不会启用 F8 或实时地图。`；检查：含“显式附加模式仅接管窗口”/“不启用 RGSS 运行时注入”=True；**正在等待=False、约需要30秒=False、等待注入就绪=False、已启用运行时注入=False**（`cheat-page-honest=True`）。
  - **overlay详情（点击“状态”页真实UIA读取）能力行**：`能力：运行 ✓ · 翻译 不适用 · 作弊 显式附加不启用RGSS运行时注入（需注入运行/装脚本） · 实时地图 显式附加不启用RGSS运行时注入`；不含“运行时注入（等待游戏就绪）/等待注入就绪”（`details-honest=True`）。
  - 显式附加宿主关闭（采用 adopted 只 Detach）后**原预启动 sayoko PID9204 仍 alive=True**（不杀既有）；脚本随后为验证普通自启主动关闭自有预启动进程。
- **普通自启同 H/data/env=1（未装脚本）**：清理预启动后同 H 点「注入运行」→真实自启 VX Ace sayoko（loading 窗/ready/reveal）→等 host 上屏+overlay 展开（约 19s，避免 R46 的 5s 过早查询）→点击“修改/状态”读取：
  - 作弊页含**“已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）；就绪后游戏内按 F8 呼出修改器，实时地图自动显示。…”**；含“正在等待”/“约需30秒”/`GTBOX_RGSS_INJECT=1` 均 True；含“显式附加”=False（`normal-cheat-retains-wait=True`）。
  - 详情能力行：`能力：运行 ✓ · 翻译 写回 · 作弊 运行时注入（等待游戏就绪） · 实时地图 等待注入就绪`；含“运行时注入（等待游戏就绪）/等待注入就绪”=True、含“显式附加不启用”=False（`normal-details-retains-wait=True`）。
  - 关闭普通自启宿主后 cleanup finalGtbox=[]/finalGame=[]；无残留。
- 脚本时点说明：首次06:32 run 的 normal 两项False 是脚本在注入后仅5s（host仍离屏加载中/overlay未建）就读取造成；改为等 host 上屏+Open overlay后06:33 run 两项True（产品无回归）。首轮不算产品失败，本报告引用最终通过轮。

## 4. 未验/风险（如实）
1. 真机仅 **VX Ace sayoko 100%DPI Debug**（预启动显式附加+普通自启同env）；鲁克斯利亚遗迹/其它VX Ace未真机；H1.87.62安装版及 library H 多引擎（RenPy/Unity/VX Ace一般附加）由其验收；本代理未改产品其它行为。
2. **已装脚本路径**仅纯helper/selftest验证（installed优先原“已安装/F8/补丁脚本”文案；按任务不做真实安装、未改真实库/游戏）；真实安装脚本后重启的 F8/地图仍沿用既有功能，未由本轮重测。
3. **adoptOnly已装脚本**：安装后脚本改写游戏 Data/Game.ini，需重启游戏才生效；本轮未在真实 sayoko 安装/重启验证；文案提示重启。普通自启30秒后“已启用运行时注入”真机只读到“正在等待…”阶段（未等满30s验证F8/地图注入成功）；helper/selftest覆盖已注入原文案，注入行为未改。
4. 普通 InjectRun 的隐式 AdoptedExisting（非 `_adoptOnly`）仍照旧 TryAttach/调用 InitRgss（未改），故不显示诚实修正文案；此为本轮明确范围（显式附加 adoptOnly）。
5. generic提醒：通用附加确认框仍无“请等进入标题/主菜单后再附加”（仅VX Ace作弊hint/本helper AdoptCheatHint有）；确认框文字非阻断未改；其它引擎（Ren'Py/Unity/Godot）adoptOnly 不启用其运行时 Prep/注入的诚实说明由现有 runtimeNote（R44/R48多引擎报告）覆盖，非本轮改动。
6. 产品文件冻结；repo未留build/temp（外部audit保留）；本代理无残留进程。
