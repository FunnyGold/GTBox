# G7 Godot 主题/字体中文 fallback 可行性只读审查（2026-12-27）

> 性质：**只读代码/文档审查 + 方案设计**。仓库 HEAD `d622835d`（`git log -1 --oneline` 实测；工作树中其它并发代理的字体探针改动与本任务无关）。本轮**未**改产品代码、未写/重建任何 PCK、未启动游戏、未联网安装、未测魔女、未改真实游戏原件/H 数据、未 commit/push。唯一写入为本报告。

## 0. 结论先行

1. **现状没有 Godot 字体修复**。`GodotOverlay.Build`（`src/GTBox.Core/Engines/GodotOverlay.cs:139-217`）只是把原 PCK 全量重建到临时文件 → `GodotAdapter.ApplyCore(..., mergeI18nInPlace:true)` 写译文 → 复制为 `gtbox_overlay.pck`；`Launch`（:251-271）传 `--main-pack`；`GodotRunCopy`（`GodotRunCopy.cs:164-434`）只复制 exe/PCK/旁置文件并写白名单纯文本。全部 `Godot*` 源码无 `ThemeDB` / `fallback_font` / `FontVariation` / `SystemFont` / `FontFile` / 字体 hook（与 `docs/evidence/g7-font-baseline-2026-12-27.md:71` 一致）。
2. **底层 PCK 写入 API 支持“新增条目”，但 overlay 产品路径没有接入口。** `GodotPck.Set(path, bytes)` 明确是“替换/新增一个条目”（`src/GTBox.Core/Saves/GodotPck.cs:410-430`，新增走 `Entries.Add`）；`Build()`（:433-442）重算条目大小/MD5/偏移，`BuildV3()`（:460-499）重写目录。现有 overlay 只经 `ApplyCore` 间接 `Set`+`Build`（`GodotAdapter.cs:931-932`），实际新增过的只有 i18n 目标语言表（:716-726、:777）。**距离 = 一个 `GodotPck.Set` 调用/一个 overlay 扩展参数**，但还有产品门槛：`Build` 在无译文时直接失败（`GodotOverlay.cs:195-196`），纯字体试验还需新入口或至少 1 条译文。CLI `pck --replace` 拒绝新条目（`CommandLine/PckCommand.cs:66`），不能用它验证“加文件”。
3. **`override.cfg` 是比改 `project.binary` 更小的可行路线。** Godot 文档写明 `res://override.cfg` 会被读取覆盖项目设置，并可通过 `application/config/project_settings_override` 指定覆盖文件；`override.cfg` 可加 `[autoload]`（社区 issue #71589 证明新 autoload 会生效但排最后；前置 `autoload_prepend` 是 2025-12-01 才合入 master 的 PR #113078，旧版本不可依赖）。`[gui] theme/custom_font="res://<已导入字体>"` 有真实第三方先例（The Roottrees are Dead macOS 中文修复，仅一个 `override.cfg`）。**不改 `project.binary`**：仓库没有其写入器，且无必要。
4. **但仅设 `ThemeDB.fallback_font`/`gui/theme/custom_font` 不是万能字体修复。** Godot 官方文档：`ThemeDB.fallback_font` 是“每个 Control/Theme 没有其它可用值时才用的兜底字体”；`Font.fallbacks` 才是“当前字体缺某字形时逐字替换的 fallback 链”。游戏自定义 Theme/控件显式设了 Latin-only 字体时，必须把 CJK 加入那些实际 Font 的 `fallbacks`（或在渲染层 hook），只改 ThemeDB 兜底无效。且 GDScript 只能在**能拿到 Font 对象**时追加 fallback，对自绘 `draw_string(font)`、未挂树的预加载字体、位图/硬编码字形不保证；静态字形/图集/OCR 本身也不可 fallback。
5. **A 路线（overlay/override.cfg + GDScript autoload）仅在“允许 `--main-pack`、PCK 可读、过 `CheckBuildable`”的 Godot 4 构建上可测。** 现有安全闸：`SupportsPathOverrides`（exe 含 `without support for path overrides` 即否，`GodotOverlay.cs:32-57`）；pck v1（Godot 3）拒绝；Godot ≥4.5 且改 `.gdc/.scn/.res` 二进制时拒绝（:93-131）。真实样本中 `pone 4.6.0`、Sachiko、Interdimensional、ZombieSurvival、借金天国 4.6.3、Hakoniwa 4.7.1 已判不支持 `--main-pack`（`docs/evidence/godot-real-compat-2026-12-21.md:42-51`、`new-games-r123-godot-renpy-2026-12-26.md:12-13,36-37`）；`Project Hadal 4.5.1` 允许 `--main-pack` 但改二进制会崩；`Going Flat 4.4.1` 曾通过覆盖包闸门。对禁用路径覆盖/加密 PCK 的游戏，A 不可行，只能 B 或 C。**A 路线文档与 API 依据充分，但本轮零实机验证**：overlay 根 `override.cfg` 是否被 4.4–4.7 各导出模板读取、release 模板能否 `load()` 明文新增 `.gd`、raw TTF 如何载入，均未实测。
6. **实验原生桥不是 GDExtension/GDNative，而是自研注入 DLL + 内联 detour，只按文本 hook 工作，没有字体能力。** `experimental/godot_bridge` 明确“实验，不接入默认构建”（`README.md:1-5`）；`bridge.cpp` 共 10 个槽只含 `RichTextLabel::add_text/append_text/set_text` 与 `Label::set_text`（:74-86），按 **exe 名 + 运行时映像大小** 选 4 个精确桶（:595-606），无任何 `Font/Theme/ThemeDB/TextServer` 代码。可在现有 `Label::set_text` hook 里追加“设置 fallback/字体覆盖”的引擎调用作为 B 的起点，但距产品化还缺：更多版本桶（含 4.6.3/4.7.1）、引擎导出符号/ClassDB 调用解析、主线程安全、GDScript/SceneTree 访问或 GDExtension 正规接入、关闭默认、宿主接线与失败回退；README M14 记录 64 槽与真实项目失败面（`README.md:5,37-41`）。
7. **推荐排序：A1（只写 override.cfg 指到游戏已有 CJK 字体）→ A2（新增 GDScript autoload + 主题字体 fallback 链）→ B（原生 hook，覆盖无路径覆盖/加密 PCK）→ C（仅诊断/OCR 兜底）。** 下一步最小实现建议见 §4，样机建议见 §5。

## 1. 现有能力逐项核对（文件:行）

| 问题 | 结论与证据 |
|---|---|
| `GodotOverlay.Build` 是否支持添加新文件/改 `project.binary`/加 autoload？ | **不直接支持。** `Build` 只做“全量 copy → ApplyCore → File.Copy(overlay)”（`GodotOverlay.cs:180-200`），没有预置/后置 `pck.Set` 的钩子；`ApplyCore` 里仅 i18n 目标表会新建条目（`GodotAdapter.cs:716-726,777`）。`project.binary` 仅作为普通条目可读写，仓库无配置写入器；`autoload` 无实现。 |
| 底层 PCK 写入 API 能否加新文件？ | **能。** `GodotPck.Set` 文档“替换/新增一个条目”，已存在则更新 `Data/Size/Md5/Flags`，不存在则 `Entries.Add`（`GodotPck.cs:410-430`）；`Build()` → v3/v1-2 重打包（:433-499）；`FromDirectory` 可把目录中的新文件打进新 PCK（:335-408），`PckCommand --pack` 已用它（`PckCommand.cs:19-32`）。注意 `Set` 新增路径经 `Normalize` 剥掉 `res://`（:245-251），与 v3 原条目一致；覆盖已有条目会把 `Flags=0`；`LoadAllData` 全量入内存，大包内存/磁盘开销需评估。 |
| overlay 是否保有原包全部条目？ | 是：`pck.LoadAllData(); pck.Build()` 全量重建（`GodotOverlay.cs:182-185`），所以新增 1 个 `.gd`/字体/`override.cfg` 不会丢原条目；但条目顺序/偏移变化，`BuildV3` 从头排布，不存在“仅追加尾部”的轻量写。 |
| `override.cfg` 能否设 `autoload`/`gui/theme/custom_font`？ | **按官方文档与公开先例可以。** 文档：`gui/theme/custom_font` = “Path to a custom Font resource to use as default for all GUI elements of the project”；`res://override.cfg` 始终被读取；该覆盖可被项目设置 `application/config/disable_project_settings_override=true` 关闭（需要静态检查该键）。先例：Roottrees 修复只放一个 `override.cfg`（`[gui] theme/custom_font="res://fonts/SourceHanSansSC-Normal.otf"`），修复的是“没有显式设字体的 Label 落到内置 Open Sans 无中文”。autoload 先例：godotengine/godot issue #71589（4.0b13/3.5/3.4，override.cfg 新增的 autoload 生效但总排最后）；PR #113078（`autoload_prepend`，仅新 master）。`res://` 字体必须是已导入资源（`.fontdata` 重映射）；raw `.ttf` 直接给 `custom_font` 未验、预期不可靠。 |
| `ThemeDB.fallback_font` 能否直接解决自定义 Latin 字体缺字？ | **单设不能。** ThemeDB 文档：`fallback_font` 是每个 Control/Theme 的兜底值，“Used when no other value is available to the control”。若游戏 Theme/控件有字体，ThemeDB 不参与；需要 `Font.fallbacks`（文档：“substitute if a glyph is not found in this current Font”；FontVariation 的 fallbacks 为空时用 base_font 的 fallbacks）或替换实际字体对象。`gui/theme/custom_font` 只改项目默认字体，不改游戏自定义 Theme/逐控件 override。 |
| GDScript 能否在运行时造 CJK fallback？ | 公开 API 具备：`SystemFont.new()` + `font_names` / `allow_system_fallback`；`FontFile.load_dynamic_font(path)`；`Font.fallbacks` 可写。MTool 静态分析也出现过 `FontFile.load_dynamic_font`/`SystemFont.new()`/`font_names` 字符串（`docs/evidence/reference-hook-analysis-2026-12-21.md:79-109`，仅外部先例，禁止抄代码）。但**把原始 TTF 放进 PCK 再动态载入**、`FontFile.data` 赋值、对共享 `FontFile` 原地改 `fallbacks` 的刷新时机，本轮均未实测。 |

## 2. 实验原生桥现状（Godot native bridge）

- 形态：自研 x64 native DLL `experimental/godot_bridge/out/gtbox_godot_bridge.dll` + 自研注入器 `gtbox_inject64.exe`（`CreateProcessW` → `CreateRemoteThread(LoadLibraryW)`，`src/injector.cpp:319,456,509-524`；`--suspended-inject`/`--early-inject`），**不是** GDExtension/GDNative（README:82-104；`reference-hook-analysis-2026-12-21.md:10-14` 只是 MTool 的 GDExtension/GDNative 路线，GTBox 没有采用）。
- 版本桶（`src/bridge.cpp:74-86,595-606`；`tools/compat-godot-native/verify_bucket.py:11-53`）：`godot_4_6_0_x64`（pone.exe，4 文本钩子）、`godot_4_7_2_mobhent_x64`（仅 Label）、`godot_4_4_1_goingflat_x64`（4 文本钩子）、`godot_4_7_0_justan_x64`（仅 Label）。未知哈希/exe 名+映像大小 → `hooks_skipped: unregistered_executable_or_image_size`（fail-closed，`bridge.cpp:595-606`）。
- 能力：仅 LABEL取出/回填翻译（共享内存 64 槽映射 + 热重载），`capture_prepare` 用原参数或自有 Godot String 调跳板；成功安装 10 槽中按桶对应的槽；**全仓 `bridge.cpp` 搜 `Font|Theme|font|theme` 零命中**，无字体验证、无字体 hook、无 Engine API 调用。README:23“未解决产品级主线程安装与签名”；README:5 M14 明确仍 experimental、不应默认发布。
- 挂 ThemeDB/字体 hook 的可行性与缺口：
  - 可行起点：沿用现有“主线程文本 hook 内对引擎对象操作”的模式，在 `Label::set_text`/`RichTextLabel` 入口读取 `this` 后调用引擎的 `Control::add_theme_font_override`/`Font::set_fallbacks`/`ThemeDB` 访问器；或直接 detour `Font::get_char_size`/`TextServer` shaping 做逐字回退。
  - 缺口：① 需要新的版本桶与函数签名/ABI 校验（4.4.1 与 4.6/4.7 的 Font/Theme/TextServer 方法签名漂移；4.7.2 RichTextLabel 已因闭包绑定只有 Label）；② 当前桥无引擎导出符号/ClassDB/MethodBind 调用机制，要新增模块/函数指针解析并防错；③ 字体 API 必须在主线程、对象存活且 Resource 引用计数正确，现有停止世界卸载很脆；④ 需处理已缓存 glyph/重新排版；⑤ 无 GDScript/SceneTree 访问、无 GDExtension 初始化握手，正规 GDExtension 注入还要解决导出包自动加载声明；⑥ 产品未接线、默认关闭、无签名/发布；⑦ 对加密 PCK（借金天国 4.6.3 flags=3、Hakoniwa 4.7.1 flags=3）理论上可绕过解包，但先要在现有版本桶外扩到这些版本，风险最高。
- 结论：B 是唯一不依赖路径覆盖、能触达加密/禁覆盖样本的方向，但**本轮不建议先做**；先以 A 的零风险实验验证“游戏是否真缺字体 + fallback 是否有效”。

## 3. 最小可测试方案排序

### A1（最便宜，先做）：仅 `override.cfg` 指到 PCK 内已有的 CJK 字体

- 适用：Godot 4.0+、能 `--main-pack`、PCK 未加密且已有可加载 CJK 字体资源（例如官方中文版自带 Source Han/Noto 的导入文件，或游戏本就内置但未设为默认的字体）；只修“无可用字体时落到项目默认字体”的控件。
- 做法：隔离副本中用 `GodotOverlay.Build` 生成 overlay（至少 1 条译文，否则 `ValuesChanged==0` 直接失败），另将 `override.cfg` 放入 overlay 包根（`GodotPck.Set("override.cfg", bytes)`；`res://override.cfg` 文档保证读取，但需实测）或仅放隔离目录 exe 旁：
  ```ini
  [gui]
  theme/custom_font="res://fonts/<游戏已有CJK字体资源路径>"
  ```
  字体路径必须从该游戏 PCK 的 `.tres/.tscn/.fontdata` 或字体清单里读出，不能编造；`.otf/.ttf` 需是已导入路径。
- 验收：裸启动/overlay 同场景截图 A/B，看原先 □/hex 缺字处是否中文；不改文字内容。
- 限制：自定义 `Theme.default_font`/控件显式 Latin 字体不会被修；raw 新字体不能直接靠本方案。

### A2（推荐主实验）：overlay + `override.cfg` 的 `[autoload]` + 新增 GDScript，建立 fallback 链

- 适用：同 A1 的 Godot 4.0+、路径覆盖可用构建；目标是“所有能拿到 Font 对象的主题/控件”而非只默认字体。
- 所需产物：
  1. `gtbox_font.gd`（短脚本，纯只读 UI API）：`extends Node`；`_ready()`/`_enter_tree()` 建立 CJK `Font`（本机试验可用 `SystemFont.new()` + `font_names=["Noto Sans CJK SC","Source Han Sans CN","Microsoft YaHei","SimHei"]`、`allow_system_fallback=true`；正式资产候选为 OFL Noto Sans SC/Source Han，需附许可、不许把 Windows 商业字体放进安装包——R127 基线结论）；加载方式可为隔离目录旁置用户自备 TTF 用 `FontFile.load_dynamic_font(abs_path)`（路径固定、校验常规文件/大小/扩展名，未验）；把 CJK 追加到 `ThemeDB.fallback_font` 的 `Font.fallbacks`（若为空则设 `ThemeDB.fallback_font = cjk`）；连接 `get_tree().node_added`，对树内 `Theme`（`default_font` 与各类 font 列表）与常见 Control 的 `get_theme_font(...)`/`theme` 递归、**原地追加**其 `fallbacks`（保留原字体/风格/度量，只对缺字生效）；同一对象/实例用字典去重，限制节点数/时间，`call_deferred`/`queue_redraw` 刷新；全程不访问网络、不 OS.execute、不读存档、不改文本、不打印译文；异常时只记录并保持原样。
  2. 在 overlay 根加 `override.cfg`：
     ```ini
     [autoload]
     GTBoxFont="*res://gtbox_font.gd"
     ```
     （可选 `[gui] theme/custom_font=...` 作为第二层）。`[autoload]` 由 override.cfg 添加在既有 autoload 之后（旧版本），所以脚本可能晚于游戏自身 autoload；用 `node_added`/`theme_changed` 监听补挂，不能假设首帧前全覆盖。
  3. 字体：本机试验优先用本机已装 Noto/Source Han（只做 SystemFont 或从隔离目录加载用户自备字体，不进仓库）；产品候选为 OFL 字体资产 + 许可文本，emoji/生僻字另计（R127：Noto 仍缺部分扩展 B/G，无 emoji）。
- 关键未验（需真机）：① `res://override.cfg` 在目标 4.4/4.6 导出模板 + `--main-pack` 下是否被读取（备选放隔离目录 exe 旁，但需确保不在原游戏目录）；② 新增明文 `.gd` 在 release 导出模板能否被 `load()`（若只认编译 `.gdc`，需要对应版本编辑器编成 `.gdc`，本轮无编辑器且禁联网安装，不先做）；③ `SystemFont` 本机字体是否真能给原 FontFile 提供缺字 fallback、已绘制缓存是否即时刷新/重排；④ 原 FontFile 是否可写 `fallbacks`、动态/字距缓存是否刷新；⑤ 只走 Theme 遍历会漏自绘 `draw_string(font)`、未入树预加载字体、`FontVariation` 自有非空 fallbacks、位图/图集字；⑥ 游戏若设 `application/config/disable_project_settings_override=true`，override 全部失效。
- 回滚：删 `gtbox_overlay.pck`（若 override.cfg/字体在隔离副本目录，一并删；不要放原件目录 exe 旁）；重新启动原 exe 校验原路径不受影响；不改原件/不写 H 数据。
- 禁网/安全边界：仅在用户授权的隔离运行副本（复制 exe+pck；APPDATA/LOCALAPPDATA/TEMP 指向隔离目录）试验；脚本静态审一遍无 HTTPRequest/HTTPClient/WebSocketPeer/OS.execute/OS.shell/OS.create_process/Engine 动态代码；字体与脚本大小上限/非重解析点；不默认启用、不随产品发布、不改存档；失败即回退到原游戏/现有译文 overlay/OCR，不静默把“生成成功”当“字体已修复”。

### B（中期，仅在 A 证伪/需覆盖禁路径样本时）：原生桥主题字体 hook

- 复用 `experimental/godot_bridge` 的注入/桶/回执框架，先扩桶（目标 4.4.1 已存在，再加 4.6.3/4.7.1 等需逐个独立定位与校验）；在获得 Label/RT Label 对象后设置 `add_theme_font_override` 或 `Font.fallbacks`，或 hook `Font`/`TextServer` 字形回退；全部引擎调用需主线程、正确 String/CowData ABI 与引用计数。产品化前置：默认关闭 opt-in、仅隔离副本、失败回退、未知桶 fail-closed、停止卸载已验、宿主接线（当前未接）。本轮不建议直接投入。

### C（兜底，不修渲染）：诊断 + OCR

- `tools/compat-font-r127/probe_font.py` 只读查 PCK 内提取字体 cmap 覆盖与译文码点缺口（覆盖表不等于渲染结果）；`tools/compat-godot-visual/drive_scan.py`+`analyze_shots.py` 做隔离副本截图与 WinOCR；OCR 可能误读 tofu、不能修复缺字，仅用于验证/诊断；对位图字、硬编码字形、加密 PCK 无解包时只能 OCR 悬浮兜底。

## 4. 下一步最小实现建议（本轮不改）

1. 先做 **A1 只读探查**：对 `Going Flat 4.4.1`（已证 `--main-pack` 通过、v2 未加密）在隔离副本里读 PCK 条目/场景里的字体引用，确认是否有游戏自带 CJK 字体资源可写进 `override.cfg [gui] theme/custom_font`；用一个 `override.cfg` 做最小 A/B（不改代码）。
2. 同时做 **A2 脚本最小原型**（独立实验文件，不入产品 csproj）：新增内容仅 `gtbox_font.gd` + overlay 根 `override.cfg`（`[autoload]`），先打印一次脚本是否被加载/ThemeDB 引用是否变化，再逐级加“追加 fallbacks”；先用本机 Noto/Source Han 系统字体验证，不打包字体。
3. 若 A2 在 release 模板证实 `.gd` 明文不加载或 `override.cfg` 不被读：记录为门禁证据，A 仅保留 A1；不要为本轮联网装编辑器；将无路径覆盖样本（借金天国 4.6.3、Hakoniwa 4.7.1）留给 B/C。
4. 产品化再议时才加：`GodotOverlay.Build(..., fontAssist:...)` 参数/internal helper（在 `pck.Build` 前 `pck.Set` 新增文件；允许无译文但只增辅助文件；保留安全闸与隔离副本边界）、字体探针门禁、回执字段 `fontAssistApplied/fontPaths/fallbackType`、默认关闭+明确回滚。

## 5. 后续真机字体验收样本（1–3 个，均只引用已有 audit/报告，本轮未启动）

| 优先 | 样本 | 版本/现状线索（已有证据） | 建议验收目的 |
|---|---|---|---|
| 1 | **Going Flat** | Godot 4.4.1.stable.official；内嵌 PCK v2、flags=0x2、11,663 条；`project.binary` autoload `Loc -> res://core/loc.gd`；自研 i18n JSON；历史覆盖包闸门通过、`--main-pack` 可用（`godot-i18n-goingflat-2026-12-21.md:10-14`、`godot-real-compat-2026-12-21.md:42-51`、`GodotOverlay.cs:91`）。原路径 `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe`。 | A1/A2 正向首选：4.4.1 与现有原生桥桶重合，可 A/B 对照；先静态查主题字体/是否有自带 CJK 字体。 |
| 2 | **温柔妹妹的调教拍摄记录** | Godot 4.6.3 强线索（exe 尾部 GDPC、嵌入 PCK 约 298,688,036 B、起始 104,636,416、pack v3、flags=2=REL_FILEBASE、file_base=0x70）；目录/README 标“官中”，但尚未用 GTBox 解析，**未运行/未提取**（`new-games-r134-triage-2026-12-27.md:5-10`；路径 `E:\Other\Game\F95Zon\GoDot\[RPG.官中] 温柔妹妹的调教拍摄记录`）。 | 4.6.3 + 嵌入 PCK 的 A 路线新版本验收；官中线索→若已有 CJK 字体可先试 A1；需先在授权隔离副本中 `pck --list/extract` 核实 flags=2 确不含目录加密位及 `SupportsPathOverrides`；不测试内容。 |
| 3 | **HakoniwaHaremColony 1.0.1**（或同类的借金天国） | Hakoniwa：Godot 4.7.1、外置 `harem-colony.pck` v4、flags=3 目录加密、`--main-pack`=否；借金天国：Godot 4.6.3、pck v3、flags=3 目录加密、`--main-pack`=否（`new-games-r123-godot-renpy-2026-12-26.md:12-13,36-37`；`new-games-r134-triage-2026-12-27.md:19-20`）。 | **负向门禁样本**：A 必须 fail-closed（提示仅能 B/C），不得生成 overlay 冒充；同时记录 `--main-pack`/加密静态探测证据；不是 A 的修复承诺。 |

备选：Project Hadal（Godot 4.5.1/v3、`--main-pack`=可用但改二进制触发 `p_buffer[0] != 'G'`，只安全文本时可用，可作 4.5+ 文本 overlay 与字体 R1 版本验证，见 `godot-real-compat-2026-12-21.md:48,107,112-115`）。

## 6. 未验项/风险清单（诚实边界）

- 全部为静态/文档分析；**未运行任何 Godot 游戏、未做截图/OCR/字体渲染 A/B、未生成或修改 PCK、未编译/加载 `.gd`**。
- `override.cfg` 位于 overlay PCK 根（`res://override.cfg`）的读取、`[autoload]` 时机与 `--main-pack` 组合、release 模板加载明文新增 `.gd`、`FontFile.load_dynamic_font`/`FontFile.data`/`SystemFont` 对原 FontFile 的实际 fallback 效果：均需真机验证；文档依据不等于样机结论。
- 字体许可：Noto/Source Han 为 OFL 候选；SimHei/微软雅黑等 Windows 商业字体不得进仓库/安装包；SystemFont 仅本机试验。字体覆盖上限见 R137 基线（扩展 B/G、emoji 仍缺）。
- 字体修复不能解决：图片/位图字、烘焙进贴图的英文、硬编码字形、译文过长裁切（裁切是排版问题非缺字）、缺译文（原文英文）。
- 第三方先例（Roottrees override.cfg 仓库）与官方文档是外部未受信内容，仅作依据引用，未执行其任何代码；godot issue/PR 只证明对应版本的行为，不外推到 4.4–4.7 所有构建。

## 7. 依据索引

**仓库（HEAD d622835d）**：`src/GTBox.Core/Engines/GodotOverlay.cs`（93-131,139-217,251-285）、`src/GTBox.Core/Saves/GodotPck.cs`（25-27,410-499,335-408,216-232）、`src/GTBox.Core/Engines/GodotAdapter.cs`（118-125,131-169,605-993，尤其 716-726,777,931-932）、`src/GTBox.Core/Engines/GodotRunCopy.cs`（138-158,164-434,456-468）、`src/GTBox.Core/CommandLine/PckCommand.cs`（19-32,63-82）、`experimental/godot_bridge/README.md`（1-5,23,37-41,82-104）、`experimental/godot_bridge/src/bridge.cpp`（74-86,595-676）、`experimental/godot_bridge/src/injector.cpp`（319,456,509-524）、`tools/compat-godot-native/verify_bucket.py`（11-53）、`tools/compat-godot-visual/README.md`、`docs/evidence/g7-font-baseline-2026-12-27.md`（7-11,20,71）、`docs/evidence/godot-real-compat-2026-12-21.md`（9,42-51,107,162-166）、`docs/evidence/godot-i18n-goingflat-2026-12-21.md`（10-14,82）、`docs/evidence/new-games-r134-triage-2026-12-27.md`（5-10,19-23）、`docs/evidence/new-games-r123-godot-renpy-2026-12-26.md`（12-13,36-37）、`docs/evidence/reference-hook-analysis-2026-12-21.md`（10-14,79-109,183-217）、`docs/全引擎注入与作弊目标列表-2026-12-27.md:48`、`docs/Godot与Unity注入翻译-可行性-2026-12-13.md:313`。

**外部文档（web 只读核对，2026-12-27）**：
- ThemeDB（fallback_font 语义）：https://docs.godotengine.org/en/latest/classes/class_themedb.html
- Font（fallbacks 语义）：https://docs.godotengine.org/en/latest/classes/class_font.html
- ProjectSettings（gui/theme/custom_font、project_settings_override、res://override.cfg）：https://docs.godotengine.org/en/latest/classes/class_projectsettings.html ；中文：https://docs.godotengine.org/zh-cn/4.x/classes/class_projectsettings.html
- 真实第三方先例（仅 override.cfg，未在本机执行）：https://github.com/Kevin-66/roottrees-zhcn-macos-font-fix （`override.cfg`：[raw](https://raw.githubusercontent.com/Kevin-66/roottrees-zhcn-macos-font-fix/main/override.cfg)）
- Godot issue #71589（override.cfg 添加 autoload 生效但排最后）：https://github.com/godotengine/godot/issues/71589 ；PR #113078（autoload_prepend，2025-12-01 合入 master）：https://github.com/godotengine/godot/pull/113078
