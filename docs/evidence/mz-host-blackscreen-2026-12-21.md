# MZ 内置宿主启动黑屏根因与修复（Mogitate Bearing Fruit v1.01）

- 日期：2026-12-21（隔离真机复跑 09:00–09:36；本机 Windows）
- 任务：`task-83`（承接 `game-compat-triage-2026-12-21.md` §2.3，H1.87.21 两次内置宿主均黑屏）
- 样本（隔离副本）：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\games\mz-mogitate\`
- 基线：主工作副本 `E:\Downloads\DeepSeek\GTBox` HEAD `21a1875`（v1.87.21）源码；已安装对比用 `triage\app\GTBox.exe`（1.87.21+579de75）
- 约束：不碰游戏原件、H 真实数据、其它 agent 未提交改动；不联网、不改版本、不 commit/push/Release/签名

## 1. 结论

**根因是焦点丢失导致 RMMZ 主动暂停场景更新，不是 WebView2 加载失败、JS 异常、WebGL/Canvas 渲染坏、GPU 或静态服务/MIME/路径问题。**

宿主在 `Loaded` 时创建并 `Show()` 独立的「GTBox 覆盖层」悬浮球窗口（`ConstructivistHostOverlayWindow`，无边框、`Topmost=true`，默认 `ShowActivated=true`）。它抢走宿主窗口的前台/键盘焦点；游戏 WebView2 从未获得键盘焦点，`document.hasFocus()` 恒为 `false`。RMMZ 1.9 的 `SceneManager.isGameActive()` 直接返回 `window.top.document.hasFocus()`，而 `SceneManager.updateScene()` 仅在 `isGameActive()` 为真时调用 `_scene.update()`。于是：

- Effekseer WASM 初始化、资源加载、场景切换框架本身都正常；
- `Scene_Boot → Scene_SplashScreen` 能走到，但 Splash 场景的淡入/计时 `update()` 永远不执行（停在 `fadeOpacity=255`、`wait=0`），画布呈纯黑；
- 引擎 tick / `frameCount` 仍以约 60fps 增长、WebGL renderer 正常重绘同一张全黑帧，所以日志看似“一切正常”、截图稳定为全黑。

修复仅两处、共 32 行新增：`RuntimeHostWindow` 的悬浮球 `ShowActivated=false`，并在 CoreWebView2 就绪后及导航完成后把键盘焦点交给游戏 WebView；`RuntimeHostView`（页签内嵌宿主）同步补提交后/导航完成时聚焦。修复后同一隔离样本在宿主内进入 `Scene_Title`，截图亮度/颜色数恢复、OCR 识别出标题与菜单项，关闭宿主无残留。

## 2. 修前复现与根因证据

### 2.1 Release 基线（带 Trace，仍黑屏 2/2）

独立数据：`triage\data\mz-mogitate-mzdiag-baseline1`；证据：`tools/compat-mz/evidence/before-release-trace/`（另两次原始 triage `gui`/`gui2` 同样是 meanLuma 9.39 / darkRatio 0.9395 / 37 色）。

- 宿主画面（点击后观察 31.47s，`t+31.2s` 截图）：`meanLuma=9.39`、`stdLuma=42.73`、`darkRatio=0.9395`、`nearWhiteRatio=0`、`distinctColors=37`；OCR 仅 `Mogitate Bearing Fruit v 1 刀 1`（宿主标题）。
- 宿主 Trace（`.live`）：
  - `09:00:24.309 导航开始` → `09:00:33.503 导航完成 success=True`（首次加载约 9.2s，含 Effekseer WASM）；
  - 仅有一条 `log entry level=error source=violation`：`Permissions policy violation: unload is not allowed in this document.`，调用栈来自 `SceneManager.setupEventHandlers`（只是 Chromium 对 `unload` 监听的策略提示，不是脚本异常/崩溃）；
  - `09:00:37.158 [console]` `UTA_CommonSaveMZ.js: CommonSave.load: completed to load common save.`；
  - 无 `Runtime.exceptionThrown`、无 `errorPrinter`、无导航失败/资源加载失败；之后页面静默。
- 重要排除项：基线环境无翻译项目（词典 0 条），所以宿主 `InjectCheatsAsync` 得到 `null` 是**空词典下作弊脚本未安装**的独立现象，不是黑屏原因；黑屏在无任何注入脚本运行时即出现，且黑屏样本的 `03-running-snapshot.json` 中 `gameProcs=[]`（没有启动外部 Game.exe）。

![修前 Release 宿主截图（全黑）](../../tools/compat-mz/evidence/before-release-trace/03-host.png)

### 2.2 隔离 Debug 的 2s 页面状态诊断（证实焦点→暂停）

为定位，从 HEAD 导出隔离源码到 `triage\work-mz`（不污染主工作副本 bin/obj），临时加入 `GTBOX_MZ_DIAG=1` 诊断：每 2s 用 `ExecuteScriptAsync` 读 `document.hasFocus()`、`SceneManager.isGameActive()`、当前 Scene、`frameCount`、`fadeOpacity/waitTime`、renderer、canvas 尺寸、`#errorPrinter`，并订阅 CDP `Runtime.exceptionThrown`。诊断循环只在隔离构建中，**最终补丁不含诊断代码**。

修前诊断（`triage\evidence\mz-mogitate\mzdiag-debug3`，归档于 `evidence/before-debug-diagnostic/`）：

| 诊断时刻（导航完成后） | focus | activeGame | frameCount | scene | fade / wait | 说明 |
|---|---|---|---|---|---|---|
| +2.49s | `false` | `false` | 65 | `Scene_Boot` | 0 / — | 加载完成，即将切 Splash |
| +4.49s | `false` | `false` | 98 | `Scene_SplashScreen` | `255 / 0` | 已进 Splash，但 update 不再执行 |
| +24.51s | `false` | `false` | 1300 | `Scene_SplashScreen` | `255 / 0` | 10 秒后仍同一冻结帧 |
| +32.52s | `false` | `false` | 1780 | `Scene_SplashScreen` | `255 / 0` | 直到关闭前状态不变 |

同时：`renderer=1`（WebGL）、`cn=816, ch=624`、`css width:816px;height:624px`、标题 `春花结实好时光 v1.01`、`err=""`、无任何 `Runtime.exceptionThrown`；运行快照 `foreground=0x4E084A` 正是「GTBox 覆盖层」，而宿主窗口为 `0x10E0810`、主窗 `0x570988`。整窗指标仍是 `meanLuma=9.39 / darkRatio=.9395 / 37 色`，OCR 仅宿主标题。

RMMZ 侧对应代码（样本 `js/rmmz_managers.js`，行号 2143–2161）：

```js
SceneManager.updateScene = function() {
    if (this._scene) {
        if (this._scene.isStarted()) {
            if (this.isGameActive()) {
                this._scene.update();
            }
        } else if (this._scene.isReady()) { /* … start … */ }
    }
};
SceneManager.isGameActive = function() {
    // [Note] We use "window.top" to support an iframe.
    try { return window.top.document.hasFocus(); }
    catch (e) { return true; }
};
```

`js/rmmz_core.js` 的 `Graphics._onTick`（约 808 行）仍每帧调用 tick handler 并 `_app.render()`，`SceneManager.updateMain` 也仍执行 `updateFrameCount → updateInputData → updateEffekseer → changeScene → updateScene`；只有 `_scene.update()` 被 `isGameActive()===false` 跳过。因此“帧计数正常增长但场景永远停帧”与代码完全一致。

宿主侧对应代码（修前 `RuntimeHostWindow.xaml.cs`）：`Loaded` 调度 `EnsureOverlay()` → `_overlay.Show()`（默认激活且 `Topmost=true`）→ 之后 CoreWebView2 初始化/导航，全程没有任何 `web.Focus()`；于是前台停留在悬浮球，WebView2 文档无焦点。MV/Twine 不走 RMMZ 的 `isGameActive` 暂停门控，所以它们的画面仍正常。

![修前 Debug 宿主截图（同样全黑）](../../tools/compat-mz/evidence/before-debug-diagnostic/03-host.png)

## 3. 最小修复

工作副本实际改动仅以下两个文件（`git diff --stat`：+32 行，0 删除；未改 Core/Injector/Planner/TranslationPrep）：

1. `src/GTBox.App/RuntimeHostWindow.xaml.cs`
   - `EnsureOverlay()`：在 `_overlay.Show()` 之前设置 `_overlay.ShowActivated = false;`（L150），悬浮球不再抢前台；仍正常显示/跟随宿主，后续点击仍可交互。
   - 新增 `FocusGameWebView(bool activateHost)`（L166–178）：仅当宿主激活时 `web.Focus()`；初始化阶段必要时 `Activate()` 宿主后聚焦。
   - `EnsureCoreWebView2Async` 完成后以 `DispatcherPriority.Input` 调用 `FocusGameWebView(true)`（L624–625）；每次 `NavigationCompleted success=True` 时调用 `FocusGameWebView(false)`（L702）作为刷新/重载后的兜底。
2. `src/GTBox.App/RuntimeHostView.xaml.cs`（页签内嵌宿主同源防护）
   - 新增 `FocusGameWebView(AttemptState attempt)`（L248–258），只在 `Window.GetWindow(this).IsActive` 且本代次已提交/仍有效时 `web.Focus()`。
   - `StartAsync` 提交后 `BeginInvoke` 调用（L186）；`NavigationCompleted` 成功后调用（L159）。

没有对游戏文件/插件/静态服务器作修改；没有用强制 `SceneManager.isGameActive=()=>true` 绕过游戏逻辑（那会让真正失焦时也继续跑，改变语义）。修复让 GTBox 不再在启动时抢走游戏焦点，符合 RMMZ“窗口有焦点才更新场景”的设计。

## 4. 修复后验收（真实 GUI，隔离数据）

### 4.1 诊断版验证焦点链（`mzdiag-fix1`）

同一样本、同样 `GTBOX_MZ_DIAG=1`：

- 导航完成 +2.03s：`focus=true`、`activeGame=true`、`frameCount=0`、`scene=Scene_Boot`、`next=Scene_SplashScreen`；
- +4.03s：`focus=true`、`activeGame=true`、`frame=120`、`scene=Scene_SplashScreen`、`fade=0`、`wait=1`、`splash=img/system/960x720.png`（Splash 正常执行）；
- +6.03s：`focus=true`、`activeGame=true`、`frame=235`、`scene=Scene_Title`，之后直到 +32.07s 持续 `Scene_Title`、帧计数递增（1797）；
- 快照 `foreground=0x9706BE` 为「GTBox · Mogitate Bearing Fruit v1.01」宿主窗口（不再是覆盖层 `0x550A22`）；
- 宿主截图：`meanLuma=92.92`、`darkRatio=0.4796`、`distinctColors=1110`，OCR 识别出 `Mogitate Bearing Fruit v 1 刀 1 重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我`。

### 4.2 最终补丁无诊断构建验收（`mzfix-final1`）

把主工作副本最终两文件复制回 `triage\work-mz` 覆盖诊断版后重新 `dotnet build -c Debug`（0 错误），用 `tools\compat-mz\run-gui.ps1` 无 `GTBOX_MZ_DIAG`/无 `GTBOX_HOSTTEST_SHOT` 复跑。隔离数据：`triage\data\mz-mogitate-mzfix-final1`；证据：`tools/compat-mz/evidence/after-final/`。

| 指标 | 修前 Release（`mzdiag-baseline1`） | 最终补丁 Debug（`mzfix-final1`） |
|---|---|---|
| 观察时长（点击后） | 31.47s，仍黑 | **36.46s（≥25s），已显示标题** |
| meanLuma（整窗，0–255） | 9.39 | **92.97** |
| darkRatio | 0.9395 | **0.4796** |
| distinctColors | 37 | **1112** |
| OCR 文本 | 仅 `Mogitate Bearing Fruit v 1 刀 1` | `Mogitate Bearing Fruit v 1 刀 1 重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我`（标题 + 重新开始/继续游戏/选项/回想模式/阅读我） |
| 宿主前台状态 | 覆盖层 `0x4E084A`，宿主 `0x10E0810` | 宿主 `0x27094A`（见快照） |
| 关闭宿主（UIA 关闭） | `hostGoneMs=293`，`mainForegroundMs=317` | **`hostGoneMs=222`，`mainForegroundMs=259`** |
| 回主窗/残留 | `returnedToMain=true`，hostAlive=0，gameProcs 0 | **`returnedToMain=true`，`hostStillAlive=[]`，`aliveGamePidsAfter=[]`，主窗按钮 18** |

最终截图与 OCR：

![最终补丁后宿主截图（标题与菜单可见）](../../tools/compat-mz/evidence/after-final/03-host.png)

```text
ENGINE=zh-Hans-CN
TEXT=Mogitate Bearing Fruit v 1 刀 1 重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我
BOX  853 477  94 23 重 新 开 始
BOX  853 521  94 23 继 续 游 戏
BOX  877 565  46 23 选 项
BOX  854 609  93 22 回 想 模 式
BOX  866 653  70 23 阅 读 我
```

### 4.3 回归：MV 与 Twine 同路径不回归

均使用最终补丁的同一隔离 Debug 可执行文件、独立数据目录、`run-gui.ps1 -CloseMode host`；证据在 `tools/compat-mz/evidence/regression-mv/`、`regression-twine/`。

| 样本 | 引擎/路径 | 观察时长 | meanLuma / darkRatio / 颜色数 | OCR/画面 | 关闭与回主窗 |
|---|---|---|---|---|---|
| A Nursery Tale Story（`mv-nursery`） | MV / StaticHttp 内置宿主 | 21.94s | 65.83 / 0.1399 / 703 | OCR 含 `Nursery Tale Story`、`新游戏 继续游戏 回想…`；画面正常 | `hostGoneMs=186`、`mainForegroundMs=206`、`returnedToMain=true`、无残留 |
| Ashfall RPG v0.6.4（`twine-ashfall`） | Twine / WebFile 内置宿主 | 18.18s | 43.40 / 0.0065 / 302 | OCR 453 字符，含 `ASHFALL RPG` 内容提示与 `I AM 18 OR OLDER...` 按钮；画面正常 | `hostGoneMs=156`、`mainForegroundMs=177`、`returnedToMain=true`、无残留 |

对比 triage 原值：MV 修前 meanLuma 65.73（本次 65.83）、Twine 43.2（本次 43.40），无回归。覆盖层窗口仍出现并可见（`GTBox 覆盖层` 记录在各 timeline）。

### 4.4 selftest

最终补丁 Debug 构建运行 `GTBox.exe --selftest`（隔离 `GTBOX_DATA_DIR=triage\data\mz-selftest-final`、隔离 APPDATA/LOCALAPPDATA/TMP），退出码 0：

```text
结果：通过 1401 / 1401  ✔ 全部通过
· 已清理本次自测新建的 12 个项目文件
```

日志归档：`tools/compat-mz/evidence/selftest-1401.log`（159,681 字节）。

## 5. 工具与证据

- `tools\compat-mz\run-gui.ps1`：从 `tools\compat-triage\test-gui.ps1` 复制并只修正 `-AppExe` 被 `dot-source common.ps1` 覆盖的问题（原脚本此前即使传 `-AppExe` 仍启动 `triage\app\GTBox.exe`）；窗口/OCR/关闭验证逻辑未改。
- `tools\compat-mz\collect-evidence.ps1`：一键归档以下证据；`tools\compat-mz\README.md` 说明复跑命令与诊断口径。
- `tools\compat-mz\evidence\`：`before-release-trace/`、`before-debug-diagnostic/`、`after-debug-diagnostic/`、`after-final/`、`regression-mv/`、`regression-twine/`、`selftest-1401.log`。每组含截图、OCR、`result.json`（像素/关闭指标/窗口快照）、`timeline.txt`，前后诊断组另含 `.live` Trace。
- 完整原始运行证据仍在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\evidence\`；隔离源码工作目录 `triage\work-mz\`（HEAD 导出 + 最终补丁，仅用于构建/验证）。

复跑（最终补丁 Debug）：

```powershell
$exe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\work-mz\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz\run-gui.ps1 -Key mz-mogitate -Tag mzfix-final1 -WaitSec 42 -ObserveSec 32 -CloseMode host -AppExe $exe
```

## 6. 限制与未覆盖

- 本次验收对象是 HEAD 源码 + 最终补丁的隔离 Debug 构建（与 selftest 同配置），不是发布用的 Release/单文件/1.87.22 安装包；按要求未执行 publish/签名/版本号更新/commit/push，发布包复验由主代理统一构建后进行。
- 纯文本模型未做人工目视判断，画面结论基于真机窗口截图统计、Windows OCR、WebView2 页面诊断状态与前台 HWND 对照；前后截图已随证据归档。
- `RuntimeHostView`（页签内嵌宿主）补丁与主副本一同编译通过，但本次真实 GUI 复跑主路径是独立 `RuntimeHostWindow`（triage「注入运行」路径）；页签路径未单独真机跑 UI，只在同一代码模式上补齐，建议发布前如有入口再点验一次。
- 已确证并修复的是“启动后初始焦点被悬浮覆盖层抢走”。按 RMMZ 设计，用户主动点击其它窗口/悬浮球后游戏会暂停；点击游戏画面重新获得焦点后应恢复，本次未对“点击恢复”单独做自动化复跑。
- 只实测一个 MZ 样本（极重插件/加密资源/多张 Splash）与原有 MV、Twine 回归样本；其它 MZ 插件组合未逐一测试。
