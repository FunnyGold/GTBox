# G2.2 可行性试点：NW.js 版 RPG Maker MZ「原 exe → 本机 CDP → 注入 JS」

- 日期：2026-12-27（Asia/Shanghai）；核心实测 00:51–01:07，用户要求暂停后于 01:26 恢复，仅补写报告、复制轻日志、做只读哈希/残留复核，**未重跑或新启动游戏**。
- 测试者：`g22-mz-cdp-pilot`（subagent）；回报对象：lead。
- 仓库：`H:\File\DeepSeek\GTBox`。本轮开始时 HEAD `96c435e9`；收口时 HEAD `ef289250`（其他代理新增规则文档提交，本轮未 commit/push）。
- 范围：只读真实原件；只在 audit 隔离副本启动原 `Game.exe`；没有实际翻译、没有改 `Game.exe`/`package.json`/`www`/产品源码、没有写真实 H 数据/存档、没有测魔女。

## 结论（先看）

1. **两份样本均为 NW.js 0.48.4 RPG Maker MZ，原 `Game.exe` 接受 `--remote-debugging-port`，CDP 成功。** `/json/version` 返回 `Chrome/85.0.4183.121`；`/json/list` 有游戏 `page` target；端口只监听 `127.0.0.1`。
2. **游戏页面 JS 确实可写，不是只拿到调试端口。** 两样本均通过 `Runtime.evaluate` 写入并读回：全局 marker、改 `document.title`、向 DOM 插入可见绿底覆盖层、给 `SceneManager._scene` 写自有属性；`Scene_Title`、`Graphics`、`nw`、`require`、`process` 等均在页面内。
3. **GTBox 同款注入机制可工作：`Page.addScriptToEvaluateOnNewDocument` + `Page.reload`。** 两样本 reload 后新文档都出现预加载 marker 和紫底覆盖层；旧页内 marker/绿徽标消失（证明是真正新文档预加载，不是旧 DOM 残留）；均重新回到 `Scene_Title`，CDP 记录 0 个运行时异常/console error。
4. **截图成功且已做像素级复核；OCR 不可用。** 注入后截图出现与 CSS 精确同色的覆盖层像素块（绿底 `#0a7d32` 9,947 px + 黄边 `#ffff00` 1,808 px；预加载紫底 `#5b168c` 10,265 px + 青边 `#00ffff` 1,880 px），注入前这些颜色为 0。
5. **边界：只验证到「测试标记 JS 注入」；没有验证 GTBox 实际 RuntimeInjection 译文脚本、词典命中、`Bitmap.drawText`/`Window_Base` hook 或画布中文译文显示。** 因此结论是「这两份样本走原 exe CDP 注入路线在机制上可行，且现有 GTBox 同款 preload/reload 步骤实测可用」，不是「GTBox 端到端翻译已通过」。
6. **清理与完整性：** 本轮自有 `Game.exe` 残留 0，端口 64057/64058 无监听；两副本全文件 SHA-256 前后核对均 changed=0/missing=0；两原件仅只读，从未启动。已把轻证据/日志收进 `tools/compat-other-games-r127/`（共 20 文件、3,082,475 B ≈ 2.94 MiB）。

## 1. 样本与 NW.js 版本（只读原件）

| 项 | ① Kingdom of Collars | ② Going To The Caves NTR |
|---|---|---|
| 真实原件（未启动/未写） | `E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars` | `E:\Other\Game\F95Zon\RPG\[RPG] Going To The Caves NTR` |
| 体积 / 文件数 | 1,144,631,593 B（约 1.14 GB 十进制 / 1,091.6 MiB）/ 1,752 文件 | 4,435,445,399 B（约 4.44 GB 十进制 / 4,230.0 MiB）/ 4,726 文件 |
| 启动壳 | `Game.exe`（无 `nw.exe` 也不必替代启动） | `Game.exe` |
| `Game.exe`、`nw.dll`、`nw_elf.dll` 文件版本 | **0.48.4**，ProductName=nwjs | **0.48.4**，同左 |
| `node.dll` 文件版本字段 | 0.44.0-beta1；以运行时为准是 Node 14.12.0 | 同左 |
| `node.dll` 大小（两样本相同） | 12,323,840 B | 同左 |
| `package.json` 关键字段 | `name:"rmmz-game"`、`main:"index.html"`、`chromium-args:"--force-color-profile=srgb --disable-devtools"`；window 816×624 | 同左；window 1920×1080 |
| 运行时 `nw.App.manifest` | `name=rmmz-game`、`main=file://H:\...\r127-mz-cdp\copies\kingdom\index.html`、`chromiumArgs` 同上；window title=`首輪の王国` | `main=file://H:\...\r127-mz-cdp\copies\cavesntr\index.html`；window title=`Going in the caves NTR` |
| 运行时 `process.versions` | **nw 0.48.4 / chromium 85.0.4183.121 / node 14.12.0 / v8 8.5.210.26** | 同左 |
| CDP `/json/version` | `Browser: Chrome/85.0.4183.121`、Protocol 1.3、V8 8.5.210.26 | 同左 |
| `Game.exe` SHA-256（两原件/副本相同） | `B2FE0F8CD0ADB1D2…`（全哈希见副本清单） | 同左（同一 NW 0.48.4 壳） |

只读核对：两原件 `Game.exe/nw.dll/nw_elf.dll/node.dll/package.json/index.html/js/main.js/js/rmmz_core.js/js/plugins.js` 与既有 r123 隔离副本关键哈希一致。`js/main.js` 是标准 MZ 启动器（Kingdom 注释 v1.7.0，Caves v1.9.0；都会加载 Pixi、rmmz_core/managers/objects/scenes/sprites/windows、plugins，最后 `SceneManager.run(Scene_Boot)`）。NW 0.48.4 的 DevToolsManage 日志实测 MZ 1.7.0。

## 2. 隔离启动方式

### 副本与环境

- 复用/复制自 `gtbox-audit-20261224\r123-newgames\nw-rpg\copies\{kingdom,cavesntr}`（r123 已做 CLI extract 的完整副本，关键哈希已复核）；本轮用 `robocopy /E /COPY:DAT /DCOPY:T /R:1 /W:1 /MT:8 /XF *.gtbproj` 复制到 **`H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp\copies\{kingdom,cavesntr}`**，不带 `.gtbproj`，不写 r123 目录。
- 副本文件数：kingdom 1,752、cavesntr 4,726；与本轮原件一致。
- 隔离根 `…\r127-mz-cdp\env\<sample>\`，环境变量指向：`USERPROFILE=...\profile`、`APPDATA=...\appdata\Roaming`、`LOCALAPPDATA=...\appdata\Local`、`TEMP/TMP=...\temp`、`GTBOX_DATA_DIR=...\gtbox-data`、`HOME=...\profile`；另移除继承的 `ELECTRON_RUN_AS_NODE`、`NW_JS_AS_NODE`、`CHROME_CRASHPAD_PIPE_NAME`。各样本实测生成 118 文件 / 约 12.26 MB 用户数据于 audit 的 `env\<sample>`（主要是 `nw-userdata`），**未启动真实 H GUI，未写真实 H 数据/原件**。

### 实际命令（PowerShell `Start-Process`，副本根为工作目录）

```powershell
Game.exe --remote-debugging-port=64057 `
  --remote-debugging-address=127.0.0.1 `
  --user-data-dir=H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp\env\kingdom\nw-userdata `
  --no-sandbox --no-first-run --no-default-browser-check `
  --enable-logging=stderr --log-file=...\logs\kingdom-chromium.log
```

- ② 仅端口改 `64058`、样本目录改 `cavesntr`；实际完整参数/环境/工作目录/父 PID 在各 `*-launch.json`。
- 启动记录：① root PID **22824**，约 01:02:22 启动；② root PID **29180**，约 01:05:47 启动。两样本进程树各 **9 个自有 exe 进程**（browser root、2 crashpad、gpu-process、renderer/utility 等），完整列表在 `evidence/audit-logs/*-processes-after.json`（只筛 `ExecutablePath == 本轮副本 Game.exe`）。
- 实际窗口：① PID 22824 Responding=True、MainWindowHandle=658076、标题 `Kingdom of Collars`；② PID 29180 Responding=True、MainWindowHandle=133846、标题 `Going in the caves NTR`。
- 监听核对：`Get-NetTCPConnection -State Listen` 仅 `127.0.0.1:64057 → PID 22824`、`127.0.0.1:64058 → PID 29180`，无 0.0.0.0 监听。
- stderr 实测均出现 `DevTools listening on ws://127.0.0.1:<port>/devtools/browser/...`；Kingdom 另外读到 DevToolsManage 插件控制台输出 `RPG Maker Name : MZ`、`Version : 1.7.0`。Caves 的 DevToolsManage 未见同等输出，但 DevTools 监听行、CDP 与页面证据均成立。

## 3. CDP 实测结果

| 检查项 | ① Kingdom | ② Caves NTR |
|---|---|---|
| `/json/version`、`/json/list` | 200 JSON；1 次轮询即拿到；探测启动到响应 **127 ms** | 200 JSON；1 次轮询；**112 ms** |
| targets | 1× `page` + 2× `background_page` | 同左 |
| 选中的游戏 page | title `rmmz-game`；URL `chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html`；type=page，有 `webSocketDebuggerUrl` | 同左 |
| 初始 `document.title`（boot 后） | `Kingdom of Collars` | `Going in the caves NTR` |
| 初始 `readyState` / `body.innerText` | `complete` / **空，长度 0**（canvas 绘制文字，DOM 无游戏正文） | 同左 |
| `typeof` 探测 | `SceneManager=function`、`Graphics=function`、`nw=object`、`require=function`、`process=object`、`DataManager=function`、`Window_Base=function`、`Bitmap=function` | 同左 |
| 初始场景 | `Scene_Title`（boot 后非 Scene_Boot 于约 +0.80 s 观察到） | `Scene_Title`（约 +1.00 s） |
| `Graphics` 读回 | width 816、height 624、box 808×616、frameCount 75 | width 1920、height 1080、box 1892×1052、frameCount 67 |
| CDP 注入后的运行时异常 / console error | 0 / 0 | 0 / 0 |

说明：页面 target URL 显示为 NW 生成的 `chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html`。同一页面内 `nw.App.manifest.main` 明确指向本轮 **audit 副本**的 `file://H:\...\r127-mz-cdp\copies\<sample>\index.html`，并同时具备 rmmz 引擎全局与 MZ 场景/图形状态，故选中的确为游戏页面 target，而非无关浏览器页。

## 4. JS 可写证据

### 4.1 页面内 `Runtime.evaluate`（两样本相同）

写入并读回结果（完整对象见各 `*-cdp-result.json` 的 `evidence.inpageWriteResult` / `evidence.afterInpage`）：

- `window.__gtPilot = { marker: "GTBOX_R127_CDP_OK", titleBefore: "Kingdom of Collars" / "Going in the caves NTR", href: ... }`；
- `document.title = "GTBOX_R127_CDP_OK | " + 原标题`，读回 `titleAfter` 两样本均为 `GTBOX_R127_CDP_OK | <原标题>`；
- 向 `document.body` 插入 `div#gtbox-r127-pilot-marker`，文本 `GTBox R127 CDP PILOT`，绿底黄边、`position:fixed`；`domAdded=true`，实测 `getBoundingClientRect` = `{x:16, y:16, width:265.3125, height:51}`；
- 给 `SceneManager._scene` 写 `__gtPilotMarker="GTBOX_R127_SCENE_PATCH_OK"`，读回 `scenePatched=true`，`sceneClass=Scene_Title`，无异常。即不仅写 `window`/DOM，也写入了实际 MZ 场景对象属性。

### 4.2 GTBox 同款预加载 + reload（两样本通过）

测试当时（HEAD `96c435e9`）代码走读：`src/GTBox.Core/Runtime/MvMzInjector.cs` 的 CLI 启动原 exe 路径为「`--remote-debugging-port=<free>` 启动 → 等 `/json/list` 的 page webSocket → CDP `Page.addScriptToEvaluateOnNewDocument` → `Page.reload`」。本轮探针复现同款调用序列，只注入无害测试标记脚本：

1. `Page.enable`、`Runtime.enable`；`Page.captureScreenshot` 存注入前图；
2. `Runtime.evaluate` 页内 marker → 读回 → 存注入后图；
3. `Page.addScriptToEvaluateOnNewDocument({ source })`：脚本在新文档定义 `window.__gtPilotPreload={marker:"GTBOX_R127_PRELOAD_OK",...}`，并在 DOM 可写时添加 `div#gtbox-r127-preload-marker`（文本 `GTBox R127 PRELOAD OK`，紫底青边、`position:fixed; left:16px; bottom:16px`）；
4. `Page.reload` → 轮询新文档读回 → 截图 → `Page.removeScriptToEvaluateOnNewDocument(identifier)`（记录 `preloadRemoved=true`）。

两样本 reload 后读回：

| 读回项 | ① Kingdom | ② Caves NTR |
|---|---|---|
| `readyState` / `document.title` | `complete` / `Kingdom of Collars` | `complete` / `Going in the caves NTR` |
| `window.__gtPilotPreload.marker` | `GTBOX_R127_PRELOAD_OK`（新文档产生） | 同左 |
| 紫色预加载覆盖层 / DOM 文本 | 存在 / `GTBox R127 PRELOAD OK` | 同左 |
| 旧 `window.__gtPilot` / 旧绿徽标 / 旧 scene marker | 均不存在（null/false） | 同左 |
| 场景类 | `Scene_Title` | `Scene_Title` |
| `document.body.innerText` | `GTBox R127 PRELOAD OK`（只读到我们插入的 DOM 徽标，不是 canvas 正文） | 同左 |
| CDP 记录异常 | runtimeExceptions=0、consoleErrors=0 | 同左 |

→ 预加载脚本确实在 reload 后的**新文档**执行并可改 DOM；GTBox 的「先注册新文档脚本，再 reload」机制在 NW.js 0.48.4/Chromium 85 上可用。再次强调：这里预加载的是测试标记脚本，不是 `RuntimeInjection.BuildScript` 本体。

## 5. 截图与像素复核

`Page.captureScreenshot(format="png", fromSurface=true)` 两样本注入前/后/reload 后各成功 1 张，共 6 张，均存于 `tools/compat-other-games-r127/evidence/`。环境无可用 OCR/视觉桥：本模型无图像输入，`modlens` 报未配置 vision provider，系统无 `tesseract`/`magick`（有 ffmpeg，但无需转码）；故用 Pillow 对截图 PNG 做精确颜色/边界/差异复核，未编造 OCR 文本。截图像素数字与 CDP 读回的 DOM 文本/尺寸/颜色互相印证。

| 样本 | 截图 | 实际截图尺寸 | 文件大小 |
|---|---|---:|---:|
| Kingdom | `kingdom-before.png` / `kingdom-after.png` / `kingdom-preload-after-reload.png` | 816×624 | 37,299 / 41,754 / 42,279 B |
| Caves NTR | `cavesntr-before.png` / `cavesntr-after.png` / `cavesntr-preload-after-reload.png` | 1904×1041（窗口配置 1920×1080，截图是实际视口） | 959,849 / 962,744 / 963,903 B |

Pillow 精确 RGB 统计（CSS 实色，圆角会略缩边，颜色像素数两样本一致，与固定像素 CSS 徽标一致）：

| 标记 | 颜色（CSS） | 注入前 | Kingdom 注入后 | Caves 注入后 | 像素 bbox（含边界，右/下为开区间） |
|---|---|---|---:|---:|---|
| 页内绿底徽标 | `rgb(10,125,50)` / `#0a7d32` | 0 px | 9,947 px | 9,947 px | (19,19)–(277,63) |
| 页内黄边 | `#ffff00` | 0 px | 1,808 px | 1,808 px | (16,16)–(280,66) |
| 预加载紫底徽标 | `#5b168c` | 0 px | 0 px（该阶段前为 before） | 0 px（该阶段前为 before） | — |
| 预加载青边 | `#00ffff` | 0 px | 0 px | 0 px | — |

- reload 后截图：两样本紫底 `#5b168c` 均 10,265 px；青边 `#00ffff` 均 1,880 px。Kingdom bbox：紫 (19,560)–(289,604)、青 (16,557)–(292,607)；Caves bbox：紫 (19,977)–(289,1021)、青 (16,974)–(292,1024)（均在各自视口左下方，和 `left:16px; bottom:16px` 相符）。
- 注入前两样本截图中上述四色命中均 0；绿/黄徽标仅 after 图出现，紫/青徽标仅 reload 后图出现。
- 全图 before→after 差异：Kingdom 21,481 px（4.219%，bbox 16,16–612,352）；Caves 20,567 px（1.038%，bbox 16,16–1053,837）。before→reload(preload)：Kingdom 22,039 px（4.328%，bbox 16,312–612,608）；Caves 21,881 px（1.104%，bbox 16,798–1053,1025）。差异 bbox 还包含游戏标题画面自身动态像素，故**以精确标记颜色掩码证明注入覆盖层**，不把全图差异全部归因于注入。
- 截图可打开查看：[kingdom-after.png](../../tools/compat-other-games-r127/evidence/kingdom-after.png)、[kingdom-preload-after-reload.png](../../tools/compat-other-games-r127/evidence/kingdom-preload-after-reload.png)、[cavesntr-after.png](../../tools/compat-other-games-r127/evidence/cavesntr-after.png)、[cavesntr-preload-after-reload.png](../../tools/compat-other-games-r127/evidence/cavesntr-preload-after-reload.png)。

## 6. 清理、隔离与只读完整性

- **只清自有精确进程**：`cleanup.ps1` 先读本轮 `*-launch.json` 的副本 `Game.exe` 绝对路径与启动时间；仅匹配 `ExecutablePath == 本轮副本 exe` 且 `StartTime >= 记录启动时间-5s` 的进程，逐个 `Stop-Process -Force`。不按 `Game.exe` 进程名杀其他代理；清理时的进程树/清理结果在 audit `logs` 及轻日志副本。
- 实测：Kingdom root 22824（子进程含 crashpad 21488 等）→ `kingdom-cleanup.json` `cleanedAt=2026-12-27T01:05:20.224+08:00`，`remainingOwnPids=[]`；Caves root 29180（crashpad 29528 等；25812 在操作时已自行退出）→ `cavesntr-cleanup.json` `cleanedAt=2026-12-27T01:07:40.912+08:00`，`remainingOwnPids=[]`。PS 5.1 不支持 `Process.Kill($true)`，首版脚本曾因此失败，已改 `Stop-Process` 后清空；最终无残留。
- 收口复核（01:26–01:28，只读）：两轮自有 exe 进程 **0**；当时系统 `Game.exe` 总数 0；`64057/64058` 无监听。没有对其他进程做任何终止。
- 副本全量完整性：本轮启动前对隔离副本全部文件算 SHA-256（`logs\<sample>-copy-manifest-before.tsv`），收口再次全量计算：**Kingdom 1,752 → 1,752，changed 0、missing 0；Caves 4,726 → 4,726，changed 0、missing 0。** 游戏测试期间没有改副本内任何文件；用户数据只写到了 audit `env`。
- 原件只读：仅顶层目录枚举/体积、关键文件 SHA-256 读取与 robocopy 读取；从未对原件启动 exe、未写原件。收口将两原件顶层名称/大小/mtime 与启动前快照比较，`Compare-Object` 无差异（65 行）；这是顶层快照核对，不宣称对原件做了全量哈希复核。
- 产品源码：本轮只新增未跟踪的 `tools/compat-other-games-r127/` 与本文报告；`git status` 中其他 `src/GTBox.Core/CommandLine/*` 修改、`tools/compat-font-r127/` 等不是本代理所为，未触碰、未提交。
- 时间盒/暂停守约：00:51 开始，约 01:02–01:06 完成两样本实测，01:07 收到暂停时立即停止后续测试并清进程；01:26 收到「开始/恢复收口」后仅做报告、轻日志复制、只读哈希/清理复核，**未再复制游戏或启动游戏**。

## 7. 未实测边界与建议

### 未实测（不可外推）

- **没有实际翻译**：未跑 `translate/import/apply/export/audit/overlay`，未写词典，未运行 GTBox CLI `--cli inject` 本体，未加载/执行 `RuntimeInjection.BuildScript`、作弊面板或真实译文。未证明对文字绘制语句做 hook 后能在 Chromium 85 上命中、切换译文或正常显示中文，也未验证插件兼容、性能、字体缺字。
- 只探测了标题画面 `Scene_Title`；未点开始/读档/存档、未注入中局场景、未验证 reload 对进行中游戏的影响；Caves NTR 的标题画面较 Kingdom 大（1904×1041 视口），但仅证明截图/JS 可写。
- 未做 OCR；未验证非回环调试、未分别去掉 `--no-sandbox`/`--remote-debugging-address`/`--user-data-dir` 测最小参数集；未测试其他 NW.js 版本。`nw.exe` 不存在也不必要。

### 风险判断与下一步建议

1. **本路线对这两份 NW.js 0.48.4 MZ 样本值得继续。** `package.json` 的 `--disable-devtools` 没有阻断外部 `--remote-debugging-port`；不要只凭该字段/旧 MV 样本结论判定本类样本不支持 CDP，应以实际探测 `/json/version`、`/json/list` 的 page target 为准。
2. **自启建议沿用已验证参数**：原 `Game.exe --remote-debugging-port=<free> --remote-debugging-address=127.0.0.1 --user-data-dir=<GTBox 自有隔离目录>`，隔离 `APPDATA/LOCALAPPDATA/USERPROFILE/TEMP`，并移除 `ELECTRON_RUN_AS_NODE/NW_JS_AS_NODE`；等 `/json/list` 的 page+WebSocket 后走既有 `Page.addScriptToEvaluateOnNewDocument` + `Page.reload`，异常/超时只清理自己启动的 root 树。
3. **下一小步先做「实际注入 payload 的兼容性」而非直接全量翻译**：在隔离副本、标题画面用小型合成测试词典（不落真实译文）执行 GTBox 现有 `RuntimeInjection` 脚本，检查 Chromium 85 语法/API 支持、`__gtbox`/`__gtboxStats()`、`enginePatched/bitmapPatched`、`hits` 是否增长及截图/OCR 是否有 Canvas 译文；若脚本用了较新浏览器 API，需版本化 polyfill 或降级构建。随后才评估实际 `--cli inject` 端到端和是否把它用于产品主路径（现有 GTBox 主界面的 MZ「注入运行」走 WebView2，CLI 走原 exe CDP，二者不要混为同一已验结论）。

## 8. 证据清单与复现入口

均在仓库 `tools/compat-other-games-r127/`（untracked，轻量，共 20 文件 3,082,475 B）：

- 脚本：`launch.ps1`（只允许 audit 副本+隔离 env）、`cdp-probe.mjs`（HTTP 轮询→页内注入→preload/reload→截图，仅 Node 内置模块+回环 CDP）、`process-snapshot.ps1`（只筛本轮副本 exe）、`cleanup.ps1`（只清本轮副本 exe）。
- 核心结果：`evidence/kingdom-cdp-result.json`（9,113 B）、`evidence/cavesntr-cdp-result.json`（9,196 B）——含 `/json/version` 摘要、targets、initial/after/reload 完整读回、写入结果、截图元数据；`stage="done"`、`errors=[]`。
- 6 张 PNG：`evidence/{kingdom,cavesntr}-{before,after,preload-after-reload}.png`。
- 轻日志副本 `evidence/audit-logs/`：`kingdom-launch.json`、`kingdom-processes-after.json`、`kingdom-cleanup.json`、`kingdom-stderr.log`；`cavesntr-launch.json`、`cavesntr-processes-after.json`、`cavesntr-cleanup.json`、`cavesntr-stderr.log`（未复制大清单/整包 env）。
- 完整 audit：`H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp`（`copies\` 两完整隔离副本、`env\` 隔离用户数据、`logs\` 启动/清理/原件顶层/全量 SHA-256 清单；另有一个空占位目录 `evidence\`；最终截图/JSON 均落在仓库 tools evidence）。

关键 SHA-256（仓库 tools 证据，收口时计算）：

| 文件 | SHA-256 |
|---|---|
| `evidence/kingdom-cdp-result.json` | `A4D7C1F05181B2C207131CD5BC99503F0D451E790F4E44ABB626363B7198AB3B` |
| `evidence/cavesntr-cdp-result.json` | `AC3DA2A051367456FCA1BE1DB13E748D6B6DC7D39F25C476C22A51171406ACE5` |
| `evidence/kingdom-after.png` | `FFE219690501D4D471FF56F4DDE28FA170439DA18E1427BC2B366B749C0A6789` |
| `evidence/kingdom-preload-after-reload.png` | `D1BEF6301C19C9AF2E603EA9AB1AD4FD920252C20F4BD39FEC1CDFCD8170D416` |
| `evidence/cavesntr-after.png` | `6846D7529C2B62AC1BEBAEA0C9A2170C5787CD4343770B4CA2A9B9636528D823` |
| `evidence/cavesntr-preload-after-reload.png` | `41A2F86E52D181B7E233C2F8A244B64D38C8117BE8E7763EE81E9B2BD099A33` |

复现（仅在明确授权的新测试窗口、仅 audit 副本；本轮已暂停收口，不再执行）：

```powershell
& .\tools\compat-other-games-r127\launch.ps1 -Sample kingdom -Port 64057
# 轮询/注入/截图；若需 GPU/环境差异的外层重试另记录实际结果
node .\tools\compat-other-games-r127\cdp-probe.mjs --port 64057 --sample kingdom --outDir .\tools\compat-other-games-r127\evidence --waitMs 45000
.\tools\compat-other-games-r127\cleanup.ps1 -Sample kingdom
```
