# P0 技术验证：H2 运行时未命中文本实时机翻回填（MV/MZ 优先）

- 日期：2026-12-20；分支基线：`1.87.2` HEAD `c04141c`（未改版本号、未 commit/push/Release/签名）。
- 定位：技术验证 / 默认关闭 PoC；不是生产完整集成，不改现有 RuntimeInjection/XAML/主机的默认行为。
- 新增范围：`tools/h2-realtime-spike/`、本报告、可选新文件 `src/GTBox.Core/Runtime/H2RealtimeBridge.cs`（新增 `H2RealtimeOptions`/`H2RealtimeBridge`；未改 `RuntimeInjection.cs` 等现有文件）。
- 结论一句话：**在隔离副本的真实 MV 1.6.2 `rpg_windows.js` 原型 + 真实 `RuntimeInjection.BuildScript` 输出上，用 headless Chromium 验证了“字典未命中→原文同步显示→本机回环 mock 返回→自动回填中文；字典命中零额外请求；H2 关闭零行为；客户端/服务端预算阻断；缓存命中不重复计费；超时/500/401 原文不受损”全链路，真实 MV 场景 48/48 通过。真机 WebView2 进程、真实游戏画面、MV 插件组合、MZ 运行时与真实 Provider 均未实测（grep/静态分析 MZ 样本 `rmmz_windows.js` 并给出差异与未验证项）。**

---

## 1. 现状静态分析

### 1.1 现有 `RuntimeInjection.BuildScript(..., enginePatch:true)`（`src/GTBox.Core/Runtime/RuntimeInjection.cs`）
| 补丁 | 行为 | 对“未命中整句”的局限 |
| --- | --- | --- |
| `Window_Base.prototype.drawText/drawTextEx` | 画前用 `trEngine(text)` 精确归一化查词典，命中返回译文 | `trEngine` 只做 `dict[norm(t)]`，未命中原样返回；不处理句子/整段，不发起任何异步 |
| `Bitmap.prototype.drawText` | 逐字符/逐块位图绘制前查词典 | MV 消息窗逐字符绘制（`Window_Base.processNormalCharacter → this.contents.drawText`），整句 key 几乎不可能命中 |
| `Window_Message.prototype.startMessage`（外层包装） | 调原 `startMessage` 前读 `$gameMessage.allText()`：先查原始整句 → 再按句拆分；命中则在原函数返回后 `this._textState.text = this.convertEscapeCharacters(rawHit); this.newPage(this._textState)`，并 `stats.messageHits++`；原先是 `_textState.text` 再查一次 | 未命中直接放行，消息窗只显示原文；没有回填/缓存/预算概念 |
| `__gtboxSetEnabled(false)` | `unpatchEngine()` 把原型还原为 `__gtboxOrigStartMessage`（原始 startMessage）并刷场景 | 会把任何后来叠在 `startMessage` 外层的包装一并摘掉；重新开启只重挂自己的补丁，**不会自动恢复 H2 外层**（见 §5 实测 T5b） |

### 1.2 MV 与 MZ 消息显示路径（只读隔离副本/样本核对）
- **MV 1.6.2**（隔离副本 `rpg_windows.js`）：`Window_Message.prototype.startMessage` 同步执行：`_textState = {index:0,text: convertEscapeCharacters($gameMessage.allText())}` → `newPage(_textState)`（`contents.clear()`）→ `updatePlacement/updateBackground/open`。之后 `update()` 每帧经 `updateMessage()` 调 `processCharacter`：MV 消息窗继承 `Window_Base.processCharacter`，普通字符走 `processNormalCharacter` 逐字 `contents.drawText(c,…)`；`\n`、`\f`、`\x1b` 控制码分别处理换行/翻页/颜色等待等；`onEndOfText` 后 `_textState=null`，窗口仍停在等待输入状态，`terminateMessage()` 才 `$gameMessage.clear()`。`Window_ChoiceList.drawItem` 走 `drawTextEx`；`Window_ScrollText.startMessage/refresh` 是另一条滚动文本路径。
- **MZ（样本 `rmmz_windows.js` 静态核对，未运行）**：`startMessage` 先 `const text=$gameMessage.allText(); const textState=this.createTextState(text,0,0,0); textState.x=this.newLineX(textState); textState.startX=textState.x; this._textState=textState; this.newPage(...); this.open(); this._nameBoxWindow.start();`。`newPage` 用 `textState.startX`、`updateSpeakerName()`、`updateMessage` 有 `flushTextState/shouldBreakHere/isWaiting`，**不存在 `Window_Message.prototype.refresh`**；选择窗为 `_choiceListWindow`、名字框为 `_nameBoxWindow`。MZ 下同样可以“改 `_textState.text` + 调 `newPage`”回填（与现有 RuntimeInjection 字典命中路径相同），但重启 `startMessage()` 会再次 `_nameBoxWindow.start()`，且 MZ 的 `createTextState/rtl/width` 与插件差异需实机验证。
- **本 MV 样本启用的消息相关插件**（`plugins.js` 37 个启用）：`MPP_MessageEX`、`KMS_MapActiveMessage`、`SupportFaceChat`、`UTA_MessageSkip`、`MessageWindowHidden` 等。它们可能改写 `Window_Message` 的原型/分页/打字机逻辑；本次 harness 只加载 base `rpg_windows.js`，**未加载任何插件**。

### 1.3 本机翻译服务现状（`src/GTBox.Core/Server/LocalTranslationServer.cs`）
- 已具备：`TcpListener(IPAddress.Loopback, Port)` 仅回环监听；`/health`、`/v1/models`、`/v1/chat/completions`、`/translate`（GET/POST text/plain）；`TranslateOneWithUsageAsync` 已实现术语保护、`TranslationCache`（key=ProviderId/from/to/variant/text）、`UsageLedger.IsBudgetReached` 预算检查（缓存命中在预算检查之前、不消耗 token）、备用 Provider、真实 usage 入账。
- **对浏览器游戏页直接复用存在 4 个缺口**：① 无 H2 专用端点/结构化错误，预算拦截对 `/translate` 是 502 纯文本、对 chat 是 502 `ErrorJson` 而非可机读的 `budget_exhausted`；② Origin 仅在存在时校验回环，**缺失 Origin 也放行**，且没有每会话 token（本机任何进程/回环页面可消耗预算）；③ 没有 `OPTIONS` 预检分支（游戏页与翻译服务不同端口属跨源，带 `X-GTBox-H2-Token` + JSON 会触发预检，当前会 404）；④ 没有按调用方（H2 实时用途）的请求数/字符数限流。
- 因此本 PoC 在 mock 中先固定一份**候选 H2 专用端点契约**（见 §3），推荐实现为 `LocalTranslationServer` 新增 `POST /h2/translate`（或独立 `H2RealtimeServer` 复用 `TranslateOneWithUsageAsync`），而不把 token/回填逻辑塞进现有 `/translate`。

---

## 2. 方案比较

| 方案 | 做法 | 侵入/兼容 | 结论 |
| --- | --- | --- | --- |
| A. 只挂 `Bitmap.drawText`/`trEngine` 查机翻缓存 | 同步路径只查已到达译文 | 最不侵入，但首见消息永远不翻译；逐字符画无法整句替换 | 作为“已缓存译文的零闪烁显示层”，不能单独完成补翻 |
| B. **外层包装 `Window_Message.prototype.startMessage` + 会话缓存 + 异步重启（选用）** | 原逻辑不动；字典未命中才登记；译文到达且仍为当前消息时用 `this.startMessage()` 重启（再次进入时命中缓存，在首帧前替换 `_textState.text` 并 `newPage`） | 仅新增独立默认关闭脚本；不改同步 draw 循环；不改现有补丁字节；依赖获得字典命中信号（`__gtbox.messageHits` 前后差） | **PoC 采用**；实测 48/48；风险集中在插件改写 startMessage / 多页重启回归，需按样本灰度和插件特征探测 |
| C. 包装 `Window_Message.refresh` / 直接改 `_textState` 后 `refresh()` | 复用已有刷新 | MV/MZ `Window_Message` 没有通用 `refresh`；直接改 text 不清屏会与原英文叠加；`refreshContents` 也不是 MV 原生 | 不选（现有引擎的 refresh 只用于标题/命令窗） |
| D. MutationObserver / DOM 观察 | 监听 canvas 旁文本 | MV/MZ 对话画在 canvas 上，DOM 无文本；现有 DOM 补丁只服务非 canvas UI | 对对话无效 |
| E. 轮询 `DataManager`/`$gameMessage`/`SceneManager._scene._messageWindow` 状态 | 定时器每 N ms 检查并覆盖 | 无原型侵入但捕获时机晚、翻页/重复/插件状态难界定，空转成本；仍要做回填 | 仅作为后备探测思路，不作为主路径 |
| F. 注入游戏脚本命令/改游戏事件/静态回写 | 预埋 hook 或写回游戏文件 | 侵入游戏数据/文件，违背不改原游戏样本；不能覆盖运行时动态拼接文本 | 不做 |
| 显示层备选：译文到达后用 DOM 覆盖层显示 | 不改消息窗状态机 | 需精确对齐消息窗坐标/字号/换行/滚动；原文仍在下面，可能遮挡或错位 | 作为“玩家已翻页导致过期”时可选提示，不进本轮 PoC |

### MV/MZ 差异与风险清单
- **MV 逐字绘制**：缓存命中时在 `startMessage` 返回后、首帧 `updateMessage` 之前替换 `_textState.text` 并 `newPage`，所以首帧直接画中文、无英文闪烁（T3 已验证）。首见未命中时先按原文正常打字，译文到达后重启清屏重画（T2 验证中途重启；T2b 验证打字已结束 `_textState=null` 仍可重启）。
- **不自动换行**：MV/MZ 原文靠事件内显式换行/分页；中文译文长度常变，必须按 `win.textWidth()`/`contentsWidth()` 折行（PoC 已实现贪心折行并避免行首标点，见 `h2_bridge.js:wrapLines`；宽度为确定性近似字宽，真实字体度量留待真机）。仍可能超出屏幕高度 → 由原 `needsNewPage` 自动翻页。
- **控制码/变量**：送译前用 `convertEscapeCharacters` 解析 `\V/\N/\P/\G` 并剥离 `\C[n]/\FS[n]/\I[n]` 与 `\!\.\|><^${}` 等（stub T13 验证发送纯文本 `Hello there, traveler.`）；译文里的反斜杠双写避免被游戏当控制码；换行统一为空格后按宽度重排，原显式分页 `\f` 不再保留（长文按高度自动分页）。
- **多页/玩家已翻页**：若译文到达时 `_textState` 已被新消息替换、窗口关闭或 `$gameMessage.allText()` 变化 → 判定过期，只写缓存不重启（`staleResponses++`）。限制：同一 `_textState` 对象内玩家已翻到第 2 页时当前仅靠 `_textState===capture.state` 判定，可能把用户带回第一页；后续应按 `state.index`/页边界或 `pause` 细分（见 §6）。
- **循环/重复文本**：会话 `Map` 缓存 + in-flight/queued 去重 + 失败冷却 `failedUntil`；同一原文再次出现零 HTTP、零计费（T3）。
- **预算/超时/取消**：客户端会话预算（请求数/字符数）、最大并发 1、最小间隔、队列上限、`AbortController` 超时；新消息/关闭开关时 `abortStale` 取消旧在途与排队；服务端 `429 budget_exhausted` 后本页不再发任何请求；401/403 视为致命鉴权失败停发。注意：客户端 abort 不保证上游零计费（T9 的 mock 慢请求在 700ms 后仍会完成并计费一次）。
- **选项/名字框/滚动文本/战斗日志**：不在本轮 PoC 路径。后续可在 `Window_ChoiceList.prototype.drawItem`（MV/MZ 均走 `drawTextEx`）读取会话缓存并在译文到达时 `refresh()`；`Window_ScrollText.startMessage/refresh`、MZ `Window_NameBox` 单列里程碑，逐引擎验证。

---

## 3. 架构与交互时序（PoC）

```
宿主 GTBox（仅用户显式开启且当前为 MV/MZ）
  ├─ 先执行现有 RuntimeInjection.BuildScript(dict, raw, enginePatch:true)   ← 字节级未改
  ├─ 生成每次运行随机 token（>=16 字符，推荐 128-bit hex），启动/复用本机翻译服务
  └─ 仅在开启时追加执行 H2RealtimeBridge.BuildScript(H2RealtimeOptions{Enabled=true, Endpoint=回环/h2/translate, Token=...})
页面（游戏 origin http://127.0.0.1:<gamePort>）              本机服务（127.0.0.1:<trPort>）
  Window_Message.startMessage
    → H2外层: 读 $gameMessage.allText()，清洗纯文本 plain；查会话缓存
    → 调现有 RuntimeInjection 包装（→ 原始 startMessage）
    → 若 stats.messageHits 增加：字典命中，直接返回（H2 不介入）
    → 未命中:
        命中会话缓存 → applyNow(): 译文折行→转义→_textState.text=convert(...)→newPage；首帧中文
        未命中 → 长度/字符集/预算/队列准入 → fetch POST /h2/translate (X-GTBox-H2-Token, JSON{text})
                                                + CORS 预检 OPTIONS → 204 回显回环 Origin
                 服务端: Origin 校验→token 常量时间比较→限流/字符上限→缓存→预算→Provider→usage入账
        客户端收到 200 {ok,text,cached,usage} → 写会话缓存
            若仍为当前消息 → this.startMessage() 重启（此时命中会话缓存，首帧前替换为译文）
            否则 → stale，仅缓存供下次出现使用
        429 budget_exhausted → 全局停发，原文保留；401/403 → 停发；超时/5xx/网络错 → 冷却去重，原文保留
```

### 候选后端契约（H2 专用，建议随实现落到 `LocalTranslationServer` 或新 `H2RealtimeServer`）
- `OPTIONS /h2/translate`：仅当 `Origin` 是回环 `http(s)://127.0.0.1|localhost|::1[:port]` 返回 204 + `Access-Control-Allow-Origin: <回显 Origin>` + `Vary: Origin` + `Access-Control-Allow-Methods: POST, OPTIONS` + `Access-Control-Allow-Headers: Content-Type, X-GTBox-H2-Token`；其它 403。
- `POST /h2/translate`：要求 `Origin` 回环、`X-GTBox-H2-Token` 等于本会话随机 token（推荐 `CryptographicOperations.FixedTimeEquals`；缺失/错误 401，不回显 token），`Content-Type: application/json`；请求 `{v:1,text:string,maxChars?:number}`；响应 200 `{ok:true,text,cached:boolean,usage:{prompt_tokens,completion_tokens,total_tokens}}`；预算达上限 429 `{ok:false,error:"budget_exhausted",used,budget}`（缓存命中仍 200 cached:true usage=0）；鉴权 401；`/h2/*` 之外不改变现有 `/translate` 与 `/v1/chat/completions` 兼容行为。服务端日志只记计数/错误码，不记原文与 token。
- 服务端复用：`TranslateOneWithUsageAsync`（沿用 `_settings.ProviderId/SourceLang/TargetLang/术语/CacheEnabled/TranslationCache/UsageLedger/备用链`）；按 token 的滑动窗口限流（请求数/字符数/并发）为 H2 新加薄层；`GameId` 复用现有本游戏术语作用域。

### 默认关闭设置与接口（建议）
- 设置（按游戏）建议名：`RealtimeFallbackEnabled`（默认 `false`），配套 `RealtimeFallbackBudget`（每会话请求数/字符数上限，默认 40 条/8000 字符；叠加现有全局 token 预算）、`RealtimeFallbackNoticeShown`（首次开启前明确提示“未命中原文会经本机服务发送给已配置翻译服务”）。`H2RealtimeOptions` 已含全部默认值（`Enabled=false`）。
- 后端：`LocalTranslationServer` 新增 `H2Token`/`EnsureH2Token()`（每宿主会话/每次运行随机）、`/h2/translate` 端点与限流；现有 `/translate`、`/v1/chat/completions` 行为不变。
- JS 注入点：`RuntimeHostWindow.xaml.cs`/`RuntimeHostView.xaml.cs` 现有注入 `BuildScript(... enginePatch:true)` 成功且收到 `installed=true` 之后，仅当 `RealtimeFallbackEnabled && IsEnginePatchHost` 时 `ExecuteScriptAsync(H2RealtimeBridge.BuildScript(opts))`；把给页面的 `Endpoint`（`http://127.0.0.1:<LocalTranslationServer.Port>/h2/translate`）与 token 一并注入；`__gtboxH2.dispose()` 在关闭开关/导航/宿主关闭时调用。

---

## 4. 安全 / 预算 / 隐私设计
1. **默认关闭与双重门控**：`Enabled=false` 时脚本只暴露 `__gtboxH2Install`，不挂原型、不发请求、不创建 `window.__gtboxH2`；运行时 `setEnabled(false)` 恢复原型、取消在途/排队、不再拦截；现有 `__gtbox.enabled===false` 时 H2 外层直接透传。
2. **仅回环**：`endpoint` 只接受 `http://127.0.0.1|localhost|[::1][:port]/...`，拒绝 userinfo/其它协议/域名（T11：`example.com` 拒绝安装）。本机服务只 `TcpListener(IPAddress.Loopback,…)`。
3. **每会话 token + Origin 回环 + 无 `*` CORS**：token 至少 16 字符（推荐 `RandomNumberGenerator.GetBytes(16)` hex），只放请求头，不进 URL/日志；缺失/错误 token 401；非回环 Origin 或缺失 Origin 403；`Access-Control-Allow-Origin` 只回显回环 Origin（security-probe 已验证 401/403/204/200 全部符合）。这补上现有服务“无 Origin 也放行、无预检”的缺口。
4. **预算双保险**：客户端会话请求/字符上限（T6：第 2 条新原文 `blockedBudget=1`、0 新请求、原文保留；缓存命中仍可用）+ 服务端现有 `UsageLedger` token 预算（T8：mock 429 `budget_exhausted` 后第 2 条原文保留，第 3 条 0 请求；`blockedBudget=1`）。失败重试有冷却（T9/T10），不刷屏、不循环烧额度。
5. **缓存不重复计费**：会话内 Map（T3：重复原文 0 HTTP、mock providerCalls 不变）+ 服务端 `TranslationCache`（T7：清空会话/重装桥后同文请求返回 `cached:true, usage=0`，mock `providerCalls=0, cacheHits=1, tokensBilled=0`，H2 `serverCacheHits=1, providerTokens=0`）。
6. **隐私**：只发送清洗后的游戏原文给**本机** 127.0.0.1 服务；是否外发到第三方 Provider 完全由用户已配置的 GTBox Provider 决定且需显式开启首次提示；不写回游戏文件/项目词典/磁盘缓存；会话缓存仅页面内存，卸载/重载即失；日志只记计数（`lastError` 截断为错误码，不含原文）。
7. **失败关闭/降级**：非回环/弱 token 拒绝安装；401 后本页停发（T11：错误 token 第二次请求不再发出、原文保留）；超时/500/网络错一律原文继续显示、不抛到游戏主线程（T9/T10）。客户端 abort 不保证上游不计费，需服务端在请求断开时把取消传给 Provider（后续）。

---

## 5. 实测证据

环境：Windows，Python 3.13.5 + `websocket-client`，Microsoft Edge 159.0.4402.55 `--headless=new` 经 CDP 执行；**无 Node/jsdom**。`runtime_injection.js` 从 HEAD `RuntimeInjection.cs` 原始模板逐字提取并仅替换占位符；`real-mv` 加载仓库外隔离副本（审计目录 `gtbox-audit-20261220\h2-realtime-spike\mv-sample\www\js\rpg_windows.js`，MV 1.6.2），真实 `Window_Message/Window_Base` 原型方法，仅把 canvas/窗口管理替换为记录型 stub、字宽用确定性近似；`stub` 为自写极简 MV 语义模拟。mock 译文为预置中文或 `【机翻】原文` 占位，非真实翻译。

| 运行 | 结果 | 证据文件 |
| --- | --- | --- |
| 真实 MV 原型 + `h2_bridge.js`（库模式） | **48/48 PASS**，`ok:true` | `tools/h2-realtime-spike/evidence/run-real-mv.json` |
| stub 引擎（额外含控制码清洗 T13） | **49/49 PASS**，`ok:true` | `tools/h2-realtime-spike/evidence/run-stub.json` |
| 真实 MV + **C# `H2RealtimeBridge.BuildScript` 生成的 lib 脚本** | **48/48 PASS**（dotnet build 0 警告 0 错误） | `evidence/run-real-mv-csharp-lib.json`、`h2_script_from_csharp_lib.js` |
| 真实 MV + C# 生成的默认关闭脚本（含 autoInstall） | **48/48 PASS** | `evidence/run-real-mv-csharp-default.json`、`h2_script_from_csharp_default.js` |
| mock 服务安全探针（原始 HTTP，不经浏览器） | 全部符合预期 | `evidence/security-probe.json` |

关键实测（真实 MV 运行 `run-real-mv.json`）：
| 场景 | 断言/实测值 |
| --- | --- |
| T1 安装但 `enabled:false` | receipt `{ok:true,enabled:false,wrapped:false}`；无 `__gtboxH2`、原型无 `__h2Wrapped`；miss 句显示原文；mock 请求 0 |
| T2 未命中→异步回填（mock 延迟 200ms） | 同步返回后 `_textState.text` 仍为原文、`requestsSent=1,restarts=0,gtHits=0`；输出了部分英文打字；译文到达自动重启：`_drawn="这扇旧门从里面锁上了。"`；H2 `requestsSent=1,responsesOk=1,restarts=1,providerTokens=47`；mock `requests=1,providerCalls=1,cacheHits=0,preflights=1`，服务端收到的原文为 `The old gate is locked from the inside.` |
| T2b 打字已结束（`_textState=null`）后译文才到 | 先显示完整英文，随后重启回填为 `"微风拂过宁静的村庄。"`，`restarts` 递增 |
| T3 同文再次出现 | 会话缓存命中：`startMessage` 返回后 `_textState.text` 已是中文；最终 `_drawn="这扇旧门从里面锁上了。"`；mock `requests` 前后均为 2、`providerCalls` 不变；H2 `cacheHits 2→3` |
| T4 预翻字典命中 `"Welcome to the village."` | `_drawn="欢迎来到村庄。"`；`__gtbox.messageHits` +1；H2 `requestsSent/cacheHits/applied` 均不变；mock 请求数不变 |
| T5 H2 运行时关→开 | `setEnabled(false)` 后原型未包装、miss 句原文显示、0 新请求；`setEnabled(true)` 后同句请求 1 次并回填 `"大家都去哪儿了？"` |
| T5b 与现有 `__gtboxSetEnabled(false)` 交互 | GTBox 关闭后 H2 外层被一并移除（`wrapAfterGtOff=false`）→ 零请求原文显示；GTBox 再开后 `wrapAfterGtOn=false`（**需宿主重装 H2**）；实测重装 H2 后回填 `"提灯闪了两下，然后熄灭了。"` 成功 |
| T6 客户端预算 `maxRequestsPerSession=1` | 第 1 条 `【机翻】Fresh line one for budget.` 正常回填；第 2 条新原文 `blockedBudget=1,clientBudgetExhausted=true,requestsSent=1`、mock 请求数仍 1、显示原文 `Fresh line two must be blocked.`；预算耗尽后重复第 1 条仍缓存命中显示中文、0 新请求 |
| T7 服务端缓存（清会话/重装桥） | 预热 `providerCalls=1,tokensBilled=55`；重装后 `cacheSize()===0`，同文请求 mock `providerCalls=0,cacheHits=1,tokensBilled=0`，H2 `responsesOk=1,serverCacheHits=1,providerTokens=0`，`_drawn="微风拂过宁静的村庄。"` |
| T8 服务端预算拒绝 | mock `providerCallBudget=1`：第 1 条成功；第 2 条 429 `budget_exhausted` → `blockedBudget=1`、原文 `Server budget should cut this line.` 保留；第 3 条 `requestsSent` 仍为 2、mock 请求仍 2、原文保留 |
| T9 超时（`timeoutMs=250`，mock 延迟 700ms） | 原文完整保留，`timeouts=1,failures=0,restarts=0,requestsSent=1`；立即重复同句 `failedDedupe=1,requestsSent=1`、mock 请求仍 1；延迟解除后新句正常回填（`requestsSent=2`） |
| T10 上游 500 | 原文 `A 500 should leave the original text intact.` 保留，`failures=1,restarts=0,lastError="500:mock_upstream_error"`；重复同句冷却去重，请求数仍 1 |
| T11 安全失败关闭 | 非回环 endpoint：`ok:false,error:"endpoint-not-loopback-http"`、未安装；短 token：`ok:false,error:"token-too-short"`；错误长 token：请求 1 次得 401 → `authFailed=true,failures=1`，原文保留，后续句不再发请求（`requestsSent=1`、mock 请求 2 含上次未授权 1 次） |
| T12 dispose | `window.__gtboxH2===undefined`，`startMessage.__h2Wrapped` 为假，原型恢复 |
| T13（stub）控制码清洗 | 原文 `\C[2]Hello there, traveler.\C[0]` → mock 收到 `Hello there, traveler.`；显示 `【机翻】Hello there, traveler.` |
| security-probe（原始 HTTP） | 无 token→401；错 token→401；有效 token+`https://evil.example` Origin→403；有效 token+缺失 Origin→403；本地 Origin 预检→204 且 `ACAO` 回显、`Allow-Methods: POST, OPTIONS`、`Allow-Headers: Content-Type, X-GTBox-H2-Token`；恶意 Origin 预检→403；首次调用→200 `cached:false,total_tokens:30`；二次→200 `cached:true,usage 全 0`；`providerCalls=1,cacheHits=1` |

**未验证 / 失败项**：没有断言失败；以上通过均属于 mock/隔离原型层面，不代表已真机验收。未验证：① 真实 GTBox 宿主 `RuntimeHostWindow` + WebView2 进程 + 真实游戏启动/存档/输入（含鼠标/键盘确认时恰逢重启的 UX）；② 本样本启用插件 `MPP_MessageEX` 等对 `startMessage`/分页/打字机的改写；③ MZ 运行时（本轮只静态核对源码差异）；④ 真实 Provider 的翻译质量、中文长度导致的真实字体溢出/多页翻页回归、术语保护在实时文本上的效果；⑤ 真实 `LocalTranslationServer` 改动（本轮未改服务端，仅 mock 契约与安全探针）；⑥ 客户端超时/取消是否能让上游不计费（T9 已显示 mock 端仍会完成慢调用）；⑦ 玩家在译文到达前已翻到同一消息第 2 页时的重启回归边界。

---

## 6. 限制、集成清单与里程碑
### 限制（PoC 明确不做/未做）
- 不覆盖选项窗、名字框、滚动文本、战斗日志、菜单/帮助文本（只有 `Window_Message` 对话）。
- 默认 `sourcePattern='[A-Za-z]{2,}'` 面向英→中；日→中需改为假名/脚本混合检测（否则纯汉字日文会被跳过），并按目标语言调整。
- 折行使用 `win.textWidth`（真实引擎用字体度量，harness 为确定性近似），行首禁则仅基本标点集合；长译文自动翻页是否与 `\!`/`\.`/插件暂停兼容未真机验证。
- `window.__gtbox.messageHits` 前后差作为字典命中信号耦合现有脚本；若未来 RuntimeInjection 重构需同步；H2 外层会被现有 `__gtboxSetEnabled(false)` 摘掉，重开不会自动恢复（T5b 已证实）。
- 客户端超时 abort 不等于服务端停止计费；PoC 未实现服务端按会话字符/速率限流与请求断开传播取消。

### 下一步集成清单（按顺序，均保持默认关闭）
1. **后端**：`LocalTranslationServer` 增加每宿主会话随机 token（不落盘/不进日志）、`/h2/translate` POST+OPTIONS、回环 Origin 校验、常量时间 token 比较、429 `budget_exhausted` 结构化响应，内部复用 `TranslateOneWithUsageAsync` 与现有 `TranslationCache`/`UsageLedger`；补单测：401/403/预检/缓存命中不扣费/预算 429。
2. **宿主注入**：`RuntimeHostWindow.xaml.cs`（主路径）与 `RuntimeHostView.xaml.cs`（内嵌视图如有需要）在现有 `BuildScript(..., enginePatch:true)` 成功且 `stats.installed` 后，仅在设置 `RealtimeFallbackEnabled`（默认 false，按游戏）且 `IsEnginePatchHost` 时追加 `ExecuteScriptAsync(H2RealtimeBridge.BuildScript(opts))`；验证回执 `ok && wrapped`；导航/重注入后重装；`__gtboxSetEnabled(false→true)` 或任何 `BuildScript` 重注入后由宿主重新执行 H2 脚本；关闭时 `__gtboxH2.dispose()`。
3. **设置/隐私 UI**：新增默认关闭开关与每会话预算输入、首次开启确认提示（原文将经本机服务发往已配置 Provider）；状态显示“已补翻 N 条 / 本次会话预算 / 失败原因（不含原文）”；不写游戏文件，不做“保存到项目”除非用户另行显式操作。
4. **真机灰度**：先在 DemoMv/本样本隔离副本上用真实 GTBox 宿主验证 T2/T2b/T3/T4/T5；再逐个启用消息插件样本（MPP_MessageEX、KMS_MapActiveMessage、SupportFaceChat、UTA_MessageSkip、MessageWindowHidden）核对 `messageWrapped/H2 wrapped` 与重启行为，加插件特征白/黑名单；之后按 MZ 样本验证 `startMessage/createTextState/newPage/_nameBoxWindow`，修 MZ 重启细节。
5. **后续里程碑**：M1 对话窗（本轮已 PoC）→ M2 选项窗 `Window_ChoiceList.drawItem+refresh`、滚动文本/名字框按引擎开启 → M3 多页/已翻页保护（记录页边界，不把玩家拉回第一页）、服务端限流/取消传播、默认开启仅限白名单样本 → M4 会话统计/QA 指标（requestsSent/responsesOk/restarts/stale/timeouts/blockedBudget/cacheHits）接入宿主状态。

### 本轮改动文件
- 新增：`tools/h2-realtime-spike/`（`h2_bridge.js`、`run_harness.py`、`harness.html`、`harness.js`、`engine_adapter.js`、`sync_csharp.py`、`gen_h2_script/`、`README.md`、`evidence/`）。
- 新增：`src/GTBox.Core/Runtime/H2RealtimeBridge.cs`（独立类，无现有文件改动）。
- 新增：`docs/evidence/p0-h2-realtime-spike.md`（本报告）。
- 未改：`RuntimeInjection.cs`、`LocalTranslationServer.cs`、`LocalHttpServer.cs`、`RuntimeHostWindow.*`、`RuntimeHostView.*`、`MainViewModel.*`、XAML、版本号；未 commit/push/Release/签名。
