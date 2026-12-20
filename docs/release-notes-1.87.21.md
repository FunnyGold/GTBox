# GTBox 1.87.21 更新说明

本版按用户新指令从“加功能”转为 **游戏运行时兼容性与稳定性攻坚**：修复关闭游戏后回不到 GTBox、内嵌比例/固定启动尺寸、Ren'Py 标题菜单漏翻、Godot 覆盖包硬拦时的可用路线、Unity 本地后端端点写错；并完成参考软件只读分析。当前为本地版本（尚未 push GitHub/Release）。

## 1. 关闭游戏后返回 GTBox 主界面 + 内嵌比例/分辨率（真实复现→修复）

### 根因（确凿）
- 旧 `NativeHostWindow` 从未监听被嵌入游戏进程的 `Exited`。向嵌入游戏发 `WM_CLOSE` 后游戏进程约 0.46–1s 已退出，但宿主窗口仍显示，覆盖层仍写“已嵌入（父窗口 0x…）”，GTBox 主窗压在后面；再关宿主也不会自动还原/置前主窗（主窗最小化时宿主随之隐藏且不恢复）。这就是“关闭游戏后回不到软件界面”。
- `NativeEmbedSession.Embed` 用 `GetWindowRect`（含标题栏/边框）算 `GameAspect`：Godot 实测外框 1296×759 → 1.707，而客户区 1280×720 → 1.778；导致“等比”嵌入变成 1264×741 的轻微拉伸。
- `EmbedLaunchMode=fixed` 时旧逻辑在默认 auto 比例下静默忽略固定宽高（设 1024×576 仍以 1264×711 启动）。

### 修复
- `src\GTBox.App\NativeHostWindow.xaml.cs`：订阅游戏 `Process.Exited`（并补查订阅前已退出）；游戏退出→停定时器→日志 exit code→自动关闭宿主；`OnClosing` 解绑事件，`Closed` 关闭覆盖层并调用 `ReturnShellToFront`：主窗 Show、还原最小化、AttachThreadInput 到当前前台线程 + BringWindowToTop/SetForegroundWindow/TOPMOST→NOTOPMOST/Activate/Focus，立即+ApplicationIdle+300ms 重试；`RuntimeHostWindow` 关闭时同样恢复主窗。
- `src\GTBox.App\NativeHostWindow.xaml.cs`：`EmbedLaunchMode=fixed` 时优先使用固定宽高启动参数。
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`：嵌入比例改用 `GetClientRect` 客户区宽高比，窗口矩形仅回退；日志打印客户区/窗口/启动三比例。

### 真实回归（隔离 Godot/Unity/MV 样本，工具 `tools\compat-embed\`，原始证据在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\embed\evidence\`）
- 基线 H1.87.20：关闭嵌入游戏后进程已退出但宿主持续显示过期“已嵌入”，主窗位于后面；关宿主不自动前台，最小化主窗时宿主隐藏不恢复。
- 修复后：Godot `final-fix3-godot-minmain` 运行中最小化主窗→关游戏→宿主自动消失，42ms 主窗回前台（vis=True/icon=False），残留子进程0；Unity `final-fix3-unity-minmain` 31ms 回前台；`after-fix2-closehost` 点击宿主关闭→游戏退出、宿主销毁、29ms 主窗前台；`after-fix2-godot` 29ms/`after-fix2-unity` 34ms；MV RuntimeHostWindow 关闭后34ms主窗前台。
- 比例：Godot/Unity 嵌入由 1264×741 修为 1264×711=1.7778，黑边上下55/56对称；宿主缩放/最大化/还原跟随 Godot 实测 1024×576、1852×1042居中、还原1024×576、960×640→944×531(T/B=35/36)；stretch 铺满每次 game rect=HostArea rect（fill=1/1）；fixed 启动修复前 `--resolution 1264x711` 被忽略，修复后 `--resolution 1024x576 --windowed`。
- 报告 `docs\evidence\embed-return-resolution-2026-12-21.md`。未验证/局限：本机样本未复现闪退/黑窗；Ren'Py/Electron/独占全屏未测；覆盖层“结束游戏→确认”自绘按钮未真实点中（共用 Closed 路径）；fixed 仅启动尺寸，运行期仍随面板 fit/stretch；游戏内重建 HWND/DPI>100% 未测。

## 2. Ren'Py：标题菜单/设置页等界面文案漏翻（真实复现→修复）

- **根因**：Ren'Py 界面文案在 rpyc pickle 中是 `_("开始游戏")` / `__("...")` 包装字面量，旧 `RpycScanner` 的括号/长度过滤将其丢弃；源码 `.rpy` 只匹配 SayLine，收不到 screens 的 `_()`。旧验收只手动写了3条 `old/new` 菜单字符串，不代表真实对白/菜单全覆盖；另偶有 `who is not None` 等 Python 表达式噪声被提取。
- **修复**（仅 `src\GTBox.Core\Engines\RenpyAdapter.cs`）：高精度回收 `_()`/`__()` 字符串字面量（散装 rpyc、rpa 内 rpyc、源码 `.rpy` 三路；`Kind=ui`，`File=rpyc|...` 只走覆盖层字符串替换，不做源码行回写）；过滤 `\bis (not )?None\b` 与 `d.who` 噪声；跳过自己生成的 `gtbox_translations.rpy/.rpyc` 防止重提取自反馈。
- **真实结果**：TheHeroine 隔离副本提取 1137→**1264**（1135 对白 +129 界面，精确剔除2条噪声）；apply 生成1264条覆盖层并删除旧 `.rpyc`；真实 exe 重启无 errors/traceback；OCR 标题7项全部带【GT译】（基线0项）：开始游戏/读取游戏/画廊/设置/关于/帮助/退出，窗口标题 `【GT译】The Heroine's Vendetta`；正文快捷栏 回退/历史/快进/自动/保存/快存/快读/设置 及侧栏全部带标记。seeds-of-chaos 提取 99261→99350（+90真实界面文案，-1噪声）；HeroPartyMustFall 70456条含86界面文案（该样本自身 `could not find label 'start'`，未宣称启动验收）。
- 报告 `docs\evidence\other-engines-compat-2026-12-21.md`；截图/OCR 在 `docs\evidence\other-engines-20261221\`。未验证：全量 App selftest 由本版集成补跑；多语言硬编码切语言未取得新样本证据。

## 3. Godot：覆盖包被禁用路径覆盖/安全闸拦住时的“安全运行副本”路线（真实 pone 复现）

- **根因第一层**：`pone.exe` 是 Godot **4.6.stable**，含 `without support for path overrides` → `godotoverlay --check` 判不支持 `--main-pack`；`RuntimeTranslationPrep.PrepareGodot` 返回 PathOverridesDisabled，旧界面只提示写回。6个真实样本检查：pone/Sachiko/Interdimensional/ZombieSurvival 禁路径覆盖；魅魔庄园(v1)/Hadal(4.5.x)过不了安全闸 → 覆盖包只可能对 4.0–4.4 且不禁路径覆盖者有效。
- **真实 pone 数据**：PCK v3、1305条目、未加密（26.7MB）；提取410条 = 6 个 JSON 381 条正文对话（pinkie_lines 97/84、aj 50/50、rarity 50/50）+ 二进制 `.gdc/.scn` 29条（11文件，HUD/教程等）。
- **新增 `GodotRunCopy.cs`**：不改原游戏；复制 exe + 外部/顶层 pck（跳过 `gtbox_overlay*`）到 `data\godot-run\<gameId>\`；写 `gtbox-run-copy.json`（SafeTextOnly/ValuesChanged/FilesChanged/ChangedPaths）；仅对运行副本调用 `GodotAdapter.ApplyCore(...safeTextOnly:true)`，只写 `.json/.csv/.txt/.po` 等纯文本+i18n，**整组跳过 .gdc/.scn/.res**；`Launch/Remove/GetRunEntry/IsInstalled`。
- **`GodotAdapter.cs`**：新增 `SafeTextExt`/`IsSafeTextEntry`，`ApplyCore` 新增可选 `safeTextOnly=false`（默认保持原调用/覆盖包行为）；`GodotOverlayCommand` 新增 `--run-copy`/`--launch-run-copy`/`--remove-run-copy`，`--check` 显示运行副本状态。
- **主代理接线**：`RuntimeTranslationPrep.PrepareGodot` 在覆盖包不可用或构建失败时先尝试 `GodotRunCopy.Build`，成功返回 `Result.RunCopyGame`；`NativeHostWindow` 将运行副本作为启动游戏对象（`NativeEmbedSession.StartAsync`/比例探测/日志），覆盖准备成功时日志显示“安全运行副本（原游戏不改）”；**移除 Godot 覆盖包失败时自动弹“先应用写回再启动”的建议**（不再默认诱导全量写回 4.5+），失败时仅明确提示 .gdc/.scn/.res 文字需原生桥。
- **真实复跑**：pone 仅 JSON 写回 exit0，改6文件/381处，1299个非JSON（含全部.gdc/.scn/.res）逐字节不变、exe哈希不变；全量写回410条会改4个.gdc重压缩+7处.scn定长，不可作为4.6默认路径；`--run-copy` 在项目410条全有译文时仍只改6 JSON/381处、跳过11个二进制资源/29条；原 exe/pck 哈希前后不变；副本 exe 启动 5/10/16s 存活、窗口 `Pone`、stdout/stderr/Godot日志无ERROR。`--remove-run-copy` exit0 清理。
- **未验证**：实际进入游戏对话后画面中文 OCR——自动化能到 `Pone` 窗口但无法点开对话，仅OCR到 splash/title；不能宣称对话画面已中文。安全副本只覆盖纯文本资源，`.gdc/.scn/.res` 内的 HUD/教程等29条仍原文（需后继原生桥）。报告 `docs\evidence\godot-real-compat-2026-12-21.md`。
- **参考软件分析（只读，未使用其代码）**：`docs\evidence\reference-hook-analysis-2026-12-21.md`：MTool GodotHook 4.1+ 是版本分桶原生桥，GDExtension/MinHook 钩 `RichTextLabel::add_text/append_text` 与 `Font::draw_string*`，经命名管道/本地 WS 回传；RenpyThief `Godot_x64.dll` 是伪装 winmm 的转发代理+自研 hook（高熵壳未解），`texthook.dll` 是 Textractor GPL 改版（不可抄），另有 RapidOCR 兜底。GTBox 长期需 clean-room x64 Godot 原生桥，本轮已启动独立 POC（`experimental\godot_bridge\`，不改主产品）。

## 4. Unity：XUnity 本地后端端点名写错，后端0命中（已修配置）

- **根因**：`XUnityInstallCommand.WriteConfig` 把 `Endpoint` 写成 `GoogleTranslateCompat`，这是 XUnity 自带**在线 Google 出站端点**，不会请求 GTBox 本地后端；官方本地端点是 `CustomTranslate`（旧文档误记成 `Custom`）。之前实测“后端0命中”根因在此，不是后端协议坏。
- **主代理集成修复**：`XUnityInstallCommand.cs` 两处 `Endpoint=GoogleTranslateCompat`→`CustomTranslate`（含帮助/注释）；`XunityServeCommand.cs` 帮助 `Endpoint=Custom`→`CustomTranslate`；`XUnityBackendServer.WriteConfiguredPort` 写回时同时 `SetIniValue(lines,"Service","Endpoint","CustomTranslate")`（已有旧安装再次运行/内嵌准备会自动迁移），保留 `[Google] ServiceUrl` 与 `[Custom] Url`；`RuntimeTranslationPrep.PrepareUnity` 沿用它写回端口。
- **真实证据（other-engines agent）**：A Small Village 隔离副本离线 BepInEx 5.4.23.2 + XUnity 5.6.1 成功加载；带标记静态 `GTBox.txt` 导出后 OCR 六菜单全部【GT译】；仅开后端且 Endpoint=GoogleTranslateCompat 时后端日志0命中（XUnity 取在线机翻，非 GTBox）；手动改 `Endpoint=CustomTranslate` 后 GTBox 后端日志真实命中 `Select a script to play`/`Confirmation message.`（2/9，AutoGenerated只写入2条带标记命中，无 Could not find endpoint）。
- **未解决/下一步**：① A Small Village(Naninovel) 当前 extract 仅121条内部样式/属性串，真实菜单 `NEW GAME/CONTINUE/...` 未被提取，导致即使后端修好也大多数文本缺原文；可先用 XUnity 自动缓存 `_AutoGeneratedTranslations.txt` 走现有 `xunity --import` 回填，再考虑扩展 Naninovel 提取；② `--miss-status 503` 连续未命中会让 BepInEx 日志出现9次503 Error并“5 or more consecutive errors…Shutting down translator endpoint”，可能中途停翻，后续评估替代策略，本轮未改默认。
- 报告 `docs\evidence\other-engines-compat-2026-12-21.md`。

## 5. 自测与构建状态
- Debug 1.87.21 构建 0 错误；`--selftest` **1401/1401 PASS**（`round25-selftest-iso2\logs\selftest-20261221-064331.log`；原 Godot 自测2项按新语义更新为“安全运行副本且原exe/pck不变”，各补1项检查，总数1399→1401）。
- 发布 UIA 门禁对 Debug 1.87.21：**95/95 PASS、6/6页、5/5节、exit0**（`round25-uia-smoke-debug`）。
- Release/Setup/H 重装见后续记录；**1.87.19–1.87.21 均未 push GitHub / 未发 Release**（GitHub 最新公开仍 v1.87.18）；未签名。
- 仍在进行：独立集成验收（task-77）与 clean-room Godot native bridge POC（task-76，未进入产品构建）。后续迭代重点：Godot 实际对话中文验证/安全副本覆盖更多纯文本样本/原生桥 POC；Unity 提取缺口与 503 连续错误；Ren'Py 多语言/特殊UI；更多游戏打不开/闪退/分辨率样本。


## 6. 独立集成验收与 Godot 原生桥 POC 补充（2026-12-21 07:22）
- **独立验收（task-77，compat-integration-verifier）**：报告 `docs\evidence\compat-integration-verify-2026-12-21.md`，结论 **PASS（发现真实缺陷 0）**。真实 Debug1.87.21 UIA 两轮点击「注入运行」：无旧写回确认框、无任何对话框；0.6–0.9s 出现宿主；自动重建 `data\godot-run\661cf…\`，meta SafeTextOnly=true/ValuesChanged=381/FilesChanged=6/ChangedPaths=["pone.pck"]；运行中 pone 进程路径与 Win32 ExecutablePath 均为运行副本 exe（父 PID=GTBox，命令行 `--resolution 1264x711 --windowed`），9.6–9.7s 嵌入为宿主子窗 1264×711；原件 pone.exe `5DC964CB…` / pone.pck `ACF7B01E…` / 隔离项目 `2EF4999F…` 前后哈希不变；关闭游戏窗→宿主594ms消失、pone617ms退出、主窗回前台；UIA 关闭宿主→pone299ms退出、宿主664ms消失、主窗回前台、残留0。XUnity `--cli xunity --install --from <离线>` 全新/旧配置两路均写 `Endpoint=CustomTranslate`、[Custom] Url/[Google] ServiceUrl 指向本地端口；回环 `xunity-serve` GET Custom 协议命中 HTTP200 译文，未命中503。未验证：宿主 LogText 在折叠面板/自绘覆盖层 UIA 无法直读日志原文（分支由进程路径/meta/原件不变/无旧确认框强证明）；游戏内对话气泡中文显示；本轮 XUnity 未起游戏进程（另 agent 已真实游戏静态表 OCR 证据）。
- **Godot clean-room 原生桥 POC（task-76）**：报告 `docs\evidence\godot-native-bridge-poc-2026-12-21.md`，源码 `experimental\godot_bridge\`、工具证据 `tools\compat-godot-native\`；未改主产品/未进入默认构建。M1 通过：自研 x64 注入器把自研 DLL 注入真实 Godot4.6 pone 副本，模块加载/回调/导出探针/卸载后进程存活；M2 通过（只读观测）：独立从 ClassDB bind_method 定位四入口 RVA，实机四钩子安装正常卸载，`Label::set_text` 命中182次/182可读，100条非空、44种唯一文本，含真实对白 “Ah, I do hope you saved some energy for round two, dear!” 与 Auto/Back/Slow/Master Volume/Voice Volume/Fullscreen/Manual/Depth/Force 等UI；RichTextLabel三钩子本轮0命中（该样本UI用Label）。M3 未完成：尚无回环异步通道、译文回填/重绘/中文字体，不能表述为翻译已生效。下一步：无阻塞本地通道→主线程安全安装/卸载→Font::draw_string*覆盖/回填/中文字体→更多版本桶与长期稳定。

## 7. 最终交付记录（2026-12-21 07:35）
- 1.87.21 由干净提交 `579de757d3ea925e43dc4024cc343e4fb2c24d42` 构建；H 盘安装版 GUI/CLI **1.87.21+579de757…**（安装 selftest **1400/1400**，selftest-20261221-073320.log）；发布 UIA 门禁对最终 H 安装版 **95/95 PASS、6/6页、5/5设置节 exit0**（round25-uia-smoke-H18721）。
- 产物：GTBox-1.87.21-Setup.exe 219,143,571 B、zip 241,666,097 B；两处 dist 保留 1.87.20/1.87.21，本地 manifest 指向 1.87.21；dev/main+主仓库 clean。1.87.19–1.87.21 仍未 push GitHub / 未发 Release（公开最新 v1.87.18）；未签名。
