# Bastion Mono XUnity 深化：level* TMP 富文本/短 UI 提取、警告正文替换边界、SourceLang/噪声/安装日志/后端日志修复（2026-12-21）

> 任务：task-97（承接 task-95）。只操作隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-unity-xunity\`（新副本 `bastion-deep\`，新数据 `data-bastion-deep\`、`data-bastion-check\`、`data-sav-deep*\`、`selftest-work-deep*\`），原件只读、未联网上传/下载、未改版本号、未 commit/push/Release/签名；H 安装版 `H:\Game\Other\GTBox`（1.87.24，`6de8e2e`）仅用于对照版本/未修改。所有真机结果来自**本轮新建的隔离 Debug 构建**（`new-unity-xunity\bin\cli-deep\`、`selftest-art-deep\`），没有覆盖共用 bin 或 H。
> 改动均在 lead 授权的写作用域内：`UnityAdapter.cs`、`UnityXUnity.cs`、`Cli.cs`（仅 `Extract` 新建项目 SourceLang）、`XUnityInstallCommand.cs`、`XUnityBackendServer.cs`、`XunityServeCommand.cs`、`SelfTest.Unity.cs`、`SelfTest.XUnity.cs`、`tools\compat-new-unity-xunity\`、本报告。

## 0. 结论摘要

| 项目 | 本轮结果 | 判定 |
|---|---|---|
| 警告正文根因 | 18+ 警告正文是 `Bastion_Data\level0` 里一个序列化的 **TMP m_text**（偏移 0x100D4，长度前缀 0x16d=365 字节，UTF-8 带 `<color>`/`<size>`/换行）；旧 `UnityAdapter.FindSources` 只扫 `*.assets`/bundle **不扫 `level*`**，且 `LooksLikeProse` 拒绝 `<` 开头、字母占比低的富文本 → 双漏 | ✅ 已定位 |
| 提取修复 | 新 `UnityAdapter` 扫描 `*_Data/levelN`、剥 TMP 标签后判自然语言（**原文保留标签与换行**）、短 UI 白名单、TMP/Shader 属性与对象名过滤、跨文件去重。干净 `bastion-deep` extract：**226 条**（旧 640），警告富文本 **1 条 365 字符完整入项目**；`Continue/Quit/New Game/High Scores/Gallery/Credits/Display Mode:/Full Window` **8 个菜单首次提取直接命中**（旧 0）；`SourceLang=en`；旧 500 左右 TMP/材质属性噪声 0 条 | ✅ 提取修复成功 |
| 警告正文真机替换 | 静态 `GTBox.txt` 同时写入 365 字符富文本 key 与 6 个纯文本片段 key（`Attention!` + 正文 5 句），真实启动 `Bastion.exe`：**警告页 OCR 标题与正文仍全部英文**。后端未命中 key 日志证明 XUnity 5.6.1 只向后台请求过纯文本片段 `Attention!`（及主菜单 `v6d`），**正文 5 句从未请求**；补齐片段静态 key 后 `Attention!` 不再请求后端（静态表命中），画面仍不变；BepInEx 仅有 2 条 `TMP_Text_SetCharArray_Hook3` 无法挂载 Warning | ❌ **未修好**：不是提取/词典/缓存遗漏；是 XUnity 5.6.1 对 TMP 1.4.0 富文本/启动首场景文本的运行时替换边界。正文可提取、可翻，但当前 XUnity 外挂替换不了；不建议本轮硬改插件 |
| Logo `Bastion` | 资源字符串搜索没有独立标题串（只有 `app.info` 的 `Impy.Bastion`、类名 `BastionRoom`、对白/长句中的 “Bastion”）；全轮后端请求无 `Bastion`；未请求=未捕获。判定为位图/Sprite 美术 Logo（未做贴图解码/像素级确认） | 不可文本翻译（如实标） |
| SourceLang | 根因：`Cli.Extract` 新建 `TranslationProject` 未赋 `SourceLang`，模型默认 `"ja"`。已改：显式 `--from` 优先；Unity 未指定时用已有 `TextFilter.GuessLanguage(segments)`，否则 `extractOptions.SourceLang??"en"`；旧项目在 `UnityXUnity.Import` 中安全纠偏（unity + SourceLang 空/auto/ja + ≥20 拉丁片段 + 0 CJK → en）。真实验证：新 extract `SourceLang=en`；旧 650 条 Bastion 项目（ja）走新 `xunity --import` 后变 `en`（650 条不变） | ✅ 已修并验证 |
| 短 UI/噪声（Bastion） | 226 条 = Mono 73 + assets 40 + level* 113；菜单/警告/帮助/提示/结局条件完整；残留少量白名单副作用（`globalgamemanagers.assets` 的 `Save`/`Start`、小写 `credits`），TMP 属性类噪声 0 | ✅ 达到提纯/召回目标 |
| A Small Village 回归 | 新 extract **100 条 / 87 唯一**（旧 raw 121 条含重复与噪声，旧项目后因缓存回填到 160 条/116 唯一）；**六菜单 NEW GAME / CONTINUE / SETTINGS / SCENE GALLERY / CREDITS / EXIT 全部直接命中（旧 0 直接命中）**；`SourceLang=en`。首轮 49 唯一漏掉真实设置标签后扩白名单，已找回 `Language:`/`English`/`Option B/C`/`QUICK LOAD`/`BASIC SETTINGS`/`CG GALLERY`/`BGM Volume` 等；仍缺 `1. Empty`、`1280 x 720 @ 60Hz`（旧项目里是 XUnity 运行时缓存回填项，需真机运行后再 `--import`，非本次静态漏提；`1. Empty` 类需运行时生成） | ✅ 菜单无回退且首次直提；原始条数 121→100 系去重/去噪所致，需知悉 |
| 安装日志文案 | 根因：`--from` 的 BepInEx 目录自带 `plugins\XUnity.AutoTranslator`，`CopyBepInExFrom` 已把它复制进来，随后 `hasXUnity=true` 走“已装，跳过”。已区分 `hadXUnityBefore`/`installedBepThisRun`，首次离线安装输出 `XUnity：已随 BepInEx 一并复制安装完成`；真实 clean 副本 `--install` 复验通过 | ✅ 已修 |
| 后端命中可观测性 | 旧 `XunityServeCommand` 每 500ms 只看单值 `server.LastHit`，并发/窗口内多条只打印最后一条。后端加 `TryTakeHit`/`TryTakeMiss` FIFO（保留 `LastHit`/`Hits`/`Misses` 原语义）；CLI 每轮排空逐条打印 `命中 …` / `未命中 <key>` + `未命中累计 N`；`200` 原文返回、缓存回填/清理行为不变 | ✅ 已修（self-assertions 见 §4） |
| Debug selftest | **1439 / 1439 PASS**（本轮新增 10 条 Check 全 PASS；给定基线 1430，实际净增 9，日志见 `evidence\deep\selftest-deep-final.log`） | ✅ 通过（隔离 Debug artifacts 构建） |

## 1. 证据与复现环境

- H 安装版版本：`H:\Game\Other\GTBox\build-info.json` → `version 1.87.24`、`sourceCommit 6de8e2ea126e2d695fd43af3ceb495f4066c4f31`（只读，未改 H）。
- 工作副本：`E:\Downloads\DeepSeek\GTBox`（`main 21a6055` + 本任务授权改动；其他代理并行改动未碰）。
- 干净隔离样本：`new-unity-xunity\bastion-deep\`（从原件重新复制，146.3 MB）；`data-bastion-deep\` 独立项目；`data-bastion-check\` 复验提取；`data-sav-deep2\` A Small Village 回归；离线 BepInEx 5.4.23.2 / Doorstop 4.3.0 / XUnity.AutoTranslator 5.6.1 / ResourceRedirector 2.1.0 仍用 `other\offline\xunity-bepinex5`。
- 隔离 Debug 输出：`new-unity-xunity\bin\cli-deep\gtbox-cli.exe`（`GTBox CLI 1.87.24`，0 错误）、`new-unity-xunity\selftest-art-deep\bin\GTBox.App\debug\GTBox.exe`（`--artifacts-path` + `tests` junction）。
- 证据目录：`new-unity-xunity\evidence\deep\`（本报告引用文件均在这里，均在仓库外）。
- 第三轮真机插曲（保留证据 `s3-warning-static*/`）：`xunity --install --port 18771` 写的 `AutoTranslatorConfig.ini` 是 18771，而第一次 harness 把后端起在 18776/18777 → XUnity 日志 `ConnectFailure/积极拒绝`、`Failed: 'v6d'`、`Failed: 'Attention!'`。这是**取证端口未对齐**，不是后端崩溃；改回 18771 后连接/命中正常。另：早期用 `gtbox-cli.exe` 起后端有被并行代理按进程名清理的风险，最终改用 `dotnet …\gtbox-cli.dll` 独立进程取证；`run_e2e.py` 已加前台激活重试（曾有一次截到被其他窗口覆盖的 GTBox GUI，重跑后正常）。
- 本报告的真机主证据：`s4-warning-18771\`（正确端口，静态完整富文本 key）、`s5-warning-misskeys\`（加未命中 key 日志）、`s6-warning-fragments\`（再补 6 个纯文本片段 key）。三次均真实启动到警告页并点击 `Continue` (732,511) 进主菜单。

## 2. Bastion 警告正文与 Logo 根因（task-97 ①）

### 2.1 警告正文是真实 TMP 文本、位于 level0

`Bastion_Data\level0`（109,732 字节）0x100D4 处是 `u32 小端长度 0x16d(365) + UTF-8`，内容（与项目提取原文一致，`\n` 为真实换行）：

```
<color=#FFCC99><size=14>Attention!</size></color>


This game is intended FOR ADULTS ONLY!
You must be over the age of 18 to continue past this point.
It contains a broad range of sexual scenarios, but is primarily focused on voyeurism and NTR.
The sexual encounter scenes are avoidable and can be skipped.
All characters are fictional and are over 18 years of age.
```

- `level0` 同类序列化文件还有 `level1..level26`（约 2.5 MB），含 `High Scores`/`New Game`/`The looming shape of the Bastion...` 等 UI/提示/教程/帮助/结局条件文本；`level0` 里警告后紧跟的就是 `High Scores` 等菜单文本。
- 旧 `FindSources` 无 bundle 时只 `EnumerateFiles(dir, "*.assets")`，**不包含无扩展名的 `level0`**；即使扫到，`LooksLikeProse` 对 `<` 开头直接返回 false、且标签/换行使字母占比不足。这是“extract 没有警告正文/菜单”的直接根因，**不是 XUnity 或字体问题**。
- 另一大类 `level*` 文本是 `时长:说话人:台词 ;时长:说话人:台词` 的对话脚本（如 `31:Lizzie: Hmm, a most enticing clue! ;53:Naomi: ...`，共约 300+ 条长串）。它们是真实剧情脚本数据，但不是屏幕上逐条 TMP 显示的完整 key；本轮**不把整段脚本当普通句子直接收**（避免与 XUnity 单条显示 key 错配），待按显示串解析；未进入 New Game 验剧情对话（见 §6）。

### 2.2 警告正文为何仍不能替换：真机证据链

1. `s4/s5`：`GTBox.txt` 含 **365 字符原始富文本 key + 译文**（`fill_bastion_deep.py`，译文=`【GT译】`+原文，23 条译文；完整文件快照 `evidence\deep\GTBox-deep-warning.txt`）。真实启动：t=10/13/20 警告页 en-US OCR 全文英文、zh-Hans-CN OCR 仅 Quit/Continue 按钮出现 `〔 GT 译 〕`；点击 Continue 后 t=28/36 主菜单仍出现 `〔 GT 译 〕 New`、`〔 GT 译 〕 The looming shape…`、`[GTiäl Hig h Scores`、`[GTm C edits`、`Gallery` 等测试标记。
2. 后端未命中 key（新 `TryTakeMiss` 日志，`s5-warning-misskeys\backend-stdout.log`）：

```
  未命中累计 1
  未命中 v6d
  未命中累计 2
  未命中 Attention!
  未命中累计 3
```

   第 1 次为空 key 探活（miss 计数 +1，无 key）；之后只有 `v6d`、`Attention!`。全轮 **没有任何正文句子**（`This game is intended FOR ADULTS ONLY!` 等）到后端；`_AutoGeneratedTranslations.txt` 只有 `v6d=v6d`（`Attention!` 是富文本片段，XUnity 未持久化自缓存）。BepInEx 无 Error/Exception（只有 2 条 TMP hook Warning）。
3. `s6`：在 `GTBox.txt` 除完整富文本 key 外，再追加 6 行纯文本片段：`Attention!` 与正文 5 句各 `=【GT译】…`（`GTBox-deep-warning-plus-fragments.txt`）。重启后：后端日志只有 `未命中累计 1`、`未命中 v6d`、`未命中累计 2` —— **`Attention!` 不再请求后端（静态表命中）**；但 t=10/20 OCR 的 `Attention!` 标题和正文 5 句**仍然全部英文**；主菜单标记仍正常。
4. 结论：**不是词典/缓存/导入遗漏**。XUnity 5.6.1 在 TMP 1.4.0 下只“看到了”警告标题片段 `Attention!` 并把它当普通翻译单元处理，正文 5 句从未产生翻译请求；连 `Attention!` 在静态表命中后画面也不变。与 BepInEx 日志 `Could not find method for type TMPro.TMP_Text and name SetCharArray and parameters (int[], int, int)` / `Could not hook 'TMP_Text_SetCharArray_Hook3'` 一致——高度怀疑正文经由该未挂上的 `SetCharArray(int[],int,int)` 重载/富文本分段路径设置，或首场景反序列化的 TMP 文本在 hook 生效后只被部分识别；**未做 Assembly-CSharp IL 反编译，最终调用路径未证实**。
5. 后续可选（本轮未做/不建议硬改）：升级 XUnity 到支持 TMP 1.4.0 该重载的版本；或写/找补丁插件在场景加载后主动扫描 TMP 组件翻译；或配置实验 `ForceMonoModHooks/InitializeHarmonyDetourBridge`（本机无新版包、未联网）；或对警告页资产做离线本地化（GTBox Unity 只读，不做）。产品应如实提示：**首场景把 TMP 富文本写在序列化文本里的游戏（Bastion 类）可能只能翻后续菜单，警告页保持原文**，避免把“已提取/有译文”误当“画面必替换”。

### 2.3 Logo 判定

- 对 `Bastion_Data`（排除 Managed/level*）做 UTF-8/UTF-16LE `Bastion` 搜索（`logo-and-sav-compare.txt`）：仅命中 `app.info` 的 `Impy.Bastion`、`globalgamemanagers(.assets)`、`sharedassets12/14/9.assets` 的对白/长句；`level*` 候选中只有 “The looming shape of the Bastion …” 句子；无独立 `Bastion` 标题串。全轮后端从未请求 `Bastion`。→ 标题是位图/Sprite 美术 Logo（不是文本层），**不可文本翻译**；未做纹理解码/像素级确认。

## 3. 代码改动清单（保持最小、不碰其它引擎）

1. **`src\GTBox.Core\Engines\UnityAdapter.cs`**
   - `FindSources`：无 bundle 时在 `*.assets` 之外追加 `*_Data/level<数字>`（仅顶层、严格正则 `^level\d+$`）。
   - `ScanBytes(..., seen, sceneFile)`：跨资源去重（按 `Trim()`）；场景文件用 `LooksLikeSceneText`，assets 用原散文规则 + 新噪声规则；`IsKnownUiLabel` 先于普通判定（放行全大写/单 token UI）。
   - `LooksLikeProse`：`<` 开头先 `StripRichTags` 再判自然语言；原文不剥标签、不改写，保证 XUnity key 与导出原文一致。
   - `LooksLikeUnityNoise`：保留原规则，新增 TMP/出口 ` SDF`/`Atlas`/`Material`、路径/类型尾缀、短括号、单字母控件名（`b card b`/`F care`/`B - exit`）、`ControlPrefixes`、emoji fallback 名、`PropertyWords` ≥2、标题式材质/字体/对象名过滤；UI 白名单优先放行。
   - `ShortUiLabels` + `IsKnownUiLabel`：约 100 个按钮/设置/语言标签（英文、语言名、选项 A-D、`1. Empty` 式槽位、`1280 x 720 @ 60Hz` 式分辨率）；`LooksLikeSceneText`：富文本多行/单行、多行纯文本、句末标点/虚词/长度规则；`LooksLikeMonoDialogue` 对白名单短标签放行（Assembly-CSharp 里的 `YES/NO/LOAD/SAVE/Continue` 等）。
2. **`src\GTBox.Core\CommandLine\Cli.cs`**（`Extract` 新建项目 SourceLang 2 处）：显式 `--from` 优先；Unity 未指定时 `TextFilter.GuessLanguage(result.Segments.Select(s=>s.Original??""))`；其它引擎 `extractOptions.SourceLang??"en"`。已有项目不覆盖。
3. **`src\GTBox.Core\Translation\UnityXUnity.cs`**：新增 `NormalizeLegacySourceLanguage(project)`；`Import` 末尾调用（条件：`EngineId=unity`、SourceLang 空/auto/ja、≥20 条拉丁原文、0 条 CJK 片段 → `en`，并记录原值日志）。`Export` 的 200/缓存逻辑未动。
4. **`src\GTBox.Core\CommandLine\XUnityInstallCommand.cs`**：新增 `installedBepThisRun`/`hadXUnityBefore` 与 `DescribeXUnityInstall(hadXUnityBefore, installedBepInExThisRun, force)`；`CopyBepInExFrom` 后若已带入 XUnity，首次安装输出 `XUnity：已随 BepInEx 一并复制安装完成`；“已装，跳过”仅在操作前已装且本次未复制时出现。
5. **`src\GTBox.Core\Runtime\XUnityBackendServer.cs`**：新增 `_hitHistory`/`_missHistory` FIFO、`TryTakeHit`/`TryTakeMiss`；命中/未命中入队；`LastHit`/`Hits`/`Misses`/`MissStatus`/200 行为保持。
6. **`src\GTBox.Core\CommandLine\XunityServeCommand.cs`**：每 500ms 排空命中/未命中队列逐条打印（`命中 … [H/M]`、`未命中 <key>`），保留 `未命中累计 N` 与结束汇总；`--once` 语义保持。
7. **`src\GTBox.App\SelfTest.Unity.cs`**：+5 条断言（富文本多行原文保留提取、短 UI 白名单 5 键、11 类噪声过滤、重复去重/真卡牌句子保留、对话脚本不强收）。
8. **`src\GTBox.App\SelfTest.XUnity.cs`**：+5 条断言（旧项目 ja→en 英文、含日文保持 ja、首次离线安装文案、后端 3 次命中 FIFO 不丢、miss 200 原文 + Misses/Miss queue 不变）。
9. **`tools\compat-new-unity-xunity\`**：`run_e2e.py`（`ensure_foreground` 重试、`--cli` 支持 `.dll` 经 dotnet 启动）、`probe_strings.py`（字节搜索）、`analyze_levels.py`/`simulate_filter.py`（规则原型与审阅）、`fill_bastion_deep.py`、`README.md`。

## 4. 验证记录

- **构建**：`dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug` 0 错误通过；`dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug -o bin\cli-deep` 0 错误（末次修改后重建成功）；`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --artifacts-path selftest-art-deep` 0 错误。
- **Bastion 新 extract**（`evidence\deep\extract-deep.log`、`project-deep-extract.json`）：`扫描 57 个资源/块，提取 226 条`；`Assembly-CSharp.dll 73`、`level0 41`、`level10 33`、`level2 15`、`level8 7`、`level6 4`、`level15 4`、`level9 3`、`sharedassets9.assets 30`、`sharedassets12.assets 3`、`sharedassets6.assets 2`、`globalgamemanagers.assets 2`、`sharedassets13/3/2.assets 各1`、`level1/4/7/11/12/16 各1`；`SourceLang=en TargetLang=zh-CN`。原文含标签的警告 1 条（`unity|level0` locator 126，len 365）；菜单 8 键直提；旧 `02-bastion-originals.tsv` 中 TMP 属性/材质/控件名/类型名全部不再出现（`extract-deep-inspect.txt`）。
- **Bastion 真机**（`s4/s5/s6`）：见 §2.2；三次均 `WM_CLOSE` 后 0.4s、exit=0、无新增 `UnityCrashHandler64.exe`、无残留；后端由 harness terminate。`s4` 确认完整富文本静态 key 下 OCR 警告仍英文；`s5` 抓到 `Attention!` 未命中 key；`s6` 确认片段静态命中但画面仍旧英文。BepInEx 仅 2 条 hook warning，无 Error/Exception（正确端口后）。
- **SourceLang 旧项目兼容真机**：`data-bastion-oldtest` 复制旧 650 条项目（`SourceLang=ja`），新 CLI `xunity --import` → 日志 `读了 5 个文件、10 条缓存条目，匹配到已有 8 条片段（已保存项目）`，`SourceLang=ja→en`，650 条不变（`old-project-import-lang.log`）。
- **安装日志真机**：`evidence\deep\install-deep-v2.log`：`BepInEx：从本地复制 4 项…`、`XUnity：已随 BepInEx 一并复制安装完成`。
- **A Small Village 回归**（`data-sav-deep2`、`sav-regress\extract-sav-deep2.log`）：`扫描 5 个资源/块，提取 100 条`，`SourceLang=en`，87 唯一；六菜单全 HIT（前三来自 `mono|Assembly-CSharp.dll`，SCENE GALLERY/CREDITS/EXIT 来自 `unity|resources.assets`）；`Language:/English/Option B/Option C/QUICK LOAD/BASIC SETTINGS/CG GALLERY/BGM Volume` 等 HIT。旧 `unity-task80\data` 项目为 160 条/116 唯一（含旧缓存回填）；旧独有 83 项主要是 TMP/Shader 属性噪声（应删）以及运行时缓存生成的 `1. Empty..9. Empty`、`1280 x 720 @ 60Hz` 等；后者仍可走运行时 `_AutoGeneratedTranslations` → `xunity --import` 回填，不是静态提取回退。
- **selftest**：`selftest-art-deep\bin\GTBox.App\debug\GTBox.exe --selftest`（全新隔离 `selftest-work-deep-retry1\{data,appdata,localappdata,temp}`，`tests` junction 指向仓库 `tests`）→ **通过 1439 / 1439，全部通过（55.4s）**。新增 10 条 Check 全 PASS：Unity（levelN 富文本多行保留标签 / 短 UI 白名单 / 11 类噪声过滤 / 重复去重且保留真卡牌句子 / `时长:说话人:台词` 脚本不强收），XUnity（旧项目 ja→en 英文 / 含日文保持 ja / 首次安装文案 / 后端 3 次命中 FIFO 不丢行 / miss 200 原文 + Misses + Miss queue）。此前在 `selftest-work-deep2/deep3` 两次在既有 `TestGlossaryTools` 处报 `glossary.json is being used by another process`（388/389，未执行到 Unity/XUnity 段；疑为并行环境对刚写文件的短暂锁/安全软件扫描），换新目录重试即完整通过；与本轮改动无关。
- **未在 H 1.87.24 上重跑其 selftest**（任务给定 H 基线 1430/1430）；本轮未替换 H/共用 bin/未做 Release；新增断言只在本轮 Debug（见上）。

## 5. 未验 / 未解（如实）

1. **警告正文运行时替换未成功**（只提取成功）。未反编译 Assembly-CSharp 证明正文走 `SetCharArray`；未升级/替换 XUnity 或写补丁插件；不建议把“警告正文已翻”写入任何交付说明，应写“可提取，XUnity 5.6.1 默认替换不了，需新版/补丁或离线本地化”。
2. 未进入 `New Game` 的剧情/对话（时间用于根因实验与回归）；`level*` 中发现的 `时长:说话人:台词` 对话脚本本轮**未拆分、未真机验证**；未验证真实中文语义译文/长译文排版/字体观感（测试均为 `【GT译】+原文`，OCR 无人工目检）。
3. Logo 未做纹理解码/像素级确认，仅由“无独立字符串/无请求/仅见资源名与对白”判为图片/Sprite。
4. A Small Village `1. Empty` 等运行期生成标签不再静态直提；保留原运行时缓存回填路径；未在 1.87.24 H 上复跑完整端到端（只用新 Debug 提取+OCR 真机用于 Bastion；A Small Village 仅 extract 回归）。
5. 其他环境的 `TextFilter.GuessLanguage` 对中英/日英混排 Unity 项目的判定未做多样本回归（本轮仅 Bastion 英文、A Small Village 英文两项；纯日文项目未测，只对 selftest 合成日文项目断言“旧项目纠偏不误改 ja”）；未联网、未下载新版 XUnity/BepInEx。
6. 取证坑：XUnity 请求端口必须与 `AutoTranslatorConfig.ini` 当前端口一致（`--export` 不改端口）；真机 `/tmp`/APPDATA 隔离副本里的日志与 `/evidence/deep/` 同步保存；并行代理启动/清理 GTBox 会抢前台/杀 `gtbox-cli` 进程，已通过 `ensure_foreground` 重试与 `dotnet …dll` 后端规避。

## 6. 隔离证据索引（`new-unity-xunity\evidence\deep\`）

- 提取/原型：`extract-deep.log`、`extract-deep-inspect.txt`、`project-deep-extract.json`、`level-strings.json`、`level-unique-printable.txt`、`level-analysis.txt`、`level-candidates*.txt/json`、`filter-sim.txt`、`bastion-assets-originals.txt`、`logo-and-sav-compare.txt`。
- 译文/导出：`fill-deep.out`、`export-deep.log`、`GTBox-deep-warning.txt`、`GTBox-deep-warning-plus-fragments.txt`、`install-deep.log`、`install-deep-v2.log`、`install-deep-config.ini`、`old-project-import-lang.log`。
- 真机：`s4-warning-18771\`、`s5-warning-misskeys\`、`s6-warning-fragments\`（各含 `summary.json`、`shot-t*.png`、`shot-t*.ocr-*.txt`、`backend-stdout.log`、`backend-stderr.log`）；失败端口对照 `s3-warning-static\`、`s3-warning-static2\`。
- 回归：`sav-regress\extract-sav-deep*.log`、`sav-regress\project-sav-deep*.json`。
- selftest：`selftest-deep-final.log`（完整 1439 PASS 日志）；失败尝试日志保留在 `selftest-work-deep2\data\logs\`、`selftest-work-deep3\data\logs\`。
