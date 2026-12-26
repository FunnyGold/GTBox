# BrokenSky V0.7.1 实际汉化交付（2026-12-26；DeepSeek分批翻译，H1.87.87/GTCBox Ren'Py覆盖层）

用户：“有空帮我翻一下 `E:\Other\Game\F95Zon\VN\[VN] BrokenSky-V0.7.1-win`，到时候我试试”。本地操作；**未改产品源码/未push/未Release/未签名**；未测魔女的侵袭；真实H数据未写；只对用户指定BrokenSky游戏新增项目/覆盖层/字体，保留原工程备份。

## 结果（可试玩）
- 真实游戏路径：`E:\Other\Game\F95Zon\VN\[VN] BrokenSky-V0.7.1-win`
- 真实提取项目：`[VN] BrokenSky-V0.7.1-win.zh-CN.gtbproj`（CLI extract当前H1.87.87；Ren'Py rpy/rpyc网络）
- **提取条目 21,841 / 21,841 全部有非空中文译文（100% 提取条目；唯一原文15,872条约1.38M字符）**
  - 类型：message 20,709、choice 755、ui 121、runtime 256（重复原文只译一次并按全部出现写回）
  - 最终 Revision 5，9,747,333字节，SHA-256 `a30aa08c60194b87087586d3e375d990af39188258007130e0f211cf20a3ce47`
- 覆盖层 `game\gtbox_translations.rpy`（2,942,018字节，SHA-256 `a8cee0948a813f195fabacd21c608d911fe7bcb3578755ceddd11062a363f579`）+ `game\gtbox_cjk_font.ttf`（9,753,388字节）已apply到真实BrokenSky；不改原 `.rpy/.rpyc/archive.rpa`。
  - apply报告实际生效 **15,842** 条：对白/选项15,477、界面字符串111、屏幕/输入运行时常量254；跳过33条（游戏自带tl已定义8、原文==译文25）。归档来源119条保持只读。
  - 卸载：删除 `game\gtbox_translations.rpy`（及首次启动可能生成的同名`.rpyc`）与`game\gtbox_cjk_font.ttf`；若要恢复原工程，用audit备份。
- 原始空工程备份：audit `r123-broken-final\project-original-extracted.gtbproj` SHA `0324d36c…c68875`；最终备份 `project-final-broken-sky-zh.gtbproj`；阶段备份 `project-before-partial-merge.gtbproj`/`project-before-merge2/3`/`project-before-final-merge`；原 `.gtboxpatch`如有保留。

## 翻译方式与质量控制
- 产品H1.87.87配置的DeepSeek/Google/MyMemory无可用API key：Google免费端点HTTP429、MyMemory当日免费额度用尽且首条出现“QUE\nRY LENGTH LIMIT EXCEEDED”错误（只在隔离副本，未进入真实项目）；**真实项目从干净提取开始**。
- 采用 **DeepSeek分批人工审阅式翻译**（64批，每批250条左右；UI+选项300/284条、runtime255条；message 61批×250条）；由lead建唯一原文索引/去重，子代理逐条译简体中文并写JSON；lead校验：id全覆盖、无空译、UTF-8/JSON、`[...]`变量/`{...}`标签逐项token一致（或同multiset且balanced；源文自身不闭合标签如BK15758人工确认补闭合）、反斜线转义/百分号指令不缺失。64批全部通过；最终合并校验 skipped=[]。
- 统一专名表：Wistala维斯塔拉、Oliver奥利弗、Kasweha卡斯韦哈、Nadir纳迪尔、Taz塔兹、Eirronth艾罗恩、Scylla斯库拉、Tommy汤米、Altair阿尔泰尔、Floyd弗洛伊德、Avra阿芙拉、Shoshi肖希、Peach桃乐丝；其他名字合理音译。
- 成人/亲密/粗口原文忠实翻译；**机器批量翻译，未做逐句人工润色**；可能出现语境误译/译名微小不一致/个别语句生硬；100%提取条目≠游戏所有可见文本100%。

## 真机/文件验证
- 在audit副本（与真实项目相同最终译文/覆盖层）用隔离APPDATA/TEMP直接启动 `BrokenSky.exe`：22s后进程存活，Ren'Py日志完成bytecode保存、gl2渲染器初始化（Intel UHD630）无语法/启动错误；截图1920×1080，RapidOCR识别到中文标题 **破碎天空**（OCR同时混入桌面其它窗口文字；截图存 `tools/compat-other-games-r123/brokensky/smoke-title-final.png`、`smoke-title-final-ocr.json`）。
- 未在真实游戏目录启动（用户可正常打开游戏试玩；首次启动可能生成 `.rpyc`缓存）。
- 边界：图片/图库字/logo/按钮图未OCR；archive.rpa约998MB未解包挖掘其它文本；运行时动态拼接/条件表达式/Python生成与tooltip仍需实际游玩确认；游戏自带8条tl与25条原文==译文按Ren'Py规则跳过；GalGame图鉴大量内容已译但实际到达性未逐一验证。若发现漏译可继续补译/重apply；Ren'Py覆盖层仅对已提取字符串生效。

## 文件
- 真实项目/中间状态：audit `H:\File\DeepSeek\gtbox-audit-20261224\r123-broken-final\{tr-in,tr-out,merge-state.json,final-merge-state.json}`
- repo轻证据：`tools/compat-other-games-r123/brokensky/{smoke-title-final.png,smoke-title-final-ocr.json,final-merge-state.json,final-stats.json}`；完整project备份在audit（9.7MB；不入repo）。
