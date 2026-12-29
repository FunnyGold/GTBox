# Round117 证据（注入主线，T3-B）：MZ 原窗口 CDP 翻译全链路（Kingdom of Collars，3 条菜单译文；1.88.78，无产品改动）

日期：2026-12-30 06:0x–06:1x（Asia/Shanghai）
轮次：Round 117（goal round 120；承接 Round116；非推送节点，下次推送 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r261-t3-mz-cdp-translation`
版本：产品保持 **1.88.78**（无代码改动；H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`）
性质：**注入主线（T3-B）**：MZ 原 exe CDP 注入路径的翻译全链路——译文项目注入 → 游戏内显示中文（游戏窗口 OCR）→ 悬浮层“运行”页关闭运行时翻译 → 恢复英文 → 再开启 → 恢复中文 → 运行时统计；不写游戏目录/不写 plugins.js。

## 1. 材料与方法
- 译文项目：沿用历史项目 `r127-mz-cdp\copies\kingdom\kingdom.zh-CN.gtbproj`（`gtbox-translation` v1，EngineId=mz，SourceLang=en→zh-CN，18262 段中 **3 段已译**：`data/System.json|terms.commands[11]` Options→选项、`[18]` New Game→新游戏、`[19]` Continue→继续）。仅**复制**到隔离数据目录 `work\data\projects\<gameId>.project.json`（`--cdphosttest` 未注册游戏根，`ProjectStore.PathFor` 走 legacy data/projects 路径）；不写游戏目录。
- 脚本：`r261-t3-mz-cdp-translation\mz_cdp_translation_audit.py`（基于 Round114/116 审计脚本头部助手，重写 main：注入等待 → 游戏窗口 OCR → 展开悬浮层 → 关/开运行时翻译 → 收起 → OCR → 统计 → 关闭/清单）。
- 环境：H 1.88.78，`--cdphosttest=6a38d4746262b5f7548dc70a771fae14`（产品 `ElectronHostController`），隔离 data/APPDATA/TEMP/USERPROFILE，`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；游戏 `E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars`；OCR=OcrRead.exe zh-Hans-CN（去除空白后匹配中文关键词）。
- `run1`：中文 OCR 为带空格 `新 游 戏 继 续`，初版关键词判定未去空格→数组为空（实际 OCR 文本已正确）；修正为去空格匹配后 `run2` 干净通过。证据：`run2\tr-result.json`、`run2\tr-*-uia.json`、`work\evidence\tr-*.png`、`work\data\logs\gtbox-20261230.log`、`mz-cdp-translation2.out.txt`。

## 2. run2 结果（H `1.88.78+c973c0fe…`，`hostPid=36728`，游戏窗口 `Chrome_WidgetWin_1`「Kingdom of Collars」[544,208,1376,871]）
- `06:04:24` 文件日志 `MZ CDP 作弊面板：Kingdom of Collars：已注入 作弊面板已注入（17168 字符）；F8 打开/关闭`（作弊面板注入在 `InjectAsync` 之后完成，说明译文注入已执行）；游戏启动到可交互约 8s（`cheat done` 于 15.07s）。
- 译文注入后初始 OCR（`tr-01-initial-game.png`，悬浮层收起）：`K•ngdom of Collars Kingdom of Collars 新 游 戏 继 续 TL: BlueLatex` → 中文命中 **新游戏、继续**（英文菜单词 New Game/Continue 不再出现）。
- 展开悬浮层（`tr-02-open`）：UIA 出现动作 **`运行时翻译：开（点击关闭）`**、`运行时统计`（说明 `_dict.Count=3` 已注入且当前开启）。
- **关闭翻译**：真实点击 UIA 元素 `运行时翻译：开（点击关闭）` → UIA 动作变为 `运行时翻译：关（点击开启）`；点面板 `关闭 ×` 收起后 OCR（`tr-04-off-game.png`）：`K•ngdom of Collars Kingdom of Collars New 6ame Continue Options TL: BlueLatex GTBox` → 英文命中 **new、continue、options**，中文消失（恢复原文）。
- **再开启**：展开 → 真实点击 `运行时翻译：关（点击开启）` → UIA 变回 `运行时翻译：开（点击关闭）`；收起后 OCR（`tr-06-on-again-game.png`）：`… 新 游 戏 继 续 …` → 中文命中 **新游戏、继续**（恢复中文）。
- **运行时统计**：点击动作 `运行时统计` → UIA toast `运行时统计：hits=2 · misses=4581 · 漏译 0 次 · 样本 0 条`（`tr-07-stats`）。
- **重连**：`06:04:52 WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.` → `WARN CDP 连接已断开…尝试重连本机调试端口 50919…` → `INFO CDP 已自动重连（第 1 次）：chrome-extension://…/index.html（端口 50919）`；随后统计/关闭正常。
- **收尾**：`hostExit=0`、无残留进程；Kingdom 清单 **1753 文件 / 1,144,631,692B same=true**（`manifest-compare-after-round117.json`）。

## 3. 结论与边界
- T3-B（MZ 原 exe CDP 翻译全链路）在 1.88.78 真机通过：译文项目注入→中文显示→悬浮层运行页开关→英文/中文切换→运行时统计→干净关闭→清单一致；操作入口为 GTBox 悬浮层“运行”页动作（`运行时翻译：开（点击关闭）`/`运行时翻译：关（点击开启）`/`运行时统计`），注入桥为 `ElectronRuntimeSession` CDP（`InjectAsync`/`ToggleAsync`/`StatsAsync`，均走 Round114 自动重连助手）。
- 边界：本次译文项目仅 3 条菜单术语（历史项目），OCR 命中 `新游戏/继续`（英文侧 `Options` 可见；开启状态下 `选项` 未在本次 OCR 文本中出现，可能未识别/未显示，不影响开关切换结论）；`hits=2/misses=4581` 为注入脚本原样统计（菜单重绘/大量未命中文本）；未做长句正文翻译、漏译诊断导出、其它 MZ 样本。
- 无产品代码改动：产品保持 1.88.78（H `1.88.78+c973c0fe…`）；Debug1783/H1782 复用 Round114 门禁；E dist 1.88.74–78；G/E 同步 clean；未 push（非节点，下次 Round125）。

## 4. 下一步 Round118
- ①T3-C：G4.1 注入+嵌入一体化只读审计/最小实验（`NativeEmbedSession` 对 NW.js/MZ 窗口嵌入：SetParent/句柄归属/多进程/失败回退；先纯审计与受控实验，不破坏现有未嵌入路径）；或 ②进入游戏/战斗后补测 `战斗失败`/`切换全部独立开关` 生效；③T3-B 补其它按钮/译文与漏译诊断导出；④T4+ 规划与 Round125 推送准备。
