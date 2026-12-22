# GTBox 1.87.28 之后改动只读审查（ponytail-review Round10）

- 基线/对象：`E:\Downloads\DeepSeek\GTBox`，`HEAD=a33dc0e`（1.87.32；含 `fc08fd9` 1.87.29、`fd2f8f2` 1.87.30、`f19c6dc` 1.87.31、`61941cf` 1.87.32）。
- 范围：`git diff 38cf2a3..HEAD -- src experimental/godot_bridge tools/compat-godot-native/verify_bucket.py`（32 src 文件 + 实验脚本；新增约 1100 行）及 SelfTest；重点：RuntimeInjection typewriter/inlineOwned、ElectronAdapter 常量折叠 mask、RenPy FontGroup/_gtbox_string_types、UnityXUnity 转义、MvMzInjector.WebViewMvBootSyncShim + RuntimeHostWindow 挂接、M9/M10 实验工具、上轮未修 P2。
- 方式：只读源码 + 在 `tools/ponytail-review-round10/` 建隔离 harness（C# 引用编译好的 Debug `GTBox.Core.dll`；Node 假 DOM 执行由该 DLL 真实 `RuntimeInjection.BuildScript`/`MvMzInjector.WebViewMvBootSyncShim` 生成的字符串；Edge/Chromium headless 只读本地 HTML 验证同步 XHR setter 行为；Python 单测与边界脚本）。未改产品源码、未提交、未运行真实游戏/H 数据、未联网（只用本机 Edge/Node/Core DLL）。
- 原始证据汇总：`tools/ponytail-review-round10/evidence_r10.txt`、`evidence_p2m.txt`；脚本：`apiharness/Program.cs`、`bin/node_check_r10.js`、`bin/node_check_bootshim.js`、`bin/browser_xhr_test.html`、`scripts/check_p2m_edges.py`。

```powershell
cd E:\Downloads\DeepSeek\GTBox\tools\ponytail-review-round10
dotnet run --project apiharness -- dump "$PWD\bin"     # 从编译Core DLL导出真实injection脚本+shim
& 'C:\Users\Administrator\AppData\Local\Programs\DeepSeek Harness\resources\runtime\primary-runtime\dependencies\node\bin\node.exe' bin\node_check_r10.js
& 'C:\Users\Administrator\AppData\Local\Programs\DeepSeek Harness\resources\runtime\primary-runtime\dependencies\node\bin\node.exe' bin\node_check_bootshim.js
dotnet run --project apiharness --no-build -- renpy "$PWD\bin"
dotnet run --project apiharness --no-build -- xunity
dotnet run --project apiharness --no-build -- xunityserver
dotnet run --project apiharness --no-build -- unity
dotnet run --project apiharness --no-build -- electron
python -B -X utf8 scripts\check_p2m_edges.py
# 现有单测：cd experimental/godot_bridge; python -B -m unittest -v test_project_to_map  (4/4 OK)
#          python -B -m unittest -v test_controller                        (10/10 OK)
```

## 这轮改动做什么（What this change does）

1.87.29–1.87.32 主要是在修上一轮审查发现并继续兼容性补丁：修复 DOM 单内联锚点拆译被覆盖（新增 `inlineOwned`）、锚点词译文定位、Electron 模板常量折叠只扫 JS 区；Ren'Py 把 CJK FontGroup 独立成块并兼容 Python2 `unicode`；XUnity 转义先转义反斜杠；新增 Luminati 逐字对话只读 Shadow DOM 字幕层与 `typewriterHits/typewriterOverlay` 统计；新增 MV 内置 WebView2 启动数据同步垫片以修 ntragent 黑屏；收窄 Unity 噪声规则、XUnity 命中历史队列设 512 上限、Godot 写入跳过 `Excluded`、Generic 去掉 `.md`；实验目录 M9 增加 JustanNPC 4.7.0 第四桶/early 注入，M10 增加 `project_to_map.py` 及测试。1.87.31/1.87.32 还包含 ntragent 垫片与项目→map 实验验证。

## 发现（按严重度；P0 无）

### P1（建议发版前修/至少收窄）

1. **【P1 风险·Node+Chromium 实测】MV 启动同步垫片会永久强制所有“两参 GET 启动数据文件”变同步，可能弄崩其他 MV 插件**
   - 位置：`src/GTBox.Core/Runtime/MvMzInjector.cs` L134-148（`WebViewMvBootSyncShim`，关键 L138 `boot` 正则、L144 `if (args.length < 3 && GET && boot.test(u)) args[2] = false;`）；挂接点 `src/GTBox.App/RuntimeHostWindow.xaml.cs` L672-682（对**所有** `EngineId=="mv"` 且 `StaticHttp` 的宿主在文档创建时注入，无启动阶段/一次性限制）。
   - 触发条件：任意 MV 插件/脚本在游戏运行任意时刻调用 `var x=new XMLHttpRequest(); x.open('GET','data/Actors.json'); x.responseType='json'; x.timeout=...; x.send();`（两参 `open` 在标准 XHR 里默认 async=true）。垫片只要看到 `args.length<3` 且 URL 命中 `data/(Actors|Classes|Skills|Items|Weapons|Armors|Enemies|Troops|States|Animations|Tilesets|CommonEvents|System|MapInfos|Test_*).json` 就把第三参改为 `false`；它不区分 MV 自己的 `DataManager.loadDataFile` 与插件，也不限制只在启动时生效。
   - 实际影响/证据：
     - Node 假 XHR 跑真实 `WebViewMvBootSyncShim`：`open('GET','data/System.json')` → `["GET","data/System.json",false]`；同样 `open('GET','data/Actors.json')`（模拟启动后的插件请求）→ `[...,false]`；三参 `open('GET',url,true)` 保持不变；`POST`/完整 URL/`../data` 不改。见 `evidence_r10.txt` “Node boot sync shim”。
     - 真实 Chromium（本机 Edge headless，`bin/browser_xhr_test.html`）实测：两参默认异步时 `x.responseType='json'; x.timeout=1000` 均正常；一旦 `open(..., false)` 同步，**设置 `responseType='json'` 或 `timeout` 均抛 `InvalidAccessError`**（“The response type cannot be changed for synchronous requests made from a document”/“Timeouts cannot be set for synchronous requests...”）。所以插件若两参读 `data/System.json`/`data/Actors.json` 等并设 `responseType`/`timeout`，原本在 WebView2 正常，现在会抛异常中断插件逻辑；即使未设这两个属性，主线程同步 XHR 也会阻塞渲染/脚本直到本地 HTTP 返回（MV 启动数据库为 13 个文件顺序同步）。受影响的是所有 MV StaticHttp 游戏（不只 ntragent）。
     - 风险范围说明：未在真实 WebView2 上跑过带此类插件的 MV 游戏样本，但“垫片把两参变同步→Chromium 同步 XHR setter 抛错”两段均已实测；是否命中取决于该游戏插件是否对上述启动数据文件使用两参 XHR。
   - 最小修复/测试：把同步限制在真正的启动数据库加载阶段，例如在 shim 中仅当 `window.DataManager && typeof DataManager.isDatabaseLoaded === 'function' && !DataManager.isDatabaseLoaded()` 时才强制同步（加载完成后所有插件两参请求恢复原生异步），并记录/限制每个归一化 URL 只同步一次；或只在调用栈来自 `DataManager.loadDataFile` 时改。补 Node 测试覆盖“启动阶段2参→同步；DataManager加载完后同URL 2参→保持异步”；如可，在 ntragent + 一个使用 `responseType='json'` 的 MV 插件夹具上回归。若 `DataManager.isDatabaseLoaded` 在默认数据未全载入时语义不够早，可加一次性 boot URL 白名单状态并在检测到 `$dataSystem`/加载完成后清空。

2. **【P1 实验工具·Python 实测】M10 `project_to_map.py` 把用户标记 `Excluded` 的条目仍写进 map，且被排除旧译文可反杀正常译文**
   - 位置：`experimental/godot_bridge/project_to_map.py` L93-127：L93 `if seg.get("Excluded") is True: marked_excluded += 1` 只计数不跳过；L96-110 只跳过空白/相等/非字符串；L111 `semantic_valid += 1`；L123 起照常进 `groups`→L145 `safe[key] = g`→输出 map。`Failed` 同样只计数不跳过（若 Failed 语义只是“上次翻译失败但保留旧译文”，保留可能可辩；`Excluded` 明确是用户排除/跳过，必须排除，GitHub 其它适配器/Godot/Generic/RenPy 都按 `!Excluded` 过滤）。
   - 触发条件：项目里有 `Excluded=true` 且 `Translated` 非空（例如先翻译过再勾“跳过”，或从别处导入后排除），或同 key 有一条正常译文 + 一条被排除的旧译文。
   - 实际影响/证据（`evidence_p2m.txt`，`scripts/check_p2m_edges.py`）：
     - 输入 `Visible=>可见`、`SkipMe=>不应写入 (Excluded)`、`FailedOne=>旧译文 (Failed)`、`Disabled=>禁用译文 (Excluded)` 时输出 `map_text` 包含全部四条：`LEAK_EXCLUDED: True LEAK_FAILED: True LEAK_DISABLED: True`，`eligible_unique_keys=4`，不计入任何 skipped 原因。
     - 同 key 输入 `Key=>正常译文` + `Key=>已排除的旧译文 (Excluded)` 时，`conflicting_translation_keys=1`、`map_text=''`——被用户排除的旧译文把正常译文整键挤掉（fail-closed 反而扩大伤害）。真实项目 8693 语义有效条中若有此类条目，会把用户不想上屏的译文显示到游戏（最多前 8 条）或静默漏掉可译条目。
     - 现有 4 项 `test_project_to_map` 全过，但唯一 Excluded 夹具 `SkipMe` 的 `Translated` 为空，所以没覆盖此路径。
   - 最小修复/测试：在读取 `Excluded`/`Failed` 后、`semantic_valid += 1` 之前直接 `if seg.get("Excluded") is True: skip["excluded_segment"] += 1; continue`（或保留 `marked_excluded` 统计但跳过；`Failed` 是否跳过按产品语义决定，若保留旧译文需在报告/README 明示，否则也跳过并计数）。补测试：Excluded 有非空译文不进 map；正常+Excluded 同 key 不同译仍输出正常译文。M10 尚未接入主产品，但接线前必须修。

### P2（建议修/补边界，按优先级排）

3. **【P2 已实测·本轮修复引入】RuntimeInjection `inlineOwned` 只增不减：被应用复用改写的文本节点永久跳过翻译，禁用时旧原文覆盖新内容**
   - 位置：`src/GTBox.Core/Runtime/RuntimeInjection.cs` L221-225（`if (inlineOwned.has(n)) { if (!stats.enabled) 还原 orig; return; }`）、L274 `const inlineOwned = new WeakSet()`、L328/L348 添加；`applyNode` 的常规 `orig` 刷新路径在 L228-260。
   - 触发条件：某个宿主元素被 `walkInline` 拆译后（节点加入 `inlineOwned`），页面脚本（Vue/React/原生 JS 复用文本节点）把其中 before/after 文本节点的 `nodeValue` 改成新内容，例如 `beforeNode.nodeValue='Next label'`（词典有 `Next label→下一标签`）。MutationObserver 触发 `applyNode(beforeNode)`，因 `inlineOwned.has(n)` 恒真直接 return，新文本不翻译；随后禁用翻译时 `orig.get(n)` 还是旧值，又把应用新内容覆盖回旧原文。
   - 实际影响/证据：Node 假 DOM 执行真实 HEAD `BuildScript`（`evidence_r10.txt` T5）：
     - `host2` 初始 `Click <b>here</b> to continue`，正确拆译为 `点击这里继续`（本轮 P1 修复生效，T2）。
     - 应用把 before 节点改为 `Next label` 并触发 `characterData` 观察回调后，`host2` 仍是 `"Next label这里继续"`（新文本未翻、与旧拆译后半混排）。
     - `__gtboxSetEnabled(false)` 后 `beforeNode` 变回 `"Click "`、`host2` 变回 `"Click here to continue"`，应用写入的 `"Next label"` 被丢弃。
   - 最小修复：为 inline 节点保存“上次由 walkInline 写入的值”（如 `const inlineOwnedValue = new WeakMap()`，`setNodes`/inside 写入时记录）。`applyNode` 中仅当 `inlineOwned.has(n) && n.nodeValue === inlineOwnedValue.get(n)` 才走 owned 分支；若当前值不等于 ownedValue，说明外部已改写，`inlineOwned.delete(n); orig.delete(n);` 后按普通新文本重新翻译（且禁用时不应还原已被外部覆盖的旧值）。补行为测试：拆译后复用节点改值再观察，应翻译新内容且禁用不回滚外部更新。现有 `SelfTest.Injection.cs` 仍以 `Contains("inlineOwned")` 一类源码断言为主，抓不到此类状态问题。

4. **【P2 已实测·本轮修复引入】Electron 模板常量折叠 mask 未屏蔽注释：注释里的旧赋值覆盖真实常量；跨行赋值反而漏折；HTML 实体双重解码仍在**
   - 位置：`src/GTBox.Core/Engines/ElectronAdapter.cs` L196-197（只把模板与引号字符串替换成等长空格，**注释未 mask**）、L205-213（在 `jsCode` 里找首个 `name\s*=`，再回 `js` 原串按下标取字面量；注释里的 `xn =` 会命中，L208 只跳过空格/Tab 不跳换行，导致多行赋值失败）、L236-237（先 `&amp;`→`&` 再 `&lt;`→`<` 的旧双重解码未改）。
   - 触发条件/实测（`evidence_r10.txt` electron 节，反射调用真实 `ExtractTemplateUiTexts`）：
     - `// const xn = "0.0.0";\nconst xn = "0.38.2"; r.innerHTML=\`<div>A GAME v${xn}</div>\`;` → 提取 **`A GAME v0.0.0`**（应 `v0.38.2`）。块注释 `/* var xn = '1.2.3'; */ var xn = '4.5.6';` → **`Build v1.2.3`**（应 `v4.5.6`）。被注释掉的旧版本号会进入词典，真实 DOM 文本 `A GAME v0.38.2` 匹配不到，模板 UI 漏翻/翻错键。
     - `const xn =\n  "0.38.2"; r.innerHTML=\`<div>Build v${xn}</div>\`;` → 提取为空（旧版正则用 `\s*` 可以匹配换行；本轮手写跳过空白只处理 `' '`/`\t`，属回归性漏提）。
     - `const x = \`<div>Use &amp;lt;b&amp;gt; to make bold</div>\`;` → 仍提取 `Use <b> to make bold`，而浏览器 `textContent` 是 `Use &lt;b&gt; to make bold`，运行时键不匹配。
     - 本轮已修：HTML 属性 `id="app"` 不再误折进 `${id}`（实测只输出 `Welcome`）；引号字符串中含 `xn = '9.9.9'` 不再误折（输出 `Build v0.38.2`）。
   - 最小修复/测试：在 `jsCode` 上再把 `//[^\r\n]*` 与 `/\*[\s\S]*?\*/` 替换为等长空白（保留换行可选），或解析时跳过注释区间；`p` 扫描空白改为 `char.IsWhiteSpace(js[p])`（或直接用正则匹配原始 js 的引号字面量）以支持多行赋值；HTML 实体用一次 `System.Net.WebUtility.HtmlDecode` 或把 `&amp;` 放到最后替换。为注释/多行/实体各加一条 SelfTest。

5. **【P2 已实测】Unity 噪声规则收窄后仍误删常见短 UI/提示**
   - 位置：`src/GTBox.Core/Engines/UnityAdapter.cs` L376（`s.Contains('/') && !hasFunction && !endsPunct` 一律判 Shader/资源路径）、L378-387（无句末标点时的单字母词规则）；短句另受 `LooksLikeProse`/`LooksLikeSceneText` 的“至少两个词/长度”限制。
   - 触发/证据（`evidence_r10.txt` unity 节，`resources.assets`+`level0` 同夹具）：
     - 上轮例子已修复并保留：`Press X to continue.`、`Press Z to interact with objects.`、`Visit example.com for more information.`、`Attack Enemy`、`Plan B failed, but we keep moving.`、`Do you know what e.g. means?`、`She graded it a C yesterday.`。
     - 仍被丢弃：`Save/Load`、`BGM/SFX`、`OK/Cancel`、`Yes/No`、`Play/Stop`（L376 斜杠规则；这些是常见双语/成对按钮标签）；`Press X`、`Key Z`、`Plan B`、`Stage B`（无句末标点单字母规则）；`Chapter 1`、`Sample B file`（字数/词数门限，部分为既有 `LooksLikeProse` 限制而非本轮新增）。
   - 影响：上述短标签/按键提示不会进入项目，用户无法翻译；不改游戏文件。建议斜杠规则只针对“整体无空格+首词像资源目录/已知后缀”的对象名（或至少放过白名单/成对短标签），单字母规则限定为无虚词且全词极短的对象名模式（例如首词/尾词是 b/r/f/t 这类对象前缀）；把上述样例加入必须保留 SelfTest。`Chapter 1` 这类数字短标签可考虑用 `IsKnownUiLabel` 模式（`chapter|stage|sample` + 数字/单字母）识别。

6. **【P2 已实测】XUnity 转义对孤立 `\r` 仍不处理：导出多行/译文被 `ReadAllLines` 截断**
   - 位置：`src/GTBox.Core/Translation/UnityXUnity.cs` L285 `Escape`（处理 `\r\n`→`\n`、`\n`→`\n` 转义，但**单个 `\r` 原样写出**）、L287-305 `Unescape`、`Import` L93 `File.ReadAllLines`（按 `\r`、`\n`、`\r\n` 分行）。
   - 触发条件：原文或译文含孤立 `\r`（如某些从旧格式/OCR/网页复制来的文本用 CR 分行）。
   - 实际影响/证据（`evidence_r10.txt` xunity 节）：9 条含尾部/多个反斜杠、字面 `\=`、`\n` 字面/真实换行、前后空格的往返中 7 条完全一致；但值 `译文\r孤立回车` 导出后文件出现 1 个裸 `0x0D`，导入时该行被拆开，`Normal <sprite=5> key` 的译文只剩 `译文`、`孤立回车` 被丢弃（`roundtrip mismatches=2/9`，另一条是 `\r\n` 按设计归一为 `\n`）。Purge 自缓存测试 4/4 正常。本轮反斜杠/`\\=` 修复本身在其余边界（尾部1/2/3个反斜杠、`\\=`、`\=`、字面 `\n`、真实换行、Purge）全部通过。
   - 最小修复：`Escape` 先把孤立 `\r` 归一为 `\n`（与 `\r\n` 一致）或转义成 `\\r` 并在 `Unescape` 还原；补单测。另：XUnity 真实缓存/表是否会像本轮假设那样把反斜杠写成 `\\`，仓内真实样本只有 `\=`/`\n` 行、无反斜杠样例，未能联网核对 XUnity 源码；若 XUnity 实际只解 `\n`/`\=` 而不把 `\\` 还原为 `\`，GTBox 导出含反斜杠的 key/value 到真实 XUnity 时可能出现双反斜杠/键不匹配——建议用真实 XUnity 5.6.1 做一条含 `C:\` 的导出验真（列为未验证兼容性风险）。

7. **【P2 静态风险·上轮未修】GodotRunCopy 旁置复制仍无大小/数量/类型上限**
   - 位置：`src/GTBox.Core/Engines/GodotRunCopy.cs` L179-248（`CopyCompanionDir` L185/L190 递归复制 exe 同目录所有非 reparse point 文件，只跳过 `.pck/.lnk/.tmp/gtbox_overlay*/.git/gtbox-run*`；无总字节/文件数限制，不排除 screenshots/saves/mods/logs）。
   - 风险：Godot 游戏 exe 同目录有大体积截图/录像/存档/模组/更新缓存时，安全副本 Build 会整目录复制占用磁盘与时间；每次 Build 先 `Directory.Delete(dir,true)` 删除旧 run-copy（含副本内用户游玩产生的存档）。本轮未见修动。属静态风险，未在真实大目录计时/实测。

8. **【Nice/Lean】小项**
   - `project_to_map.py` L197-222：map 先写 `.tmp` 后 `os.replace` 原子发布，但 `--report` 是直接 `rp.write_text`；若报告写失败（磁盘满/权限）返回 2 时 map 已替换发布。可先写报告 `.tmp` 并两者都就绪后再替换，或明确顺序。
   - `GodotRunCopy.Build` 中 `InspectI18nRuntime(pck)` 与随后 `ApplyCore` 内部再次 `InspectI18nRuntime(pck)` 重复解压扫描全部 `.gd/.gdc`（上轮建议仍在，低优先）。
   - `project_to_map.py` 的 `Failed` 语义需文档明确：`Failed=true` 且带旧译文时当前会输出；若产品把 Failed 视作“旧译文仍可用”，保留合理但要写清；否则与 Excluded 一同跳过。
   - M10 `scripts/check_p2m_edges.py` 的 `weird types` 显示 `Excluded:"true"` 字符串不视为排除（只认 JSON bool true），与 C# 反序列化 bool 必须 JSON bool 一致，可接受，无需改。

## 上轮（Round6）问题复核状态

| 上轮问题 | 当前状态 | 本轮证据 |
|---|---|---|
| P1 DOM `walkInline` 被 `applyNode` 覆盖 | 已修（T1 输出 `现在开始支持 Patreon`）；但新 `inlineOwned` 引入 P2 旧节点复用问题（发现3） | Node T1/T2/T5 |
| P1 XUnity 反斜杠往返丢条目/错位 | 已修：尾部1/2/3反斜杠、`\\=`、`\=`、`\n`、真实换行、Purge 全通过；新增孤立 `\r` P2（发现6）与真实 XUnity `\\` 约定未验证 | `xunity` |
| P1 RenPy 仅 UI/仅 runtime 缺 FontGroup | 已修：uiOnly/runtimeOnly/sayOnly/say+ui/say+runtime 均 `FontGroup=True wrapFontDef=True stringTypesDef=True typesBeforeUse=True`，无 `isinstance(x, str)`，含 `(str, unicode)` Py2 兼容 | `renpy` |
| P2 RenPy 7/Python2 unicode | 静态已修（`_gtbox_string_types=(str,unicode)` fallback `(str,)`）；仍无 Ren'Py 7 实机验证 | `renpy` |
| P2 Unity 噪声误删 | 上轮样例已保留；剩余 `Save/Load`、`OK/Cancel`、`Press X`、`Plan B` 等误删（发现5） | `unity` |
| P2 XUnityBackendServer 队列无界 | 已修：600 hit+600 miss 后两队列均 512，drain 各 512（`evidence_r10.txt`） | `xunityserver` |
| P2 Electron 模板常量折叠 HTML 属性误折/实体双解 | 属性误折已修；注释旧赋值误折+跨行漏折+实体双解仍在（发现4） | `electron` |
| P2 GodotRunCopy 旁置复制无限制 | 未修（发现7） | 代码走查 |
| Godot `Excluded` 旧问题 | 已修：`allGroups`/`i18nSegs` 均 `!s.Excluded`，stats 增加 `ExcludedFilled/ExcludedUnsafeFilled` 并从未填数扣除；新增 SelfTest.GodotStats 断言较完整（本轮未跑完整 App selftest，只读代码走查） | 代码/SelfTest |
| Generic `.md` 冗余 | 已修：Extensions 去掉 `.md`，文档/警告同步删除 | diff |

## M9/M10 实验代码补充核对（未运行真实游戏）

- `tools/compat-godot-native/verify_bucket.py` 新桶 `godot_4_7_0_justan_x64`：sha256/file_size/image_size 与 `bridge.cpp` 的 `kJustan470ImageSize`、exe 名 `JustanNPC_0.2.exe`、入口 RVA `0x188d1c0`、14B prologue `415741565756534883ec404889cb` 一致；`verify_bucket.py` UTF-8 无 cookie 可被 Python3 正常执行，无参数打印用法退出2。
- `controller.py`：`bucket=="godot_4_7_0_justan_x64"` 自动选 `--early-inject`，其他桶仍 `--suspended-inject`；现有 `test_controller` 10/10 通过（FakePopen，不启动真实游戏）。M8 health 的 `target_alive` 在 injector 无报告退出且 rc!=None 时仍探测目标存活（测试覆盖）。
- `bridge.cpp`：`kHookCount=10`；`g_hooks[9]` Justan Label RVA/序言同 verify；g_hook_page 4096 字节按 0x100×i 分配到 i=9 偏移 0x900 仍够；`emit_hook_stats` 27 个格式符与 27 个参数逐项对齐（含新增 `justan_label_set_text_calls` 与 `g_hooks[9].calls`）；`injector.cpp` `hook_names[10]`/`flags>=10` 同步；新桶只装 Label 钩子 `g_hooks[9]`，未改旧桶安装分支。
- `injector.cpp` `maybe_reload_maps` L230-234：空/纯注释 watcher 文件使 reload 失败并保留旧表（M8 设计）；启动时仍允许空表。未发现新确定 bug。
- `RuntimeHostView.xaml.cs`（旧页签宿主）没有挂 BootSyncShim，但 Shell XAML L2060 明确“旧 RuntimeHostView 已无生产入口”，实际生产入口 `MainViewModel.Runtime.cs` 使用 `RuntimeHostWindow`，故不列为漏挂。

## 判定

- **Verdict: 先修 1、2（或至少收窄/文档限制）再发下一版；3–7 排入后续修复/补行为测试。**
- **P1 已即时消息 lead**（05:27/13:54 前后两条：发现1、2）。其余为 P2 或静态风险。
- 风险说明：发现1的“插件被误同步后 responseType/timeout 抛错”在 Chromium/Edge 已验证 setter 行为，但未在真实带此类插件的 MV 游戏上跑；XUnity 真实 `\\` 约定未联网/未实机核对；GodotRunCopy 大目录复制未实测；未运行完整 App selftest（避免改真实数据/与其他 agent 抢构建，复用 Debug Core DLL 13:17 编译产物）；未审 1.87.32 纯文档/证据/工具脚本以外的发布资产。
