# G7 字体基线审计与缺字探针（2026-12-27；只读审计，未改产品）

- 基线仓库 HEAD 96c435e9（后续本文件同轮文档）；安装 H 1.87.88+ac6b237d。工具/证据：`tools/compat-font-r127/`（`probe_font.py`、`test-suite.json`、`README.md`、`evidence/`），audit `H:\File\DeepSeek\gtbox-audit-20261224\r127-font`。
- 探针：纯 Python 标准库只读解析 TTF/OTF/TTC 的 cmap/outlines/head/name/OS2；`selftest-results.json` 自测通过；证据为轻量 JSON（完整输出只在 audit；不复制受限字体到 repo）。

## 关键发现
1. **当前 Ren'Py 覆盖层的 `gtbox_cjk_font.ttf` 实际是运行时从 Windows 字体目录复制的 `simhei.ttf`（SimHei，9,753,388B，SHA-256 AA4560DD…33B8）**，不是随包 OFL 字体。`RenpyTranslationOverlay.EnsureCjkFont` 优先 `simhei.ttf`，其次 Deng/msyh.ttc/simsun.ttc/Noto/SourceHan；用于本地生成覆盖层，不随安装包分发。字体名称/许可需后续核查（本机字体 metadata：Microsoft supplied font，fsType=8；不要把它打进发布包）。
2. **BrokenSky 当前覆盖层文本的字符集**（从真实 `gtbox_translations.rpy` 提取，唯一字符 2,970）：SimHei 可映射 2,969，空白1，缺失0，覆盖率 99.97%（mapped coverage 100%）。即 **BrokenSky 当前文本理论上不缺字形**；若实际仍见 ▯，更可能是某个界面绕过 14 样式包装/用位图字/图片字/字体缓存，或 `显示不全` 是译文过长裁切，而不是 SimHei 缺这个字。需拿具体画面/截图定位。
3. **通用测试串（1,347 个唯一字符，含高频/日常/生僻/假名/半角/全半角/emoji/符号）中 SimHei：存在1,072，缺失274（79.58%）**：rare_cjk 6/16 缺（如 U+20BB7 𠮷、U+2A6A5 等非BMP/极生僻）、平假名4/87、片假名1/88、半角假名58/58、emoji186/186、全角标点6/44（FF61–FF65、FFE6）、符号/单位14/72（含 æ/œ/ñ/©/®/™/↔/¶/†/‡ 等）。原因是 SimHei 只覆盖 GB 系常用汉字/Latin，不含 emoji、半角假名、部分拉丁扩展与生僻扩展。
4. 本机已装的其他字体（不在 repo）：**Noto Sans CJK Regular**（C:\Windows\Fonts\NotoSansCJK-Regular.otf, 16.5MB）：测试串存在1,161/1,347，缺186（rare4、emoji185、tofu10），覆盖拉丁扩展/假名/全半角更好；**Source Han Sans CN Regular**（8.36MB）：存在1,159，缺188（rare6、emoji185、tofu10）。Noto 仍不含 emoji 与部分增补平面生僻字；emoji需要彩色/符号字体（且游戏渲染未必支持）。
5. `RenpyTranslationOverlay.AppendFontFallback`（约312–349行）的 `FontGroup` 目前只声明 `2E80–9FFF`、`F900–FAFF`、`FF00–FFEF` 区间，并在固定14个 style 上包 wrapper；不覆盖 `U+2000–206F` 一般标点/符号、`U+20BB7` 等扩展B、emoji/半角假名（部分不在范围）；自定义 style/直接 `Font()`/图片字/bitmap font 会绕过 wrapper。若其他游戏出现▯，这些比“字体文件缺失”更常见。
6. 其他引擎字体接入（待后续逐项实测）：Unity 有 TMP POC（动态 FontAsset/fallback 未产品化）；Godot 覆盖层/语言提示未统一设置 ThemeDB fallback；MV/MZ 有字体修复工具但自有WebView/CDP注入未统一；Electron RuntimeInjection CSS/Canvas字体策略需补；RGSS 未统一替换 Font.default_name；Win32未做 HFONT fallback。

## 建议的最小产品补丁（下一轮实施，尚未改）
- 统一字体候选策略：优先可再分发/覆盖更广的字体（SourceHanSansCN/NotoSansCJK 或内置 OFL），保留 SimHei 回退；提供设置/环境变量覆盖 `GTBOX_CJK_FONT`，日志记录实际选用字体/缺字诊断；不得把微软系统字体打进安装包。
- Ren'Py：扩展 FontGroup 范围覆盖常用中文标点/符号与扩展区；测试 OTF/CFF 字体在 FontGroup 的兼容性（先用隔离副本回归，不破坏 BrokenSky）；如可行优先 Source Han/Noto（比 SimHei 覆盖广）或提供缺字探针提示。
- 缺字探针做成产品诊断：TextBridge/各引擎渲染前检测译文码点、记录缺失 list；UI提供“字体/缺字诊断”。
- 各引擎后续按目标列表 G2/G7：TMP 动态fallback/图集重建、Godot ThemeDB fallback、MV/MZ/Electron CSS/Canvas字体、RGSS Font替换、Win32 HFONT/DirectWrite。
- 对“显示不全”另做布局：中文度量/换行/缩字号/行距/UI裁切，不作为缺字处理。
