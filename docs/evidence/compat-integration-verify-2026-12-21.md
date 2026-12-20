# GTBox 1.87.21 集成后独立验收报告（2026-12-21）

- 任务：`task-77`（独立验收子智能体 compat-integration-verifier；从 lead 接收）
- 被测可执行文件：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`
  - `ProductVersion = 1.87.21+da48e54c9c970cec5493232a083a7f33da534d35`，`FileVersion = 1.87.21.0`
  - 大小 195,072 B，修改时间 2026-12-21 06:42:25；SHA-256 `737D9DB68FCCA5B1793FB72DEBFE64B318B32B9E4069233212B547B7B54EC53A`
  - 验收期间**未重建、未改产品源码/版本/签名、未 commit/push**；只新增 `tools\compat-verify-20261221\` 与本报告。
- 隔离根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\main-gui-godot\`（均为本次新建的副本/夹具）
- 未触碰 `H:\Game\Other\GTBox`、用户真实数据、`godot\data*` 原有数据与 `godot\work\pone-pristine` 原件；未联网。
- 脚本：`tools\compat-verify-20261221\{prepare-godot-data,capture-hashes,verify-godot-gui,probe-host-log,verify-xunity}.ps1`；原始证据副本在 `tools\compat-verify-20261221\evidence\`。

## 0. 结论总览

| 项 | 结果 | 依据摘要 |
|---|---|---|
| 1a. Godot「注入运行」真实 UIA 点击 → 自动生成安全运行副本（无旧写回确认框） | **PASS** | 两轮点击均未出现任何确认/对话框；点击后 0.6–0.9 s 直接出现宿主 `GTBox · Pone 安全副本验证` |
| 1b. `data\godot-run\661cf…\` 重建且 meta 符合预期 | **PASS** | `BuiltAt=07:01:29 / 07:01:54`；`SafeTextOnly=true, ValuesChanged=381, FilesChanged=6, ChangedPaths=["pone.pck"]`，文件仅 `pone.exe/pone.pck/gtbox-run-copy.json` |
| 1c. 原 exe/pck/隔离项目/原副本未被误改 | **PASS** | 前后 SHA-256 全部相同（见 §1.3）；`runcopy_settings.json` 仅因 GTBox 自身保存设置而变化（预期行为） |
| 1d. 进程指向运行副本 exe，游戏窗口嵌入宿主 | **PASS** | `Win32_Process.ExecutablePath` 与 `Get-Process.Path` 均为 `…\main-gui-godot\data\godot-run\661cf…\pone.exe`，父 PID=GTBox，命令行 `--resolution 1264x711 --windowed`；9.6–9.7 s 嵌入为宿主子窗（`Engine`/`Pone`/1264×711） |
| 1e. 宿主日志/边界提示原文出现「翻译准备：Godot：…安全运行副本…」与 `.gdc` 说明 | **部分未直接取证（见 §1.5）** | 宿主 `LogText` 在默认折叠的 `LeftPanel` 内，WPF UIA（ControlView/RawView）均未暴露；新覆盖层为自绘无 AutomationPeer（展开后 RawView 文本 0 行）。路径/进程/meta/源码链路强证明走的是新分支，但日志原文未直接截图/OCR，不谎报 |
| 1f. 关游戏窗口 → 宿主自动消失、主窗回前台、无残留 | **PASS（第 1 轮）** | WM_CLOSE 游戏窗后：宿主 594 ms 消失、pone 617 ms 退出、前台切回主窗 `0x260A9E`、GTBox 存活、残留 pone=0 |
| 1g. 点宿主「关闭」→ 游戏退出、宿主消失、主窗回前台、无残留 | **PASS（第 2 轮）** | UIA 点击宿主「关闭」：pone 299 ms 退出、宿主 664 ms 消失、前台切回主窗、残留 pone=0 |
| 2. XUnity `Endpoint=CustomTranslate` 落盘 + 回环 Custom 协议命中 | **PASS** | Debug CLI `--cli xunity --install --from <离线> --port 18731` exit 0：新建/旧配置改写两种路径均得 `Endpoint=CustomTranslate`、`[Custom] Url` 与 `[Google] ServiceUrl` 同为 `http://127.0.0.1:18731/`；`xunity-serve` 回环请求返回 `【GT译】Font Material`（命中 1 次），未命中探针 HTTP 503 |
| 3. 游戏内对话气泡中文显示 | **未验证** | 纯文本模型不目视截图；本轮未做画面 OCR/对话点击。数据层此前已证副本 pck 内 JSON 为中文 |
| 4. release-ui-smoke 全量回归 | **未重跑（按任务可省）** | 由主代理运行；本轮仅确认真实 Debug 主界面可启动、卡片/按钮 UIA 正常、版本 1.87.21 |

**发现真实缺陷：0 个。** 说明：日志原文未能通过无障碍读取属于取证限制/可测性改进点，不是功能失败。

---

## 1. Godot GUI 主路径（最重要）

### 1.1 隔离环境与操作
- 复制 `godot\data-runcopy` → `main-gui-godot\data`；删除复制出的 `data\godot-run\*`（旧副本含 1 个游戏目录，强制重建）。`data\projects\661cf2e5d3e0c701fb960fe09d6e1469.project.json` 保留（160,759 B，410 条中 381 条有译文）。
- `data\library.json` 写入单条卡片：`Id=661cf2e5d3e0c701fb960fe09d6e1469`，`ExePath=E:\Downloads\DeepSeek\gtbox-compat-20261221\godot\work\pone-pristine\pone.exe`，`RootDir=…\pone-pristine`，`EngineId=godot`，`EngineName=Godot`，`Title=Pone 安全副本验证`，`TagIds=[]` 等；SHA-256 `0EE21305…614C56`。
- `data\settings.json`：`UpdateAutoCheck=false`、`UpdateFeedUrl=""`、`ProviderId=echo`、`LastGameId/LastHostGameId=661cf…`、`AutoCoverOnLaunch=false`（其余沿用原隔离设置）。
- 启动 Debug GTBox：`GTBOX_DATA_DIR=<main-gui-godot\data>`、`GTBOX_NEWFRONT_PAGE=0`，另将子进程 `APPDATA/LOCALAPPDATA` 指向 `main-gui-godot\runtime\appdata|localappdata`（避免 Godot `user://` 写到真实用户目录）。
- 真实 UIA：`AutomationElement.FromHandle(主窗句柄)` 查找按钮 `注入运行` → `InvokePattern.Invoke()`（`07:01:26.798`、`07:01:52.258` 两次均成功）。主窗按钮实测：`命令面板 Ctrl+K | … | 注入运行 | 开始翻译`，卡片计数 `全部 1 | 已译完 1 | 未翻译 0`。
- 每轮结束后由脚本清理本次启动的 GTBox 进程树；`Get-Process -Name GTBox,pone` 最终为空。

### 1.2 两轮时间线（来自 `evidence\godot-gui-integration\timeline.txt`，均为墙钟本地时间）

**第 1 轮（关闭游戏窗口）**
| 时刻 | 事件 |
|---|---|
| 07:01:26.798 | UIA 点击「注入运行」ok |
| 07:01:27.415 | 可见顶层窗口：主窗 + 宿主 `GTBox · Pone 安全副本验证`（0x270A0A，owner=主窗 0x260A9E）+ 覆盖层 `GTBox 覆盖层`；**没有额外对话框** |
| 07:01:29 | 运行副本 `BuiltAt`（meta 写入） |
| 07:01:30.117 | 新 `pone` 进程启动（PID 27084，GTBox 子进程）；脚本于 07:01:30.931 观测到，路径=运行副本 `…\main-gui-godot\data\godot-run\661cf2e5d3e0c701fb960fe09d6e1469\pone.exe`，命令行 `"…\pone.exe" --resolution 1264x711 --windowed`；标准输出为 `Godot Engine v4.6.stable.official.89cea1439`、OpenGL 设备初始化正常 |
| 07:01:36.523 | 游戏窗嵌入：hwnd=0x1D0BC4，pid=27084(pone)，class=`Engine`，title=`Pone`，visible=true，parent=0x7906BE（宿主 HwndHost），rect 328,195,1264×711；宿主 UIA 文本含 `已嵌入（父窗口 0x7906BE）` |
| 07:01:41.193 | 运行中快照：three visible top-level：主窗、宿主（owner 主窗）、覆盖层（owner 宿主）；meta/哈希落盘 |
| 07:01:45.200 | 向嵌入游戏窗 0x1D0BC4 `PostMessage WM_CLOSE`（模拟用户关游戏） |
| 07:01:45.813 / 45.835 | 宿主窗口消失（594 ms）/ pone 退出（617 ms） |
| 07:01:45.884 | 实际前台窗口 `0x260A9E pid=17628(GTBox) title='GTBox — 游戏翻译工作台'`；随后采样至 ~07:01:49 仍是主窗 |
| 07:01:49.765 | 主窗存在=True 可见=True 最小化=False 前台=True 应用存活=True 残留新 pone=0 |

**第 2 轮（UIA 关闭宿主）**
| 时刻 | 事件 |
|---|---|
| 07:01:52.258 | UIA 再次点击「注入运行」ok |
| 07:01:53.182 | 新宿主 `GTBox · Pone 安全副本验证`（0x0A0BC0）；无任何确认框 |
| 07:01:54 | 运行副本重建 `BuiltAt=07:01:54`（旧副本被替换，`gtbox-run-copy.json` 写于 07:01:54.614） |
| 07:01:55.767 / 07:01:56.653 | 新 `pone` PID 3936 启动（点击后 4.4 s 观测）；路径同为运行副本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\main-gui-godot\data\godot-run\661cf…\pone.exe`，父 PID=17628；命令行同上 |
| 07:02:01.827 | 嵌入：hwnd=0x4A098C，pid=3936(pone)，class=`Engine`，title=`Pone`，parent=0x290A0A，1264×711 |
| 07:02:10.530 | UIA 点击宿主标题栏按钮「关闭」ok（不是 WM_CLOSE 兜底） |
| 07:02:10.838 / 07:02:11.202 | pone 退出（299 ms）/ 宿主窗口消失（664 ms） |
| 07:02:11.233 | 实际前台窗口=`0x260A9E pid=17628(GTBox) title='GTBox — 游戏翻译工作台'`；采样至 ~07:02:14 一直为主窗 |
| 07:02:15.033 | 主窗存在=True 可见=True 最小化=False 前台=True 应用存活=True 残留新 pone=0 |

> 第 2 轮后脚本清理：`Stop-ProcessTree` 结束本次 GTBox PID 17628；`05-final-leftover.txt`：`leftoverNewPone=0`。

### 1.3 文件/哈希证据（`evidence\godot-gui-integration\cycle*\03-*.json`、`evidence\hash-after.json`、`hash-before.json`）

| 文件 | 验收前 SHA-256（前/全） | 验收后 SHA-256 | 判定 |
|---|---|---|---|
| 原件 `godot\work\pone-pristine\pone.exe` (104,437,248 B) | `5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8` | 同左 | **不变** |
| 原件 `godot\work\pone-pristine\pone.pck` (26,738,624 B) | `ACF7B01E62AC6029FE2E263D85CDF2C83827711AE92A963619F1FC41E497B803` | 同左 | **不变** |
| 隔离项目 `main-gui-godot\data\projects\661cf….project.json` | `2EF4999F66786636F0D893220A141B7BAE213FD06EE486E2F584F32A505AF646` | 同左 | 不变 |
| `main-gui-godot\data\library.json` | `0EE2130550DE1BA49799144C22AEE5113B27B15F9454A7EC3D63052FB1614C56` | 同左 | 不变 |
| 原副本 `godot\data-runcopy\godot-run\661cf…\gtbox-run-copy.json` | `F272AE75FDFFA5427252DDE3D4CD3C09FAC536C48C54BD4959A1804A243C5D6B` | 同左 | 未被误改 |
| 原副本 `godot\data-runcopy\godot-run\661cf…\pone.pck` | `098947F4D47FF52680EE042A288CB9C5DED6850A2F7797A632979F3855DD6BE4` | 同左 | 未被误改 |
| **新运行副本** `main-gui-godot\data\godot-run\661cf…\pone.exe` | （验收前不存在） | `5DC964CB…F718BB8`（=原件 exe） | 新生成 |
| **新运行副本** `…\godot-run\661cf…\pone.pck` | （验收前不存在） | `098947F4…5DD6BE4`（=安全文本副本 pck，26,745,440 B，比原件 +6,816 B） | 新生成 |
| **新运行副本 meta** `…\gtbox-run-copy.json` | （不存在） | 第 2 轮 `7AC64C08…C75109`；三次重建文本一致 | 新生成 |
| 隔离 `data\settings.json` | `CD351F26…` | `D01A244A92DBD8643C00F42202F817F9F60EB6CA65FA71EE7F2355C525344904`（4,617 B） | 仅 GTBox 自身保存设置导致；非游戏文件 |
| 被测 Debug `GTBox.exe / GTBox.dll / GTBox.Core.dll` | `737D9DB6…4EC53A` / `AEEE184F…A26C465` / `94A4A781…2EF5883` | 同左 | 验收期间二进制未变 |

- 运行副本目录清单（第 2 轮末）：`gtbox-run-copy.json`(613 B)、`pone.exe`(104,437,248 B，mtime 保持 2026-12-02 01:24:05)、`pone.pck`(26,745,440 B，mtime 07:01:54.597)。
- 两次运行中哈希快照 `cycle1\03-hash-during.json`、`cycle2\03-hash-during.json` 与上述一致（原件不变、运行副本文件在位）。
- 原 `godot\work\pone-pristine` 目录始终仅 `pone.exe, pone.pck`；原 `godot\data-runcopy\godot-run\661cf…` 保持 `gtbox-run-copy.json(612 B, BuiltAt 06:27:19), pone.exe, pone.pck`；`godot\data\godot-run` 不存在（未被本次触碰）。

### 1.4 meta 原文（`evidence\godot-gui-integration\cycle2\03-run-copy-meta.json`）
```json
{
  "GameId": "661cf2e5d3e0c701fb960fe09d6e1469",
  "SourceExe": "E:\\Downloads\\DeepSeek\\gtbox-compat-20261221\\godot\\work\\pone-pristine\\pone.exe",
  "SourcePack": "E:\\Downloads\\DeepSeek\\gtbox-compat-20261221\\godot\\work\\pone-pristine\\pone.pck",
  "RunExe": "E:\\Downloads\\DeepSeek\\gtbox-compat-20261221\\main-gui-godot\\data\\godot-run\\661cf2e5d3e0c701fb960fe09d6e1469\\pone.exe",
  "Copied": ["pone.exe", "pone.pck"],
  "SafeTextOnly": true,
  "ValuesChanged": 381,
  "FilesChanged": 6,
  "ChangedPaths": ["pone.pck"],
  "BuiltAt": "2026-12-21T07:01:54+08:00"
}
```
（第 1 轮仅 `BuiltAt` 为 `2026-12-21T07:01:29+08:00`，其余字段相同。）

### 1.5 宿主日志/边界提示原文：取证情况（如实标记部分未直接读取）
- 期望文本来自源码（只读核对，未改）：
  - `RuntimeTranslationPrep.PrepareGodot`：覆盖包不可用 → `GodotRunCopy.Build` 成功 → 返回 `Summary="Godot：" + copyMsg + "；将启动安全运行副本（原游戏不改）"`、`RunCopyGame=GetRunEntry(game)`；`copyMsg="已生成安全运行副本（原游戏不改）：<dir>；改了 6 个纯文本文件、381 处译文；未改动 .gdc/.scn/.res 二进制。启动运行副本 exe 即可生效。"`；`Hint="仅 .json/.csv/.txt/.po 等纯文本与 i18n 生效；.gdc/.scn/.res 里的文本保持原文（待原生桥）…"`。
  - `NativeHostWindow.StartAsync`：`Log("翻译准备：" + _prep.Summary)`、`Log("  → " + _prep.Hint)`；若 `_prep.RunCopyGame is { }` → `launchGame = runCopyGame; Log("安全运行副本：" + runCopyGame.ExePath + "（原游戏不改）")`；之后 `NativeEmbedSession.StartAsync(launchGame, …)`；`_prep.Failure == None` 时不追加任何"运行时翻译未生效"边界提示，也不再弹 `ThemedDialog.Confirm("…先应用写回…")`。
  - `NativeHostWindow.Log(string)`（xaml.cs 第 155–161 行）只写 `LogText.Text`（默认折叠在 `LeftPanel`，xaml 第 49–61 行 `Visibility="Collapsed"`），不写数据目录文件日志。
- 实际可观察事实：
  - 运行中宿主标题栏/状态 UIA 文本：`Pone 安全副本验证`、`已嵌入（父窗口 0x7906BE）`、`原生窗口嵌入（按引擎准备运行时翻译）`；未出现任何确认/错误对话框（两轮脚本每 350 ms 采样可见顶层窗口，仅主窗/宿主/覆盖层）。
  - 数据目录 `data\logs\gtbox-20261221.log`（`cycle2\03-gtbox-20261221.log`）只记录 Core 的 `Log.Info`：`[接管检查] 扫描 … 未命中 pone.exe`、`嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`；**不含**「翻译准备/安全运行副本」（因为这两条走 `NativeHostWindow.Log` 的 UI 日志）。
  - 为读取 `LogText` 额外跑了 `probe-host-log.ps1`（第三次注入，07:14:42 点击 → pone PID 20532 路径同为运行副本 → 嵌入 hwnd 0x79067E 1264×711）：对宿主窗口 `UIA RawViewCondition` 枚举返回 0 个后代；随后真实鼠标点击覆盖层 GT 按钮（1546,216）把面板展开（rect 64×44 → 430×560，visible=true，且初始页签按环境变量设为日志页），对展开后的覆盖层取 `Get-UiaElements` 与 RawView 均为 0 个后代（`ConstructivistHostOverlayWindow` 为自绘 WPF，无 AutomationPeer）。证据：`evidence\host-log\timeline.txt`、`01-raw-host.json`(空数组)、`02-overlay-raw-uia.json`(空数组)、`02-overlay-control-uia.json`、`02-overlay-keylines.json`(空数组)。
- 结论：**「翻译准备：Godot：…安全运行副本…」及 `.gdc` 边界提示的宿主界面原文未通过 UIA/OCR 直接取证**（若需直接证据，建议后续对展开的日志页截图做 zh-Hans OCR，或让 `NativeHostWindow.Log` 同时写 `Log.Info` 到数据目录日志）。但本分支确已被执行：`pone` 进程由 GTBox 启动且可执行路径/父 PID/命令行/嵌入行为全部指向 `GodotRunCopy.GetRunEntry` 生成的副本，且原 exe/pck 未改；不存在旧确认框（若走了旧写回分支会出现 ThemedDialog 并且原件哈希变化）。

---

## 2. XUnity 配置与本地 Custom 协议（`evidence\xunity\`）

- 夹具：`main-gui-godot\xunity\game`（新建，非原游戏副本）：复制 `A Small Village.exe`(650,752 B)、`UnityPlayer.dll`(23,927,240 B)，建 `A Small Village_Data\Managed\` 目录使安装器判为 `Mono`。原 `other\unity\A Small Village_v0.7` 未被写入。
- 数据：复制 `other\data-unity\settings.json` 与其项目（127 条、83 条可用译文）到 `main-gui-godot\xunity\data`；因夹具 exe 路径改变，项目副本文件名与 `GameId` 改为 `LibraryStore.ComputeId(夹具exe)`=`963aa09f2e610977328954e5d6cae791`（仅改 ID 字段，译文内容不变）。
- 离线源：`other\offline\xunity-bepinex5`；命令均为 Debug `GTBox.exe --cli xunity --install --game <夹具> --from <离线源> --port 18731`，`GTBOX_DATA_DIR=<xunity\data>`，无外网。

### 2.1 安装器写配置（exit code 均为 0，stderr 均为空）
| 场景 | CLI 输出关键句（GBK 解码，原件见 `*.decoded-utf8.txt`） | 结果配置关键项（`AutoTranslatorConfig.fresh.ini` / `.existing-legacy-updated.ini`） |
|---|---|---|
| A. 全新夹具无 BepInEx/无配置 | `BepInEx：从本地复制 4 项（…\other\offline\xunity-bepinex5）`；`XUnity：已装，跳过（--force 可重装）`（离线源整目录复制）；`配置：已新建 …\BepInEx\config\AutoTranslatorConfig.ini`；`安装完成。` | `[Service] Endpoint=CustomTranslate`、`FallbackEndpoint=`；`[General] Language=zh`、`FromLanguage=en`；`[Google] ServiceUrl=http://127.0.0.1:18731/`；`[Custom] Url=http://127.0.0.1:18731/`；`[Behaviour] OverrideFont=Microsoft YaHei`、`FallbackFont=Microsoft YaHei` |
| B. 已有旧配置（`Endpoint=GoogleTranslateCompat`、`ServiceUrl/Url=http://127.0.0.1:8771/`、`Language=en`、`FromLanguage=ja`），不带 `--force` 重跑 | `BepInEx：已装，跳过`；`XUnity：已装，跳过`；`配置：已更新 …AutoTranslatorConfig.ini`；`安装完成。` | 同上：`Endpoint=CustomTranslate`、`ServiceUrl` 与 `Url` 均被改写为 `http://127.0.0.1:18731/`、`Language=zh`、`FromLanguage=en`；`[Behaviour] OverrideFont=Microsoft YaHei / FallbackFont=Microsoft YaHei` 保留（`behaviourPreserved=true`） |

原始输出：`install-fresh.out.txt`、`install-existing-legacy.out.txt`（Windows PowerShell 默认 GBK；UTF-8 转写为 `*.decoded-utf8.txt`）。

### 2.2 后端 Custom 协议回环命中
- 启动命令：`GTBox.exe --cli xunity-serve --game "<xunity\game>" --port 18731 --miss-status 503`（同一隔离 data）；stdout 显示 `项目：A Small Village_v0.7（127 条，可用译文 83 条）`、`引擎：Unity（963aa09f）`、`XUnity 后端已启动：http://127.0.0.1:18731/`。
- Custom 协议请求（XUnity 5.6.1 `CustomTranslate` 使用的 `GET /?from=en&to=zh&text=…`）：
  - `http://127.0.0.1:18731/?from=en&to=zh&text=Font%20Material` → HTTP 200，响应体 `【GT译】Font Material`（与项目译文完全一致）。
  - 同时刻后端日志追加：`命中 Font Material  →  【GT译】Font Material   [1/2]`（`[命中次数/未命中次数]`，总请求 2 次=1 次命中 + 1 次未命中探针）。
  - 未命中探针 `…text=__gtbox_verify_miss__` → HTTP **503**（`--miss-status 503` 生效，避免 XUnity 缓存原文）。
- 证据：`evidence\xunity\xunity-serve.out.txt`（及 `.decoded-utf8.txt`）、`timeline.txt`、`summary-reconstructed.json`。
- 说明：`verify-xunity.ps1` 完成了三个场景并把全部证据落盘，但 PowerShell 宿主在收尾时挂起（无 GTBox 残留进程），被 `job_kill` 终止，故 `summary.json` 未由脚本写出；上表由已落盘的 timeline/配置/输出整理，`summary-reconstructed.json` 为整理结果而非脚本原始输出。
- **边界**：本项只验证「安装器写出的配置」+「同一份 `XUnityBackendServer` 的 Custom 协议真实回环命中」，**未在本轮启动 Unity 游戏**去观察 XUnity 5.6.1 进程实际发请求（此前 `other-engines` 报告已用同一离线源 + 手工改 `CustomTranslate` 在真实游戏里命中 2 条）。未外网。

---

## 3. 未验证/限制/可测性建议
1. **宿主 UI 日志原文未直接取证**（见 §1.5）：建议 `NativeHostWindow.Log` 同时 `GTBox.Core.Log.Info(msg)` 写数据目录日志（也便于用户排障）；或对覆盖层日志页截图 OCR。当前不影响「安全副本 GUI 接线」由进程路径/meta/哈希/关闭行为得到的结论。
2. **游戏对话气泡中文显示未验证**：本轮无截图/OCR/人工目视；仅证明运行的是安全文本副本 pck（内含 6 个 JSON/381 处中文译文；`pck` 哈希与此前 JSON-only 实测能正常启动的副本逐字节相同 `098947F4…`）。能否点进对话：未做。
3. **XUnity 未做真实游戏进程端到端**：只做隔离安装器配置 + `xunity-serve` 回环，无外网；另外此前 `other-engines` 报告提示 `--miss-status 503` 连续 5 次未命中可能让 XUnity 关闭端点，属于已知风险，本轮未回归。
4. `release-ui-smoke` 未重跑（主代理负责）；本轮真实启动主窗、UIA 按钮集合、两次点击注入与关闭返回均正常。
5. 隔离 `data\settings.json` 被 GUI 重新保存（体积 6,842→4,617 B，哈希变化），属于应用正常写回自身设置；`library.json` 与项目文件未变。
6. 过程中另有一次第三方 `pone` 进程（路径 `godot-native\poc-pone\pone.exe`，非本次启动）在其他时间出现后自行结束；脚本按基线 PID 排除，所有判定仅针对本次新建 `pone`（PID 27084 / 3936 / 20532）。

## 4. 证据索引（仓库内副本 `tools\compat-verify-20261221\evidence\`）
- `godot-gui-integration\timeline.txt`：三轮（两次完整验收 + 一次日志探针另存）完整操作与观测时间线。
- `godot-gui-integration\summary.json`：两轮结构化结果（点击时刻、宿主出现 ms、pone PID/路径/命令行/启动时刻、嵌入窗口信息、运行中窗口、关闭方式/耗时、前台轨迹、残留）。
- `godot-gui-integration\cycle1\*`、`cycle2\*`：`01/02/03/04-*.json|txt`，含 `03-run-copy-meta.json`、`03-run-dir-listing.json`、`03-hash-during.json`、`03-processes.json`、`03-running.windows.*`、`03-running.uia.json`、`04-foreground-trace.txt`、`04-after-close.*`。
- `hash-before.json`、`hash-after.json`（验收前后全量 SHA-256 对照）。
- `host-log\*`：宿主/覆盖层 UIA 探针证据（空 RawView/ControlView、展开 rect、timeline）。
- `xunity\*`：配置 fresh/existing-legacy-updated/final、CLI 输出（GBK 原文件 + UTF-8 转写）、serve 日志、timeline、`summary-reconstructed.json`。
- 外部隔离原始证据：`E:\Downloads\DeepSeek\gtbox-compat-20261221\main-gui-godot\evidence\`（与仓库内副本一致；另有运行副本实际文件位于 `main-gui-godot\data\godot-run\661cf2e5d3e0c701fb960fe09d6e1469\`）。
