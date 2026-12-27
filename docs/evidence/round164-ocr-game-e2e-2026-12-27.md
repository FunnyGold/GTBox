# G2.5 `ocr --game` 真实闭环：启动→截图→OCR→项目匹配→--out（2026-12-27，Round164）

- 起点H1.88.10/09833090（Debug与H安装均已建）；本轮仅验证，不改产品代码（H仍1.88.10+09833090）；未测魔女；未改原件/真实H/APPDATA；无新游戏副本。
- 测试工程：audit`r145-renpy-extb-mini`（最小合成Ren'Py8.4.1工程，lib/renpy junction复用已有BrokenSky审计副本运行库；非游戏内容）。将script改为显示`测试成功`64px白字（style.gtbox_ocr_text.font="gtbox_cjk_font.ttf"），从本机Windows Noto OTF复制为`game/gtbox_cjk_font.ttf`（审计测试工程运行时字体，不打包/不改原件）。
- 隔离项目：audit helper`r164-ocr-game-test\helper`调用产品`LibraryStore.ComputeId(exe)`（id=d1d10561e10e6d5aaee23fb06264be05）与`ProjectStore.Save`到`r164-ocr-game-test\data\projects\d1d10561e10e6d5aaee23fb06264be05.project.json`（565B；SourceLang=zh-CN,TargetLang=en；Segment Original=`测试成功`,Translated=`OCR MATCHED`）。首次未调用AppPaths.Initialize导致保存到helper bin目录、Save=False；补Initialize并在AppData隔离目录建projects后Save=True。
- 真实命令（Python subprocess raw bytes，UTF-8）：`GTBOX_DATA_DIR=<audit data> APPDATA/LOCALAPPDATA=<audit> GTBox.exe --cli ocr --game <r145-renpy-extb-mini> --seconds 12 --lang zh-Hans-CN --json --out <r164.../ocr-game-out.json>`（Debug App GTBox.exe，非gtbox-cli）。
- 结果：exit0；stdout UTF-8（FFFD0）；窗口句柄找到（0x1F0E28），截图保存audit`data\ocr-d1d10561.png`；OCR诊断`lines=2`，实际JSON：
  - `{"text":"A Ren%• n 靶","translated":null}`（窗口标题栏识别噪声，不影响）
  - **`{"text":"测试成功","translated":"OCR MATCHED"}`**
  - `total=2, matched=1`；`--out`文件可解析且UTF-8（含中文/译文）。
  - 说明：首轮尝试脚本默认DejaVuSans无中文字形导致画面空/首次启动慢；为测试脚本指定Noto中文字体后重跑通过；这些是测试工程配置问题，非产品OCR缺陷。
- 结论：**G2.5 `ocr --game` 全流程真实跑通**：启动→等窗口→截图→Windows OCR→CJK空白归一化→隔离项目原文匹配→返回译文→控制台UTF-8 JSON+`--out` UTF-8文件；matched>0。证明1.88.8/1.88.10修复的组合有效。
- 边界：仅最小合成Ren'Py工程/单行“测试成功”/1次匹配；未在大游戏多行长句/装饰字体（BrokenSky首/次行误识仍会误识或漏匹配）/emote/多轮实玩验收；不提升OCR识别本身。按PID结束无BrokenSky残留；已保留测试工程供后续（audit内）。
