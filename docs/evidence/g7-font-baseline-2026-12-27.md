# G7 字体资产与缺字基线审计（2026-12-27，R127）

> 性质：**只读基线审计 + 独立探针工具**。仓库 HEAD `96c435e9`；安装 H `H:\Game\Other\GTBox` 为 `1.87.88+ac6b237d`（安装 `build-info.json`，与 HEAD 的 `src/tools` 无差异，HEAD 仅多文档提交）。本轮未修改产品源码、未 commit/push/Release、未启动或改写真实 BrokenSky、未写真实 H 数据、未新建游戏副本、未测魔女的侵袭、未复制/下载任何字体二进制、未联网安装依赖。工作树中其它并发代理的改动与本任务无关。

## 0. 结论先行

1. **BrokenSky 当前实际使用的中文字体是 Windows 商业字体 SimHei，而非 OFL 字体。** 真实 `game\gtbox_cjk_font.ttf`（9,753,388 字节）与 `C:\Windows\Fonts\simhei.ttf` 字节级一致，SHA-256 `aa4560dd8fe5645745fed3ffa301c3ca4d6c03cbd738145b613303961ba733b8`；安装 H 的 `selftest-work\RenpyNoiseGame\game\gtbox_cjk_font.ttf`、`selftest-work\FontMv\www\fonts\cjk.ttf` 也是同一哈希。仓库无受跟踪字体文件，H 安装根目录也没有随包 CJK 字体；产品是在 `apply` 时从系统字体目录挑一个复制并重命名（`RenpyTranslationOverlay.EnsureCjkFont`，`src\GTBox.Core\Engines\RenpyTranslationOverlay.cs:40-66`）。
2. **SimHei 的常用中文覆盖是 100%，但生僻字/半角假名/emoji 有明显缺口。** 默认测试串 1,347 个唯一码点：present 1,072、blank 1（U+3000 表意空格，正常）、missing 274；按 present 计覆盖率 79.58%。高频汉字 497/497、日常/界面字 316/316、中文标点 49/50（唯一非 present 为 U+3000 空格）+ 全角拉丁数字 62/62 + ASCII 32/32 全通过；但扩展 B/G 生僻字缺 6 个（𠮷 U+20BB7、𤋮 U+242EE、𠀀 U+20000、𪚥 U+2A6A5、𰻝 U+30EDD、𰻞 U+30EDE）、半角片假名 0/58、emoji 0/186、平假名/片假名各缺 4/1 个变体、`symbols_units` 缺 14 个。**日常中文够用，不等于全 Unicode 够用。**
3. **BrokenSky 当前真实覆盖层里的译文本身，没有 SimHei 缺字。** 只读解析真实 `game\gtbox_translations.rpy`：15,842 条译文（dict 15,731 + `translate None strings` 的 `new` 111；与既有交付报告一致），共 454,726 字符，去重后 2,970 个可检查码点（原始清单 2,971 含换行）：SimHei present 2,969、blank 1（U+0020 空格）、**missing 0**。译文里也没有字面量 `▯ □ ■ �` 等占位符。因此「如果画面还看到 ▯」**不能**再笼统归因于“SimHei 没有这些中文字形”。
4. **BrokenSky 残余 ▯ 的最可能类别是 A 的子情形：字体回退没有覆盖到所有实际渲染样式。** 真实的 `game\screens.rpy:2348-2361` 自定义了 `my_button_color` / `my_button_color12` 两个样式并硬设 `font "GlitchGoblin-2O87v.ttf"`；`screens.rpy:564/573/585/594/...` 的大量画廊/回放文本用这两个样式显示，例如 line 564 的 `text _("{size=20}[lr] first blowjob{/size}")`，而真实覆盖层 `gtbox_translations.rpy:15829-15830` 已把它译为中文。产品生成的样式白名单（`RenpyTranslationOverlay.cs:342-346`）只有 14 个内置样式，**不含 `my_button_color*`**；`_gtbox_text_init_rt` 只在 `kwargs.get("font")` 为真时包装显式传入的 font（同文件 271-277 行），不会补这些按 style 指定字体的 `text`。这些中文仍交给 GlitchGoblin → 预期显示豆腐/方块。**这是静态强线索，不是本轮实机截图结论**（本轮只读、未启动游戏重测）。
5. **字体替换建议**：后续应改用可再分发 OFL 字体（优先 Noto Sans CJK SC / Noto Sans SC、Noto Serif SC、Source Han Sans/Serif CN）并保留回退链/许可文本；本轮只读探测了本机已装的 Noto Sans CJK Regular 与 Source Han Sans CN Regular 作对比：Noto 缺 186/1,347（比 SimHei 的 274 少，多覆盖 𠮷/𤋮/半角假名/中文标点），Source Han CN 缺 188；两者都仍缺 4 个极端扩展 B/G 字，且几乎不含 emoji。Emoji 需单独用 OFL emoji 字体并由引擎实测（本次未验证彩色 emoji 渲染）。**不要**把 SimHei/微软雅黑/宋体/等线/Segoe UI Emoji 等 Windows 商业系统字体复制进仓库或安装包。

## 1. 字体资产核查

| 对象 | 只读实测 |
|---|---|
| 真实 BrokenSky `game\gtbox_cjk_font.ttf` | 9,753,388 字节；SHA-256 `aa4560…33b8`；SimHei；Version 5.03；glyphs 28,562；TrueType `glyf`；唯一 cmap `3/1 format 4`（仅 BMP）；vendorID `ZYEC`；`fsType=0x0008`（No subsetting） |
| `C:\Windows\Fonts\simhei.ttf` | 字节数与 SHA-256 与上完全一致 |
| H 安装的 `selftest-work\RenpyNoiseGame\game\gtbox_cjk_font.ttf`、`selftest-work\FontMv\www\fonts\cjk.ttf` | 同一 SHA-256（是 selftest 运行后产物/夹具，不是安装包内置；H 安装根目录无随包字体） |
| 仓库 `git ls-files` 字体 | 无 `.ttf/.otf/.ttc/.woff/.woff2/.otc` 受跟踪文件 |
| `THIRD-PARTY-NOTICES.md` | 第 11、36、73 行声明：字体为用户自备/系统字体，GTBox 不内置、不分发商业字体，许可由用户确认 |
| SimHei `name` 许可文本 | copyright：`© Beijing ZhongYi Electronics Co., 1995-2005, All rights reserved`；licenseDescription：`Microsoft supplied font. You may use this font to create, display, and print content as permitted by the license terms ... Any other use is prohibited.`；trademark：`Trademark of Beijing ZhongYi Electronics Co., China`。**不是 OFL；`fsType` 与 name 字段只是元数据，不等同完整授权，也不表示可再分发；不构成法律意见。** |
| 安装 H | `H:\Game\Other\GTBox\build-info.json`：version 1.87.88、sourceCommit `ac6b237d…`、Release win-x64；`H:\Game\Other\GTBox` 无根级 CJK 字体；只有 selftest-work 两个复制产物 |

**产品复制逻辑**（`src\GTBox.Core\Engines\RenpyTranslationOverlay.cs`）：
- `EnsureCjkFont` 40-66 行：目标为 `game\gtbox_cjk_font.ttf`；若已存在且 >100,000 字节直接复用（不验字体身份/是否缺字）；否则按 `simhei.ttf → Deng.ttf → msyh.ttc → simsun.ttc → NotoSansCJK-Regular.otf → SourceHanSansCN-Regular.otf → simfang.ttf` 复制系统字体到游戏并重命名。`.ttc` 会被复制成 `.ttf` 文件名，依赖 FreeType 按内容识别；本机 BrokenSky 命中的是第一个 `simhei.ttf`。
- 写覆盖层 `WritePlan` 479 行、旧 API `Write` 505 行调用 `EnsureCjkFont`；复制失败被吞掉，仍会写出译文，生成脚本用文件存在性判断是否启用 FontGroup（327-341 行），失败时可能静默退回原字体 → 需要明示状态/诊断。`Remove` 520 行会删除随覆盖层复制的 `gtbox_cjk_font.ttf`。
- 该做法仅在本地隔离游戏目录使用系统字体，与“不随安装包分发”的声明一致；但实际产物落到用户游戏目录、并可能是受限商业字体，G7 资产统一时应迁移到 OFL 字体并告知用户。

## 2. 覆盖实测（SimHei 与 OFL 候选）

工具：`tools/compat-font-r127/probe_font.py` + `test-suite.json`（README 见同目录）。探针只读 cmap/glyf；`present` 对 TrueType 还要求轮廓非空，`blank` 为空字形（空格类），`missing` 为 cmap 无映射或 glyph 0。每个字体原始/轻量结果见 evidence；原始 stdout JSON/日志在 audit `r127-font`。

| 分类（默认测试串） | SimHei（BrokenSky/H） | Noto Sans CJK Regular（系统已装候选） | Source Han Sans CN Regular（系统已装候选） |
|---|---:|---:|---:|
| common_highfreq 高频汉字 | 497/497 100% | 497/497 | 497/497 |
| common_daily 日常/界面词 | 316/316 100% | 316/316 | 316/316 |
| rare_cjk 生僻字（BMP/扩展 A/B/G） | 10/16 62.5% | 12/16 75% | 10/16 62.5% |
| cjk_punctuation 中文标点/全角 | 49/50（另 1 blank=U+3000，missing 0） | 50/50 | 50/50 |
| kana_hiragana 平假名 | 83/87 95.4% | 87/87 | 87/87 |
| kana_katakana 片假名 | 87/88 98.9% | 88/88 | 88/88 |
| kana_halfwidth 半角片假名 | 0/58 0% | 58/58 | 58/58 |
| emoji（按标量拆开，含 ZWJ/肤色） | 0/186 0% | 1/186（仅 U+261D ☝ 文本形态） | 1/186（仅 U+261D） |
| fullwidth_latin_digits | 62/62 | 62/62 | 62/62 |
| fullwidth_punctuation | 38/44（缺 U+FF61-FF65、U+FFE6） | 44/44 | 44/44 |
| halfwidth_latin_digits | 62/62 | 62/62 | 62/62 |
| ascii_symbols | 32/32 | 32/32 | 32/32 |
| tofu_placeholders（探针替代符，不是游戏文案） | 4/16 | 6/16 | 6/16 |
| symbols_units 常用符号/单位/拉丁扩展 | 58/72 80.6% | 72/72 | 72/72 |
| **唯一码点合计** | **1,347：present 1,072 / blank 1 / missing 274；present 覆盖率 79.58%** | 1,347：1,161/0/186；86.19% | 1,347：1,159/0/188；86.04% |

说明：
- Noto/Source Han 为 CFF/OpenType，只能按 cmap 判 `present`，未检查轮廓；SimHei 为 `glyf` 且做了空轮廓判断。`blank` 不计为缺字：SimHei 测试集的唯一 blank 是 U+3000，真实覆盖层唯一 blank 是 U+0020。
- Noto Sans CJK 比 Source Han CN 多覆盖 𠮷 U+20BB7、𤋮 U+242EE（测试集），两者都缺 𠀀 U+20000、𪚥 U+2A6A5、𰻝 U+30EDD、𰻞 U+30EDE。若需这些字，不能只换一个字体就承诺全量。
- `emoji` 分类按码点拆开（含 U+FE0F、U+200D、肤色、旗帜区域字母），不是 grapheme 整体渲染结论；Noto/Source Han 的唯一 `present` 是 U+261D（文本手势符号），不能当作 Emoji 支持。
- OFL 建议（不在本工具/仓库内下载或打包）：**Noto Sans CJK SC / Noto Sans SC、Noto Serif SC、Source Han Sans/Serif（思源）**均为 SIL OFL 1.1 上游候选，打包时必须附上游 OFL 文本与 NOTICE 并遵守保留字体名条件；本机已装副本的 `name` 表只有版权字段，OFL 文本需从上游许可文件确认。**Noto Color Emoji / Noto Emoji（OFL）**为 emoji 的单独候选，未在本轮探测/引擎实测；本机 `seguiemj.ttf` 是 Windows 商业字体，不列入可打包建议。未安装/未联网下载任何字体。

### BrokenSky 实际译文码点（比合成测试串更贴近现场）

- 只读脚本 `audit\r127-font\extract_brokensky_chars.py` 解析真实覆盖层（不改原件）：overlay 2,942,018 字节；解析到 15,842 条译文（字典值 15,731 + strings `new` 111）；总字符 454,726；唯一字符 2,971（含 `\n`）/ 2,970 可打印或空白码点；非 BMP 唯一字符 **0**；空白/控制仅 `\n` 与空格。去重清单 `audit\r127-font\brokensky-overlay-chars.txt`。
- 以该码点集跑探针（`--text-file`）：present 2,969、blank 1（U+0020）、missing 0。译文包含的中文标点/符号为 `· — ‘ ’ “ ” … 、 。 《 》 ！ （ ） ， ／ ： ； ？ ～`；全部 present。**当前交付覆盖层没有“SimHei 缺字”的直接证据。**
- 现有实机标题截图/OCR（`tools\compat-other-games-r123\brokensky\smoke-title-final.png`、`smoke-title-final-ocr.json`、`docs\evidence\brokensky-translation-2026-12-26.md`）只证明标题「破碎天空」在隔离副本显示，不代表画廊/回放等所有样式无 ▯；本轮没有新的画面观察，不能把静态结论冒充截图结论。

## 3. 各引擎字体接入现状

| 引擎/入口 | 当前是否有字体 fallback（文件:行/函数） | 缺口 | 最小改动点（建议，未实施） |
|---|---|---|---|
| **Ren'Py 覆盖层** | **有，但只对白名单样式。** `RenpyTranslationOverlay.cs`：`EnsureCjkFont` 40-66 复制系统字体；`PlanForProject` 211-214 在非空输出生成；`AppendFontFallback` 312-349 写 `_gtbox_wrap_font` + 14 个样式（342 行）；生成 `FontGroup.add(_gtbox_cjk, 0x2E80-0x9FFF / F900-FAFF / FF00-FFEF)` 再 `add(原字体, None, None)`（333-336 行）；`_gtbox_text_init_rt` 271-277 只包 `kwargs["font"]`。真实 BrokenSky 为 Ren'Py **8.4.1.25071908**；真实字体 DejaVuSans.ttf（对话/姓名）、GlitchGoblin-2O87v.ttf（界面/按钮）见 `game\gui.rpy:60-66,161,211`；自定义 `my_button_color*` 见 `game\screens.rpy:2348-2361`。 | ① 白名单漏掉自定义显式字体样式 `my_button_color`、`my_button_color12`（BrokenSky 的 gallery/replay 中文，强线索）；样式动态新建/插件命名也不会被自动包；② `style.font is None` 直接返回 None（329 行），不建 fallback；③ 范围只覆盖 U+2E80–9FFF、F900–FAFF、FF00–FFEF；U+3400–4DBF 扩展 A 落在 2E80–9FFF 内可用，但扩展 B/G（U+20000+）不在范围，emoji 不在范围；U+FF66–FF9F 半角假名虽在 FF00–FFEF 内，却被优先分给不含它们的 SimHei，而 Ren'Py `FontGroup.segment`（真实 `renpy\text\font.py:955-995`）按已登记范围选字，`add` 文档（844-874）明确“首次 add 优先”，不会在同一范围里逐字回退到原字体 → 该块会变 ▯；④ 中文引号 U+2018-201D、破折号 U+2014、省略号 U+2026、间隔号 U+00B7 不在回退范围，依赖原字体是否有；SimHei 实际含这些（测试串 present），但 GlitchGoblin 等显示字体是否含有未测；⑤ 复制的系统字体许可/版本不可控，copy 失败静默、已有文件不校验，`.ttc` 改名 `.ttf` 兼容性；⑥ 图片字体（mudge/sfont/bmfont）不可 fallback：本次扫描真实 `game\*.rpy` 未见 `register_mudgefont/register_sfont/register_bmfont/image_font`，但 GUI 图片本身可能已烘死字；⑦ 不改原脚本/字体，仅覆盖层，未实机验证全部 gallery/回放/设置。 | **P0**：在 `AppendFontFallback` 里不要只包 14 个样式：运行时遍历所有已注册且显式设了 font 的样式（需在 Ren'Py 8.4 验证可用的 style registry API，例如 `renpy.style.style_map` 之类；未实测前不可直接当事实），至少先补 BrokenSky 的 `my_button_color`/`my_button_color12` 并让 `style.font is None` 时也使用默认字体构建 FontGroup；用显式 `try/except` 记录哪些样式包装失败。**P1**：改从 OFL 字体包/用户显式配置取字，FontGroup 按“逐字回退链”而不是固定大块优先；扩展覆盖范围/emoji 单独回退；用探针做每次 apply 的缺字门禁（common 0 missing）。**根治**：在 Ren'Py 文本/font 形状层（或原生桥）对每个实际使用字体做逐字 fallback，而非样式白名单。 |
| **Unity TMP POC（实验，不入产品）** | **有实验性动态 TMP fallback。** `tools\compat-new-unity-xunity\tmp-font-poc\TmpCjkFontPoc2.cs`（v0.3.0）：`Awake` 47-92 从 env `GTBOX_TMP_CJK_FONT` 或 DLL 旁 `font-path.txt` 读用户自备常规字体（94-119）；`ValidateAndProbeFont` 121-158 只收 `.ttf/.otf`、16KiB–64MiB、文件名非粗斜黑等、非重解析点；用 `Font.CreateDynamicFontFromOSFont` + Harmony 前缀拦截自己 `_osFont` 的 `FontEngine.LoadFontFace(Font,int)` 改为 `LoadFontFace(path, pointSize)`（161-179）→ `TMP_FontAsset.CreateFontAsset(_osFont)`，设 `AtlasPopulationMode.Dynamic`（77-83）；`Apply` 195-258 把 `_fallback` 加入 `TMP_Settings.fallbackFontAssets`、默认字体及各已加载 TMP_FontAsset 的 fallback 表，对 `TMP_Text` 调 `TryAddCharacters`+`ForceMeshUpdate`，每 0.75s 轮询变化文本。 | 仅 **POC2 实验**（README 明确，不随产品安装）；依赖 Unity 2021.3/TMP 1.4.0 + BepInEx5/XUnity 5.6.1 的 Bastion 隔离样本，其他版本未验；只处理 TMP_Text，不处理 UGUI `Text`、InputField/自定义 Mesh/图片字；单一字体、无 emoji 回退；`Update` 只处理 `text` 发生变化的 TMP_Text（228 行），相同文本的 atlas 容量/材质刷新边界未覆盖；`TryAddCharacters` 失败 only warning；配置不含时 fail-open（只一条 Warning）。 | 把 POC2 产品化为可选开关：安装/设置中让用户指定 OFL Regular 字体路径，随插件部署，配置校验 + 版本探测 + fail-open + 日志；补多字体 fallback 链（CJK→emoji）；对 UGUI/静态 atlas 另路处理；先做 TMP 静态/动态容量与缺字探针门禁。 |
| **Unity 产品 XUnity 路径** | `XUnityInstallCommand.cs`：`ResolveCjkFont` 202-231 只把**系统已装中文字体族名**写入 `OverrideFont/FallbackFont`（默认顺序 Microsoft YaHei/SimHei/SimSun/DengXian/Noto Sans SC/Microsoft JhengHei，或用户 `--font` 文件名/族名）；`CopyTmpFont` 266-283 只复制用户给的 TMP **asset bundle** 到 `BepInEx/fonts` 并写 `OverrideFontTextMeshPro/FallbackFontTextMeshPro`；`WriteConfig` 415-418 写这四项。 | UGUI 依赖系统字体，不打包 OFL；TMP 只认预烘焙 asset bundle，产品不把 TTF/OTF 转 TMP asset、不自动挂动态 fallback；无字体覆盖/缺字检测；用户不提供 bundle 时 OverrideFontTextMeshPro 为空（默认 TMP 可能 tofu）。 | 保留 XUnity 路线；安装器优先检测/引导用户安装或选择 OFL 字体；产品集成 POC2 的自有插件（仅 TMP 动态 fallback）或提供自带 OFL 的 TMP asset bundle；在 `verify`/UI 显示字体来源和 TMP 是否配置。 |
| **Godot 覆盖包/语言 advisory** | **无字体 fallback。** `GodotOverlay.Build` 139-217：只读原 PCK → 临时副本 → `GodotAdapter.ApplyCore(..., mergeI18nInPlace: true)` 回写译文 → 另存覆盖包；`Launch` 251-271 传 `--main-pack`；`GodotLanguageAdvisory` 289-324 只识别/提示「English=built-in，请到 Settings → Language 选简体中文」，与字体无关。源码中 Godot* 文件无 ThemeDB/fallback_font/SystemFont/font hook 实现。 | 覆盖包仅替换文字，若游戏主题/原字体不含中文或自定义 BitmapFont/Theme 覆盖，译文仍 tofu；`.gdc/.scn/.res` 回写受版本/加密/安全闸限制；没有 glyph 缓存重建、字体加载等待、布局度量；语言 advisory 不能当字体修复。 | 先做字体覆盖探测：读出 PCK 中 Theme/字体资源或预览截图；短期覆盖包可替换/内嵌 OFL 字体资源仅作兼容性试验；长期在 Godot 原生桥按版本桶 hook `ThemeDB.fallback_font`/默认主题 fallback（3.x/4.x API 不同）或字体加载 API，挂 OFL FontFile/SystemFont 回退并刷新主题/重排；不可 hook 的走 OCR 兜底。 |
| **MV/MZ 字体修复** | **有显式安装的字体替换（面向 `Window_Base.standardFontFace`）。** `MvMzFontFix.cs`：`FontsDir` 54-55、`ListFonts` 70-101（只读 fonts 下 ttf/otf/woff/woff2，用 `TrueTypeFont` 查 family 与 24 个常用字样本）；`Check` 108-171 只用 `Sample`（50 行 24 个高频字）+ 额外串中 `c>0x2E80` 去重最多 64 字（119-120），仅 ttf/otf；`Install` 175-243 复制用户字体为 `fonts/gtbox-font.<ext>`、备份、插件写入 `js/plugins/GTBoxFontFix.js` 并追加 `plugins.js`；`BuildPlugin` 277-317 生成 `@font-face{font-family:"GTBoxFont";src:url(fontFile);font-display:swap}`（301 行）并覆盖 `Window_Base.prototype.standardFontFace` 返回该 family（304-306 行），可选覆盖 `standardFontSize`；`Uninstall` 245-275 还原。CDP 的 `MvMzInjector`/`RuntimeInjection` 翻译注入无字体处理（grep 无命中）。 | 只改 `Window_Base.standardFontFace`：不保证所有插件/自定义窗口/Canvas 自绘/Message 插件都走它；不 hook `ctx.font`，不设置全页 CSS fallback 字体栈；`@font-face` 没等 `document.fonts.ready` 就绘制，不触发重排/重绘；字体文件可能是 woff/woff2（探针/`TrueTypeFont` 无法检查，`Check` 会 unknown）或缺少生僻/假名/emoji；检测样本只看常用字，易假阳性“可修复”；不内置 OFL 字体，需用户自备。 | 复用独立探针并按 common/punctuation/rare 分档校验用户字体；插件在 `@font-face` 后设置全局 CSS fallback（`"GTBoxFont", <原 family>, sans-serif`）并等 `document.fonts.load/ready`，必要时重绘；对 `CanvasRenderingContext2D.prototype` 的 `font` 设置/fillText/measureText 做与 Electron 类似的字体族追加（注意换行/measure/窗口尺寸）；对 Bitmap/位图字和插件自绘提供显式 unsupported 说明；接入 OFL 默认字体包。 |
| **Electron / RuntimeInjection（及 Twine 等通用 Web）** | **无通用字体 fallback。** `src\GTBox.Core\Runtime\RuntimeInjection.cs` 的 `BuildScript` 生成 JS：Canvas2D `fillText/strokeText/measureText` hook 547-570 明确“**只替换传入文本，不碰字体/颜色/对齐/阴影等状态**”（549 行）；MV/MZ 的 enginePatch 路线不装该 hook。DOM 属性翻译只改文字；唯一自带字体样式在 Luminati 逐字只读字幕覆盖层 `ensureTypeOverlay` 871 行：`font-family:"Microsoft YaHei","Noto Sans SC",sans-serif`，只作用于 GTBox 自建的 Shadow DOM 字幕，不改游戏页面字体。全仓库 JS/TS/HTML/CSS 无 `@font-face`/`ctx.font`/`fonts.ready` 注入实现（grep 仅 MvMzFontFix 的 `@font-face` 字符串、C# 中少量说明与这一处内联样式）。 | 页面/Canvas 原字体缺中文时，替换成中文译文仍可能 tofu；CSP 可能阻止注入样式/外部字体；不等待字体加载、不重绘已绘制像素/Canvas；不处理自绘位图/Emoji；GTBox 自己覆盖层引用 Microsoft YaHei 是系统商业字体（只是本机字幕，不随包分发）。 | 可选注入一份 `<style>`：`@font-face`（OFL 字体，随包/由用户同意安装）+ 全局 `font-family` 回退栈；在 `fillText/strokeText/measureText` hook 中临时/按调用追加 CJK family 到 `ctx.font`（并保持 restore、字体解析/measure 一致性），字体异步加载完成后触发页面重绘/重新测量（`document.fonts.load`/`ready`）；对 Canvas 重排风险做采样回归；CSP 失败诚实回退到 OCR/提示。 |

补充：本轮未审计 VX Ace/RGSS、Win32 Generic、Kirikiri/BSScript 等引擎的字体实现（不在任务清单内），G7 总表仍按既有蓝图推进。

## 4. 若 BrokenSky 仍显示 ▯：按证据排查的顺序

`▯`/□/空框只能说明“某层字体没有该字形或被替代”，不能只凭现象断言。按可能性：

1. **A-回退路径缺口（最高可能，且有静态证据）**：译文已生效但该文本的 style/控件没用上 FontGroup。核对截图中的位置：若是画廊/回放/自定义 `my_button_color*` 文本，或某个显式 `font`/`textbutton` 自定义样式，命中此项。验证：在隔离副本用该样式加一条测试译文，观察是否方块；把 `my_button_color`/`my_button_color12` 临时纳入包装做 A/B。**最小产品补丁**见上表 Ren'Py P0。
2. **A-字体本身无字形（仅当缺字是生僻字/emoji/半角假名等）**：当前实际覆盖层 2,970 码点 SimHei missing=0，所以不是当前译文常用字的普遍原因；但若用户看到的是测试串中的 𠮷/𤋮/😀/半角假名/扩展 B/G 字，或界面里额外动态拼接了这些字，则 SimHei 确实无字形。用 `probe_font.py --font <真实游戏字体> --text "...实际文本..."` 核对码点；替换 Noto/OFL fallback。
3. **D-图片/位图字（不可 fallback）**：若 ▯/方块出现在已烘焙的 PNG/JPG 图、logo、按钮图、BitMapFont/MudgeFont 等资源里，换 TTF 与 FontGroup 都不生效；只能换资源图或 OCR 悬浮，不应宣称字体修复已解决。BrokenSky 的脚本中未发现 Ren'Py 图片字体注册，但 GUI 图片素材是否带英文字未逐张审计。
4. **B-缓存未重建**：换字体/覆盖层后旧 `.rpyc` 或运行中字形缓存未刷新；先完全退出再启动，确认 `game\gtbox_translations.rpyc` 由新 `rpy` 重新编译、`gtbox_cjk_font.ttf` 是新字体；Ren'Py FontGroup 对已存在字符会缓存，但不会凭空生成字体里不存在的字形。静态检查真实 `gtbox_translations.rpyc` 时间戳（18:38）晚于 `rpy`（14:36），未发现旧编译产物，但本轮未实机验证。
5. **C-裁切/溢出/显示不全**：若看到“缺半句话/最后一行没了/按钮文字挤掉”而不是替代方块，是中文变长、原字体度量/行高/固定宽高/按钮安全区导致的排版问题，不是缺字；要截图量测并用中文度量重排、换行/缩字/滚动/扩容器。本轮未做布局实测。
6. **不是 ▯ 的情况**：UTF-8/16 解码错误通常显示乱码（`æˆ‘` 类），不是统一方块；未提取/未命中的英文原文仍是英文，也不是缺字；需要截图/OCR 分开。

## 5. 工具与证据

### 仓库内（轻证据）
- `tools\compat-font-r127\probe_font.py`（v1.0.0，纯标准库；`--font/--text/--text-file/--suite/--face-index/--json/--quiet/--fail-on-missing`）。
- `tools\compat-font-r127\test-suite.json`（14 个分类；默认 1,347 唯一码点）。
- `tools\compat-font-r127\README.md`（用法、字段、边界、自测、OFL 建议）。
- `tools\compat-font-r127\evidence\`：`coverage-summary.json`（4 字体全分类数值）、`probe-brokensky-simhei-suite.light.json` / `probe-win-simhei-suite.light.json` / `probe-noto-sans-cjk-regular-suite.light.json` / `probe-sourcehan-sans-cn-regular-suite.light.json`（元数据+分类+唯一缺失，去掉大 `entries`/nameRecords）、`probe-brokensky-overlay-chars-simhei.light.json`、`brokensky-overlay-chars-stats.json`、`selftest-results.json`；以及只读提取/裁剪脚本 `extract_brokensky_chars.py`、`make_light_evidence.py`。

### 审计原始输出（仓库外）
根 `H:\File\DeepSeek\gtbox-audit-20261224\r127-font`：
- `probe-{brokensky-simhei,win-simhei,noto-sans-cjk-regular,sourcehan-sans-cn-regular}-suite.{json,log}`（完整逐字符 occurrence/entry、nameRecords；未复制字体二进制）；
- `probe-brokensky-overlay-chars-simhei.{json,log}`（真实覆盖层 2,970 码点逐字；完整 entries）；
- `brokensky-overlay-chars.txt`（真实译文去重字符清单；只含字符，不含整句译文）、`brokensky-overlay-chars-stats.json`、`extract_brokensky_chars.py`、`make_light_evidence.py`；
- `probe-selftest-msyh-ttc.log`、`probe-selftest-fail-on-missing.log`、`probe-selftest-pass.log`（探针自测原始输出）。

### 自测结果（详见 README/evidence）
- `py_compile` 退出 0；`.ttc` 解析/越界（`--face-index 9` 报错退出 1）；`--fail-on-missing` 对含 😀 的串退出 2、全 present 退出 0；真实 2,970 码点扫描退出 0、missing 0；SimHei Windows 原文件与 BrokenSky 副本结果完全相同；Noto/Source Han CFF cmap 解析成功。
- 自动化仅覆盖“字体表覆盖”。**没有**本轮实机启动、截图、OCR、字形光栅或各项引擎注入验证，不能把本报告当成“所有引擎无 ▯”的验收；`▯` 根因仍需按第 4 节用隔离副本截图/OCR/A-B 验证。所有产品改动建议均未实施，待用户授权后另行最小补丁与回归。
