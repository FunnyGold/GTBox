# GTBox 1.87.27 更新说明（新导入游戏兼容性第 7 轮 / Round 4）

本版按用户新规则（代码修改默认遵循 ponytail：最小完整改动、必要小测/自检、`shortcut:` 记录已知限制）完成 Round 4：Electron DOM 翻译补齐段落内换行/单内联链接与欢迎页提取；GenericAdapter 容错尾逗号/注释 JSON；H1.87.26 安装版 VX Ace 默认路径定向验收通过；Bastion 警告标题在修好转义+全新玩家设置后已替换，正文仍受 XUnity/TMP 限制；Godot 原生桥 M6 最小控制器真实闭环。仍为本地版本，未 push/Release/签名。

## 1. Electron Sunmeadow DOM 翻译：段落/内联链接/欢迎页提取（最小修复）
- **改动（4 源文件 +185/-8，遵循 ponytail full）**：
  - `RuntimeInjection.cs`：`bySentences` 不再把节点内换行当硬句界（句末空白含换行归分隔符），无标点多行逐行回退；新增 `walkInline` 单内联锚点拆译（保留 `<b>Patreon</b>` 节点/事件，原文映射可开关还原；已知限制写 `shortcut:` 注释）。
  - `ElectronAdapter.cs`：新增 `ExtractTemplateUiTexts`，扫反引号模板里的硬编码 HTML（去标签/块级拆分/内联并入整句）与短 UI 标签（Continue/Loading 等），含 `${…}` 插值跳过。
  - `SelfTest*.cs`：新增4条 Check（2模板提取+2注入脚本兜底）。
- **真实结果**：
  - extract **12,991 → 15,677 条**（JS 34→2,720、模板2,686）；欢迎页 `Thank you for playing / Support on Patreon / Continue / 长段落两句 / 含Patreon整句` 全部进入真实项目（仅 `A GAME BY… v${xn}` 留英文）。
  - 两轮真实 H/Debug+隔离测试项目（无手写键，仅用真实 extract 的62译段）：A `round4-extract` DOM全中文（除版本行+URL），zh OCR识别“阳光牧场标题/感谢游玩/由独立开发者制作/每一次更新…/在 p•tr•on 关注开发进展…/继续游戏”等；WM_CLOSE gameGone1475/overlayGone1475/mainFg1475ms/residual0 PASS。
  - B `round4-sentences` 旧逐句种子：stats installed true/enabled true、**hits=19 sentenceHits=6 nodes=962**；第2句 `【GT测试】每次更新、每个场景、每个新功能都在业余时间完成。` 已译；第3句整句 `【GT测试】在 Patreon 关注开发，第一时间看到更新，并帮助改善制作游戏的硬件。` 译出且 `<b>Patreon</b>` 保留；console2条/exception0；覆盖层UIA“运行时翻译：开（点击关闭）”；结束游戏 PASS（gameGone931/overlayGone0/mainFg0/residual0）。
  - **Continue 真实点击**：译后按钮 `【GT测试】继续游戏`(viewport 662,576,261×52)→进入开局/剧本选择画面（非世界场景）；DOM出现 `【GT测试】阳光牧场标题 / Coming home to the farm, and to her / 继续游戏 / 【GT测试】阳光牧场 / 新的旅程 / 选择 / Space / 开始 / A game by… / Dev Tools / Graphics`；stats hits=21/nodes=994；zh OCR认出“继续游戏/阳光牧场/新的旅程/Space 开始”；`Coming home…` 在 campaign.json#1/#3 已提取但种子未映射故留英文（说明后续 DOM 文本可译）；未再按 Space 进世界场景，canvas/游戏内对话覆盖边界未验。Continue 后 harness WM_CLOSE 仍 PASS（gameGone1221/overlayGone1607/mainFg1607ms/residual0）。
- **限制**：inline 仅单内联锚点且译文需保留锚点字样；extract 正则模板扫描仍有少量引擎/开发者工具标签噪声；Continue后仅到开局选择画面，未进世界场景/未验 canvas 内文字。报告 `docs\evidence\electron-sunmeadow-translate-followup-2026-12-22.md`，证据 `docs\evidence\electron-sunmeadow\{round4-extract,round4-sentences,round4-continue}\`，工具 `tools\compat-electron-sunmeadow\`。

## 2. GenericAdapter 容错尾逗号/注释 JSON（wifes_bedroom）
- **改动（ponytail 最小）**：GenericAdapter 新增私有共享 `ReadJsonOptions{AllowTrailingCommas=true, CommentHandling=Skip}` + `ParseJson`，替换 Extract 与 Apply 两处严格 `JsonNode.Parse`；JSON写出仍用原 `ToJsonString`，其余逻辑不动；`shortcut:` 注明只放宽 System.Text.Json 原生两项，单引号/无引号键/NaN仍失败告警。新增 `SelfTest.GenericJson.cs` 3条断言（尾逗号/注释数组与对象、严格JSON不变、坏JSON/代码仍告警；字符串内`,}`/`//`保留且注释不误收；Extract/Apply一致、规范化严格JSON、译文保留其余不变）。
- **真实隔离验收（Debug CLI+独立GTBOX_DATA_DIR）**：基线447条/9文件+两尾逗号告警→**537条/11文件**；新增90/移除0：priestess +23（23/23全部进入）、livestream +67（70字符串中`<3`,`:3`,`8======D`仍0条）；两告警消失。隔离 Apply 填4条译文→更新2文件/4处，回写严格JSON（Python严格json.loads通过），与“原样本容错解析后仅替换4处译文”完整文档语义相等；537条往返4译533不变、3噪声原样保留副本但不在项目；原件哈希未变。
- **未验/风险**：未真实运行游戏，未验 GameMaker 运行时是否读取被改写 dialogue JSON；data.win 主体文本仍不支持；回写会去尾逗号/注释并重排格式（真实两文件仅尾逗号规范化）。报告 `docs\evidence\wifes-json-tolerance-2026-12-22.md`，工具 `tools\compat-generic-json\`。

## 3. H1.87.26 最终安装版定向真机验收（独立代理，真实H）
- **VX Ace 鲁克斯利亚遗迹 PASS**：H1.87.26+70a21a3（SHA256 123FA2FB…D31CB），未设 `GTBOX_RGSS_INJECT`，默认连跑2轮均未黑。主证r2：嵌入RGSS Player 1096×822(4:3) t10/22/35/40 子窗 luma**126.47/126.66/126.67/126.64**、colors**2570/2580/2581/2583**（历史黑屏5.51/8色）；整宿主窗四时点OCR均读到「新的游戏/退出游戏」；**各阶段隔离data\tmp为空、模块枚举totalModules7且0个GTBoxRgssProbe模块、data递归0探针产物、日志无注入记录**；UIA关闭 game/host/main回前350/352/352ms、残留0、主窗可见前台。r1也亮但子窗被`[GT译]`成人警告翻译浮层覆盖(luma39.6/colors74非黑)，t35去除覆盖后126.55/2572；整窗OCR有菜单；如实单列未冒称子窗普通标题像素。
- **MZ Mogitate quick PASS（仅亮屏/嵌入/存活/关闭）**：H1.87.26子孙树 Chrome_WidgetWin_1标题「春花结实好时光 v1.01」嵌入1264×822；t12/t24 luma153.62/153.54、colors1590/1588（与1.87.25 153.61/1589同量级）；关窗432/434/434ms、残留0；本次整窗OCR空、子窗仅噪声`u2^0`，**不声称菜单OCR正证**。
- **H CLI抽查 PASS**：XUnity已装副本输出「BepInEx/XUnity：已装，跳过（--force 可重装）」；另一自有副本走离线`--from`输出「BepInEx：从本地复制4项」「XUnity：已随BepInEx一并复制安装完成」，配置 Endpoint=CustomTranslate/Language=zh/OverrideFont=Microsoft YaHei；`godotoverlay --run-copy` 对隔离BDCC已有项目6.7s exit0，明确告警46801条按`.tscn40840/.txt4534/.tres1217/.json210`、非白名单42057不写、已填210/实际写入210/跳过0，meta WrittenTranslations=210/Skipped=0。
- **未验/风险**：rux仅2轮默认样本，不能量化偶发黑概率；未回归`GTBOX_RGSS_INJECT=1`/F8/脚本路径；CLI未实启Unity/Godot。报告 `docs\evidence\release-1.87.26-targeted-verify-2026-12-22.md`，证据 `tools\compat-verify-18726\`。

## 4. Bastion XUnity：修好转义+全新设置下警告标题已替换；正文仍受TMP1.4路径限制
（本轮无产品源码改动，仅报告/工具；使用1.87.26修复的 `\=` 转义与全新隔离 LocalLow）
- **安全全新配置方法**：`run_with_fresh_locallow.py` 把真实 `LocalLow\Impy\Bastion` 临时改名并在原路径建junction指向空隔离目录，运行后finally删junction还原；原settings.sav/awards.sav/Player.log时间大小未变。单纯改进程USERPROFILE无效（Unity走Shell Known Folder）。
- **重测结果**：干净Bastion-r4 + H1.87.26 install/extract226/SourceLang=en/31测试译文；export `GTBox-r4.txt` 3139B/31条，富文本key中 `=` 已为 `\=`（`<color\=#FFCC99><size\=14>Attention!</size></color>…`、`<sprite\=5>\=`）；`Attention!=【GT译】Attention!` 与正文5句、菜单在表内。全新配置首跑（全屏1920×1080）：EN OCR `Attention! This game is intended FOR ADULTS ONLY! …`；ZH OCR `〖GT译〗 Attention! This game is intended FOR ADULTS ONLY! … [GT译] 0 [GT译] Continu` → **标题 Attention! 前已出现【GT译】标记（标题已替换）**，Quit/Continue也有标记；**正文5句仍全英文无标记**。后端只记录空key探活、`未命中 v6d` 等，没有正文/标题请求（标题静态命中，正文从未进管线）；自缓存仅`v6d=v6d`；BepInEx仅Hook3 Warning无Error；exit0.4s。
- **8个配置变体+每变体全新LocalLow重测**（基线/MaxCharactersPerTranslation=600/HandleRichText=False+Max600/ForceMonoModHooks/官方ALT+U×2/GeneratePartialTranslations/IgnoreVirtualTextSetterCallingRules/DisableTextMeshProScrollInEffects）：**8/8标题均标记成功、正文均全英文**（gt_zh=3=标题+Quit+Continue，body_marked=false），全部exit0.4s。→旧矩阵失败非旧表假象；正文不是提取/转义/词典/后端/长度/富文本开关/热键问题，**XUnity5.6.1对该TMP1.4警告正文设置路径未进hook**（未反编译游戏IL最终定位），需新版/补丁插件/离线本地化。
- **New Game回归**：警告→Continue→主菜单可读标记New/The looming shape…/High Scores/Gallery/Credits正常；New Game面板`【GT译】Start`；Start→剧情`STDDBen: STDDOh. Well, there it is. GTCESki`/`囗囗DBen…` → **对白已替换成功但TMP剧情字体缺中文，显示方块tofu**。
- **CJK TMP font bundle可行性**：本机不能离线生成——无Unity Editor/Hub，仓库/离线包无TMP FontAsset/可用bundle/生成工具；系统msyh.ttc/simhei/simsun/msjh/Deng均微软商业许可不可复制进仓库分发；XUnity README明确TMP只认asset bundle（Unity2018+按游戏目录内bundle路径或针对目标游戏定制；官方预构建仅Unity2018/2019且测试不充分）；OS字体族名实测失败。需要 **Unity2021.3.13f1+TMP1.4.0匹配的合法CJK TMP FontAsset asset bundle**（字体素材需分发许可如Noto Sans SC/OFL），现有`--tmp-font <bundle>`/`UnityTmpFontPath`会复制到`BepInEx\fonts\<name>`并写OverrideFont/FallbackFontTextMeshPro；本轮无bundle不能宣称剧情中文可读。建议后续加“TMP需自备CJK TMP FontAsset bundle --tmp-font”提示（本轮未改）。
- **回归**：A Small Village H1.87.26 extract100条/87唯一/六菜单直提；selftest最终主代理集成 **1450/1450 PASS**。报告 `docs\evidence\bastion-warning-retest-2026-12-22.md`，证据 `new-unity-xunity\evidence\r4\`，工具 `run_with_fresh_locallow.py`/`run_r4_config_retest.py`。

## 5. Godot 原生桥 POC M6（experimental，未进产品）
报告 `docs\evidence\godot-native-bridge-m6-2026-12-22.md`，源码 `experimental\godot_bridge\controller.py` + `test_controller.py`，README `experimental\godot_bridge\README.md`：
- **按ponytail最小实现**：复用现有injector/DLL/`verify_bucket.py`，仅新增injector `--control-file`（50ms轮询提前结束观察）和标准库Python控制器 `GodotBridgeController(game_exe,map_file,state_dir,game_args,observe_ms)`：start()先校验已登记桶→启动injector(`--suspended-inject --graceful-unload --control-file`)→等hooks_installed匹桶→返回running/bucket/pid/hooks/target_alive；health()只读回执/报告/存活→running/degraded/stopped_clean/failed/not_started；stop(timeout_s)写控制文件走原安全卸载并校验module_unloaded/alive_after_unload/unload_worker_clean；支持run(duration_s)/with/CLI。不写额外服务/网络/配置抽象，已知限制用`shortcut:`。
- **真实pone4.6**：ready state=running/bucket=godot_4_6_0_x64/pid50208/hooks_installed=true/target_alive=true；按需stop.control后exit0，报告**181/181捕获、applied=1/1（Auto→自动档，text_applied“自动档”）、drop0/unconsumed0**；alive_after_observe=true/unload_worker_clean=true/module_unloaded=true/alive_after_unload=true；无残留。4个mock单测全过；未知桶host_stub被拒exit1无状态产物。
- **RichText/Font**：真实pone控制器轮RichText三钩子计数均0（仅Label181）；新增Font::draw_string在pone4.6只读静态定位（绑定字符串RVA0x4f4fcb7，候选目标0x14c3d40，多栈参+间接分派wrapper，ABI未校准）——**未安装Font钩子/未读参数/未改渲染**；第四桶未做不宣称。
- **边界**：控制器真实自检只跑pone4.6，Mobhent/GoingFlat未回归；无服务守护/HTTP/RPC/自动重启/真实Provider/产品csproj接线；控制器被强杀不会代为卸载游戏内DLL；仍实验级非默认产品注入路径。最终二进制 DLL `021B8D55…ECA24`，injector `6FB98AC1…F76D29`，证据 `tools\compat-godot-native\evidence\m6\`。

## 6. 最终交付（待构建补齐）
- 版本1.87.27；主代理集成Debug构建0错误、仓库根+全新隔离数据 selftest **1450/1450 PASS**（round31-selftest-debug/logs selftest-20261222-030847.log）；待Release/Setup/H安装/H selftest/UIA冒烟/commit/dist补记。


## 7. 最终交付记录（2026-12-22 03:38）
- 代码提交 `abbb5431c7cfd2ef59c788743e499923950307cd`（1.87.27，干净树构建）；docs/冒烟工具收尾提交后续补记。
- Debug 1.87.27+源码构建0错误；仓库根+全新隔离数据 selftest **1450/1450 PASS**（selftest-20261222-031431.log，round31-selftest-final）。
- H 安装版（Setup来自干净abbb543）GUI/CLI **1.87.27+abbb5431…**；H selftest **1449/1449 PASS**（selftest-20261222-032418.log）；H库 **80条/失效0**。
- **发布UIA冒烟**：首次/重跑 88/95、page4 FAIL，唯一根因是鼠标悬停触发 Windows 原生 ToolTip/Popup（“备用引擎回退链”提示，x=785..1920 超出1100窗口）临时出现在UIA快照并被子元素计数；前5版未出现因鼠标上次停靠位置不同，非1.87.27布局回归。按ponytail最小修 `tools\release-ui-smoke\uia-rules.ps1` `Get-UiaVisibleElements`：仅在快照视图排除原生 `ToolTip`、`Popup` 顶层窗口及其同名 `Text` 子节点（不排除主窗控件/不碰几何阈值），恢复UTF-8 BOM兼容PS5.1。重跑最终 **95/95 PASS、6/6页、5/5设置节、exit0**（round31-uia-smoke-H18727-final）；失败两次的原始快照保留在round31-uia-smoke-H18727*作对照。
- 产物：GTBox-1.87.27-Setup.exe 265,224,654B；zip 296,701,072B；两处dist保留 **1.87.26/1.87.27**；dev/main+主仓库clean。**1.87.19–1.87.27均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机验证为隔离Debug/隔离副本/独立数据/H1.87.26 targeted；最终H1.87.27只做H selftest+发布UIA冒烟，未逐款重放Electron/Generic/VX Ace。
