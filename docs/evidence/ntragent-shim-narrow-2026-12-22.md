# ntragent WebViewMvBootSyncShim 收窄（P1 修复）报告

- 日期：2026-12-22
- 基线：HEAD `a33dc0e`（1.87.32，含 1.87.31 引入的 MV 启动同步垫片）
- 任务：task-147（P1，ponytail-review Round10 发现）
- 结论：垫片已从「所有两参 GET 启动 DB 永久同步」收窄为「仅 `DataManager.loadDataFile` 调用栈 + 启动 DB 白名单 + 每个 URL 仅首次」三层保护；Node 假 XHR 25/25、真实 Edge Chromium 16/16、隔离 Debug 真机 ntragent 3/3 中文主菜单 + MV/MZ 回归、全量 selftest 1476/1476 全通过。

## 1. 原问题（P1）
旧 `WebViewMvBootSyncShim` 对任何 `args.length < 3` 的 GET `data/(Actors|...|System|MapInfos|Test_*).json` 都把第三参改 `false`（同步）且永久生效。
真实 Edge 实测：同步 XHR 之后设置 `responseType='json'` 或 `timeout=1000` 抛 `InvalidAccessError: The response type cannot be changed for synchronous requests made from a document`；非 DataManager 栈的插件两参读取同 URL 会被错误同步，可能阻塞主线程/崩溃。

## 2. 修复内容（主工作区已落盘，未 commit）
### `src/GTBox.Core/Runtime/MvMzInjector.cs` — `WebViewMvBootSyncShim`
三层保护，全部满足才同步：
1. **基础边界**：`args.length < 3`（仅两参 `open`）、`GET`、URL 去掉 `?` 与 `./` 前缀后匹配启动 DB 正则（Actors/Classes/Skills/Items/Weapons/Armors/Enemies/Troops/States/Animations/Tilesets/CommonEvents/System/MapInfos/Test_*，地图不在内）。
2. **调用栈**：`new Error().stack` 必须精确匹配 V8 帧 `/(?:^|\n)\s*at\s+(?:async\s+)?DataManager\.loadDataFile\s*\(/`（非子串匹配，避免 `loadDataFileXxx` 误命中；取栈失败则不同步）。
3. **每个 URL 仅首次**：`syncedOnce[key]`（key=规范化 URL 小写，去 `./` 与 query）；首次同步后该 URL 的所有后续请求（含再次从 DataManager 栈发起）保持异步。
4. 额外幂等守卫：`window.__gtboxMvBootSyncInstalled` 防止脚本重复安装导致内层包装二次同步。
5. 其它：`window.top !== window` 直接返回；加 `shortcut:` 注释说明依赖 V8 `Error.stack` 帧名（若游戏覆盖 `Error.stackTraceLimit/prepareStackTrace` 则退回安全异步）。

### `src/GTBox.App/SelfTest.Injection.cs`
现有 shim 断言更新为：含 `args.length < 3`、`args[2] = false`、`XMLHttpRequest.prototype.open`、`System|MapInfos`、`new Error()).stack`、`DataManager\.loadDataFile`、`syncedOnce`、`__gtboxMvBootSyncInstalled` 且不含地图路径。

### `src/GTBox.App/RuntimeHostWindow.xaml.cs`
无需改动：挂接仍仅在 `_plan.Mode == StaticHttp && _game.EngineId == "mv"` 时执行（第 671-685 行附近），MZ 一律不注入该 shim。

## 3. 测试与证据

### 3.1 Node V8 假 XHR（25/25 PASS）
脚本：`tools\compat-ntragent\shim-narrow-node-test.js`（直接从 `MvMzInjector.cs` 抽取实际 `WebViewMvBootSyncShim` 执行）
结果日志：`tools\compat-ntragent\runs\shim-narrow-node\result.txt`
覆盖：
- DataManager.loadDataFile 栈两参 GET：`data/System.json`、`./data/Actors.json?t=1`、`/data/MapInfos.json`、`Test_Event.json` 首次同步；
- 同一 URL 第二次（含 `./`/query 规范化后）保持异步；
- 非 loadDataFile 栈两参同 URL 保持异步，且不占用该 URL 的首次同步；
- 显式 `async=true`、三参 `undefined`、POST、完整 URL、`../`、`#frag`、非白名单、地图 `Map001.json` 不碰；
- iframe(top!==window) 不安装/不同步；重复安装幂等（首次同步、第二次异步）；`Error.stackTraceLimit=0` 无栈时不同步。

### 3.2 真实 Edge Chromium headless（16/16 PASS）
脚本：`tools\compat-ntragent\shim-narrow-edge-test.py`（隔离 Edge profile `runs\shim-narrow-edge\edge-profile`，本地 127.0.0.1 临时 HTTP，仅测试 GET/POST JSON）
结果：`tools\compat-ntragent\runs\shim-narrow-edge\result.json`、`edge-stderr.txt`
关键结果：
- **a1-a4**：`DataManager.loadDataFile` 栈两参 GET `data/System.json` / `data/Actors.json` 首次被改为同步：raw args `[GET,url,false]`；同步 XHR 设 `responseType='json'` 抛 `InvalidAccessError`；`send()` 返回时 `readyState=4/status=200` 且 System 已可解析（`gameTitle=全員寝取2`）。
- **b1-b2**：非 `DataManager.loadDataFile` 栈两参 GET 同 URL `data/System.json` 保持异步（raw args 仅两参）；`responseType='json'`、`timeout=1000` 设置成功不抛，send 立即返回时 `readyState!==4`，随后 load 正常。
- **c1-c2**：同 URL `data/Actors.json` 第二次从 DataManager.loadDataFile 栈调用仍保持异步，`responseType='json'/timeout=1000` 不抛、正常异步加载。
- **d1**：DataManager 栈显式 `async=true`（Tilesets.json）不碰，`responseType='json'/timeout=1000` 正常异步。
- **d2（真实浏览器语义发现）**：三参 `open('GET',url,undefined)` 在真实 Edge 原生就被当成同步（不装 shim 的对照 XHR 同样抛 `InvalidAccessError`）；shim 原样传递 `[GET,url,undefined]`、不修改第三参，与原生行为一致，不是垫片回归。任务要求的「显式 async 第三参」对应 `async=true`，见 d1。
- **d3-d7**：DataManager 栈 POST、地图 `data/Map001.json`、非白名单 `data/custom.json`、完整 URL、`../data/System.json` 均不碰（两参异步 / POST 无同步）。
- **e1**：iframe（top!==window）不安装不同步（父页收到 frame 的 raw args 为 `[GET,data/System.json]` 两参）。

### 3.3 真机隔离 Debug（主工作区构建，复制的隔离 `bin-debug`）
主工作区 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug`：**成功，0 错误，50 警告**（GTBox.dll 14:30:14 / GTBox.Core.dll 14:29:40）。运行脚本 `tools\compat-ntragent\run-probe.ps1`，独立 `runs\<tag>` DATA/APPDATA/TEMP/WebView2 UDF，只读隔离副本。

**ntragent（MV，官方中文）**
| run | 末次/后续 OCR（zh-Hans-CN） | Trace 中 `Uncaught/Hakubox_Translate/gameTitle` 行数 | UIA「关闭」宿主 | 游戏残留 | GTBox 余量 |
|---|---|---|---|---|---|
| narrow-prod1b | `全 員 寝 又 2 ... 开 始 游 戏 继 续 游 戏 设 置`（t+9.4s 至 t+18.0s 多次一致） | 0 | 197ms 销毁 | 0 | 0 |
| narrow-prod2b | `... 开 始 游 戏 继 续 游 戏 设 置`（t+9.5s 至 t+17.9s） | 0 | 299ms 销毁 | 0 | 0 |
| narrow-prod3b | `... 开 始 游 戏 继 续 游 戏 设 置`（t+13.9s、t+16.7s） | 0 | 302ms 销毁 | 0 | 0 |

证据：`tools\compat-ntragent\runs\narrow-prod1b|narrow-prod2b|narrow-prod3b\evidence\`（`shot-*.png`、`hosttrace.live.txt`、`timeline.txt`）。
说明：另首轮 12s 采样 `narrow-prod1..3` 三次也均无任何 TypeError（截图约 1MB 标题画面），其中 prod1 在采样窗口末尾菜单文字未被 OCR 捕获；延长观察后的 `narrow-prod1b..3b` 达到 3/3 完整中文主菜单。

**回归样本（同一收窄 Debug 构建）**
| run | 样本/引擎 | OCR（末次） | 关闭 | 残留 |
|---|---|---|---|---|
| reg-narrow-nursery | MV `triage\games\mv-nursery` | `... 新 游 戏 继 续 游 戏 回 想`（中文标题菜单） | 295ms | 0 |
| reg-narrow-mogitate | MZ `triage\games\mz-mogitate` | `mz•mogitate ...`（标题画面） | 185ms | 0 |
| reg-narrow-ntrhunter | MZ `triage\games\ntrhunter` | `ntrhunter NTR STUDIOS`（标题画面） | 297ms | 0 |

证据：`tools\compat-ntragent\runs\reg-narrow-*\evidence\`。

### 3.4 全量 selftest
- 命令：主工作区 `GTBox.exe --selftest`（独立 `GTBOX_DATA_DIR`/APPDATA/LOCALAPPDATA/TEMP=`tools\compat-ntragent\runs\selftest-narrow`）。
- 结果：**通过 1476 / 1476，全部通过**，耗时 57.7s，exit 0。
- 日志副本：`tools\compat-ntragent\runs\selftest-narrow\selftest.log`；含新增断言：
  `[PASS] MV 启动数据同步垫片：仅 DataManager.loadDataFile 首次启动 DB 的两参 GET 同步`
- 说明：本轮开头一次 240s selftest 超时（疑似并行占用/锁冲突）在无其它 GTBox 进程后重跑正常；最终结果以上述 1476/1476 为准。

## 4. 未验证 / 风险
1. **未在 H1.87.32 已安装 GUI 上直接验证本收窄补丁**：使用主工作区 Debug 隔离构建 + 复制 exe；1.87.33 集成/安装后需以 H 真机复核一次 ntragent 与回归样本。
2. 收窄依赖 V8 `Error.stack` 中精确帧名 `DataManager.loadDataFile`。真实 WebView2 下已由 ntragent 3/3 真机验证通过；若某游戏改写 `Error.prepareStackTrace/stackTraceLimit` 会退回安全异步（不崩但 ntragent 类竞态可能复现），已在代码用 `shortcut:` 注释标明升级条件。
3. 三参 `undefined` 在真实 Edge 原生即同步（非 shim 所致），已通过无 shim 对照确认；shim 原样传递不碰。
4. 未验证深度游戏流程/存档桥/翻译命中与 Release/安装包；本次只做到标题菜单、关闭残留、回归标题与静态/浏览器/单元测试。
5. `tools\compat-ntragent\runs\` 保留测试证据与隔离 profile；`runs\shim-narrow-edge\edge-profile` 等临时目录未纳入版本提交（未 commit）。
