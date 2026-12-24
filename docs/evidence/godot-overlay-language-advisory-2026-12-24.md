# Round86：Godot 覆盖包“英文内置需游戏内切语言”可见提示修复（含 run-copy 误报分流）

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `53ab125e`（H1.87.67，代码 2adc568f）；**产品改 4 文件 +87/-3**：`src\GTBox.Core\Engines\GodotOverlay.cs`(+48/-?)、`src\GTBox.Core\Runtime\RuntimeTranslationPrep.cs`(+6/-?)、`src\GTBox.App\NativeHostWindow.xaml.cs`(+13)、`src\GTBox.App\SelfTest.GodotOverlay.cs`(+23)；未 commit/不改版本/不改其它；**产品已冻结供 lead build H1.87.68**（generic 最终复核 Ship 无 must-fix）。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r86-godot-language-advisory\chona\`（build-debug/runner/日志；repo 无 build）；轻证据 `tools\compat-godot-translation\evidence\chona-r86\`（selftest-r86-debug.log、h-attempt-uia-main-buttons.json、h-attempt-host.log、h-attempt-console.txt、chona-r86-evidence.json）。

## 1. 实现
1. **`GodotOverlay.Build` 成功消息纳入警告**：成功返回消息保留原前缀「已生成 gtbox_overlay.pck（…启动时加 --main-pack 使用，删掉该文件即卸载）」，并把 `patch.Warnings` 非空逐条以 `\n警告：…` 附加（含 GodotAdapter 英文内置需游戏内切语言的 warning）；CLI `--build` 直接打印该返回消息即可见警告；失败/其它行为不变。
2. **`GodotLanguageAdvisory` 纯 helper**（GodotOverlay.cs 末尾）：
   - `HasManualLanguageSwitchWarning(text)`：识别「英文为内置 / 英文内置 / English=built-in」且含「Settings → Language / Settings+Language / 需在游戏内 / 选择目标语言 / 切换语言」的 warning（普通覆盖包成功消息/无警告文案→false）。
   - `SummaryFor(on)` / `HintFor(on)`：命中 warning 时：
     - Summary = `Godot：已生成覆盖包（原文件不动），启动时带 --main-pack；注意：该游戏英文为内置，默认英文界面仍显示原文；请进入游戏 Settings → Language 选择简体中文后再显示译文；启动参数 --language 不会自动切换此游戏。`
     - Hint = `进入游戏后请打开 Settings → Language 选择简体中文（默认英文仍显示原文，启动参数 --language 不会自动切换此游戏；切换后核对画面）。`
     - 未命中：Summary 原文 `Godot：已生成覆盖包（原文件不动），启动时带 --main-pack`，Hint 空。
   - `ShouldShowHostAdvisory(failureIsNone, hasRunCopyGame, extraArgs, summary, hint)`（**generic must-fix 修复**）：仅 `failureIsNone && !hasRunCopyGame && extraArgs` 含 `--main-pack` && HasManualLanguageSwitchWarning(summary/hint) 才 true；GodotRunCopy 安全运行副本成功 Summary 也可能含同英文内置 warning，但 `hasRunCopyGame=true`/额外参数为空 → false，绝不误追加“覆盖包已生成”宿主提示，不谎称来源、不改 run-copy 流程/摘要。
3. **`RuntimeTranslationPrep.PrepareGodot`**：覆盖包成功分支调用 `manualSwitch = GodotLanguageAdvisory.HasManualLanguageSwitchWarning(msg)`，Result Summary/Hint 使用 `SummaryFor/HintFor(manualSwitch)`；ExtraArgs `--main-pack "overlay"` 不变；run-copy/失败/无需准备路径不改。
4. **`NativeHostWindow.StartAsync`**：prep 成功（非失败）且 `ShouldShowHostAdvisory(_prep.Failure==None, _prep.RunCopyGame is not null, _prep.ExtraArgs, _prep.Summary, _prep.Hint)` 时：
   - 追加 `GodotLanguageAdvisory.HostAdvisory`（`注意：Godot 覆盖包已生成，但该游戏英文为内置，默认英文界面仍显示原文；请进入游戏 Settings → Language 选择简体中文后再显示译文；启动参数 --language 不会自动切换此游戏。`）到 `_boundaryHints`（overlay 状态/详情边界提示可见），并按 marker `Settings → Language`+`英文为内置` 去重；
   - 同样提示追加到 `InfoText.Text`（overlayDetails/主界面可见），按全文 contains 去重；写 `Log("语言提示：" + advisory)`；
   - 仅 `else if` 在 `Failure != None` 分支之后；失败/取消/启动/对齐/不杀流程与 `Failure` 判定不变；run-copy、Unity、Ren'Py、无 warning 覆盖包不追加。
5. **自检**（`SelfTest.GodotOverlay.cs` +2 断言；Debug 基线1559→**1561**）：
   - `Godot覆盖包语言提示`：实际 GodotAdapter 英文内置 warning 文本→识别 True；Summary/Hint 含 `Settings → Language`/`选择简体中文`/`不会自动切换`/`--language`/`英文为内置`；普通成功消息→False，Summary/Hint 原文案不变。
   - `Godot语言提示来源分流`：overlay 成功+warning+`--main-pack`→True；run-copy 成功 Summary 含同 warning→False；无 warning overlay→False；无 `--main-pack`→False；Failure 非 None→False。

## 2. 编译/自检
- 外部 audit 构建 Debug：**0 错误**；完整隔离 selftest：**1561/1561 PASS**（exit=0；源 `selftest-20261224-194549.log`，19:45:49；日志 `tools\compat-godot-translation\evidence\chona-r86\selftest-r86-debug.log`）；2 条新断言均 PASS（warning识别/SummaryHint、run-copy来源分流）。
- 临时 `*_wpftmp.csproj` 已清；repo 无 build；当前无 GTBox/GoingFlat/Game 残留进程（本代理 H 尝试进程已清理）。

## 3. 真实 Debug H 尝试（如实：未完成，非产品失败）
- 本代理在 timebox 内拷贝 R84/R85 seeded Hdata（Going Flat 库项+项目 `2666…` 合成译文）到 audit `r86…\work\h-r86`，用 R86 Debug H 启动（隔离 data/home，existing `gtbox_overlay.pck` 584,895,520 bytes 在游戏目录）。
- 主窗 UIA 实读按钮（`h-attempt-uia-main-buttons.json`）：卡片 `注入运行` 为 Button/enabled=True，另有 `附加运行…`、`开始翻译` 等；点击 `注入运行` 返回 True（`h-attempt-console.txt`）。
- H 主日志仅有 `[19:42:20] INFO 启动加载窗已启用：Topmost=True，全局Esc热键注册=True`；脚本仅观察 10s 后结束，期间未见 Host/overlay/GoingFlat（`GOINGFLAT_PIDS:` 空）；现有审计目录日志无 `翻译准备` 行（覆盖包 584MB 构建/项目加载在 10s 窗口内未完成；timebox 到点未继续等，未把此当产品失败）。R84 上轮 2 分钟 H 尝试也未触发 loading/launch（其 runner 日志仅“启动加载窗已启用”？R84 fact 记录 H GUI normal attempt did not trigger loading/launch），根因未定位。
- **因此未真机验证**：H overlay 默认运行/状态页是否显示新 `HostAdvisory`/InfoText、Going Flat 实际 launch 与默认英文画面 OCR 未做、CLI `--build` 新 warning 未重跑（仅代码/自检覆盖）、H1.87.68 安装版/library 回归未做。**没有把 OCR 默认英文冒充中文，也没有宣称 H 真机通过。**
- 已保存的证据：`h-attempt-uia-main-buttons.json`（主窗按钮名证明“注入运行”存在且 enabled）、`h-attempt-host.log`、`h-attempt-console.txt`、`chona-r86-evidence.json`（status=incomplete-timebox）；外部 work/h-r86 保存拷贝数据/临时 H 日志（未碰原 Hdata/真实游戏文件）。

## 4. 未验/风险（如实）
1. **真机未验**（见§3）：CLI --build 输出新 warning、真实 Godot Going Flat overlay 的 `_prep.Summary/Hint` 可见提示、boundaryHints/InfoText/Overlay状态页、默认英文 OCR 与切简体中文后的译文画面均未由本代理最终真机确认；由 library/lead H1.87.68 验收。
2. generic 非阻断提醒：`HasManualLanguageSwitchWarning` 也识别 GodotAdapter 早期检测 warning（`EnglishTableIneffective` line313，若只有其它纯文本译文到目标表时可能提示切简体中文但目标表无译文，后续可收紧）；Summary/Hint 硬编码简体中文假设 TargetLang zh_CN（当前产品目标）；纯策略自检，真实 Build warnings/InfoText/OCR 靠 H 版证据。
3. 本轮仅改 4 文件 +87/-3；未运行/未改 run-copy 流程；未改版本/未提交；报告/轻证据已落盘；H 尝试副本 `work\h-r86` 在 audit（repo 无 build/work）；无残留进程。
