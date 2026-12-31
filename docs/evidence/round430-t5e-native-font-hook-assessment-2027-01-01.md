# Round330 证据：T5-E 原生字体 hook 可行性评估/决策（只读；未实施原生 hook）

日期：2027-01-01；轮次：Round330；产品/H **1.89.13**（源码 `17b4a2a4…`，本轮无代码/版本改动）；T5-E 原生字体 hook 只读评估（**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r431-t5e-native-font-hook-assessment`。

## 1. 实测/静态数据
- H1.89.13 `fontprobe --sample --json`（60 样本，r431）：msyh.ttc 52/60、simsun.ttc 52/60、simsunb.ttf 3/60、seguiemj.ttf 15/60；msyh 缺 U+20BB7/U+20000/U+2A6A5/U+2713/U+2714/U+1F600/U+1F3AE/U+25AF；单字体均不足，需多字体链（历史 r367 链 msyh→SimSun-ExtB→Segoe UI Emoji 60/60；r373 strict 组 OCR 五项中文完整）。
- H1.89.13 `godotnative --list`：四精确桶 pone 4.6.0 / Mobhent 4.7.2 / GoingFlat 4.4.1 / Justan 4.7.0，共 16 文本 hook（Label::set_text + RichTextLabel add/append/set），无字体 hook。
- PE 静态（r431/pe-static.json）：四桶 exe nsym=0；导出=3（2 个命名 AmdPowerXpressRequestHighPerformance/NvOptimusEnablement，非引擎 API；GoingFlat 导出目录 NumberOfFunctions=3）；无 Font/TextServer 公共导出。内部字符串存在 get_glyph_index×6、TextServerAdvanced×10、FontFile×3（GoingFlat 12）、shaped_text_add_string×5、font_get_glyph_index×4、FontVariation×3，但定位内部函数需 RE+精确 RVA/入口字节/ABI 验证。
- H1.89.13 `godotscript --help`：`--fallback-all`（白名单控件现有 Font 追加系统 CJK/ExtB/emoji fallback）、`--theme-font`（ThemeDB/默认主题/项目主题/RT bold-italic 槽 fallback）、`--text-map`/`--overlay-text`/`--dump-labels`；4.4.x→--script、4.6/4.7→autoload override；其它版本拒绝；均非注入脚本/配置分支。

## 2. 决策
- 本轮不做原生 Font/TextServer 注入 hook；保留 A1/A2/`--fallback-all`/`--theme-font`/overlay 文档与实验分支，继续如实标注为非注入，不计入注入验收。
- 设计文档：`docs/计划-T5-E-原生字体hook可行性评估-2027-01-01.md`（含重评触发条件与诚实边界：不修复显式 Latin-only 字体/位图字体、`--theme-font`改默认字形度量、Windows 字体不打包、Noto 许可需核实）。
- 仅只读；未启动/未注入/未做作弊 UI 验收；原游戏 exe 只读；APPDATA 最新写入仍 2026-12-30 17:55；无残留；r431 manifest（fontprobe JSON、godotnative-list、godotscript-help、pe-static、summary、manifest）；未 push（领先7，Round335节点）。
