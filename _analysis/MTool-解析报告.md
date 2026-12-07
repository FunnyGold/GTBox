# MTool 逆向解析报告

> 目标：`H:\Game\Other\MTool`（MTool，游戏翻译 + 修改工具）
> 方法：静态分析（REA / Ghidra 12.1.4 + 自带解析器）+ 资源与数据文件解析；**未执行** MTool 本体
> 结论用途：为 GTBox（同类软件）的架构取舍提供依据

---

## 1. 总体结论

MTool 不是一个"翻译器"，而是**「启动器 + 进程注入 + 运行时文本拦截 + 云端翻译 + 存档/数据修改」**的完整平台：

1. 工具本体是 **NW.js（Chromium + Node）应用**，界面用网页写；
2. 真正的业务逻辑被编译成 **NW.js V8 字节码并用 NWSEAL3 封包**（`www/loader.bin.0.67.2`），源码不可直接阅读；
3. 对游戏的支持靠 `Tool\loaders\` 里的一整套 **注入用 DLL / 启动器**（每个引擎一个，共 40+ 个文件）；
4. 注入后，DLL 在游戏进程内**挂钩 V8 的 `Script::Run` / `Function::Call`**，把翻译脚本"塞"进游戏的 JS 运行时；
5. 文本翻译走**云端服务**（`trs.mtool.app` 等），本机只做缓存与展示；
6. 附带 RPG Maker 系引擎的**内存修改器**（变量/开关/道具/无敌/穿墙/传送/事件查看）与**存档备份**。

---

## 2. 目录与角色

```
H:\Game\Other\MTool\
├─ MTool.lnk / 点我打开工具.bat          # 入口（指向 Tool\nw.exe）
└─ Tool\
   ├─ nw.exe / MTool.exe                # NW.js 引导程序（两者字节相同，2 351 616 B）
   ├─ nw.dll / node.dll / icudtl.dat    # NW.js 运行时（Chromium 内核 + Node）
   ├─ package.json / packagedef.json    # NW.js 应用清单（main = www/index.html）
   ├─ serverURI                          # 127.0.0.1:15237  ← 与游戏内 DLL 通信的端口
   ├─ crcData                            # 全部 loader 文件的 CRC 清单（JSON）
   ├─ fakeLocalStorage.json              # 设置项快照（见 §5）
   ├─ www\
   │  ├─ index.html / loader.js          # 启动页 + 引导器（31 KB，未混淆外的最小逻辑）
   │  ├─ loader.bin.0.67.2 / .0.52.0     # NWSEAL3 封包的 V8 字节码（主程序，8.3 MB / 11.7 MB）
   │  ├─ loader.bin.ff                   # 同上，供 MToolExt 原生绑定直接执行（28 MB）
   │  ├─ rawres\LangTL.json              # 19 种语言的界面文案表（1746 条 × 19）
   │  ├─ plugins\unity\native\*.dll      # Unity 钩子（UnityHook.dll / UnityHook32.dll / UHStub.dll）
   │  └─ data\<int>                      # 加密缓存/资源（自定义容器，非明文）
   ├─ loaders\                           # ★ 各引擎注入体（见 §4）
   ├─ locales\                           # Chromium 语言包
   ├─ gameLib\*.gljson + *_pic           # 游戏库条目 + 封面图
   ├─ gameSaveBackup\                    # 存档备份
   └─ gameLaunchs\ / JoyCon2Maps\ ...
```

`package.json` 的依赖只有 4 个，说明重活都在原生侧：
`legacy-encoding`（Shift-JIS 等老编码）、`pe-library` + `resedit`（**改 PE 文件**：加区段/改图标/改版本信息，用于注入与"免英文路径"处理）、`ws`（WebSocket）。

---

## 3. 启动链路（`www/loader.js` 逐个分支还原）

```js
// 伪代码，来自 loader.js 原文
if (TextEncoder.prototype.ExportBytecodeToArrayBuffer) return showTip(...);  // 被篡改的环境直接拒绝
if (window.MToolExt) {                         // ① 原生绑定已注入（正常路径）
    fetch('loader.bin.ff').then(r => new MToolExt().ExecuteBytecodeArrayBuffer(await r.arrayBuffer()));
    return;
}
// ② 否则用 NW.js 自带的字节码求值：按运行时的 nw 版本选包
var p = 'www/loader.bin.' + process.versions.nw;
nw.gui.Window.get().evalNWBin(null, fs.readFileSync(p));
```

要点：

* `window.MToolExt` 是**由 DLL 注入到 Chromium 渲染进程的 Node 原生对象**（`mtoolExtInstall / mtoolExtResolve / MToolExtNS`，见 §4 字符串证据）。
* 因此 MTool 的"翻译"能力在**游戏进程内部**执行，工具界面只是遥控器 —— 这是它比"静态改文件"类工具更强的根本原因。
* `loader.bin.*` 是 NWSEAL3 容器（文件头 `NWSEAL3` + `MTOO…`），**字节码被加密**，静态扫不到任何明文字符串，逆向成本高；官方也就靠这一点保护业务逻辑。

---

## 4. 注入与运行时机制（`mzHook.dll`，REA 分析）

`loaders\mzHook.dll`（1 667 088 B，PE32+ amd64，SHA-256 `9ca62cbb…6abc2a`，**无导出表**，靠 `DllMain`/命令行工作）。

### 4.1 导入表证据（REA `inspect_pe_imports`，ev_a85b1d00…c1731c5）

| 能力 | 关键导入 | 说明 |
|---|---|---|
| 进程注入 | `OpenProcess` `VirtualAllocEx` `WriteProcessMemory` `CreateRemoteThread` `QueueUserAPC` `SuspendThread` `SetThreadContext` | 远程线程 + OEP（入口点）注入，支持 WOW64 的 `Wow64Get/SetThreadContext` |
| 进程劫持 | `CreateProcessW` `CreateProcessAsUserW` `SetTokenInformation` `AssignProcessToJobObject` `UpdateProcThreadAttribute` `SetProcessMitigationPolicy` | 挂钩子进程创建，**游戏的子进程（渲染进程/启动器）也会被注入** |
| 通信 | `WS2_32`: `socket` `connect` `send` `recv` `select` `setsockopt` `htons` `WSAStartup` | 原生 TCP 客户端（非 WinHTTP） |
| 枚举 | `CreateToolhelp32Snapshot` `Process32First/Next` `Module32First/Next` `K32EnumProcessModules` | 找进程/模块 |
| 文件 | `CreateFileW` `ReadFile` `WriteFile` `CreateFileMappingW` | 读封包、写日志 |

### 4.2 字符串证据（REA `search_strings` + 本地全量扫描）

```
GET / HTTP/1.1                     ← 自定义 WebSocket 握手
Upgrade: mtoolsocket
Connection: Upgrade
okmtool                            ← 握手应答魔数
doConnect handshake failed helloLen=%d WSA=%d
\\.\pipe\mtool-                    ← 命名管道（单实例/唤醒）
"\MTool\wsConnectToken-            ← 每次启动写入一次性连接令牌文件
this.wch.portForDll =              ← 端口由宿主下发，默认 15237
?Run@Script@v8@@…  ?Call@Function@v8@@…   ← 直接解析 V8 符号
Can't hook v8 Run/Call for microtask injection
[mzHook] browser pid=%lu           ← 定位 Chromium 浏览器进程
remote-thread injection start: … dll=%s
injectOnOEP entered: underWine=%d target=%s dll=%s
PIDDLLInject64.exe / mzHook32.dll  ← 32 位回退
```

还原出的流程：

```
工具(nw.exe)
  ├─ 写 C:\Users\Public\MTool_Game_Tmp\<md5> 目录联接(见 EngPathLinkMaker.bat)  ← 中文路径兼容
  ├─ CreateProcess(game.exe, 注入 mzHook.dll)
  │     └─ DllMain 挂钩 CreateProcessW → 引擎启动的 Chromium 子进程同样被注入
  ├─ 在渲染进程里：MH_CreateHook(V8 Script::Run / Function::Call)
  │     └─ 注入一段"翻译补丁" JS：改写 Window/Scene 的文本绘制入口，命中词典则替换
  └─ 通过 127.0.0.1:15237 (WebSocket, 子协议 mtoolsocket, 令牌=wsConnectToken-*) 下发/上报
```

* 对 **RPG Maker MV/MZ**：游戏本身就是 NW.js，挂钩 V8 即可在 `Window_Message` 等处替换文本，**不改游戏文件、可热更新、可回滚**。
* 对 **XP/VX/VX Ace（RGSS）**：`RGSSHook.dll` 钩 Ruby 的字符串/绘制；对 **Wolf RPG**：`wolfHook*.dll` 钩 DirectX 文本绘制；对 **Unity**：`UnityHook.dll` 钩 `il2cpp`/Mono 的字符串与 UI；**Godot**：`GodotHook*.dll`；**Kirikiri**：`krkrzHook*.dll` + `tjsjson*.dll`（解 TJS 的 JSON）；**Tyrano**：内含 `MToolTranslator` 插件的旁路；**Ren'Py / Python**：`PythonHook*.dll`。
* 服务器侧还有一套 `updateJump.php`、`release.php`、`trs.mtool.app` 的云服务：翻译引擎（Bing / ChatGPT / DeepSeek / Sugoi / 彩云 / TrsNT）、账号额度、MCenter 共享。

### 4.3 内置 SQLite

DLL 里带完整 SQLite（`json_each`、窗口函数、`CREATE TABLE x(key,value,type,atom,id,parent,fullkey,path,json HIDDEN,root HIDDEN)` = JSON1 的 `json_tree` 虚表），说明**游戏文本的索引/缓存/查询在进程内用 SQLite 完成**，而不是靠 JS 里的 Map。

---

## 5. 功能面（从 `LangTL.json` 1746 条界面文案归纳）

`LangTL.json` 是 19 种语言的界面辞书，键名即功能名。按模块归类：

### 5.1 游戏库（gameLib）
`gameLib` `gameLibViewMode(Auto/List/Cover)` `gameLibDropImgHint`（拖图当封面）`titleTrs`（标题自动翻译）`added` / `lastLaunchInLib` / `pic` / `engine` / `icon`。
条目结构（实测 `gameLib\39d94aff….gljson`）：

```json
{ "injectAtOEP": true, "makeLaunchBat": false, "lazyInject": false,
  "injectOnTheFly": false, "packageRelease": false, "selfNWStart": false,
  "largeAddressAware": false, "argAppend": "", "constArgs": { "gameExe": "...\\Game.exe",
  "dllPath": "loaders\\mzHook32.dll", "is64Bit": false, "needEnglishPath": false, ... },
  "libConf": { "path": "...", "libConfKey": "md5", "added": 1757873055407,
  "engine": "mz", "title": "...", "titleTrs": "...", "pic": "../gameLib/<key>_pic" } }
```

### 5.2 翻译
引擎枚举：`TrsNT` `Bing` `Sugoi` `Sugoi32B` `ChatGPTMix` `ChatGPT` `DeepSeek` `XiaoYi(彩云)` `Free`。
流程：`submitTrs` → `trsLoading`（加载资源，可能数秒到十几分钟，游戏会卡住）→ `TranslateDataLoaded` / `TranslateDataUnLoaded`（可卸载恢复原文）→ `restoreOriTrsN`（恢复原文）。
配套：`fontSizeChange`、`fontSizePercentScale`（字号缩放）、`fixGameFont`/`gameFont`（**豆腐块/乱码修复：换字体**）、`engGameOpt`（"非中/日/韩模式"）、`exportManualTransFile` / `openTrsNDataInput`（**导出/导入人工翻译 JSON**，带 `MTool_Meta_DO_NOT_REMOVE` 元信息）、`onlyDisplay1000`、`search`/`translated`/`undone`（译文检索与撤销）、`publicShare`/`shareCntAndLimit`（共享额度）。

### 5.3 引擎与启动（各引擎专属）
`dropOrSelectAFile`（拖 Game.exe 自动识别引擎）、`unkonwEngineType`（识别不出时手选）、`webShellTrialConfirm`（NW.js/Electron 网页游戏的不确定提示）、`nonEnglishPath` / `gameInNonEnglishDir` / `EngPathLinkMaker`（**中文路径兼容**：目录联接 + 改 PE 路径）、`readOnlyGame`、`DPIUnaware`、`largeAddressAware`、`injectAtOEP` / `lazyInject` / `injectOnTheFly` / `packageRelease`、`steamGameHint`（Steam 启动时被动注入）、`fixPortUsing`（修复被动注入）、`chromiumUserDataDirPolicyAsk`（清理 Chromium 用户数据策略，避免 MV 游戏秒退）。

### 5.4 修改器（RPG Maker 系为主）
通用：`godMode` `noclip` `goto/teleport` `encounter` `speedModify` `moveSpeed` `forceKill` `windowSize` `dataLock`。
MV/MZ：`gold` `items` `switches` `variables` `actors` `party` `equip` `skills` `states` `save` `menu` `debug` `sceneManager` `eraseAllScreenPicture` `clearCurrEvent` `gotoTitle` `gotoMap` `fadeInScreen` `fixError`。
Wolf RPG：`wolfDBName_SYS/User/Conf/Vars`、数据库编辑（`showAsTranslated` 可直接在库里改文本）。
事件分析：`interpreterNames`（**逐条列出 RPG Maker 事件指令码 101/102/401/355…的中日英名称**）、`openEventMiniMap`、`updateEvPos`、`evInterpreter`、`viewNowEv`、`toggleAllConditions`。

### 5.5 存档与数据
`saveBackup` / `saveRestored`（按游戏自动备份，`AutoSaveInv_*` 默认 180 000 ms）、`gameSaveBackup\` 目录、`AutoSaveDisabled_*`。
`setForceShiftJIS`（强制 SJIS 读取）、`wolfCodePage`（非日文区域显示 `?` 的说明）。

### 5.6 平台化
`SupportsKey`（会员码/订阅）、`myInfo`（额度、到期）、`quota*`、`MCenter`（`coll` 翻译修正/脚本/合集，`collTypes`）、`oneTimeKey*`（安装包内置一次性凭据）、版本通道 `newCh/st全/stableCh/devCh/testCh`、`fixNetIssue`+`fixHostsAlert`（改 hosts 优化网络）、`pluginNotInstalled`/`pluginVersionMismatch`/`pluginSignatureMismatch`（组件签名校验）。

---

## 6. 引擎支持矩阵（`loaders\` + 官网 + `crcData`）

| 引擎 | 注入体 | 备注 |
|---|---|---|
| RPG Maker 2000/2003 | `loaders\rm2k\Player.exe`（EasyRPG） | 需额外下载 EasyRPG |
| RPG Maker XP / VX / VX Ace / RGU | `RGSSHook.dll` / `RGSSHook64.dll` | 钩 RGSS（Ruby） |
| MKXP-Z | 同上 | RGSS 兼容层 |
| RPG Maker MV / MZ | `mzHook.dll` / `mzHook32.dll` | 钩 V8，最完整 |
| Wolf RPG（1.00~最新） | `wolfHook.dll` / `wolfHook1/3.dll` + 各版本 `Wolfexe\Game.exe` | 另带整套 Wolf 运行时用于"数据修正" |
| SMILE GAME BUILDER | `AgtkHook.dll` | |
| RPG Developer Bakin | `BakinLauncher.exe` / `BakinPlayerWrapper.exe` | |
| TyranoBuilder | `MToolTranslator` 插件 / `tjsjson*` | |
| Kirikiri 2 / Z | `krkr2Hook.dll` / `krkrzHook32/64.dll` + `LocaleEmulator` | 需 LocaleEmulator 组件 |
| Ren'Py | `PythonHook.dll` / `PythonHook64.dll` | |
| Visual Novel Maker | `tjsjson32/64.dll` | TJS 引擎 |
| ChoiceScript | （`MToolLauncher.exe` + `Server.js.arm64`） | |
| SRPG Studio | `SRPGHook.dll` | |
| Pixel Game Maker MV | `mzHook` 同源（NW.js） | |
| Unity | `www\plugins\unity\native\UnityHook*.dll` + `MonoJunkiex64/x86.dll` | |
| Godot 3 / 4 | `GodotHook*.dll` | |
| Python 游戏 | `PythonHook*.dll` | |
| WebView2 游戏 | `WebView2Hook.dll` | |
| Android（Winlator / APK） | `MToolWinlator*` + Proton 容器 | 移动端分支 |
| 普通网页游戏 | `openWebgame` + CDP | |

辅助工具：`inject.exe`（154 MB，内含注入器）、`PIDDLLInject64.exe`、`PidFinder.exe`、`CPUInstructionCheck.exe`、`GetPEFileInfo.exe`、`fontSetting.exe`、`windowCapture.exe`、`editbin`、`0Harmony.dll`（.NET 运行时补丁）、`JRubyFX.jar`。

---

## 7. 对 GTBox 的取舍

MTool 的护城河是"**进程内挂钩 + 云翻译**"，代价是：要维护 40+ 个原生注入体、被杀软误杀（`evadeAntivirus` 设置项就是证据）、强依赖账号与云服务、闭源且业务逻辑加密。

GTBox 是**独立实现**，不复制其注入代码，改为三条更稳的路线：

| 路线 | 适用 | 做法 |
|---|---|---|
| **A. 静态提取 + 回写**（主力） | MV/MZ、Ren'Py、Tyrano、Kirikiri 脚本、JSON/CSV/TXT | 解析游戏数据 → 逐段翻译 → **先备份再改文件**，可一键还原 |
| **B. 运行时覆盖插件**（MV/MZ 增强） | RPG Maker MV/MZ | 往游戏 `js/plugins` 投放一个只读翻译插件 + `plugins.js` 注册，游戏启动时按词典替换，**不动 data** |
| **C. 外部挂载**（后续） | 其它引擎 | 只做文本抽取/导出，交给人工或外部流程 |

这样做的原因：
1. 本机环境角度：不需要签名驱动、不需要注入，杀软友好；
2. 工程角度：全部逻辑在一个 .NET 进程里，可测试、可回滚；
3. 用户角度：翻译后能"还原原文"，不会把游戏改坏——这恰好是 MTool 用户最常问的问题。

对 MTool 的"修改器"，GTBox 只做**只读**的存档备份/还原与 MV/MZ 数据只读浏览，不做内存改写，避免稳定性风险。

---

## 8. 证据索引

| 事实 | 证据 |
|---|---|
| mzHook.dll 身份 | SHA-256 `9ca62cbba57fcdcee84cab831b5a79276ff71a089623c8eb89c3b1a2356abc2a`，1 667 088 B，PE32+ amd64 |
| 导入表（注入/劫持/Winsock） | REA `inspect_pe_imports` → `ev_a85b1d00274396ec09ea28be9ae1d9a84db0622617b6926936618a9d9c1731c5` |
| 无导出表 | REA `inspect_native_exports` → `ev_c3adf1e3b346f416c53d4951f5d22abb48679cd5590c645a51da5825bc98bb4f` |
| 字符串（握手/管道/V8 钩子） | REA `search_strings` `json` → `ev_2a37df333ee8e0cac698451912ba441501a51da38980d3e830a7d260dd6b56b1`；本地全量扫描 5 016 ASCII + 371 UTF-16 串 |
| 启动分支 | `Tool\www\loader.js`（31 KB，未加密） |
| 界面文案 1746 条 | `Tool\www\rawres\LangTL.json`（4 151 606 字符，19 语种） |
| 设置项 | `Tool\fakeLocalStorage.json` |
| 游戏库结构 | `Tool\gameLib\*.gljson` |
| loader 清单 | `Tool\crcData`（87 项） |
| 端口 | `Tool\serverURI` = `127.0.0.1:15237`；`Tool\loaders\listenPort` = `15237` |

> 说明：`www\loader.bin.*` 为 NWSEAL3 封包的 V8 字节码（`4E 57 53 45 41 4C 33`），静态扫描无明文，未做进一步脱壳；`www\data\*` 为加密资源容器。本报告不对其内容作推断。
