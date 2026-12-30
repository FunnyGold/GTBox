# Round271 证据：T5-E 字体基线——本机候选 CJK/emoji 字体 fontprobe 只读样本覆盖（不启动/不注入/不打包字体）

日期：2026-12-31 07:1x；轮次：Round271；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非作弊 UI 验收；审计 `r366-t5e-fontprobe-baseline`。

## 1. 方法
- H `gtbox-cli fontprobe --font <字体> --sample --json`（只读 cmap 覆盖；不判断实际渲染/许可/图集/排版裁切）；样本为内置 60 码点（常用汉字+生僻/增补平面+假名+符号+emoji+▯）。
- 候选仅读取本机 `C:\Windows\Fonts` 文件，不复制/不打包/不改字体；未启动游戏/未注入/未触碰 APPDATA。
- 输出保存 `r366/*.json.txt`。

## 2. 结果
| 字体（本机） | total | present | missing | missing 码点 |
|---|---:|---:|---:|---|
| `NotoSansCJK-Regular.otf`（Noto Sans CJK Regular） | 60 | 54 | **6** | U+20000、U+2A6A5、U+2714、U+1F600、U+1F3AE、U+25AF |
| `msyh.ttc`（Microsoft YaHei） | 60 | 52 | **8** | U+20BB7、U+20000、U+2A6A5、U+2713、U+2714、U+1F600、U+1F3AE、U+25AF |
| `simsun.ttc`（SimSun） | 60 | 52 | **8** | U+20BB7、U+20000、U+2A6A5、U+2713、U+2714、U+1F600、U+1F3AE、U+25AF |
| `seguiemj.ttf`（Segoe UI Emoji） | 60 | 15 | **45** | 仅符号/emoji/少量字符；缺常用汉字、假名、全角标点等 |

- `fontprobe --find-fallbacks`（对 msyh 只读扫描）：候选 Top12 中：
  - `seguiemj.ttf`（Segoe UI Emoji）：coveredCount 5 / missing 3（缺 U+20BB7、U+20000、U+2A6A5）；
  - `simsunb.ttf`（SimSun-ExtB）：coveredCount 3 / missing 5（缺 U+2713、U+2714、U+1F600、U+1F3AE、U+25AF）；
  - 其余候选覆盖 2–4 个不等。
- 结论：**无单一本机候选覆盖全部 60 样本**；msyh（或 Noto CJK）缺失可由 **SimSun-ExtB（补 U+20BB7/U+20000/U+2A6A5）+ Segoe UI Emoji（补 U+2713/U+2714/U+1F600/U+1F3AE/U+25AF）** 组合补齐（基于 cmap 并集，未做实际渲染/回退链/排版验证）。

## 3. T5-E 下一步
- A1/A2 隔离副本试验必须以多字体 fallback 链（CJK + 增补平面 + emoji/符号）验证，不得只配单一 CJK 字体就宣称缺字修复；需真机字形/像素/OCR 对照（图片内烘死文字不计）。
- 许可/分发：Windows 字体（msyh/simsun/SimSun-ExtB/Segoe UI Emoji）为微软系统字体，**不得打包进产品/发布物**，仅可引用本机用户已有字体；Noto Sans CJK 需核实其 OFL/许可与是否允许再分发后再决定，不默认打包；用户自备字体用户自负许可。
- 未做实际 Godot fallback 注入/脚本/原生字体 hook；仅 cmap 基线，非字形渲染验收。

## 4. 数据保护与边界
- 全程只读字体文件与 fontprobe 输出；未启动游戏/未注入/未触碰 APPDATA；无代码改动、未升版、未 push（下一节点 Round275，记录提交领先7）。
