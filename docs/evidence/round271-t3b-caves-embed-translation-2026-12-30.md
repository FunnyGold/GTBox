# Round127 证据（注入主线，T3-B/T3-C）：Caves 嵌入宿主 + 3 条菜单译文注入 + 翻译关/开 OCR + 修改器回归（1.88.81，无产品改动）；附 T4 Unity Mono 规划

日期：2026-12-30 08:5x–09:1x（Asia/Shanghai）
轮次：Round 127（goal round 130；承接 Round126；非推送节点，下次推送 Round135）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r271-t3b-caves-embed-translation`
版本：产品保持 **1.88.81**（无代码改动；H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`）
性质：**注入主线（T3-B/T3-C 补测）**：Round124 Caves 仅做无译文嵌入回归；本轮给 Caves 构造 3 条菜单术语测试译文（历史 `cavesntr.zh-CN.gtbproj` 原 0 译文→写入隔离 `data/projects/<cavesId>.project.json`，不改游戏目录），在 `CdpEmbedHostWindow` 上验证“嵌入 + 译文注入 + 悬浮层“运行”页翻译关/开（宿主 OCR 中文↔英文）+ 修改器 + 自动重连 + 关闭清理 + 清单”。

## 1. 方法
- 审计 `r271-t3b-caves-embed-translation\mz_caves_embed_translation_audit.py`（r264 脚本的 Caves 变体：GAME_ROOT/Title=Caves、`WORK=work-caves`、轻量清单=全量 size+mtime + js/data/根文件 sha256 子集；项目构造：读 `AUDIT\r123-newgames\nw-rpg\copies\cavesntr\cavesntr.zh-CN.gtbproj`（6320 段/0 译文），把 `terms.commands` 中 Original `Options/New Game/Continue` 三段 Translated 设为 `选项/新游戏/继续`，写出 `work-caves\data\projects\<cavesGid>.project.json`——测试夹具，不写游戏目录）。
- 环境：H 1.88.81，`--cdpembedhosttest=0002976aff99d08fb5cb6c477c1bca56`（`CdpEmbedHostWindow`），隔离 data/APPDATA/TEMP/USERPROFILE，`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`，不写 plugins.js。
- 排查：run1 脚本 `res` 引用在定义前→UnboundLocalError（未启动宿主）；修正后 run1 二次执行 toggleOff False（UIA 抓取撞上远端断开/重连时动作面板重建空窗）+ run2 `ev(..., name=...)` 参数名冲突 TypeError（宿主/游戏被强杀，Caves `debug.log` +552B，见 §4）；run3 补了“切换按钮查找重试”并通过，但“再开”后 OCR 漏识中文；run4 完整通过（本轮证据采用 run4）。

## 2. run4 结果（H `1.88.81+998f0d01…`；hostPid 26032；宿主窗口 `GTBox · Going To The Caves NTR（CDP+嵌入）` hwnd 2102946 rect [320,110,1600,970]）
- 日志：`[08:53:38] 启动原 exe 并等待本机回环调试端口…` → `[08:53:41] 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 49779，PID 15484）` → `[08:53:41] 译文注入完成（词典 3 条）` → 作弊面板 17168 字符 → 找到游戏主窗口 → `已嵌入游戏窗口`；`embedded=True`、`embedFailedEarly=False`。
- **初始宿主 OCR**（翻译开）：`… G0ing 0 The Caves 新 沥 戏` → 中文命中 **新沥戏**（Caves 标题字体下“新游戏”的 OCR 误识；英文菜单词不出现）。
- **悬浮层“修改”页**（操作入口=悬浮层按钮真点；真实状态=UIA 文本，宿主经 CDP 回读）：初始 `Takahiro Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；真点 `2×` → `… 游戏变速 ×2 · 非战斗 · 已修改 1 项`（`[08:53:51]` 日志 `MZ CDP 嵌入宿主：修改器：speed:2 → 游戏变速 ×2` + `MZ CDP 悬浮层修改器：Going To The Caves NTR：speed:2 → 已执行（…CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`）；真点 `1×` → `… 游戏变速 ×1 · 非战斗 · 已修改 0 项`（`[08:53:55]`）。
- **翻译关**：切“运行”tab 真点 `运行时翻译：开（点击关闭）` → `[08:54:03] 运行时翻译：关（恢复原文）` → 收起后宿主 OCR `… G0ing 0 The eW Continue Options Caves` → 英文命中 **continue/options**（New Game OCR 为 eW）、中文无。
- **远端断开/自动重连**：`[08:54:09] WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.` → `[08:54:10] CDP 已自动重连（第 1 次）：…（端口 49779）`。
- **翻译开**：真点 `运行时翻译：关（点击开启）` → `[08:54:13] 运行时翻译：开` → 收起后宿主 OCR `… G0ing 0 The Caves 新 沥 戏` → 中文命中 **新沥戏**（英文无）。
- **收尾**：关宿主 WM_CLOSE → `hostExit=0`；+2s `Game.exe`=0、`GTBox.exe`=0；Caves 清单（run4 内 before/after）**4726/4726、4,435,445,951B same=true**；elapsed 53.5s；无残留。
- 结论：Caves 在 `CdpEmbedHostWindow` 上“嵌入 + 译文 3 条注入 + 悬浮层翻译关/开（中文↔英文）+ 修改器 + 自动重连 + 关闭清理”通过；与 Kingdom（Round120/121，OCR 三态为完整 `新游戏`↔`New Game Continue Options`↔`新游戏`）互为补充。

## 3. T4 Unity Mono 规划（详见计划 §42 与 `docs/计划-T4-UnityMono-2026-12-30.md`）
- 现有资产：`XUnityCommand/XUnityInstallCommand/XUnityInstallRunner/XunityServeCommand`、`UnityAdapter/UnityBundle/UnityXUnity/XUnityBackendServer/XUnityTmpCjkFont`、`MainViewModel.XUnity*.cs`、`Views/ConstructivistShellWindow.XUnity.cs`、SelfTest.Unity*/XUnity*；证据 `g21-unity-oneclick-audit-2026-12-27.md`（一键化静态+隔离实测审计：Mono 离线安装主体可用；不是从 0 到中文的一键；IL2CPP 拒绝/手动；安装器无事务/哈希/回滚/卸载；TMP 依赖实验插件/用户字体）、`g21-unity-runtime-result/verify-2026-12-27.md`（Bastion 副本 Unity 2021.3 Mono：BepInEx 5.4.23.2 + XUnity 5.6.1 + xunity-serve CustomTranslate 主菜单 OCR 新游戏/高分榜/…）。
- 缺口与路线（8–14 轮）：T4-A 基线复现/只读审计更新（Bastion 隔离副本）；T4-B 事务化一键安装（备份/校验/失败回滚/卸载/体检）；T4-C 端到端一键链路（安装→导出→翻译→起后端→启动→健康检查→菜单 OCR）；T4-D 运行时补漏闭环（首启收集→import→补译→export→重验）；T4-E TMP/UGUI 字体与版本矩阵、IL2CPP 诚实边界；T4-F 门禁/文档/推送与 T5 规划。策略：Unity Mono 暂沿用已真机验证的 BepInEx5+Doorstop 组件加载（“是否由自有注入器加载”作为 T4-A 决策项评估），安装写游戏目录须备份/可回滚并如实记录；作弊验收仍按用户新口径（GTBox UI 触发→注入桥→回读）。

## 4. 测试产物与还原（Caves）
- `debug.log`（Caves 游戏自身 NW.js 调试日志，原 33835B，sha256 `8dc7b070e3e384d3…`）在 run2 脚本异常强杀游戏后增长到 34387B（+552B）。已验证前 33835 字节 sha256 与原一致（追加写），并截回 33835B；随后按预跑内容比对：**4726 文件 / 4,435,445,399B、added/removed/changedContent 均空、contentSame=true**（`manifest-compare-after-round127-restored.json`；忽略 mtime）。非 GTBox 注入/宿主所写（成功 run3/run4 的 before/after 均 same=true）。
- `data/projects/<cavesId>.project.json` 测试夹具仅在隔离审计 data 目录；未写 Caves 游戏目录（无 `.gtbproj`/plugins 改动）。

## 5. 状态与下一步
- 产品保持 1.88.81（H `1.88.81+998f0d01…`）；Debug1783/H1782 复用 Round123 门禁；E dist 1.88.77–81；G/E 同步 clean；未 push（非节点，下次 **Round135**）；远端 main `bb9d1ff7`（Round125 推送；本地/E 领先 3+ 文档提交）；无残留进程；共享任务无 in_progress。
- 下一步 Round128：T4 Unity Mono 起步（T4-A：Bastion 隔离副本基线复现/只读审计 + 注入策略决定）或继续 T3 余项（真实嵌入失败、加载条/取消、输入/Alt+Enter、进入游戏后按钮）；Round135 推送准备。
