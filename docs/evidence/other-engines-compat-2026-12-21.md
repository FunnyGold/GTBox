# 其它引擎兼容性真实复现：Ren'Py 界面漏翻修复 + Unity/XUnity 注入根因（2026-12-21）

> 范围：非 Godot 引擎里的 Ren'Py / Unity。全程只在隔离副本
> `E:\Downloads\DeepSeek\gtbox-compat-20261221\other\` + 独立 `GTBOX_DATA_DIR` 中启动/写入/注入，
> 未修改原始游戏目录、未修改 H 的真实数据、未 commit/push/Release/签名。
> 本轮未改 Godot / NativeHost / Shell / 版本号。

## 0. 结论摘要

| 引擎/样本 | 真实启动与注入/覆盖 | 本轮结论 | 本轮改动 |
|---|---|---|---|
| Ren'Py `TheHeroine-0.1.6.5-pc`（8.5.2，归档内仅 `.rpyc`） | H 1.87.20 基线 + Debug 修复版均真实启动并进入正文 | 覆盖层**能翻正文**（OCR 见【GT译】），但**标题菜单/快捷菜单/设置页界面文案一条都没提取到**。根因是界面文案在 pickle 里是 `_("开始游戏")` 带包装字面量，被通用清洗规则按“含括号/过短”丢掉；基线还混入 `who is not None` / `d.who is not None` 噪声。修复后回收 **129 条界面文案**、剔除 2 条噪声，OCR 标题 7 项 + 正文快捷栏均带【GT译】标记。 | ✅ `RenpyAdapter.cs` |
| Ren'Py `seeds-of-chaos-0.4.16-pc`（8.5.2，英文，308 个散装 `.rpyc` + `.rpa`） | 隔离副本真实 extract 对照；本轮未重跑游戏画面 | 基线 99,261 条全部无界面文案；修复版 99,350 条（**新增 90 条真实界面文案**：`Start Game`/`Load Game`/`Preferences`/`Help`/`Quit Game`/`Music Volume`/`Text Speed`…，并剔除 1 条 Python 噪声）。 | ✅ 同上 |
| Ren'Py `HeroPartyMustFall.exe`（7.3.5，源码 `.rpy`） | 隔离副本真实 extract | 修复版 70,456 条，其中 **86 条界面文案**（`Back`/`History`/`Skip`/`Auto`/`Save`/`Q.Save`/`Q.Load`/`Prefs`/`Start`/`Continue`/`Paths`…）。副本自带历史 `game\traceback.txt`：`ScriptError: could not find label 'start'`（原样带来自 2025-11-06 的样本自身错误），未把该样本当正常运行验收。 | ✅ 同上 |
| Unity `A Small Village_v0.7`（2019.1.0f2 Mono） | 离线装 BepInEx 5.4.23.2 + XUnity 5.6.1，真实启动到主菜单 | ① **注入/加载/静态导出真生效**：OCR 六个主菜单都出现【GT译】；② **默认后端路径 0 命中**的根因是安装器写 `Endpoint=GoogleTranslateCompat`——官方 README 明确它是**在线 Google**（out-of-process），不是本地端点；隔离副本手动改成官方 `Endpoint=CustomTranslate` 后后端日志立刻出现命中【GT译】；③ 提取阶段缺口：GTBox 仅抽出 121 条内部串，`NEW GAME/CONTINUE/SETTINGS/SCENE GALLERY/CREDITS/EXIT` **一条都没抽到**；④ `--miss-status 503` 连续 5 次以上未命中会让 XUnity **关闭翻译端点**。 | ⚠️ 未改安装器（不在本子任务写作用域；给出精确修法）；仅真实复现 |
| Unity `GALs_Naughty_Room_v1.1.0`（Unity 6000.0.71f1 IL2CPP） | 仅完成隔离复制（801 MB） | 本轮未安装/启动；历史文档记有 be.793 + v31 加载日志，不代表全流程通过。 | 无 |
| Unity `IVAV -2nd Girl-_Ver1.2.0`（Mono） | 仅完成隔离复制（约 12.3 GB） | 本轮未安装/启动/验收。 | 无 |

关键判断：**优先修“提取缺口/配置端点错”这类确定性根因，不加新功能**。本轮唯一代码修改在
`src/GTBox.Core/Engines/RenpyAdapter.cs`，已由 Debug CLI 真实构建、真实重提取、真实重启游戏 + OCR 验证。

---

## 1. 环境、隔离与证据口径

- 工具链：H 安装版 `H:\Game\Other\GTBox\gtbox-cli.exe` / `GTBox.exe`（1.87.20，既有 selftest.log 1398/1398）；
  本轮修复后用 `dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug` 构建的 Debug CLI（17 秒，0 错误）复跑。
  未重新构建/替换 H 安装版，未修改其 data。
- 离线 BepInEx/XUnity 源：从只读旧审计副本
  `E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-samples\unity\A Small Village_v0.7` 的 `BepInEx\{core,plugins,patchers}` +
  `winhttp.dll`/`doorstop_config.ini` 复制到隔离 `other\offline\xunity-bepinex5`（剔除旧 config/Translation/cache/LogOutput），
  再用 H 的 `xunity --install --from` 安装；未联网下载任何包。
- 数据隔离：`other\data-unity`、`other\data-renpy`（基线）、`other\data-renpy-fixed`、`other\data-renpy-seeds-base`、
  `other\data-renpy-seeds-fixed`、`other\data-renpy-hp-fixed` 等；均复制 H 的 settings 后把 `UpdateAutoCheck=false`、`UpdateFeedUrl=""`。
- 证据：`other\evidence\` 原始截图/OCR/日志；仓库内副本 `docs\evidence\other-engines-20261221\`。
  OCR 用 Windows 自带 `zh-Hans-CN`（工具 `tools\compat-other-engine\ocr-box`），会把【GT译】识别成 `[GTE)`/`〔GT译〕` 等变体，
  均以真实带标记译文为准；文中引用时保留 OCR 原文。无视觉模型可用，因此未做“人眼观感”验收，只做 OCR + 日志 + 文件物证。
- 原样本最初状态（只读 `log.txt`）：TheHeroine = Ren'Py 8.5.2.26010301；seeds = 8.5.2；
  HeroPartyMustFall = Ren'Py 7.3.5.606（旧日志与 traceback 来自 2025-11-06）；A Small Village = Unity 2019.1.0f2。
- 测试进程均已关闭；截图/OCR/日志中没有任何 H data 或原始游戏目录的写入。

---

## 2. Ren'Py：根因、最小修复与真实复跑

### 2.1 基线实测（H 1.87.20，TheHeroine 隔离副本）

1. 真实 `extract`：扫描 6 个脚本，`script.rpyc` 1134 段 + `gallery/screens` 等 = **1137 条**；
   明细 `screens.rpyc（编译脚本）：2 段`，前三条为 `CG ARCHIVE SYSTEM v11`、`who is not None`、`d.who is not None`。
2. 把 1137 条全部填成 `【GT译】+原文`，`--cli apply --no-backup` 生成 `game\gtbox_translations.rpy`（1137 条），旧 `.rpyc` 删除；
   启动副本 exe（真实 Ren'Py 8.5.2，日志无 errors/traceback），OCR：
   - 标题画面：`The Heroine s Vendetta / 开始游戏 / 读取游戏 / 画廊 / 设置 / 关于 / 帮助 / 退出` —— **全部原文，无任何【GT译】标记**；
   - 点击“开始游戏”进入正文后：
     `[GTE) 雨点落在青石街面上，发出了清脆悦耳的声响。`、下一句 `[GTE) 在雨中，一个婴儿被一位面容憔悴的…`
     —— **正文对白确实被 `translate None strings` 替换了**（修正在此前的假设：并不是“strings 不能翻正文”）；
   - 同时右下快捷栏 `回退 历史 自动 保存 快存 设置` 无标记，侧栏 `苏子凝属性/攻击/智慧…` 也无标记。
   结论：**不是覆盖层不生效，而是界面文案没进项目/覆盖层**，用户看到“只有对白变了、菜单/设置仍然原文”即“缺斤少两”。

### 2.2 根因证据（为什么界面文案丢了）

从隔离归档解出 `screens.rpyc`（`other\inspect\heroine-rpa\screens.rpyc`），用 `PickleStrings.Extract` 转储：
`other\evidence\heroine-screens-strings.txt` 共 **1423 个 pickle 字符串**，包含：

```
[_("回退")]      [_("历史")]      [_("自动")]      [_("保存")]      [_("快存")]      [_("设置")]
[_("开始游戏")]  [_("读取游戏")]  [_("画廊")]      [_("关于")]      [_("帮助")]      [_("退出")]
[_("确定")]      [_("取消")]      [_("音乐音量")]  [_("音效音量")]  [_("语音音量")]  [_("Language / 语言")]
[FilePageNameInputValue(pattern=_("第 {} 页"), auto=_("自动存档"), quick=_("快速存档"))]
```

- `RpycScanner.TryClean`（`src\GTBox.Core\Engines\RpycScanner.cs`，不在本轮允许写作用域，未改）要求
  `t.Length >= 8`，并拒绝 `(`/`)` 等代码特征；`_("开始游戏")` 带 `_(` 包装且短，整条被丢。
- 对源码 `.rpy`（HeroPartyMustFall），`RenpyAdapter.Extract` 原逻辑只匹配 `SayLine` 并跳过 `screen`/`text` 等前缀，界面里的 `_("...")` 同样不会收集。
- `.rpa` 归档内 `.rpyc`、散装 `.rpyc`、源码 `.rpy` 三条路径都有同一缺口；这不是单个样本的特例。

### 2.3 最小修复（仅 `src\GTBox.Core\Engines\RenpyAdapter.cs`）

- 新增高精度回收：只在 pickle 原始字符串/源码文本中匹配 `_("...")`/`_('...')`/`__(...)` 字面量
  （`MarkedUiString` 正则 + `UnescapePyLiteral` 还原 `\n`/`\t`/`\"`/`\\`），不靠猜变量名，避免把屏幕属性/样式名当文案。
- 三条提取路径统一接入：散装 `.rpyc`（`ScanMarkedUiStrings`）、`.rpa` 内 `.rpyc`、源码 `.rpy`；
  以 `Kind="ui"` 落项目，`File` 用 `rpyc|...` 前缀，`Apply` 自然交给现有字符串覆盖层，**不会走源码行替换破坏 screens.rpy**。
- 过滤确定性噪声：`PythonNoneExpr`（`is None` / `is not None`）与 `d.who...` 不入项目，避免浪费翻译量/写入无效 old。
- 防自反馈：`EnumerateScripts` 与散装 `.rpyc` 扫描都跳过自己生成的 `gtbox_translations.rpy/.rpyc`，避免重新提取时把译文当原文。
- 复用现有 `RenpyTranslationOverlay.Build/Write/Escape` 与 `translate None strings` 机制；未新增 UI、未改 CLI 参数、未改 Godot/NativeHost。

### 2.4 修复后真实复跑

**TheHeroine（同一隔离副本）**

- Debug CLI `extract`：`扫描 6 个脚本，提取 1264 条对白/选项`；项目统计 **1135 条 message + 129 条 ui = 1264**；
  与基线集合差异：删除 `who is not None`、`d.who is not None` 两条噪声，新增 129 条 ui（集合精确对比）。
- `apply --no-backup`：`已生成 gtbox_translations.rpy（1264 条译文，重启游戏生效）`，旧 `.rpyc` 被删除；
  文件含 `old "开始游戏" / new "【GT译】开始游戏"`、`old "退出"` 等，197,909 字节。
- 重启真实 exe，日志正常且无 `errors.txt/traceback.txt`；OCR（`heroine-fixed-title-ocr.txt`）：

```
TEXT=0 KGTE] The Her01ne•s Vendetta [GTE) 开 始 游 戏 [GT 译 〕 读 取 游 戏 [GTE) 画 廊 [GTE) 设 置 [GTE) 关 于 [GTE) 帮 助 [GTE) 退 出 ...
BOX 87 343 227 27 [GTE) 开 始 游 戏
BOX 87 397 227 28 [GT 译 〕 读 取 游 戏
BOX 87 452 166 27 [GTE) 画 廊
BOX 87 506 167 27 [GTE) 设 置
...
```

标题栏也变为 `【GT译】The Heroine's Vendetta`；标题 7 个菜单项全部带标记。

- 点击进入正文后 OCR（`heroine-fixed-ingame-ocr.txt`）：
  `[G T 译 〕 回 退`、`[G T 译 〕 历 史`、`[G T 译 〕 快 进`、`[G T 译 〕 自 动`、`[G T 译 〕 保 存`、`[G T 译 〕 快 存`、
  `〔 GT 译 〕 快 读`、`[G T 译 〕 设 置`、`(G T 译 〕 苏 孑 凝 属 性`、`[GT 译 〕 （ 整 理 行 〕` 等全部带标记；
  对白标记在基线/修复版均可见（见 2.1 与 `heroine-overlay-screen2.png`）。

证据截图：`heroine-overlay-title-win.png`（基线，无标记）、`heroine-fixed-title.png`（修复后标题全标记）、
`heroine-fixed-ingame.png`（修复后正文快捷栏/侧栏全标记）；对应 OCR `.txt` 同目录。

**seeds-of-chaos-0.4.16-pc（仅隔离 extract 对照，未重跑画面）**

| | 基线 H 1.87.20 | Debug 修复版 | 差异 |
|---|---|---|---|
| 项目条数 | 99,261 | 99,350 | +89 |
| `Kind=ui` | 0 | 90 | +90（`Start Game`/`Load Game`/`Preferences`/`Help`/`Quit Game`/`Save Game`/`Main Menu`/`End Replay`/`Text Speed`/`Auto-Forward Time`/`Music Volume`/`Yes`/`No`…） |
| 非语法噪声 `who is not None` | 存在 | 已过滤 | -1 |

说明：seeds 是英文游戏，界面页签/设置项在 `screens.rpyc` 同样是 `_("...")`；修复后真正进入项目，后续可正常翻译并写入覆盖层。
本轮时间未再起 seeds 画面做 OCR，不把它写成已视觉验收。

**HeroPartyMustFall 0.6.2（源码 `.rpy`，仅隔离 extract）**

- Debug 修复版：`扫描 52 个脚本，提取 70456 条对白/选项`，其中 `Kind=ui` **86 条**，含 `Back`、`History`、`Skip`、`Auto`、`Save`、`Q.Save`、`Q.Load`、`Prefs`、`Start`、`Continue`、`Paths`、`英雄团队必须倒下0.6.2` 等。
- 该副本 `game\traceback.txt` 是样本自带历史错误：`File "renpy/common/00start.rpy", line 282 ... ScriptError: could not find label 'start'.`（日志 2025-11-06）。
  所以不声称该样本通过启动验收；修复只补提取，不负责修样本/汉化补丁本身。

### 2.5 Ren'Py 未覆盖点/下一步

- 已有官方 `game\tl\<语言>` 目录的游戏：现有 `DetectLanguages/MatchLanguage` 会匹配中文块并在覆盖层写 `translate <lang> strings` + `config.language`；
  本轮样本 TheHeroine 实际只有 `game\tl\None`（`tl\english` 在归档内不在 game 目录），seeds/HP 无 tl 目录，**多语言硬编码切语言样本本轮未取得运行时证据**，保持历史边界说明。
- 仍有短界面文案如果不带 `_()` 包装就不会被高精度规则回收（为准确率有意保守）；若后续遇到，可按样本证据扩展，不建议盲扫全部 pickle 字符串。
- `RpycScanner.TryClean` 的通用短串/括号规则本轮未改；修复集中在 RenpyAdapter 高精度回收，避免影响其它调用方。

---

## 3. Unity/XUnity：A Small Village 真实注入、静态导出、后端协议与提取缺口

### 3.1 隔离安装与真实加载

- 样本隔离副本：`other\unity\A Small Village_v0.7`（Unity 2019.1.0f2 Mono）。
- H `xunity --install --from other\offline\xunity-bepinex5 --port 8771` 成功（exit 0）：复制 4 项，字体选择 `Microsoft YaHei`，
  新建 `BepInEx\config\AutoTranslatorConfig.ini`（`Endpoint=GoogleTranslateCompat`，`Language=zh`，`[Google] ServiceUrl=http://127.0.0.1:8771/`，`[Custom] Url` 同地址）。
- 直接启动副本 exe（非 GTBox 宿主，也无其它注入器）：`BepInEx\LogOutput.log` 确认
  `BepInEx 5.4.23.2 - A Small Village`、`Running under Unity v2019.1.0.2698131`、
  `Loading [XUnity Auto Translator 5.6.1]`、`Loaded XUnity.AutoTranslator into Unity [2019.1.0f2] game.`、
  `Loading [XUnity Resource Redirector 2.1.0]`。**BepInEx/XUnity 确实安装并加载，不是“没注入”。**

### 3.2 静态导出路径（`GTBox.txt`）真实生效

- H `xunity --game <副本> --export auto`：按配置 `Language=zh` 写到 `BepInEx\Translation\zh\Text\GTBox.txt`，本轮导出 83 条（含把 6 个已知主菜单串加入项目副本的标记条目）。
- 启动真实 exe 到主菜单，OCR（`unity-asmallvillage-start-ocr.txt`）：

```
〖 GT 译 〕 N EW GAME    〖 GT 译 〗 CONTINUE    〖 GT 译 〕 SETTINGS
〔 GT 译 〗 SCENE GALI-#R*'    〔 GT 译 〕 CREDITS    〖 GT 译 〕 EXIT    〖 酊 译 〕 Copyright ...
```

六个主菜单按钮全部显示【GT译】前缀，证明 **BepInEx/XUnity 的运行时替换 + GTBox.txt 静态译文表 = 真生效**；
此时后端 `xunity-serve` 仍在运行但日志无命中（菜单命中静态文件，无需请求）。同时 `_AutoGeneratedTranslations.txt` 出现未带标记的中文机翻（如 `Q.LOAD=负载量`、`SAVE=保存`、`W I P=在制品`），
说明未命中条目被 XUnity 自己的端点翻译了，不是来自 GTBox（环境里 XUnity 自行触发了在线兜底；GTBox 本身未上传任何内容）。

### 3.3 后端路径为什么“0 命中”（确定性根因）

1. 移除 `GTBox.txt`、清空 `_AutoGeneratedTranslations.txt`，保持安装器原配置 `Endpoint=GoogleTranslateCompat`，重启 `xunity-serve --miss-status 503` 与游戏。
2. 结果：OCR 主菜单显示 `新游戏/继续/设置/场景画廊/退出` 等**无【GT译】标记的机翻**（`unity-asmallvillage-backendonly.png`）；
   `_AutoGeneratedTranslations.txt` 写入 `SCRIPT NAVIGATOR=脚本导航器`、`Q.LOAD=负载量`、`LOAD=负载`…（无标记）；**后端日志 0 命中 0 未命中**。
3. XUnity 官方 README（副本内 `BepInEx\plugins\README (AutoTranslator).md` 第 200-204 行）写明：
   `GoogleTranslateCompat` = *same as GoogleTranslateV2 (online google translation service), except requests are served out-of-process*；
   它不是 Custom HTTP 端点，`[Google] ServiceUrl` 这条“可选改写 Google API 地址”并不把 GoogleCompat 接到 GTBox。
   官方本地 HTTP 自定义端点的名字是 **`CustomTranslate`**（README 第 232-240 行示例 `Endpoint=CustomTranslate` + `[Custom] Url=http://...`）；
   GTBox 旧文档/安装器写的是 `Endpoint=GoogleTranslateCompat`，并且此前把 `Endpoint=Custom`（少 `Translate`）当成“官方 CustomTranslate.dll 坏了”的原因。
   结合 `src\GTBox.Core\CommandLine\XUnityInstallCommand.cs` 的 `WriteConfig`：新建/更新配置时固定写 `Endpoint=GoogleTranslateCompat`，因此**所有按当前安装器配置的 Unity 游戏都不会访问 GTBox 本地后端**。
4. 验证：只在隔离副本把 `BepInEx\config\AutoTranslatorConfig.ini` 的 `Endpoint=GoogleTranslateCompat` 改为 `Endpoint=CustomTranslate`（保留 `[Custom] Url=http://127.0.0.1:8771/`），重新启动游戏：
   - GTBox 后端日志（`unity-xunity-serve-customtranslate.log`）出现真实命中：
     ```
     命中 Select a script to play  →  【GT译】Select a script to play   [1/1]
     命中 Confirmation message.  →  【GT译】Confirmation message.   [2/9]
     ```
     （日志头部“Endpoint=GoogleTranslateCompat”只是 `XunityServeCommand` 的固定帮助文本，实际配置以 ini 为准。）
   - `_AutoGeneratedTranslations.txt` 只写入两条带标记命中：`Select a script to play=【GT译】…`、`Confirmation message.=【GT译】…`；
   - BepInEx 日志里没有 `Could not find the configured endpoint`，说明官方 5.6.1 的 `CustomTranslate.dll` 可用；此前报错是 endpoint id 写错（`Custom`）。

**结论（Unity 后端 0 命中的唯一直接原因）**：`xunity --install` 写入的 `Endpoint=GoogleTranslateCompat` 指向在线 Google，不是 GTBox 后端。
**精确最小修法（建议由持有 `XUnityInstallCommand.cs` 写权限的 agent/lead 实施，本子任务未越界改）**：

```diff
- "Endpoint=GoogleTranslateCompat",
+ "Endpoint=CustomTranslate",

- lines[i] = "Endpoint=GoogleTranslateCompat";
+ lines[i] = "Endpoint=CustomTranslate";
```

（位于 `src\GTBox.Core\CommandLine\XUnityInstallCommand.cs` 的 `WriteConfig`；`XunityServeCommand.cs` 打印的帮助同时把 `[Service] Endpoint=Custom` 改成 `CustomTranslate`。已有安装的游戏重跑一次 `xunity --install --game <游戏>` 即会走已有 cfg 分支改写 Endpoint，无需 `--force` 重装二进制。）
`XUnityBackendServer.cs` 的 Custom 协议 `GET /?from=&to=&text=` 已经实现且被真实 XUnity 请求命中，不需要改后端协议。

### 3.4 另一个稳定性风险：`--miss-status 503` 会让 XUnity 关闭端点

- 上面的 CustomTranslate 复跑中，命中 2 条、未命中 9 条；未命中返回 HTTP 503+空体（安装器/宿主默认 `RuntimeTranslationPrep` 使用 503）。
- BepInEx 日志（`unity-bepinex-log-customtranslate.log`）出现 9 次 `Error occurred while retrieving translation ... (503) No Translation`，
  末尾 `[Error :XUnity.AutoTranslator] 5 or more consecutive errors occurred. Shutting down translator endpoint.`。
- 即：**只要连续遇到 5 条没翻译的串，XUnity 会把端点停掉**，后续即便有译文请求也不会再发。用户体感是“翻着翻着不翻了/缺斤少两”。
  后续建议：要么尽量完整翻译项目，要么评估未命中返回 200 但避免 XUnity 将原文=原文永久缓存的协议方案（需真实样本复测；本轮未冒险改后端默认行为）。

### 3.5 Unity 提取阶段“缺斤少两”（本轮未修，记录确凿证据）

- A Small Village 隔离副本真实 `extract`（H 1.87.20）：`Assembly-CSharp.dll：2 条；resources.assets：119 条；提取 121 条`。
  121 条里大量是 `Font Material/Font Texture/Stencil ID/Master Volume` 等 Unity 内部样式/属性串，`Naninovel` 剧情与主菜单真实标签（`NEW GAME`/`CONTINUE`/`SETTINGS`/`SCENE GALLERY`/`CREDITS`/`EXIT`）**0 条命中**；
  所以即使注入、后端、字体都正常，**游戏画面上大部分串在项目里没有原文，自然没有 GTBox 译文**。这是 Naninovel 资源未被现有 `UnityAdapter/UnityBundle` 提取覆盖的独立问题（不在本轮 4 个允许修改文件内）。
- 现实可行的兜底（不加新功能）：利用 XUnity 自己生成的 `Translation\zh\Text\_AutoGeneratedTranslations.txt` 通过现有 `xunity --import` 回填项目再校译/重导；或后续专门补 Naninovel 资源提取。当前 `xunity --export` 只导出项目已有译文，不能创造缺失的抽取覆盖。
- 字体：本轮 A Small Village 采用 `OverrideFont=Microsoft YaHei`，OCR 能看到正常中文渲染，无方框；TMP/IL2CPP 字库问题未在本轮样本验证。

### 3.6 Unity 样本矩阵

| 样本 | 类型/版本 | 本轮做了什么 | 注入加载 | GTBox 译文生效证据 | 结论/缺口 |
|---|---|---|---|---|---|
| A Small Village_v0.7 | Unity 2019.1.0f2 Mono（Naninovel） | 真实 extract、离线 install、export、xunity-serve、直接启动到主菜单、OCR、BepInEx/缓存/日志 | ✅ BepInEx 5.4.23.2 + XUnity 5.6.1 实际加载 | ✅ 静态 `GTBox.txt` 六菜单全【GT译】；手动 `CustomTranslate` 后端命中 2 条【GT译】 | 安装器 Endpoint 写错（0 命中根因）；提取缺 Naninovel 文本；503 连续错误停端点 |
| GALs_Naughty_Room_v1.1.0 | Unity 6000.0.71f1 IL2CPP metadata v31 | 仅隔离复制 | 未运行（历史 be.793 加载日志不等于本轮验收） | 无本轮证据 | 需 BepInEx6 BE（约 33MB，离线未备包/默认关自动安装）+ XUnity IL2CPP；TMP/字库风险仍在 |
| IVAV -2nd Girl-_Ver1.2.0 | Unity Mono（约 12.3 GB） | 仅隔离复制 | 未运行 | 无本轮证据 | 留待下一轮用相同离线流程复测 |

---

## 4. 本轮文件清单与验证范围

**代码（仅 1 个文件）**

- `src\GTBox.Core\Engines\RenpyAdapter.cs`（+120/-2）：
  新增 `MarkedUiString`/`ScanMarkedUiStrings`/`ExtractMarkedUiStrings`/`UnescapePyLiteral`/`PythonNoneExpr/IsPythonNoise`；
  三条提取路径接入；跳过自生成覆盖层文件；对白/选项提取与写回逻辑不变。
- 未修改 `RenpyTranslationOverlay.cs`、`XUnityBackendServer.cs`、`UnityXUnity.cs`、`XUnityInstallRunner.cs`；
  Unity 精确修法见 3.3，待 lead/有权限 agent 合入。

**报告/工具/证据**

- `docs\evidence\other-engines-compat-2026-12-21.md`（本报告）
- `docs\evidence\other-engines-20261221\`：TheHeroine 基线/修复标题与正文 OCR+截图，A Small Village 静态/仅后端 OCR+截图，
  CustomTranslate 后端命中日志、AutoGenerated 命中表、ini。
- `tools\compat-other-engine\`：`ocr-box`（带文字框的 Windows OCR）、`rpyc-probe`（pickle 字符串探针）、
  `capture-window.py`（窗口前置/点击/截图）、`README.md`（复现命令）。
- 隔离运行根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\other\`（原始证据在 `evidence\`，源码探针在 `tools\`，样本在 `renpy\`、`unity\`）。

**验证范围与未完成项**

- ✅ Debug CLI 构建 0 错误；TheHeroine 修复后真实 extract/apply/启动/标题菜单+正文 OCR；
  ✅ seeds 修复前后 extract 对照；✅ HeroPartyMustFall 修复版 extract；
  ✅ A Small Village 离线安装、真实加载、静态导出 OCR、后端 0 命中复现、手改 `CustomTranslate` 后真实命中。
- ⏳ 未运行全量 App selftest（本轮只构建 Core/Cli Debug 并真机验证；`SelfTest.TestRenpy` 夹具无 `_()` 字符串，预期计数不变，但需回归时跑一次全量）；
  ⏳ 未修改 `XUnityInstallCommand.cs`（写作用域外）；未对 seeds/HeroPartyMustFall/Unity IL2CPP 做完整画面验收；未 commit/push。
