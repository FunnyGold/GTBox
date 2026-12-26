# G2.2 MZ 原 exe → CDP：GTBox 真实 RuntimeInjection 载荷验证（2026-12-27）

- 基线：仓库 HEAD0262113c；H1.87.89+ec9e6dee。只读已有audit副本 `H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp\copies\{kingdom,cavesntr}`（本轮未新复制游戏、未改副本游戏文件、未动原件/真实H数据/真实存档；环境/截图/日志只在audit `r127-mz-runtime`，轻证据镜像`tools/compat-other-games-r127/evidence/`）。
- 生成真实载荷：audit-only C# harness 引用 H1.87.89 GTBox.Core.dll（`harness/out/GTBox.Core.dll`，informationalVersion `1.87.89+ec9e6dee…`），用 `RuntimeDictionary.FromSegments` + `MvMzInjector.BuildScript(dict)`（即 RuntimeInjection.BuildScript(dict, enginePatch:true)）生成 `payload/kingdom-title-payload.js`：60,984 bytes / 53,798 chars / SHA256 `c90a431dba6eca2701960074491b26035c35896a254fa870d0573ddc59e52bca`，3条合成词典：`New Game→新游戏`、`Continue→继续`、`Options→选项`；元数据`evidence/kingdom-real-payload-meta.json`。不是自写替代注入器。
- 启动：`Game.exe --remote-debugging-port=64124/64125 --remote-debugging-address=127.0.0.1 --user-data-dir=<audit> --no-sandbox --no-first-run --no-default-browser-check`；隔离 USERPROFILE/APPDATA/LOCALAPPDATA/TEMP/TMP/GTBOX_DATA_DIR；只本机回环端口；CDP `/json` 找到 page `chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html`（rmmz-game）。`Page.enable`+`Runtime.enable` → `Page.addScriptToEvaluateOnNewDocument(source=真实payload)` → `Page.reload` → 等待8-9s → 读取 stats/`Page.captureScreenshot`。

## 实测结果（两样本均成功）
| 项目 | Kingdom of Collars | Going To The Caves NTR |
|---|---|---|
| 原exe带端口启动/CDP page | 成功（端口64124） | 成功（端口64125） |
| 注入前 | `__gtboxStats` undefined；截图OCR无菜单文字（画面未到菜单/暗） | Scene_Boot；`__gtboxStats` undefined |
| reload后场景 | Scene_Title | Scene_Title |
| `__gtboxStats` | `installed=true enabled=true scriptVersion=p0-3 enginePatchRequested=true` | 同左 |
| 引擎patch | `enginePatched=true windowBasePatched=true bitmapPatched=true messageWrapped=true` | 同左 |
| 词典 | `__gtboxDict` 3 keys | 同左 |
| 命中 | `engineHits=3`；`hits=0`（引擎层计数，DOM hits为0）；looked24/misses24/templateMisses0 | `engineHits=3`；dom hits0；looked25/misses25；Scene_Title |
| OCR（RapidOCR，截图 `kingdom-real-after.png`/`caves-real-after.png`） | `Kingdom / of / Collars / 新游戏 / 继续 / 选项 / TL:BlueLatex` | `RTR / Going / Caves / 新游戏 / 继续 / 选项` |
| 清理 | 仅清本次精确`Game.exe` PID树/路径，残留0 | 同左，残留0 |
| 未修改 | audit副本仅启动/页面状态；无游戏文件写入；原件/副本源文件未写 | 同左 |

- 证据：`tools/compat-other-games-r127/evidence/{kingdom-real-payload-result.json,caves-real-payload-result.json,kingdom-real-after-ocr.json,caves-real-after-ocr.json,kingdom-real-after.png,caves-real-after.png,kingdom-real-before.png,caves-real-before.png,kingdom-real-payload-meta.json}`；audit完整 `r127-mz-runtime/{payload,harness,env,evidence}`。OCR为RapidOCR包装`r119-runmode\scripts\ocr.py`；对注入前/后截图真实识别结果，未用视觉模型。
- **结论**：H1.87.89的**真实MZ RuntimeInjection载荷**在NW.js0.48.4/Chromium85页面成功安装并paint替换，两个真实英文MZ样本标题菜单实际显示中文（新游戏/继续/选项），且引擎patch命中3条；证明G2.2“启动原exe→远程调试→真实GTBox JS注入翻译”技术路线可行（仅标题菜单级小词典，不代表整游戏已自动翻译/完整覆盖）。
- **下一步产品化**：将 MZ CDP 变成GTBox可选运行路径（优先/可选；不改现有自有WebView默认）；复用现有`RuntimeInjection.BuildScript`/RuntimeDictionary、CDP连接与清理逻辑；补页面目标校验、仅127.0.0.1、进程归属/取消、失败回退自有WebView/仅打开；字体/Canvas测量、完整词典/模板、长文本/裁切、更多场景/不同NW版本与多轮冷/暖启动仍需验证。旧NW不开放端口的样本要诚实提示/走loader/native后路。
- 边界：仅小词典3条+标题画面；未验证全量翻译、Canvas字体缺字（G7）、动态文本、加载存档/游戏过程中注入稳定性、非Windows或不同NW构建；原始游戏本身未做中文覆盖层；测试未写入任何真实目录。
