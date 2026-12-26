# Round128（目标第5轮）：MZ 原 exe CDP 产品实验路径 + G7 Ren'Py 字体回退增强

- 日期：2026-12-27；基线 H1.87.90/commit ccf488e7；目标：G2.2 产品化（MZ 优先）+ G7。全程本地，未 push/Release/签名；未测魔女；未改真实游戏原件；只用已有审计副本；未新复制游戏到 H/audit。

## A. G2.2 MZ CDP 可选实验路径（产品代码）
- 入口：运行方式弹窗「启动游戏后附加运行」对 **RPG Maker MZ**（StaticHttp + exe 存在）启用，说明明确“实验路径（MZ）/NW.js/失败可改用嵌入或仅打开”；默认 `FirstEnabled` 仍是嵌入（旧 WebView 不变）。**MV 暂不开放**（LocalStorage 存档可能受浏览器配置目录影响，待单独验证）；`AttachExisting` 对 MZ 仍禁用；Electron 逻辑/日区逻辑不变。
- 核心（`ElectronRuntimeSession`）：MZ 启动参数 `--remote-debugging-port=<随机端口> --remote-debugging-address=127.0.0.1 --user-data-dir="<GTBoxDataDir>\nw-cdp\<gameId>"`；不默认 `--no-sandbox`；清除 `ELECTRON_RUN_AS_NODE` 与 `NW_JS_AS_NODE`。配置目录位于 GTBox 数据目录（运行配置，不是游戏备份，不写游戏文件夹/不写 H audit）。页面 target 仅接受 `http://127.0.0.1`、游戏 RootDir 内 `file://` 或 `chrome-extension://…/index.html`；调试 WebSocket 必须 `ws://` 回环且端口一致；超时/失败只 kill 本次启动进程树。
- **根因实测（为何必须 user-data-dir）**：独立隔离环境矩阵启动原 `Game.exe`：仅 `--remote-debugging-port`（无 user-data-dir）→ NW.js/Chromium85 立即退出（`FATAL:variations_service.cc Check failed: locale == field_trial_creator_.application_locale() ( vs. zh-CN)`，exit 0xC0000005级异常），加 `--no-sandbox` 仍崩；加 `--user-data-dir`（有无 no-sandbox 均可）→ 存活、CDP `/json/list` 有 page `chrome-extension://…/index.html`。故产品必须带独立 user-data-dir。MZ 存档在游戏 save 目录，不受浏览器配置目录影响。
- `ElectronRuntimeSession.InjectAsync`：对 MV/MZ 使用 `RuntimeInjection.BuildScript(dict, enginePatch: true)`（之前默认 false 仅 Canvas hook；实测默认 false 也能翻菜单，但开 enginePatch 后 engineHits=3 与产品 MZ 专用脚本一致）；Electron 仍沿用原默认。
- `ElectronHostController`/`MainViewModel.Runtime`：MZ 复用同一 CDP 宿主控制器但可见标题/状态/失败/诊断/通道文案改为“MV/MZ 原窗口 · CDP 注入（实验）”，不谎称 Electron；失败提示旧 NW.js 可关闭工具栏改用嵌入/仅打开；关闭确认/断开行为不变。
- **验证**：
  - Debug 构建 0 errors；Debug selftest **1622/1622 PASS**（旧1616 + 6条新增：RunMode MZ/MV/缺exe、启动参数、页面/WS白名单；RenPy 5条）。
  - 产品会话真机验收（audit-only harness `r128-build/mz-session-harness` 直接调用 Debug `GTBox.Core.dll` 的 `ElectronRuntimeSession.StartAsync/InjectAsync/StatsAsync/ScreenshotAsync/StopAsync/DisposeAsync`，针对已有 `r127-mz-cdp\copies\kingdom` 审计副本，隔离 USERPROFILE/APPDATA/LOCALAPPDATA/TEMP/GTBOX_DATA_DIR）：
    - StartAsync(port65026) 1.59s 成功：`pid=10696`，`PageUrl=chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html`；无 `--no-sandbox` 成功，带 `--user-data-dir=<harness out\data\nw-cdp\...>`。
    - 注入真实3条词典后 10s 统计：`installed=true enabled=true enginePatchRequested=true scriptVersion=p0-3 enginePatched=true windowBasePatched=true bitmapPatched=true messageWrapped=true engineHits=3 hits=0`（canvasHookInstalled=false，与 enginePatch 路径一致）。
    - 截图 `r128-build/mz-session-harness/out/session-after.png` RapidOCR：`Kingdom / of / Collars / 新游戏 / 继续 / 选项 / TL:BlueLatex`。
    - `StopAsync(false)` 后 `pid10696 alive=True`（只断开 CDP，不结束本次自有游戏）；`DisposeAsync` 后 `alive=False`（验收清理）；结束无 Game 残留。
  - 边界：已验证 Core 会话+真实游戏+真实 payload；**GUI 运行方式弹窗实际点击/RunModeDialog→MainViewModel→ElectronHostController 工具栏真实窗口流程本轮未做 UIA/截图验收**（仅 selftest 选择逻辑+Core会话+控制器文案编译）；MV 未开放；旧 NW 不支持端口/超时/失败回退真实场景未跑；Electron 回归仅 selftest+未改分支；MZ 仅 Kingdom 产品会话实跑，Caves 之前仅 CDP 原型/真实 payload 验证。
- 未提交任何游戏原件修改；audit 副本仅页面运行状态；未新复制游戏。

## B. G7 Ren'Py 字体回退增强（`RenpyTranslationOverlay`）
- 新增 `GTBOX_CJK_FONT` 环境变量：接受绝对路径或 Windows Fonts 目录内文件名（如 `NotoSansCJK-Regular.otf`）；仅接受 `.ttf/.otf/.ttc/.otc` 且>100000B现有文件；先 `.tmp` 再原子替换 `game\gtbox_cjk_font.ttf`；无效/复制失败不抛异常，记原因并复用已有/回退系统候选。**默认候选顺序仍 SimHei 优先**（OTF/CFF 之前未实测，不拿默认冒险）；未打包/复制系统字体进 repo；不写 H/audit。
- `AppendFontFallback`：保留原3段范围（2E80–9FFF/F900–FAFF/FF00–FFEF）；新增 `_gtbox_cjk_extra` 58段/164码点（· × ÷、常见引号/破折号/省略号、℃/№/€、箭头/数学符号/带圈数字等），只选 SimHei、Noto Sans CJK Regular、Source Han Sans CN Regular 三款均 present 的码位（FontGroup按范围选字体；不把 emoji/ExtB等缺字范围划给中文字体，避免原字体可显示字变▯）；样式白名单14项→33项（原14项顺序保留；追加 text/button/label/notify/prompt/history/quick_menu/tooltip/menu等，不存在的样式被 try/except 忽略）。
- 写入回执/覆盖层末尾注释记录实际选中字体与回退原因（`# GTBox CJK 字体：...`）；`WritePlan`/旧`Write` 均生效。
- 自测：`SelfTest.RenpyOverlay` +3（GTBOX_CJK_FONT绝对路径优先并复制、注释记录、无效路径不崩回退）；`SelfTest.RenpyOverlayCombos` +2（额外安全范围不含emoji/ExtB、原14样式保留+新样式）；总 selftest 1622/1622。
- 真实字体实测（已有 BrokenSky 审计副本；修改副本覆盖层/字体，不改原件）：Debug CLI `renpyoverlay --build` with `GTBOX_CJK_FONT=NotoSansCJK-Regular.otf` exit0，回执显示字体 Noto…；`gtbox_cjk_font.ttf` 大小 16,558,780B（Noto 副本）；覆盖层末尾注释 `# GTBox CJK 字体：NotoSansCJK-Regular.otf`；启动 `BrokenSky.exe` 等待主菜单并窗口截图 `r128-build/renpy-noto-test/brokensky-noto-menu.png`（1280x750）；RapidOCR：`破碎天空 / *重要通知*`（中文实际渲染、进程正常；未出现字体加载崩溃）。**OTF/CFF在Ren'Py 8.4 FontGroup可用（本样本）**。
- 边界：默认仍是 SimHei，未自动换 Noto；只有显式设置 `GTBOX_CJK_FONT` 才用更广字体；emoji/ExtB/G/半角假名在默认 SimHei 下仍缺（Noto可改善半角假名/部分符号，但仍无emoji/部分生僻）；自定义显式字体样式不做全局 registry 遍历；其他游戏/版本兼容待后续；探针自测为只读覆盖，不等于全Unicode；未打包任何第三方/系统字体二进制到仓库/安装包；无新 H/audit 备份。
