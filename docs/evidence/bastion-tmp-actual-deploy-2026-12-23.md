# 真实 Bastion 直接部署最小 TMP 中文字体方案（task-180，2026-12-23）

> task-180；已加载并遵循 skill `ponytail`：最小、显式 opt-in、仅目标真实 Bastion、不改主产品/版本、未 commit/push/Release/签名、未联网、未复制大字体进仓库、未碰 H 真实库数据；按用户总规则**直接在 `E:\Other\Game\F95Zon\未玩\Bastion v6d - Win` 真实游戏上安装，不复制隔离副本、不额外备份**（仅保存安装前文件元数据/哈希清单用于对比，非备份）。**结果：真实 Bastion 已成功部署并真机验证到 New Game 剧情；豆腐块消失，英文/`【GT译】`标记可读（OCR 小字误识 C3T，不夸大），POC2 fallback/missing0 日志齐全，自然退出无残留。**

## 0. 结论摘要

| 项 | 实际结果 |
|---|---|
| 真实目标 | `E:\Other\Game\F95Zon\未玩\Bastion v6d - Win`（`Bastion.exe 653824B`，`UnityPlayer.dll 29072920B`，`UnityCrashHandler64.exe 1123864B`）；原版 254 个文件/153,423,679B。原版主要文件 SHA-256 部署后仍完全一致：`Bastion.exe 88A0D22C…`、`UnityPlayer.dll 077B1B0E…`、`UnityCrashHandler64.exe AAEFE649…`；**原 254 文件 0 修改、0 删除**（安装前后全量哈希对比）。 |
| 本地离线依赖来源 | 全部来自本机已有、未联网：离线包 `H:\File\DeepSeek\gtbox-compat-20261221\other\offline\xunity-bepinex5`（BepInEx 5.4.23.2 / Doorstop 4.3.0 / XUnity.AutoTranslator 5.6.1 + ResourceRedirector）；安装器 `H:\Game\Other\GTBox\gtbox-cli.exe`（GTBox CLI 1.87.40）只读调用，`GTBOX_DATA_DIR` 指向 tools 工作目录；旧 `bin\gtbox-r20.exe` 仅作本地后端；旧证据 `evidence\r4\GTBox-r4.txt`（3139B）作测试译文表；POC 硬化 DLL 来自 `H:\File\DeepSeek\GTBox\tools\compat-new-unity-xunity\tmp-font-poc\GtboxTmpCjkPoc2.dll`（15360B）。 |
| 已安装组件 | ① BepInEx 5.4.23.2 + Doorstop（`winhttp.dll` 26112B、`doorstop_config.ini` 1460B、`.doorstop_version` 5B、`BepInEx\core\*` 等）从本地离线包复制；② XUnity.AutoTranslator 5.6.1 随离线 BepInEx 一并复制（`XUnity.AutoTranslator.Plugin.Core.dll` 653824B 等）；③ `BepInEx\config\AutoTranslatorConfig.ini` 由安装器新建（`Endpoint=CustomTranslate`、`Url=http://127.0.0.1:18821/`、`Language=zh`、`FromLanguage=en`、`OverrideFont=Microsoft YaHei`、`FallbackFont=Microsoft YaHei`、**`OverrideFontTextMeshPro=` 空、`FallbackFontTextMeshPro=` 空**）；④ 测试译文表 `BepInEx\Translation\zh\Text\GTBox.txt`（3139B）；⑤ 硬化 POC2 `BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll`（15360B，SHA-256 `9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8`）+ 同目录 `font-path.txt`（42B，一行 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`）；未设 env `GTBOX_TMP_CJK_FONT`。 |
| 真机启动与 POC 日志 | 真实 `Bastion.exe` 直接启动（无副本）：XUnity 加载成功（TMP `1.4.0`，Unity `2021.3.13f1`）；POC2 日志：`source=plugin-dir font-path.txt path=C:\Windows\Fonts\NotoSansCJK-Regular.otf` → `probe FontEngine.LoadFontFace(path,90)=Success (0) size=16558780` → `font accepted: family=Noto Sans CJK style=Regular pointSize=90` → `Harmony patched ... fail-open prefix` → `TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2` → `dynamic TMP_FontAsset: GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024` → **`fallback registered: globalAdded=1 fontTables=5 textsUpdated=6 why=awake`** → **`after text update: updated=6 missingChars=0 fallbackCharacters=23 patchCalls=5 patchSuccess=5`** → scene loaded `main menu` → `intro`。BepInEx **0 Error、0 条 TmpCjkPoc2 Warning**（2 条既有 HarmonyX/XUnity `TMP_Text_SetCharArray_Hook3` Warning 未变）。 |
| New Game 剧情 OCR | 真实游戏已有 LocalLow 设置（`settings.sav` 50B，之前已通过警告页），本次启动直接进入主菜单（未显示警告页）；t10 OCR 主菜单 `〖 GT 译 〗 N ew … [GT 译 〗 The looming shape …`（正常）；New Game 点击后 t13.48/16.06 面板（`Sta rt`/`Gall 10` 等）；**t19.19/22/26/32/40.6/48/56/64 八帧均为剧情 OCR：`〔 C3T 译 〕 Ben: Oh. Well, there it Skip`**。对比旧隔离基线豆腐块 `DßT 囗 ÜBen: 囗 … T 囗 囗 O WeII, there it nGTCESki`：**`囗`/`Ü` 缺字方块全部消失**，`Ben:`、`Oh. Well, there it`、`Skip` 英文可读；`【GT译】` 标记已渲染（Windows OCR 把小号中文/GT 误识为 `C3T 译`/变体，且本帧 OCR 未读出 `is.`，属 OCR 识别差异；截图 `shot-t19/22/26/32/40.6/48/56/64.png` 均 48,957B 已存；本模型无图像输入未人工目检，不夸大 OCR 小字）。 |
| 关闭/残留 | `afterClose {"alive":false,"exitCode":0,"waitedSeconds":0.4}`；`final {"gameAlive":false,"gameExitCode":0,"backendAlive":false}`；无残留 `Bastion`/`gtbox-r20` 进程；18821 端口未监听。 |
| 改动清单/回滚 | 真实 Bastion 新增 **65 个文件**（原 254 文件 0 修改/0 删除）；完整差异见 `tools\...\actual-deploy-work\evidence\before-file-list.tsv` 与 `after-file-list.tsv`。**可删回滚**：删除新增的 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version` 与整个 `BepInEx\` 目录即恢复原版目录（原 254 文件未被修改）；仅禁用 TMP 字体 POC 可只删 `BepInEx\plugins\GtboxTmpCjkPoc2\`。详见 §3。 |

## 1. 安装/部署步骤（真实游戏，无副本/无备份）

1. **只读盘点**（同 task-176）：原版仅 5 个顶层项、254 文件；无 BepInEx/XUnity/Doorstop；真实 LocalLow 已有旧玩家设置（`awards.sav` 49B、`settings.sav` 50B、`Player.log` 15580B）。
2. **保存原文件元数据哈希清单（非备份）**：`actual-deploy-work\evidence\before-file-list.tsv`（254 行：相对路径、大小、SHA-256）；随后对比证明 0 修改/0 删除。
3. **本地离线安装 BepInEx + XUnity**（联网禁止；`--from` 必填）：
   `gtbox-cli.exe --cli xunity --install --game "E:\Other\Game\F95Zon\未玩\Bastion v6d - Win" --from "H:\File\DeepSeek\gtbox-compat-20261221\other\offline\xunity-bepinex5" --port 18821`（`GTBOX_DATA_DIR` 指向 tools 工作目录，不动 H 真实数据）。输出：`BepInEx：从本地复制 4 项`、`XUnity：已随 BepInEx 一并复制安装完成`、`字体：使用系统字体族 Microsoft YaHei（OverrideFont/FallbackFont）`、`配置：已新建 ...BepInEx\config\AutoTranslatorConfig.ini`；install exit=0。新增 `winhttp.dll`/`doorstop_config.ini`/`.doorstop_version`/`BepInEx\`；XUnity config 中 TMP 两键保持空（未额外改 XUnity 配置）。
4. **部署 GTBox 测试译文表**：复制本机旧证据 `H:\File\DeepSeek\gtbox-compat-20261221\new-unity-xunity\evidence\r4\GTBox-r4.txt` → 真实游戏 `BepInEx\Translation\zh\Text\GTBox.txt`（3139B，31 条测试译文，含 `【GT译】` 前缀/完整警告/菜单/对白；非产品译文，仅测试验证用；未联网、未调用外部服务）。
5. **部署硬化 POC2**：复制 `H:\File\DeepSeek\GTBox\tools\compat-new-unity-xunity\tmp-font-poc\GtboxTmpCjkPoc2.dll` → 真实游戏 `BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll`；写同目录 `font-path.txt` 一行 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`（仅路径引用系统 OFL 字体，未复制字体）；确认无 env `GTBOX_TMP_CJK_FONT`；未改 XUnity 两 TMP 键（保持空）。
6. **本地测试后端数据（在 tools 工作目录，不写 H 数据）**：用旧 `bin\gtbox-r20.exe --cli extract --game "<真实>"`（`GTBOX_DATA_DIR=tools\...\actual-deploy-work\data-backend`）提取真实游戏 226 条，生成匹配真实路径的项目文件 `707a16b0eb9967b5f7b22dc57c9299d2.project.json`；将本机旧证据 `data-bastion-r4\projects\6acaa5ce….project.json`（234 段/31 译，含测试译文与对白片段）内容复制到新项目文件中（服务端按真实路径 ID 读取）。后端随后由 `run_e2e.py` 以 `--cli H:\...\bin\gtbox-r20.exe --data tools\...\data-backend --port 18821` 启动（仅回环 127.0.0.1，未联网），运行后自动关闭。
7. **真实启动探测**（`probe-start`，times 10/15/20 无点击，`--close-at-end`）：因真实 LocalLow 已有旧设置，直接进入主菜单（`〖 GT 译 〗 N ew …` 可读）；POC2 日志已成功注册 fallback；exit0/0.4s。证实警告页本次不出现（先前已同意），主菜单正常。
8. **真实完整运行**（`run-actual-story`）：times `10,13,16,19,22,26,32,40.6,48,56,64`，actions `12:click:205,80;18:click:1125,832`（主菜单 New Game → 面板 Start），真实窗口 1920×1080；19.19s 起进入 `intro` 剧情并保持到 64s；`afterClose`/`final` 正常，无残留。**未复制/未额外备份游戏或 LocalLow**；运行日志/截图保存于 `tools\compat-new-unity-xunity\actual-deploy-work\`（工具工作产物，非游戏副本）。

## 2. 真机日志与 OCR 证据

- 日志文件：`tools\compat-new-unity-xunity\actual-deploy-work\evidence\LogOutput.run-actual-story.log`（`probe-start` 日志同目录 `LogOutput.probe-start.log`）；真实游戏内 `BepInEx\LogOutput.log` 3005B（SHA-256 `69B7F71FADB4698C96A09B4971F748EA09D715B1E55A723F351CAF697EB409A6`）。
- XUnity/引擎：日志 `Version of TextMesh Pro: 1.4.0.`、`Loaded XUnity.AutoTranslator into Unity [2021.3.13f1] game.`、`The default backend for google translate was overwritten.`（自定义本地后端）。
- POC2 关键日志（完整见上表）：`source=plugin-dir font-path.txt path=C:\Windows\Fonts\NotoSansCJK-Regular.otf`、`probe ... Success (0) size=16558780`、`font accepted: family=Noto Sans CJK style=Regular pointSize=90`、`Harmony patched ... fail-open prefix`、`TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2`、`dynamic TMP_FontAsset: GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024`、`fallback registered: globalAdded=1 fontTables=5 textsUpdated=6 why=awake`、`after text update: updated=6 missingChars=0 fallbackCharacters=23 patchCalls=5 patchSuccess=5`、`scene loaded: main menu` → `intro`；无 TmpCjkPoc2 Warning/Error。
- 既有 Warning（与本 POC 无关，未变）：`[Warning: HarmonyX] AccessTools.Method ... TMP_Text SetCharArray (int[], int, int)`、`[Warning:XUnity.AutoTranslator] Could not hook 'TMP_Text_SetCharArray_Hook3'. Likely due differences...`；`Errors=0`、`Warnings=2`、`TmpCjkPocWarnings=0`。
- OCR 原始文件：`actual-deploy-work\run-actual-story\shot-t*.ocr-zh-Hans-CN.txt`、`ocr-en-US.txt`、`shot-t*.png`、`summary.json`；关键帧：
  - t=10.0：`〖 GT 译 〗 N ew [GT 译 〗 The looming shape Of the Bastion is finally in sight. TWO brothers …`（主菜单可读）
  - t=13.48 / 16.06：`〖 GT 译 〗 N ew [GT 译 〗 Gall 10 〖 GT 译 〗 Sta rt 〖 GT 译 〗 Hig h Scores ()T 译 〗 C edits v6d …`（New Game 面板过渡）
  - **t=19.19 / 22.0 / 26.0 / 32.0 / 40.6 / 48.0 / 56.0 / 64.0：`〔 C3T 译 〕 Ben: Oh. Well, there it Skip`**（含任务要求的 t40.6/48/56/64 四帧；豆腐块 `囗`/`Ü` 不出现；`Ben:`/`Oh. Well, there it`/`Skip` 英文可读；`【GT译】` 标记已渲染为字形，OCR 对中文小字误识 `C3T 译`；本帧 OCR 未捕获 `is.`，不宣称逐词 OCR 完美；截图均为 48,957B，未人工目检）。
- 对比基线（旧隔离证据/前序任务）：无字体 fallback 时真实同类文本 OCR 为 `DßT 囗 ÜBen: 囗 … T 囗 囗 O WeII, there it nGTCESki`（豆腐块/吞字）；本轮真实游戏相同剧情已变为可读字形，无豆腐块。
- 运行后 LocalLow（真实玩家数据，按用户规则未备份）：`Player.log` 16392B 2026/12/23 7:51:21、`Player-prev.log` 15757B 7:49:29、`settings.sav` 50B 7:50:22（游戏正常运行写入；`awards.sav` 49B 未变 2026/12/22 0:14:57）；未删除/修改用户存档，仅正常启动/推进/退出。

## 3. 真实游戏最终改动文件/哈希/可删回滚清单

**总计**：原 254 文件 **0 修改、0 删除**；新增 **65 个文件**（254→319）。新增分布：根目录 3（`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`）；`BepInEx` 根 1、`BepInEx\cache` 2（运行时生成）、`BepInEx\config` 3、`BepInEx\core` 19（离线包）、`BepInEx\plugins` 1、`BepInEx\plugins\GtboxTmpCjkPoc2` 2、`BepInEx\plugins\XUnity.AutoTranslator` 4、`...\Translators` 14、`...\Translators\FullNET` 9、`BepInEx\plugins\XUnity.ResourceRedirector` 2（以上 XUnity 文件来自离线包）、`BepInEx\Translation\zh\Text` 5（1 测试译文表 + 4 运行时自缓存/空表，其中 `_AutoGeneratedTranslations.txt` 109B 是游戏运行生成的自缓存）。完整逐文件哈希：`tools\compat-new-unity-xunity\actual-deploy-work\evidence\before-file-list.tsv`（原版）与 `after-file-list.tsv`（部署+运行后）。

关键文件 SHA-256（均为真实游戏内实际文件）：
| 文件 | 字节 | SHA-256 |
|---|---:|---|
| `winhttp.dll`（Doorstop，离线包） | 26112 | `D3B62F4C9C3E2196EF82603C52D6B98C043A0D6C125C081FD33D7CA3798B41B8` |
| `doorstop_config.ini`（离线包） | 1460 | `4D5C6DFA0F771C6A5B1B0C559ACA0BD0ECE7D08B08FFF894708DC3B73CE73CFC` |
| `.doorstop_version` | 5 | `2744735FEE2EE237E29F592F88AB669DC8D478FCA31E6DA4CAF9A4A1B3ABB7F1` |
| `BepInEx\core\BepInEx.dll` | 127488 | `C65B42034BC8FFB9F0B336E416DC3884E3F99FC5A5A89EB1F2FF7868412322CD` |
| `BepInEx\core\BepInEx.Preloader.dll` | 42496 | `116F8B879B1B87566F5CE30106FC5D5718DA69D3870315D184A4460379A765C7` |
| `BepInEx\plugins\XUnity.AutoTranslator\XUnity.AutoTranslator.Plugin.Core.dll`（5.6.1） | 653824 | `2494ECC74D32EFBCACA541CC41E5E9A37E37B58D74C213036F1EB9ED3438D13D` |
| `...\XUnity.AutoTranslator.Plugin.BepInEx.dll` | 6144 | `638CCAE87686DA8BD1B1785C239D9C17EEF67445A217157E64362CBFCC8599A0` |
| `BepInEx\config\AutoTranslatorConfig.ini`（安装器新建；TMP 两键空） | 3624 | `B1DF32CE6531094FAB7D16C76BD4F9948B40B0F1E36DD365CD02F8ED88CE0EF9` |
| `BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll`（硬化 v0.3.0） | 15360 | `9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8` |
| `BepInEx\plugins\GtboxTmpCjkPoc2\font-path.txt`（一行 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`） | 42 | `1B3321CBA6D46246CE0BC005A7CBF48705C8B4940D4ACD212B6075F39FF23ADE` |
| `BepInEx\Translation\zh\Text\GTBox.txt`（旧 r4 测试译文 31 条） | 3139 | `69198B77A394CEF12A626CDDE907345F4A35FCD63651B8CB359DFAB2C0837A0F` |
| `BepInEx\config\BepInEx.cfg`（首次运行生成） | 5564 | `8443D78F427027C263511CF66EEC454DDF96DEE397D042B4F8E00673D3653719` |
| `BepInEx\LogOutput.log`（本次运行日志） | 3005 | `69B7F71FADB4698C96A09B4971F748EA09D715B1E55A723F351CAF697EB409A6` |

**可删回滚清单（按用户规则，用删除即回滚；未额外备份游戏文件）**：
1. **完整回滚到原版目录**：退出游戏/后端后，删除真实游戏根下 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version` 与整个 `BepInEx\` 目录（含配置/插件/译文/缓存/日志）；原版 254 文件从未被修改，删除这些新增项即恢复原版目录（原版 exe/dll/Data 哈希均已核对未变）。
2. **仅禁用/卸载 TMP 字体 POC（保留 BepInEx/XUnity）**：删除 `BepInEx\plugins\GtboxTmpCjkPoc2\` 目录（`GtboxTmpCjkPoc2.dll` + `font-path.txt`）；不需要改 XUnity 配置（两 TMP 键原本为空）。
3. **仅移除测试译文**：删除 `BepInEx\Translation\zh\Text\GTBox.txt`（及其运行时生成 `_AutoGeneratedTranslations.txt` 等可留可删，XUnity 会重建）。
4. 本次未创建任何正式产品安装/卸载清单，也无隔离副本/备份副本；回滚不涉及 H 数据/主产品。

**工具工作产物（非游戏副本，位于 H:\File\DeepSeek\GTBox\tools\compat-new-unity-xunity\actual-deploy-work\）**：`evidence\before-file-list.tsv`、`after-file-list.tsv`、`LogOutput.probe-start.log`、`LogOutput.run-actual-story.log`；`logs\install-actual.log`、`extract-real.log`、`probe-start.out`、`run-actual-story.out`；`data-backend\`（匹配真实路径 ID 的后端测试项目 234段/31译）、`data-cli\`、`appdata-backend\`、`probe-start\`、`run-actual-story\`（summary.json、shot-t*.png、OCR txt）；以及 `tools\compat-new-unity-xunity\README.md` 追加 task-180 记录。未修改主产品/版本/安装器源码、未 commit/push/Release/签名、未联网下载未知二进制、未复制大字体进仓库（`font-path.txt` 仅指向系统已有 OFL Noto 路径）。

## 4. 真实验证/未验/风险（如实）

- **已真实验证**：真实游戏上安装 BepInEx 5.4.23.2 + XUnity 5.6.1（本地离线包）+ GTBox 测试译文/本地后端 + 硬化 POC2 DLL/插件旁 font-path；真实 `Bastion.exe` 启动、主菜单→New Game→Start→剧情（t19.19..64，含 t40.6/48/56/64）；POC2 配置来源 `plugin-dir font-path.txt`、Noto OTF `font accepted`、`CreateFontAsset(osFont)=ok`、fallback 注册、`missingChars=0 fallbackCharacters=23`；`囗`/`Ü` 豆腐块消失，英文 `Ben:`/`Oh. Well, there it`/`Skip` 可读、`【GT译】`标记渲染；0 Error/0 插件 Warning；自然退出 0.4s/exit0、无进程/无端口残留。
- **未验/限制**：本次真实 LocalLow 已有设置，启动直接到主菜单，**未重新显示/验证警告页**（旧隔离环境警告标题此前已验证可读；正文英文仍是 XUnity 管线问题，字体不解决）；OCR 小号中文误识 `C3T`、本帧 OCR 未读出 `is.`，且本模型无图像输入未人工目检截图；仅测试译文（31 条 `【GT译】` 前缀）与本地离线测试后端，不是正式翻译、未使用外部 API/网络；真实用户找不到/未安装 OFL Noto Regular 时插件 fail-open（此前隔离验证，真实机器当前有该字体）；Harmony 前缀依赖 TMP 1.4.0/Unity 2021.3 内部签名，其它版本未测；2 条既有 HarmonyX/XUnity SetCharArray Warning 未变；真实运行写入 LocalLow `Player.log`/`settings.sav` 等自然游戏数据（按规则未备份）；POC 仍 experimental opt-in，不接产品默认，不捆绑/复制任何字体或商业微软字体。
- **许可/安全**：BepInEx（LGPL-2.1）/XUnity（MIT）/ResourceRedirector 来自本机已有离线包，未联网；Noto Sans CJK OFL 仅系统路径引用，未复制；未安装任何微软字体；回滚删除新增项即可。
