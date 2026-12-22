# ntragent（RPG Maker MV）内置 WebView2 宿主黑屏 P0 修复报告

- 日期：2026-12-22
- 基线：HEAD `e73a322`（1.87.30）
- 样本：`library5\games\ntragent`（全員寝取2-NTRエージェント Ver26.08.21，MV，官方中文隔离副本）
- 结论：根因是 **MV 启动数据异步加载与 Hakubox_Translate 100ms 定时回调的竞态**；在 GTBox 用本地 HTTP 加载 `www` 时，竞态输掉 → 插件读 `$dataSystem.gameTitle` 抛 TypeError → MV `SceneManager.onError` 调 `stop()` 永久停主循环 → 黑屏并绘制错误文字。已用仅 MV 的文档级最小垫片修复，隔离构建 A/B 真机验证通过。

## 1. 根因与证据

### 1.1 样本与数据本身正常
- `www/data/System.json`：17,881 字节，无 BOM，Python 严格 `json.loads` 成功，57 个键；`gameTitle` 非空。
- MV 启动的 14 个 data JSON（Actors/Classes/Skills/Items/Weapons/Armors/Enemies/Troops/States/Animations/Tilesets/CommonEvents/System/MapInfos）全部严格校验通过。
- `Hakubox-Translate-zh-CN.json` = `{}`（2 字节），不是损坏 JSON。

### 1.2 隔离 Debug 复现（同一构建、同一副本、同配置）
工具：`tools\compat-ntragent\run-probe.ps1`（只用隔离 DATA/APPDATA/TEMP/WebView2 UDF 与隔离 GTBox Debug 副本）。
- **run `diag1`（冷启动，黑屏复现）**
  - Trace：`tools\compat-ntragent\runs\diag1\evidence\hosttrace.live.txt`
  - `[08:25:39.503] 导航完成 success=True`
  - `[08:25:39.610] [console] ... "Uncaught TypeError: Cannot read properties of null (reading 'gameTitle')"`，stack 为 `SceneManager.onError (rpg_managers.js:1922)`；下一条 log 明确指向 `http://127.0.0.1:37805/js/plugins/Hakubox_Translate.js` 行 `279`（导航完成后仅 **107ms**）。
  - 同一 Trace 后续：`延迟结束，准备注入` → `InjectAsync 进入，词典 0` → `作弊脚本返回：null` → `读取注入回执失败：页面没有返回注入状态`（游戏循环已被 onError 停掉，GTBox 注入还没开始）。
  - OCR（截图 `tools\compat-ntragent\runs\diag1\evidence\shot-03.png`，t+9.3s）：
    `0 全 員 寝 取 2 ． NTR 工 一 丿 工 冫 卜 Ver26 。 0 21 Error Uncaught TypeError: Cannot read properties of null (read ing 'gameTitle')`
    与 H 安装版黑屏错误完全一致。
- **run `diag2`（紧接着的 warm 启动，同一隔离 Debug exe 与同一副本）**
  - 无任何 `Uncaught TypeError` / `Hakubox_Translate.js` 控制台错误；
  - OCR（`tools\compat-ntragent\runs\diag2\evidence\shot-04.png`，t+11.7s）：
    `全 員 寝 又 2 ． NTR 工 一 工 冫 卜 Ver26 。 0 21 开 始 游 戏 继 续 游 戏 设 置`
  - 说明非样本损坏、非必现，是时序竞态。

### 1.3 启动时序探针（隔离实验构建，仅测试用，不在主工作区）
- 探针：`WebViewMvBootProbe`（实验 worktree 临时加入）记录 `XMLHttpRequest`、`window.$dataSystem` setter 与 window error。
- **Baseline（`GTBOX_HOSTTEST_MVBOOTFIX=0`，warm 恰好没翻车），run `ab-base3`**
  - `tools\compat-ntragent\runs\ab-base3\evidence\hosttrace.live.txt` 内 `GTBOOT T15`：
    - `data/Actors.json`…`data/System.json` 全部为并发异步 XHR，`t0=3294..3297ms`，耗时 28–109ms；`System.json` 是第 13 个请求。
    - `$dataSystem` 置 `object` 的时刻 = **3382ms**（DataManager XHR 开始后约 85–88ms）。
    - `ConfigManager.load()` 紧随 `DataManager.loadDatabase()`（3294ms 发起）之后，Hakubox `applyData→setLanguage→loadLocalTranslateFile→setTimeout(100ms)` 的回调按推算约在 **3394ms**，与 System 就绪仅约 **12ms** 余量（warm 才没翻车；冷启动、HTTP 并发 6 连接上限 + 短连接下 System 稍慢即触发 `diag1`）。
    - `errors=[]`。
- **Fix 组（`GTBOX_HOSTTEST_MVBOOTFIX=1` + 探针），run `ab-fix1`**
  - `tools\compat-ntragent\runs\ab-fix1\evidence\hosttrace.live.txt` 内 `GTBOOT T15`：
    - 14 个启动 DB 逐个同步完成：`t0=2875ms` 起至 `2999ms`（每个 5–35ms，总耗时约 124ms）；
    - `$dataSystem` 置 `object` = **2995ms**，发生在 `DataManager.loadDatabase()` 返回之前、远早于 `ConfigManager.load()` 的 100ms 回调；
    - `errors=[]`，OCR 到完整中文主菜单。

### 1.4 机制链
1. `Scene_Boot.create()`（`www/js/rpg_scenes.js`）：`DataManager.loadDatabase()`（14 个并发异步 XHR），紧接着 `ConfigManager.load()`。
2. `ConfigManager.load()` 同步完成 → `ConfigManager.applyData→translateModule.setLanguage→loadLocalTranslateFile`，经 `setTimeout(...,100)` 回调执行 `document.title = translateModule.getText($dataSystem.gameTitle)`（`www/js/plugins/Hakubox_Translate.js:279`）。
3. GTBox 内置宿主用本地 HTTP（`LocalHttpServer`，`Connection: close`、Chromium 单 host 6 并发）替代 NW.js 的本地文件访问；`System.json` 排第 13 个，冷启动/负载下晚于上述 100ms 回调才解析赋值 → `$dataSystem` 为 null → TypeError。
4. 该异常从计时器抛出成为全局 `window error` → `SceneManager.onError`（`rpg_managers.js:1922`）→ `this.stop()` 永久停止 `requestAnimationFrame` 主循环 + `Graphics.printError('Error', e.message)` 画出错误文字 → **黑屏 20 色 + 永久 TypeError 画面**，即使 System.json 之后才到也无法恢复。

## 2. 最小修复（主工作区已落盘）

### `src/GTBox.Core/Runtime/MvMzInjector.cs`
新增常量 `WebViewMvBootSyncShim`（仅注入 MV 的极简文档级脚本）：
- 包裹 `XMLHttpRequest.prototype.open`；
- 仅当 **调用只传两个参数**（`open('GET', url)`，即 MV `DataManager.loadDataFile` 的原生写法）、方法为 GET、URL 为启动数据库名单
  `Actors|Classes|Skills|Items|Weapons|Armors|Enemies|Troops|States|Animations|Tilesets|CommonEvents|System|MapInfos|Test_*`（`data/X.json`，允许 `./` 前缀）时，把第三个参数强制为 `false`（同步）；
- 地图加载（`data/MapXXX.json`）与插件显式传 `async` 参数的请求完全不碰；带 `?` 查询串的 URL 不匹配（按启动 DB 路径处理）；MZ 不挂接。

### `src/GTBox.App/RuntimeHostWindow.xaml.cs`
在 `InitAsync()` 中，仅当 `_plan.Mode == StaticHttp && _game.EngineId == "mv"` 时：
```csharp
await web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(MvMzInjector.WebViewMvBootSyncShim);
```
在 `Navigate(url)` 之前挂接（文档创建最早时机执行），并沿用本文件已有的失败容错（记录日志、不阻断启动）。

### `src/GTBox.App/SelfTest.Injection.cs`
新增 1 条断言：垫片包含 `XMLHttpRequest.prototype.open`、`args.length < 3`、`args[2] = false`、`System|MapInfos` 且不含地图目录路径。

> 未修改 `RuntimeInjection.cs`、未改游戏任何文件、未改其它引擎/版本、未 commit/push/Release/签名。

## 3. 真机验证（隔离 Debug 构建，`tools\compat-ntragent\bin-wt`）

> 验证环境：从 HEAD `e73a322` 的独立 worktree 构建 Debug，实验版仅比主补丁多一个环境变量控制的诊断探针；生产组不设探针/修复环境变量，默认启用修复。所有运行使用独立 `tools\compat-ntragent\runs\<tag>` DATA/APPDATA/TEMP/WebView2 UDF，只读隔离游戏副本，不触碰 H 真实数据。

### 3.1 ntragent 修复版（默认修复，无探针变量）
| run | 画面 OCR（末次采样） | 错误 | 关闭宿主（UIA「关闭」） | 本游戏残留进程 | GTBox 余量 |
|---|---|---|---|---|---|
| fix-prod1 | `全 員 寝 又 2 ... 开 始 游 戏 继 续 游 戏 设 置`（t+12.0s） | 无 | 300ms 销毁 | 0 | 0 |
| fix-prod2 | `全 員 寝 又 2 ... 开 始 游 戏 继 续 游 戏 设 置`（t+11.9s） | 无 | 287ms 销毁 | 0 | 0 |
| fix-prod3 | `全 員 寝 又 2 ... 开 始 游 戏 继 续 游 戏 设 置`（t+12.1s） | 无 | 291ms 销毁 | 0 | 0 |

证据目录：`tools\compat-ntragent\runs\fix-prod1..3\evidence\`（`shot-04.png`、`timeline.txt`、`hosttrace.live.txt`）。3/3 到中文标题菜单，无 `gameTitle` TypeError、无 `Hakubox_Translate.js:279` 控制台错误。
说明：OCR 为 `zh-Hans-CN` 引擎，对繁体/日文字形会输出简体或近似字（如「全員寝取2」被识别为「全 員 寝 又 2」），与原始 H/裸启验收一致；关键菜单项「开始游戏/继续游戏/设置」稳定可读。

### 3.2 回归样本（同一修复版，隔离运行）
| run | 引擎/样本 | OCR（末次） | 关闭 | 残留 |
|---|---|---|---|---|
| reg-nursery | MV `triage\games\mv-nursery` | `SKNursery ... 新 游 戏 继 续 游 戏 回 想`（标题菜单） | 187ms 销毁 | 0 |
| reg-mogitate | MZ `triage\games\mz-mogitate` | `mz•mogitate`（标题） | 287ms 销毁 | 0 |
| reg-ntrhunter | MZ `triage\games\ntrhunter` | `ntrhunter NTR STUDIOS`（标题） | 217ms 销毁 | 0 |

证据：`tools\compat-ntragent\runs\reg-nursery|reg-mogitate|reg-ntrhunter\evidence\`（`timeline.txt`、`shot-*.png`）。MZ 分支根本未挂接新垫片；MV nursery 同走垫片后仍正常进标题。

### 3.3 主工作区构建 / selftest
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug`：**成功**，0 错误，50 警告；产物 `GTBox.dll` 09:02:44、`GTBox.Core.dll` 09:02:13（含主工作区其它 agent 当前改动）。
- 全量 `GTBox.exe --selftest`（隔离 `GTBOX_DATA_DIR`/APPDATA/TEMP）：**240s 内未完成，被终止（exit 1），无 stdout/selftest.log，本轮未取得通过数**；未确认是否与并行改动或全量自测耗时有关。
- 新增的 `SelfTest.Injection.cs` 断言已编译进主工作区 Debug；**尚未观察到该断言在 selftest 中执行通过**。建议集成轮在无并行构建时重跑全量 selftest 并确认。

## 4. 未验证项 / 风险
1. **未在 H 安装版真实 GUI 上验证本补丁**（H1.87.30 为旧构建；验证使用同源 HEAD 的隔离 Debug 构建）。
2. 完整 selftest 未跑完（见 3.3），需集成轮补跑；未做 Release/安装包验证。
3. 未做深入游戏流程（新游戏/读档/存档桥/翻译命中）验证；仅验证到标题菜单与关闭残留。
4. 垫片仅同步 MV 启动数据库（两参数 `open`）；若其它 MV 插件用显式三参/不同路径绕过，不受影响也不保证其时序；该取舍是刻意保持最小的安全边界。
5. `tools\compat-ntragent\` 下保留了复现脚本、隔离实验 `bin-debug`/`bin-wt` 与各轮 `runs\` 证据；均为临时/证据文件，不纳入版本提交（未 commit）。

## 5. 复现/验收命令
```powershell
# 隔离 Debug 探测（参数化 exe/game root）；默认修复版用 bin-wt，原始行为用 bin-debug
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-ntragent\run-probe.ps1 `
  -Exe E:\Downloads\DeepSeek\GTBox\tools\compat-ntragent\bin-wt\GTBox.exe -Tag fix-check -ObserveSec 11

# 基线对照：原始 bin-debug + 冷启动多次可见间歇黑屏/TypeError（Trace 在 runs\<tag>\evidence\hosttrace.live.txt）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-ntragent\run-probe.ps1 `
  -Exe E:\Downloads\DeepSeek\GTBox\tools\compat-ntragent\bin-debug\GTBox.exe -Tag base-check -ObserveSec 11
```
