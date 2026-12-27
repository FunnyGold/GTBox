# G0 温柔妹妹：GTBox 只读 PCK 探针（2026-12-27）

## 结论

- **可读、未加密、GTBox 解析与解包均成功**。样本不是「加密 PCK 只能 native/OCR」：`pack_flags=2` 仅是 `REL_FILEBASE`（相对 file_base 偏移），不是目录加密；18873 个条目的 `entry.flags` 全为 `0`，也无单文件加密。
- GTBox `gtbox-cli.exe pck --file <exe> --list` 退出码 **0**，报告 `pck 格式 v3 · Godot 4.6.3 · 18873 个文件 · 403,324,464 字节`、`标志：相对偏移`，没有报加密/不支持/版本错误。
- `pck --unpack` 到审计隔离目录退出码 **0**：18,873 个文件，条目逻辑总字节 **250,542,067 B**，与文件表求和及实际落盘总和完全一致；另有 1 个 GTBox 解包清单 `.gtbox-pck.json`（2,248,586 B），不计入资源统计。
- 仅使用已安装的 `H:\Game\Other\GTBox\gtbox-cli.exe` 执行 `pck --list/--unpack`；设 `GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261224\r139-wenrou-pck\data`。**未启动游戏、未运行 extract/translate/overlay、未触碰真实存档/H数据、未写游戏目录、未联网、未改产品代码、未分析 APK**。全部解包产物只在 H: 审计目录，仓库只新增本报告与少量文本/JSON 证据（无大资源）。

## 证据 1：GTBox 输出

- 样本：`E:\Other\Game\F95Zon\GoDot\[RPG.官中] 温柔妹妹的调教拍摄记录\優しい妹の調教撮影記録.exe`（403,324,464 B）。
- `pck --list`：`exit=0`，421 ms；stdout 203 行，列出前 200 个后提示「还有 18673 个」。日志：[wenrou-pck-list.stdout.txt](../../tools/compat-other-games-r127/evidence/wenrou-pck-list.stdout.txt)、[meta](../../tools/compat-other-games-r127/evidence/wenrou-pck-list.meta.json)。
- `pck --unpack`：`exit=0`，31,066 ms；输出 `已解包 → H:\File\DeepSeek\gtbox-audit-20261224\r139-wenrou-pck\extract`、`解包完成：18873 个文件`。日志：[wenrou-pck-unpack.stdout.txt](../../tools/compat-other-games-r127/evidence/wenrou-pck-unpack.stdout.txt)、[meta](../../tools/compat-other-games-r127/evidence/wenrou-pck-unpack.meta.json)。
- 汇总 JSON：[wenrou-pck-summary.json](../../tools/compat-other-games-r127/evidence/wenrou-pck-summary.json)。

## 证据 2：文件表头与安全边界（只读独立复核）

| 字段 | 值 |
|---|---|
| 嵌入基址 / PCK 大小 | `0x63CA000`（104,636,416）/ 298,688,036 B；exe 尾部 12 B 为 `[u64 size][GDPC]` |
| magic / format / Godot | `GDPC` / 3 / 4.6.3 |
| pack_flags | `0x2`，仅 `REL_FILEBASE`；`PACK_DIR_ENCRYPTED(0x1)` 未置位 |
| file_base / dir_offset | `0x70`（112）/ `0x11AD98C0`（296,589,504）；头 40 B + 尾部目录 |
| 条目数 / 标志分布 | 18,873 / `flags=0` × 18,873（`PACK_FILE_ENCRYPTED(0x1)` 无） |
| 条目逻辑总大小 | 250,542,067 B（约 238.94 MiB） |
| 边界/路径检查 | 无越界条目、无绝对路径/盘符/`..` 穿越条目；可安全解包到独立目录 |

含义：Godot 4 的 `PACK_REL_FILEBASE=2` 表示条目偏移相对 `file_base`；GTBox 的 `GodotPck` 已按该规则计算绝对偏移并在本样本成功读取。上一轮 r134 把 `flags=2` 列为「疑似加密」只是待核验线索，本轮以实际解析与解包否定“此样本加密”。

## 证据 3：解包产物、元数据与中文字体线索

- 落盘核对：18,873 个资源文件 + `.gtbox-pck.json`；资源字节 250,542,067 = 文件表逻辑总和；`project.binary`、`lang/lang.zh.translation`、`lang/lang.en.translation`、`lang/ui.zh.translation`、`ZLabsBitmap_12px_CN` 与 `pixel_cn` 的 `.fontdata`、`icon.png` 共 7 项 MD5 与文件表逐一相符（见汇总 JSON）。
- **没有 `project.godot` 文本**（导出包常规，不含工程源文件）；有 `project.binary`（8,881 B，`ECFGD` 头，Godot 二进制工程配置）。其可见配置字符串：项目名 `温柔妹妹的调教拍摄记录`；版本 `1.0.0`；`application/config/features`: `4.6`、`Mobile`；`internationalization/locale/fallback=zh`、`language_filter=en,ja,zh`；`gui/theme/custom_font=res://resource/fonts/ui_multilingual.tres`；注册 6 个翻译 `res://lang/lang.{en,ja,zh}.translation`、`res://lang/ui.{en,ja,zh}.translation`。
- **内置语言资源**（`lang/`，均为 `RSRC` 二进制 `Translation`，不是明文 CSV；原始 CSV 未入包，仅 `.csv.import` 残留）：

| 文件 | 字节 | 备注（解码后 UTF-8 启发式字符扫描，非解析 key 数） |
|---|---:|---|
| `lang/lang.zh.translation` | 293,455 | 59,592 个 CJK/假名匹配，其中假名仅 2 → 中文正文 |
| `lang/ui.zh.translation` | 11,783 | 1,861 个 CJK 匹配，假名 0 → 中文 UI |
| `lang/lang.ja.translation` | 390,447 | 91,792 匹配，假名 66,689 → 日文 |
| `lang/ui.ja.translation` | 13,271 | 2,344 匹配，假名 1,547 |
| `lang/lang.en.translation` | 239,764 | 英文 |
| `lang/ui.en.translation` | 9,784 | 英文 |

  `zh` 正文与 UI 文件均在包内，与目录「官中」线索一致；只做静态字节层确认，**未启动验证切换语言/显示**。
- **字体与字号线索**：`.godot/imported/` 下 8 个 `.fontdata`（`RSRC` 二进制 `FontFile` 容器，不是裸 TTF），另有 `resource/fonts/*.ttf.import` 及两个 `FontVariation` 导出资源 `ui_multilingual.res`(889 B)/`ui_multilingual_ja.res`(864 B)，引用 `res://resource/fonts/ZLabsBitmap_12px_{JP,JP_FALLBACK,HC_FALLBACK,CN}.ttf`。

| `.fontdata` 名称（省略 hash 中间段） | 字节 |
|---|---:|
| `ChillBitmap_16px.ttf-*.fontdata` | 4,118,804 |
| `pixel_cn.ttf-*.fontdata` | 1,292,676 |
| `RobotoMono-Regular.ttf-*.fontdata` | 59,051 |
| `ZLabsBitmap_12px_CN.ttf-*.fontdata` | 1,292,686 |
| `ZLabsBitmap_12px_HC.ttf-*.fontdata` | 1,043,294 |
| `ZLabsBitmap_12px_HC_FALLBACK.ttf-*.fontdata` | 1,296,166 |
| `ZLabsBitmap_12px_JP.ttf-*.fontdata` | 714,373 |
| `ZLabsBitmap_12px_JP_FALLBACK.ttf-*.fontdata` | 1,296,798 |

  字号线索主要来自字库名：`ZLabsBitmap_12px_*`（CN/HC/JP/fallback，12px 位图风）与 `ChillBitmap_16px.ttf`（16px）；`pixel_cn.ttf` 名称未标字号。项目级自定义字体指向 `ui_multilingual.tres`（已编译为 `FontVariation`，基字/回退链为上述字库）。实际运行时按钮/对话框最终像素字号仍需运行或读脚本/主题确认，本次未验证。

## 边界与下一步

- 本次只证明 **GTBox 对 4.6.3 嵌入 PCK、flags=2、18,873 条目可读且可完整解包**；未运行完整 `extract/audit/translate/import/overlay` 产品链，未证明翻译回写/覆盖层注入/渲染显示。
- 该样本无需因“PCK 加密”退回 native 内存桥或 OCR；后续可走正常 Godot 文本提取流程，再另做中文显示/字号回归（位图字库在缩放/不同窗口尺寸下是否糊、缺字由真实 GUI 验收）。
- 审计现场（大文件，不入仓库）：`H:\File\DeepSeek\gtbox-audit-20261224\r139-wenrou-pck\extract`（解包产物）、`...\data\wenrou-pck-entries.csv`（完整 18,873 行文件表）及前后目录快照。
- 原件保护：运行前后样本目录递归文件数 3 → 3，相对路径/大小/UTC mtime 深度比较一致；exe SHA-256 前后均为 `11FCAE6F5523293492FB9B9E1E1038DF65DA11EE343B3E232F91033365F808C1`。
