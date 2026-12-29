# Round103 证据（注入主线，T2）：真实注入 F8 面板 + 实时地图 JSON 验收；Core 编码首行与 live-map 目录修复

日期：2026-12-29（Asia/Shanghai）
轮次：Round 103（goal round 104 承接；T2 RGSS 注入稳定化）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r246-t2-f8-maptest`（sayoko 直注 F8/MapProbe）、`r245-t2-watchdog-f8`（Round102 F8 背景）
版本：1.88.71（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（真实注入 Ruby 的 F8 面板/实时地图真实交互验收 + 产品修复），非脚本安装/非字体分支。未安装任何 Scripts/Game.ini 补丁。

## 1. 目的与关键发现

Round102 在 rux 嵌入路径发现并修复看门狗误报/编码错误，但因 rux 开场长对话 message busy（`Scene_Map#update` 中 `if Input.trigger?(:F8) && !$game_message.busy?`），F8 被忽略，面板未打开。Round103 目标：
1. 用 **sayoko 直注**（原版 `Game.exe`，启动即 `Scene_Map`、无对话 busy）执行真实 `RgssCheats.BuildRubyScript` + 探针 v3，实际按 F8/ENTER 验证修改器面板与实时地图 JSON；
2. 用 H1.88.71 嵌入 rux 验证 real-time `live-map/<id>.json` 在宿主路径真实生成；
3. 修复验证中发现的 Core 编码首行/输出目录问题。

**本轮发现的 2 个真实产品缺陷（已修，1.88.71，提交 `d0085297`）**：
- **Core API 首行编码**：Round102 的 `# encoding: UTF-8` 前缀加在 `template` 后，又被 `built = RgssFontFix.BuildRubyScript(...) + "\n" + built` 覆盖到后面；H 路径靠宿主 snippet 第二道 guard 才生效，但 `RgssCheats.BuildRubyScript` 本身输出首行仍是字体 fallback 注释。修复：所有前缀（FontFix/MapProbe）拼完后，最终 `return "# encoding: UTF-8\n" + built;`。实测首行=`# encoding: UTF-8`，脚本 15,684 字符/16,349 字节（探针 32KB 缓冲内）。
- **纯注入路径 live-map 目录缺失**：`MapProbe` Ruby 用 `File.open(OUT,'wb')` 写 `data\live-map\<gameId>.json`，目录不存在时异常被 `rescue` 静默吞掉；产品仅在安装作弊脚本/点传送时创建该目录，纯运行时注入路径从未创建。修复：`NativeHostWindow.InitRgssInjectionAsync` 执行 Ruby 前 `Directory.CreateDirectory(RgssMapProbe.OutputDir(_game))`。

## 2. sayoko 直注 F8 / MapProbe 审计（`sayoko_f8_audit.py`，探针 v3，原版游戏）

环境：`E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe`（RGSS301，x86/WOW64），隔离 `APPDATA`/`LOCALAPPDATA` 到审计目录；脚本为 `CheatScriptDump` 调用 `RgssCheats.BuildRubyScript(new CheatOptions(), GameEntry{Id=sayoko-r103,...})` 生成；按宿主相同规则把顶层 `class/module` 改为 `::` 根命名空间后经远程线程 `GTBoxRgssRun` 执行；送入真实 F8/ENTER 按键并 OCR。

| 运行 | 脚本/目录 | evalReturnCode | F8/ENTER 结果 | MapProbe JSON |
|---|---|---|---|---|
| sayoko-run（原始未变换/未建目录） | 原始 BuildRubyScript 输出；无 `::` 变换；live-map 不存在 | **6**（脚本错误） | F8 未打开 GTBox 面板（ENTER 打开游戏自己的存档选择界面） | 无 |
| sayoko-run2 | 加根命名空间 `::` 变换；live-map 仍不存在 | **0** | **F8 打开 GTBox 面板**：OCR 读到「无敌：关 穿墙：关 不遇敌：关 移速：1x 物品/武器/防具 技能 开关 传送（地图） 关闭」「地图：96 … GTBox 1.3.9」；ENTER 后 OCR 仍面板（重绘） | 无（目录缺失，被 rescue 吞） |
| sayoko-run3 | 加 `::` 变换 + 预建 `data\live-map` 目录 | **0** | F8 面板同上；OCR 读到 GTBox 1.3.9/地图 96；ENTER 重绘；窗口存活；WM_CLOSE exit0 | **`data\live-map\sayoko-r103.json` 生成** |

- `sayoko-run3` MapProbe JSON 摘要（完整见 `r246-t2-f8-maptest\data\live-map\sayoko-r103.json`）：
  `{"ok":true,"waiting":false,"id":96,"name":"D 标题","width":17,"height":13,"tileWidth":32,"tileHeight":32,"player":{"x":1,"y":0,"d":2},"events":[8 项，含 主线<NotUpdate>/光标/文字<色调对象外>/光一郎演出/光一郎/萨耶子/格雷科/海的光2],"cells":"…"}`
- 说明：
  - **F8 面板真实打开并被 OCR 确认**（命令列表 + 状态窗 GTBox 1.3.9/地图 96）；
  - ENTER 后面板重绘（OCR 行略变），但“金钱 +10000”的具体数值未用 OCR 数值对比确认，不把加钱数值作为已验证项；
  - 根命名空间 `::` 变换是宿主注入路径已有逻辑（`NativeHostWindow` Regex），直注审计必须同样处理，否则 RGSSEval 在 `Scene_Base` 作用域下嵌套定义导致 6 个脚本错误、F8 不生效；
  - 本轮直注验证的是真实探针 + 真实 BuildRubyScript + 真实按键/面板/MapProbe；**GTBox 宿主嵌入路径**的 F8 面板仍受 rux 对话 busy 限制（见 §3），未把直注结果冒充宿主嵌入 F8 验收。
  - `sayoko-run3` 退出 exit0、无残留；sayoko 完整清单 4086 文件/450,027,368 字节不变（§4）。

## 3. H1.88.71 嵌入 rux 新游戏 + live-map JSON 真实生成

`run-host-test.ps1 -Key rux -SampleOffsets '10,36,50,58' -WaitSec 75 -ActionsJson [UP@21, ENTER@23, 0x77@49] -Tag r103-rux-map`，`GTBOX_RGSS_INJECT=1`，隔离 data/APPDATA，junction 指向真实 rux 不复制。

- 落盘 RGSS 日志（`rux-h18725-r103-rux-map\gtbox-before-close.log`）：
  ```
  [15:13:46] INFO  RGSS: 注入桥开始（鲁克斯利亚遗迹，PID 36244）：等待游戏画面稳定后加载探针
  [15:13:46] INFO  RGSS: 注入桥：画面稳定检测 luma=126.2 streak=2 waitMs=593
  [15:13:46] INFO  RGSS: 注入桥：探针已附加（gameHwnd=0x7C505DC，RGSS300/301 双库探针）
  [15:14:17] INFO  RGSS: 注入桥：30s 稳定等待完成 luma=116.2，开始执行 Ruby
  [15:14:17] INFO  RGSS: 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
  ```
- 动作/采样：UP@t21、ENTER@t23 进入新游戏（t36 宿主短暂 `-32000` 屏外过渡，看门狗不误报）；t50/t58 宿主恢复，子窗 luma **115.02/115.03**，OCR「行会职员第一次来这里吗？」/对话继续（F8 于 15:14:25 按下仍被 message busy 忽略，无 Encoding 错误）；关闭 355/357/357ms、无残留。
- **live-map JSON 真实写入**：`G:\DeepSeek\gtbox-compat-20261221\new-engines2\data\rux-h18725-r103-rux-map\live-map\4c197c2c1c14b89039969f0cbd764876.json`（2,841 字节）：
  `{"ok":true,"waiting":false,"id":3,"name":"冒険者ギルド","width":25,"height":20,"tileWidth":32,"tileHeight":32,"player":{"x":20,"y":9,"d":8},"events":[{"id":1,"x":20,"y":18,"name":"出口"...},{"id":2,"x":20,"y":7,"name":"行会职员"...},...]}`
  → 纯注入路径（未安装 Scripts/Game.ini）下 MapProbe 在场景地图运行时写出实时地图快照，宿主 `PollRgssMap` 可读取（文件路径按 gameId `4c197c2c…`）。

## 4. 目录清单与零改动

Round103 运行后完整清单对比：
- `sayoko`：4086 文件/450,027,368 字节 `same=true`（`sayoko-manifest-compare-after-round103.json`）
- `rux`：1965 文件/518,701,725 字节 `same=true`（`rux-manifest-compare-after-round103.json`）
- `HeNTeRia`：292 文件/274,799,599 字节 `same=true`（`hent-manifest-compare-after-round103.json`）
- 未写 Scripts/Game.ini/Game.rgss3a/存档；无残留 `Game`/`GTBox`。

## 5. 构建与门禁
- Debug selftest **1777/1777 PASS**（`r246-t2-f8-maptest\selftest-debug\logs\selftest-20261229-150739.log`）。
- H release selftest **1776/1776 PASS**（`r246-t2-f8-maptest\h-selftest\logs\selftest-20261229-151744.log`）。
- H 安装：`1.88.71+d0085297605a4b5475d387887b1e184a635c47a4`（GTBox/CLI 一致）。
- H CLI bridge 烟测：PID 5376、`echo:h-r103`、exit0、298ms。
- E 镜像 dist 保留 **1.88.67–1.88.71 五版**（移除 1.88.66）；G/E 经 ff 同步；本轮非推送节点，未 push（GitHub `main` 仍 `dd6ae963`；下次 Round105）；未 Release/签名。

## 6. 边界与下一步（Round104 / Round105 推送）
- 已验证：真实注入脚本的 F8 面板在 sayoko 地图场景可见（直注）；live-map JSON 在 sayoko 直注与 rux 宿主嵌入路径真实写入；编码首行/目录修复；三游戏清单零改动。
- 未完成：**GTBox 宿主嵌入路径的 F8 面板实际打开**仍被 rux 长对话 message busy 限制（需等对话结束/切到可操作地图，或 sayoko 嵌入黑屏修复后再验）；sayoko 嵌入子窗黑屏（非 RGSS 注入，属宿主嵌入/游戏自身）根因未定位；看门狗“探针导致黑屏”路径未真实触发；探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 无卸载。
- Round104（Round105 推送前最后一轮）：①准备第 3 次 GitHub 推送（G/E clean、ff、ls-remote、从 E origin main 推送并回读报告范围）；②继续 T2：尝试用 rux 对话结束后的可操作场景或 sayoko 嵌入修复验证宿主嵌入 F8；查 sayoko 嵌入黑屏；评估 T2 进度；③文档/镜像同步（E dist 保留最近 5 版；Round105 推送后报告远端 SHA）。

## 7. 证据文件清单
- 直注 F8/MapProbe：`r246-t2-f8-maptest\sayoko_f8_audit.py`、`sayoko-cheat.rb`、`sayoko-cheat-root.rb`、`sayoko-run*/sayoko-f8-result.json`、`sayoko-0*.png`、`dump2.out.txt`、`data\live-map\sayoko-r103.json`、`data\logs\rgss-font-fix-sayoko-r103.log`
- 嵌入 rux：`r246-t2-f8-maptest\r103-rux-map.out.txt`、`rux-map-actions.json`、`G:\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\rux-h18725-r103-rux-map\`（result/timeline/log/PNG/OCR）、`...\data\rux-h18725-r103-rux-map\live-map\4c197c2c….json`
- 清单：`r246-t2-f8-maptest\{sayoko,rux,hent}-manifest-compare-after-round103.json`
- 自测：`r246-t2-f8-maptest\selftest-debug\logs\selftest-20261229-150739.log`、`h-selftest\logs\selftest-20261229-151744.log`
