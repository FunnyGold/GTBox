# G7/G2.3 `fontprobe` 直读 Godot `.fontdata`（RSCC 解包 + 内嵌 sfnt cmap 探测）——2026-12-27 Round176

- 起点 H1.88.12/7f5dc6af；本轮产品推进到 **1.88.13**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；无新游戏副本；只读 Would-Be PCK/字体；审计目录 `gtbox-audit-20261224\r176-fontdata-probe`。
- 动机：Round175 发现 GoingFlat 内置 `.fontdata` 的 NotoSansSC 缺 ExtB/emoji/符号，而 `pck --get` 提取的 `.fontdata` 不是裸 TTF（开头 `RSCC`），现有 `fontprobe --font` 不能直接探；需先手工解包。本轮把该路径产品化。

## 格式分析与解码（审计侧先用 Python 验证）
- `NotoSansSC.fontdata` 13,290,728B，头：`RSCC` | version=2 (LE) | blockSize=4096 | totalSize=17,773,492，随后是块数 `ceil(17773492/4096)=4340` 个 u32 LE 压缩块长度表（起始偏移 16，表结束偏移 16+4340*4=17376），后接 4340 个独立 zstd 帧（`28 B5 2F FD` 起始恰在 17376），每块解压 4096B，末块余量。
- Python zstandard 逐块解压全部 4340 块成功：输出 17,773,492B；尾 4B 为 `RSRC` 资源尾标记；资源内索引 1049 处为合法 sfnt 头：`00 01 00 00`、numTables=23、表记录 23 张（BASE/GDEF/GPOS/GSUB/HVAR/OS/2/STAT/avar/cmap/fvar/gasp/glyf/gvar/head/hhea/hmtx/loca/maxp/name/post/prep/vhea/vmtx），cmap 存在；最大表尾 17,772,298（可用 17,772,443）→ 提取 TTF 17,772,298B。早期误把字符串表中索引 980 的 `00 01 00 00` 当 TTF 头导致假解析失败，按合法表目录校验后定位到 1049。
- 产品复用已有 `ZstdSharp.Port 0.9.1`（GTBox.Core 已引用，无新增依赖）。

## 产品改动（1.88.13）
- 新增 `src/GTBox.Core/Fonts/GodotFontData.cs`：
  - `TryUnwrapFontData`：识别 `RSCC`（解压 v2 分块 zstd，上限 256MB/262144块，块长/块数/总长/每块解压长度校验）或 `RSRC`；从资源字节扫描合法 sfnt（版本/表标签可打印/表范围/包含 cmap/长度≥64），返回截到字体的 sfnt 字节；失败返回 false，绝不抛到调用方。
  - `TryDecompressRscc`：小端头解析、逐块 `Decompressor.Unwrap`、累计长度校验；损坏/截断/超限返回 false。
  - `TryExtractSfnt`：仅接受合法目录，避免把资源字符串/数据里的 `00 01 00 00` 误当 TTF。
- `TrueTypeFont.Load`：读文件后若 `GodotFontData.TryUnwrapFontData` 成功则用内嵌 sfnt 继续，原有 TTF/OTF/TTC 路径不变；`FamilyHint` 由内嵌 name 表读出（实例为 `Noto Sans SC Thin`）。
- `FontProbeCommand`：用法/错误信息加入 `Godot字体.fontdata`、RSCC/RSRC 说明；`--text/--sample/--json`/`--find-fallbacks` 全部沿用，JSON 字段不变（fontPath 仍为原 `.fontdata` 路径）。
- 新增 `SelfTest.FontProbeGodotData.cs`（+1 断言，已注册）：构造最小 sfnt（cmap format12 含 U+4E2D 中、U+20BB7 𠮷，不含 U+1F600 😀）+ 3 块 RSCC（blockSize=64，zstd Compressor 压缩）；断言 `TryUnwrapFontData` 得 RSCC、提取 172/172B、`TrueTypeFont.Load(temp.fontdata)` 的 cmap 判断 中/𠮷 有、😀 缺。

## 实测（Debug CLI + Debug selftest）
- Debug CLI 构建 0 错误。
- `gtbox-cli fontprobe --font r172-pck-get\NotoSansSC.fontdata --text '渲染𠮷𠀀𪚥龘靐😀🎮✔' --json`：
  - `familyHint:"Noto Sans SC Thin"`, `totalCodepoints:10, presentCount:4, missingCount:6, unknownCount:0`
  - missing：`U+20BB7 U+20000 U+2A6A5 U+1F600 U+1F3AE U+2714`；exit 2。与 Round175 Godot 运行时 `has_char` 日志（渲/龘/靐/齉/爩 true；ExtB/emoji/✔ false）一致（该文本未含齉爩）。
- `fontprobe --font ... --sample --find-fallbacks`：唯一码点 60、有 53、缺失 7（ExtB3 + ✔ + 😀🎮 + ▯），exit 2；候选 Top：Segoe UI Emoji 4/7、Segoe UI Symbol 4/7、Meiryo 3/7、SimSun-ExtB 3/7、細明體-ExtB 3/7…（只读 cmap；可能需组合）。与 Round175 结论一致：NotoSansSC 单字体不够，需 fallback 组合。
- 负向：将 `.fontdata` 两处字节翻转后 `fontprobe` 输出 `无法读取字体或不是支持的 sfnt/TTF/OTF/TTC/Godot .fontdata`，exit 1（不崩、不误报覆盖）。
- Debug selftest：**1711/1711 PASS**（原 1710 + 1 新断言；日志 `r176-fontdata-probe\selftest-debug\logs\selftest-20261227-234052.log`，新断言 PASS：`kind=RSCC blocks=3 extracted=172/172 cjk=True extb=True noEmoji=True`）。

## 边界
- 只读 cmap 覆盖；不判断实际渲染/布局/字体许可/图集重建。RSCC 仅验证 v2 分块格式；其他版本/加密资源不支持则返回失败。不写回 PCK/字体。
- `--find-fallbacks` 仍只扫描本机 Windows Fonts，给出候选不是接入回退链；需要多个字体组合。
- 未测其它游戏 `.fontdata`（仅 GoingFlat NotoSansSC）；H 安装版与最终门禁见 release notes 补记。
