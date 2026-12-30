# Round272 证据：T5-E 字体 fallback 链离线度量对照（msyh → SimSun-ExtB → Segoe UI Emoji，缺字 6→0）

日期：2026-12-31 07:1x；轮次：Round272；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非作弊 UI 验收；审计 `r367-t5e-fontlayout`（只读度量；未启动游戏/未注入/未触碰 APPDATA）。

## 1. 设置
- `H:\Game\Other\GTBox\gtbox-cli.exe fontlayout`（离线度量，不渲染/不改游戏）；样本为内置常用/生僻/假名/emoji 样例，24px，1024×720 文本框；字体仅读取本机 `C:\Windows\Fonts`，未复制/打包。
- 对照 A：`--font msyh.ttc`（无 fallback）。
- 对照 B：`--font msyh.ttc --fallback simsunb.ttf --fallback seguiemj.ttf`。

## 2. 结果（`msyh-only.json.txt` / `msyh-chain.json.txt`）
| 指标 | msyh 单字体 | msyh + SimSun-ExtB + Segoe UI Emoji |
|---|---:|---:|
| FontSize | 24 | 24 |
| LineHeightPx | 31.676 | 31.676 |
| LineCount | 1 | 1 |
| Width | 808.148 | **878.602** |
| Height | 31.676 | 31.676 |
| OverflowX / OverflowY | false / false | false / false |
| **MissingGlyphCount** | **6** | **0** |
| MissingCodepoints | [10004, 127918, 128512, 131072, 134071, 173733] | [] |
| SuggestedScale | 1 | 1 |
| FontUsages | msyh 32 glyphs | msyh 32、SimSun-ExtB 3、Segoe UI Emoji 3 |
| FallbackPaths | [] | simsunb.ttf、seguiemj.ttf |

- 结论：离线度量下，fallback 链将样本缺字 6→0，使用三字体共同覆盖（CJK + 增补平面 + emoji/符号）；宽度 808.148→878.602（+70.454px），单行在 1024×720 内无溢出，建议缩放 1。
- 边界：仅 `FontLayoutProbe` 离线 cmap/advance 度量；**未在 Godot 中实际设置/渲染该 fallback 链**，不代表字形像素/图集/布局裁切/授权可用；需 T5-E A1/A2 真机对照。

## 3. 许可与数据保护
- 所用 msyh/SimSun-ExtB/Segoe UI Emoji 均为本机微软系统字体，不得打包；Noto 需核实 OFL/再分发；用户自备字体用户自负许可。
- 仅只读字体文件/CLI 输出；未启动游戏/未注入/未触碰 APPDATA；无代码改动、未升版、未 push（下一节点 Round275，记录提交领先8）。
