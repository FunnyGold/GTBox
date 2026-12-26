# GTBox G7 缺字探针（compat-font-r127）

独立、只读、纯 Python 标准库的字体覆盖探针，供 G7「中文缺字/▯▯▯/显示不全」基线与后续各引擎门禁复用。**不联网、不安装依赖、不修改字体、不复制或分发任何字体文件**；仅把字体当二进制解析。Python 3.9+（本机实测 3.13.5）。

## 文件

| 文件 | 用途 |
|---|---|
| `probe_font.py` | 探针：`cmap`（format 0/4/6/10/12/13，format 4/12/13 用 `bisect` 二分）、`name`、`OS/2`、`head`、`maxp`、`post`、TrueType `loca/glyf` 空轮廓判断；TTC 集合按 `--face-index` 选 face |
| `test-suite.json` | 可复用测试串：高频汉字/日常词/生僻字（BMP、扩展 A/B/G）/中文标点/平假名/片假名/半角假名/emoji 组合序列/全角拉丁数字/全角标点/半角拉丁数字/ASCII 符号/占位符/游戏符号单位 |
| `evidence/` | 本轮轻证据（字体元数据、分类覆盖统计、实测摘要；不含字体二进制、不含整份译文） |

## 用法

```powershell
# 默认测试串 + 完整逐字符表 + 保存 JSON
python -X utf8 tools\compat-font-r127\probe_font.py --font "C:\Windows\Fonts\simhei.ttf" --json out.json

# 只看字体元数据/分类覆盖/缺失码点（仍会列出缺失码点）
python -X utf8 tools\compat-font-r127\probe_font.py --font "path\font.ttf" --quiet

# 自备测试串；可重复 --text 累加
python -X utf8 tools\compat-font-r127\probe_font.py --font "path\font.ttf" --text "常用中文，假名あア，生僻𠮷𤋮😀"

# 用一个 UTF-8 文本/字符集文件（例如真实译文去重后的码点文件）
python -X utf8 tools\compat-font-r127\probe_font.py --font "path\font.ttf" --text-file chars.txt --quiet --json out.json

# 其他套件 / TTC face / CI 门禁（有 missing 时退出码 2；字体格式错误退出码 1）
python -X utf8 tools\compat-font-r127\probe_font.py --font "path\font.ttc" --suite my-suite.json --face-index 0
python -X utf8 tools\compat-font-r127\probe_font.py --font "path\font.ttf" --text "中文😀" --fail-on-missing
```

参数：`font`（位置或 `--font`）、`--text`、`--text-file`、`--suite`、`--face-index`（默认 0）、`--json`、`--quiet`、`--fail-on-missing`、`--version`。

## 输出字段与判定

- 字体元数据：路径/大小/SHA-256/face、sfnt 版本、表列表、glyph 数、`cmap` 全部子表与选中项、`name` 名称（family/full/version/PostScript 等）、`license`（copyright/licenseDescription/licenseUrl/manufacturer/designer/vendorID/fsType 及位标签）。另保留完整 `nameRecords`、`OS/2`、`head`、`post`。
- 每个码点一条：`char`、`codepoint`（U+XXXX）、`glyph`（cmap 得到的 glyph id，0=无）、`status`、`outline`、`category`（测试分类）、`name`（Unicode 名称）、`unicodeCategory`（Unicode 通用类别）。**按 Unicode 码点逐字检查，不按 grapheme 分簇**；emoji 的 ZWJ/肤色/变体选择符会被拆成独立码点。
- `status`：`present`=cmap 命中且（glyf 字体）轮廓非空；`blank`=cmap 命中但 glyf 空轮廓（空格/表意空格等，**不是缺字**）；`missing`=cmap 无映射或映射到 glyph 0。对 CFF/bitmap 字体只做 cmap 检查，映射非 0 记 `present` 且 `outline="unknown"`，不证明轮廓/颜色渲染。
- 汇总：`summary.unique` 为跨分类去重统计（`total/present/blank/missing/coverage/mappedCoverage`）；`categories` 为各分类独立统计（含 `missingCodepoints`）；`entries` 为逐 occurrence；`uniqueMissing` 为缺失码点去重清单。`coverage = present/total`，`mappedCoverage = (present+blank)/total`。
- 若字体无可用 Unicode cmap、只有 WOFF/WOFF2、TTC face 越界等，stderr 打 `ERROR: 字体解析失败：...` 并退出 1。

**边界**：只证明字体表的 cmap（及 glyf 空轮廓）覆盖，不等于引擎最终排版/渲染结果；不能发现字体回退链其它节点提供的字形、字形缓存未刷新（B）、裁切/换行/溢出（C）、贴图/位图字体/烘死文字（D）、编码乱码、CSS `@font-face` 未加载、TTC 未选中的其它 face。对尾部/组合序列/颜色的实际渲染需引擎实测与截图/OCR。

## 本机自测（2026-12-27，Windows）

结果与原始日志在 audit `H:\File\DeepSeek\gtbox-audit-20261224\r127-font`，轻汇总见 `evidence/selftest-results.json`：

| 用例 | 结果 |
|---|---|
| `py_compile` | 退出 0 |
| BrokenSky `gtbox_cjk_font.ttf` 默认测试串 | 退出 0；1,347 唯一码点：present 1,072 / blank 1（U+3000 表意空格）/ missing 274 |
| 同一字体 `--text "中文😀" --fail-on-missing` | 退出 **2**（缺 U+1F600） |
| 同一字体 `--text "中文爱" --fail-on-missing` | 退出 0（全 present） |
| `msyh.ttc --text "中文𠮷Ａ，😀"` | TTC 解析成功（face 0，Microsoft YaHei），缺 U+20BB7、U+1F600，退出 0 |
| `msyh.ttc --face-index 9` | 报「TTC 只有 2 个 face…越界」，退出 1 |
| 真实 BrokenSky 覆盖层译文码点集 `--text-file` | 2,970 个可检查码点：2,969 present + 1 blank（U+0020 空格），**missing 0** |
| Noto Sans CJK Regular / Source Han Sans CN Regular | 均成功用 format 12 cmap；CFF 只做 cmap 检查（见 `evidence/coverage-summary.json`） |

## 测试串说明

`test-suite.json` 是 G7 烟测清单，不是完整字符集：`common_highfreq` 为约 500 个高频字（跨类别有重复），`common_daily` 为日常/游戏界面词，`rare_cjk` 覆盖 BMP/扩展 A/B/G，`cjk_punctuation`/`fullwidth_*`/`halfwidth_*` 分别检查中文标点与全半角，`kana_*` 三种假名分开统计（半角片假名单列），`emoji` 含肤色/ZWJ/旗帜序列，`tofu_placeholders` 是探针自身用的替代符（不是要游戏展示的文案），`symbols_units` 为常见符号单位与拉丁扩展。可自行追加 `--text`/`--text-file`，不应把 emoji 缺字率与常用中文缺字率混成一个指标。

## 参考字体（仅建议 OFL，不在本工具内下载/打包）

- 首选 **Noto Sans CJK SC / Noto Sans SC、Noto Serif SC、思源黑体/思源宋体 Source Han Sans/Serif**（SIL OFL 1.1；打包时附上游 OFL 文本/NOTICE，保留字体名约束）。本轮只读探测了本机已装 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`（Noto Sans CJK，65,535 glyphs，cmap format 12）与 `SourceHanSansCN-Regular.otf`（30,888 glyphs）作为对比；并未把任何系统字体复制进仓库。
- 常见中文/标点/假名：Noto Sans CJK 在本测试串上明显更全（含 𠮷 U+20BB7、𤋮 U+242EE、半角假名），Source Han Sans CN 漏此二字；扩展 A/B/G 极端生僻字仍可能缺，需回退链或明确列出未覆盖字符。
- Emoji 需单独评估 **Noto Color Emoji / Noto Emoji**（OFL）等字体与引擎渲染支持；本次实测 Noto Sans CJK 与 Source Han Sans CN 基本不含 Emoji（测试集仅 U+261D 文本形态命中），不能把 CJK 字体当 Emoji 解。
- **不建议**复制/打包 `simhei.ttf`、`msyh.ttc`、`simsun.ttc`、`Deng.ttf`、`seguiemj.ttf` 等 Windows 商业系统字体（即使本机存在）。Microsoft 的 `name` 许可文本明确限制使用范围；`fsType` 元数据（如 SimHei 0x0008）不是授权可再分发的依据。若产品继续在本地运行时读取系统字体，应在 UI/说明中如实标注「本地使用系统字体，不随包分发，许可由用户系统授权决定」。

## 复用建议

1. 把本探针的 cmap/名称/许可解析升级或移植到 GTBox 现有 `src\GTBox.Core\Fonts\TrueTypeFont.cs`（当前仅 BMP `char`、无许可/轮廓/非 BMP emoji 检测，见 G7 报告）。
2. 各引擎缺字门禁建议分两档：`common_highfreq + common_daily + cjk_punctuation` 目标 0 missing；扩展生僻/假名/emoji 单列「显式未覆盖清单」，不得只测“能显示中文”。
3. 该工具只作答「字体里有没有字形」，不能单独判断画面里的 ▯ 来自哪一层；要结合引擎字体接入审计、截图/OCR 与布局检查。
