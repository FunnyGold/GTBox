# GTBox Godot 原生桥 M14 报告：真实测试项目在64槽下的覆盖率与主产品接入评估（2026-12-22）

> 任务 `task-164`（子智能体 `godot-native-bridge-dev`，承 [M13报告](godot-native-bridge-m13-2026-12-22.md)）。**已重新加载并遵循 `ponytail`**：本轮只读评估+报告，**未改任何DLL/injector/controller/项目工具/主产品代码**，未commit/push/Release/签名，未碰原件/H真实数据，未联网、未复制商业GPL；外部项目/样本未入仓库。证据仅摘要/生成map/回执：[evidence/m14](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m14)。

## 0. 结论先行

1. **64槽不是当前真实覆盖率瓶颈**：四个已有真实Godot测试项目里，observed真实Label命中数分别为Mobhent **1/22唯一**、Justan **14/35唯一**、GoingFlat **7/9唯一**、pone **0/44唯一**；都远低于64。M10“只命中SYSTEM”不是容量问题。
2. **主因是项目抽取内容/标记状态与原生Label raw原文不对齐**：Mobhent 21个未命中唯一中，18个常见UI/动态文本（SHOPPING/GAMES/RELATIONS/时钟/日期等）在项目`Original`里根本不存在；3个免责声明在项目但`Excluded=True/Translated空`，且其中2条原文>127B。Justan项目虽有975条，但只含14条changelog英文行与observed匹配；主菜单Start/Load/Gallery/Options/Exit等不在项目Original。GoingFlat命中7/9，剩2个仅大小写不同或Excluded空译+换行；pone UI标签几乎不在410条项目里，唯一长文本命中又被规范化/长度/边缘空白拦。
3. **现有“真实项目”的译文也都是合成测试译文**：compat目录中四个Godot项目均带`【中】汉化测试文本：`前缀（非人类真实译文、非H数据、非真实Provider）；因此本报告量化的是“项目条目/标记/文本与运行Label的匹配覆盖率”，**不是翻译质量或真实用户词典覆盖率**。没找到可读的非测试人类译文Godot项目；不能伪造。
4. **真实run_project（最终M13二进制64槽）**：Mobhent真实项目成功 exit0（map1、捕获76、applied1、distinct1、drop0/clean）；Justan真实项目成功 exit0（map14、捕获100、applied14、distinct14、drop0/clean）。GoingFlat真实项目生成map7但本次live遇一次瞬时suspended LoadLibrary超时→`exit1 live_failed`，未冒充成功、未新OCR；离线匹配覆盖7/9仍有效。>=2桶真实run_project目标已由Mobhent+Justan达成。
5. **产品建议：暂不默认接入/不发布为通用能力**。可作为默认关闭的显式实验接点做小范围原型；需要两阶段启动（基线观察→二次启动注入）、用户等待/可能重复启动、仅4精确桶、64条raw精确、依赖外部run-copy/注入器；回退必须走原i18n/普通启动。详见§3。

## 1. 项目盘点与只读覆盖率

只读盘点外部`gtbox-compat-20261221`共216个`.project.json`，大量为非Godot或0译文测试；Godot且有译文的代表项目：Mobhent-0.2.4(8849条/8693有效)、JustanNPC0.2(975/975)、Going Flat(23451/21924)、pone-pristine(410/410)、sachiko(1179)、succubus-manor(4611)、interdimensional(966)等。后三个没有对应运行桶真实baseline，不纳入实测。四个项目的`Translated`均以`【中】汉化测试文本：`/【GT…】等测试前缀开头，**不代表真实用户译文**。

用最终`project_to_map.generate(project, 真实baseline capture)`只读统计，observed为`event=="text_captured"`的非空raw文本（applied不计）；map条数为64槽下实际选中真实项目匹配键。完整JSON [coverage-summary.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m14/coverage-summary.json)。

| 桶/真实项目 | 项目条数→有效→wire eligible唯一 | observed唯一/非空事件 | 命中唯一/事件 | map条数 | 覆盖率（事件；唯一） | 未命中主因 |
|---|---:|---:|---:|---:|---|---|
| **Mobhent4.7.2** `7449…` | 8849→8693→6890 | 22 / 103 | **1 / 1** | **1** (`SYSTEM`) | 0.971%；4.545% | 21未命中：18个UI/动态原文不在项目；3个免责声明`Excluded=True`且译文空+2条>127B |
| **Justan4.7.0** `8a53…` | 975→975→636 | 35 / 47 | **14 / 14** | **14** | 29.79%；40.0% | 21未命中：Start/Load/Gallery/Options/Exit/???/设置/版本号/8条changelog等不在项目Original |
| **GoingFlat4.4.1** `2666…` | 23451→21924→20103 | 9 / 9 | **7 / 7** | **7** | 77.78%；77.78% | `BEFORE WE START`与项目仅大小写不同(raw不匹配)；`GOING\r\nFLAT`项目Excluded空译且含换行 |
| **pone4.6.0** `661c…` | 410→410→277 | 44 / 100 | **0 / 0** | **0** | 0%；0% | 大部分设置UI标签原文不在项目；唯一原文命中含首尾空白/过长被wire拒 |

各项目wire跳过概览：Mobhent `excluded156,from_too_long476,normalization_not_wire_exact180,to_edge_ascii_whitespace543`；Justan `from_too_long11,normalization_not_wire_exact188,to_edge_ascii_whitespace36`；GoingFlat `excluded1527,from_too_long160,normalization_not_wire_exact19,to_edge_ascii_whitespace1522`；pone `normalization_not_wire_exact95,to_edge_ascii_whitespace38`。Mobhent map1/project eligible6890、Justan map14/eligible636、GoingFlat map7/eligible20103、pone0/277，均未触及64上限。

### 1.1 为什么M10 Mobhent只命中SYSTEM——逐类证据
- project与observed精确raw求交仅`SYSTEM`；其余21唯一：
  - 18个：`08:00`、`Monday, 1 September · morning`、`Tap anywhere or pull the bar up`、`1`、`18+`、`4G`、`CHAPTERS`、`CHAT`、`COMMUNITY`、`Drag icons around. Drop one on another to make a folder.`、`FEED`、`GALLERY`、`GAMES`、`Nothing opened yet`、`OPEN APPS`、`RELATIONS`、`SAVES`、`SHOPPING`——**在项目全部8849条Original中不存在**（非大小写、非规范化匹配，no case-insensitive hit）。多为运行期UI/时钟/手机模拟动态标签，非PCK可抽静态文本或抽取范围未覆盖。
  - 3个免责声明英文行：`All characters are fictional…`(106B)、`This game contains…`(207B)、`By continuing…`(149B)在项目中存在，但`Excluded=True`、`Translated=""`（被GTBox排除/未译），**M10b规则拒绝空译/Excluded，正确不注入**；且后两条原文>127B超wire上限。
- 项目大量合法译文来自PCK内数据/说明/其他语言字符串（含俄/德/英App说明），与游戏实际渲染的Label集合交集很小；项目`SourceLang=ja`但observed界面是英文，也提示抽取源/语言与运行显示不一致。不是64容量或缓存漏命中；`SYSTEM`实际被命中回填1次。
- 结论：即便把map容量增到6890也无法提高上述18个“项目没有的原文”或3个“禁用空译”；要提高真实覆盖需先改抽取/语言对齐/翻译状态，而非桥容量。

### 1.2 Justan/GoingFlat/pone细因
- Justan既有项目975条/975有效，但observed命中14条全部为英文changelog行（`-Added gallery…`等），不是主菜单；项目可能抽取自不同版本/日语源/静态资源，UI按钮Start/Load/Gallery/Options/Exit等不在Original（no raw/normalized/case-insensitive）。
- GoingFlat本次真实项目对age screen覆盖好：7/9唯一命中包含年龄确认、成人提示、Yes/No、WAITING ON THE RIG、ON THE RIG、Six months. One phone.；未命中`BEFORE WE START`大小写差异（不做模糊匹配，正确fail-closed），`GOING\r\nFLAT`被Excluded且空译+换行（原生Label text含CRLF，wire不支持换行）。真实项目有21924有效可以用于该游戏大部分已抽文本，但需要实际运行界面覆盖验证（本次live失败未实证applied7）。
- pone真实项目410条多来自gui场景控件/资源描述，不是运行时设置界面短标签；observed44唯一中43不存在项目，唯一长文本命中被规范化/长度/边缘空白拒绝→map0；说明并非所有“真实项目有效译文多”都能转成运行时Label覆盖。

## 2. M14真实run_project验证（最终M13二进制，64槽）

统一用`experimental/godot_bridge/run_project.py --baseline <已有真实捕获> --observe-seconds ...`，生成map严格来自**现有真实项目**，未伪造译文。证据[runs](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m14/runs)。

### 2.1 Mobhent真实项目：成功
- 输入：`new-godot-i18n-verify\data-mobhent\...7449…project.json` + M10真实observed capture +隔离Mobhent；`observe-seconds18`。
- 结果：`exit0, ok=true, status=ok, map_entries=1, live_applied=1, live_stopped_clean=true`；生成map45B SHA `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC`（同M10/M11真实项目）。
- 捕获76/76、非空57事件/唯一18、applied1=消费1，目标`【中】汉化测试文本：SYSTEM`，distinct1；drop0/unconsumed0/bad0/write0；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`，target_pid26732 clean无残留。原始回执/捕获/摘要归档 `runs/mobhent-real/`。
- OCR：**复用M11真实项目同map(45B同SHA)的现成真实UI证据** [m11 OCR](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/runs/mobhent-ui/m11-ocr.json)：底栏原SYSTEM→`【中】汉化测试..`0.77、4×裁剪`【中】汉化测试`0.838；是真实项目测试译文前缀可见中文，本轮未重新抓屏/不冒充新OCR。

### 2.2 Justan真实项目：成功
- 输入：`new-godot-triage\data\justannpc\...8a53…project.json`（975/975）+ M9真实early capture +隔离Justan；`observe-seconds25`。
- 结果：`exit0, ok=true,status=ok,map_entries=14,live_applied=14,live_stopped_clean=true`。生成map1441B SHA `781B1E88B46882471ABC920E570C8FD3C945D4D075BD14B2DAA8785ADE8D4690`，14条均为项目真实存在changelog测试译文（前缀`【中】汉化测试文本：`）。
- 捕获100/100、非空47事件/唯一35、**applied14/14、14个不同目标**（每条changelog行各1次），drop0/unconsumed0/bad0/write0；target_pid26124，all unload/alive=true clean无残留。`runs/justan-real/`。
- OCR：这14条为changelog长列表/主菜单不可见，主菜单Start/Gallery等不在项目→**无新可见中文OCR**；不把M12合成全菜单OCR冒充真实项目结果。Justan真实项目测试译文是否在changelog页面可见未抓取，未验。

### 2.3 GoingFlat真实项目：map生成成功但live瞬时失败（fail-closed）
- 离线/工具阶段成功用真实项目+M7真实GoFlat captured生成**map7条**（510B SHA `94B0CB...5DC36`），selected覆盖7/9。证据`runs/goingflat-real-failed/generated.map,map-report.json,summary.json`。
- 真实`run_project`（baseline复用、observe28）：`exit1,ok=false,status=live_failed,errors:["live BridgeError: bridge not ready within 20.0s"]`；未启动成功live/capture0，未冒充成功/[applied]；底层迟到injector报告target_pid20240,module_loaded=false（suspended LoadLibrary超时，和M13 Justan慢启动同类瞬时环境问题），最终injector自行终止目标清理，无残留。不是项目生成/map错误（map7已写且hash确定）。未重派controller ready_timeout60；**M14没有新GoingFlat真实applied/OCR证据**，仅离线预测覆盖7/9，不夸大。

## 3. 产品接入评估（只设计，本轮不改主产品）

### 3.1 现有GTBox Godot流程 vs 实验桥
- 现有 [GodotRunCopy.cs](../../src/GTBox.Core/Engines/GodotRunCopy.cs)：生成隔离run-copy，复制exe/pck及旁置，安全文本写回白名单`.json/.csv/.txt/.tsv/.po/.pot`与i18n表；`GodotRunCopy.Launch`直接启动副本；`GodotAdapter`/`GodotOverlay`/`GodotOverlayCommand`负责抽包与overlay PCK。对编译成`.translation/.remap`的i18n或非白名单场景资源，`Build`会明确失败并提示“需原生桥/重新编译方案”。这是**离线改文件/pck→启动**的模型，重启后从资源加载译文。
- 实验bridge：[controller.py](../../experimental/godot_bridge/controller.py) + run_project.py 是**运行期注入进程**：外部Python宿主包装自行编译的`gtbox_inject64.exe`与DLL；require隔离run-copy exe路径；`verify_bucket`只认四精确构建；baseline观察→project_to_map精确raw→第二次启动注入→stop clean。没有修改run-copy文件/pck，译文只在被hook的Label::set_text调用期间生效，窗口关闭即失效。
- 接口差异：GTBox C#不知道Python控制器/共享内存/回执格式；控制器返回JSON文件与退出码而非.NET对象；启动方式需走injector而非直接Process.Start；正常GTBox的i18n译文/覆盖包不自动成为bridge字典（需另生成map）；bridge无UI设置/用户 consent/状态展示；生命周期/强杀风险由宿主承担。

### 3.2 最小分层/调用路径（建议，不实施）
```
GTBox.App 启动流程（默认不变；新增显式实验开关）
  └─ Core.GodotNativeBridge（新，opt-in；或原型阶段只调外部Python）
       ├─ Gate: EngineId=godot + verify_bucket四精确桶 + 用户显式opt-in + run-copy隔离exe存在
       ├─ Baseline: 无映射启动run-copy →观察窗口(约10–20s或用户手动Continue/进入关键界面)→clean stop→保存baseline capture
       ├─ Map: 调project_to_map(真实项目json只读+baseline)→若map_entries=0 fail-closed回退原流程
       ├─ Live: 新controller实例/新临时目录+生成map→注入run-copy→health/回执→用户关闭游戏/停用→stop clean
       └─ Fallback: 失败/超时/未知桶 → 终止自有副本→返回原GodotRunCopy/i18n或普通启动；不伪造成功
```
- **默认必须关闭**：未经过真实人类译文/更广样本验证前只能显式“实验功能”opt-in（Debug/设置开关），默认走现有i18n/run-copy；不得自动替换默认Launch。产品需显示“实验，仅Label，64条，可能不稳定”及可一键关闭/回退。
- **两阶段UX成本**：baseline需实际运行游戏并等用户经过关键界面；M14证明不做UI驱动时只能采到启动/免责声明/初始菜单。要覆盖设置/对话需自动驱动（不稳定）或用户多操作；随后需二次启动/重新加载。用户可见两次启动、额外等待、临时profile/存档风险（必须隔离副本/临时APPDATA，不写用户真实存档/H数据）。不能把capture观察的键当用户全部所需。
- **临时数据**：baseline capture/生成map/report/回执每会话可能MB级JSONL（长会话更大），应放`%TEMP%`或应用数据`godot-native/<gameId>/<session>/`，按会话清理；日志不得上传；map不含敏感额外数据但capture可含屏幕文本/潜在隐私，需本地保留策略/可删除。
- **预计改动文件（若未来实施opt-in原型，仅评估，不本轮改）**：
  1. 新 `src/GTBox.Core/Engines/GodotNativeBridge.cs`：能力门控、调用受控实验控制器/解析summary、状态结果类型（少量）。
  2. 修改 `src/GTBox.Core/Engines/GodotRunCopy.cs` 或新增旁路Launch入口：experimental时通过bridge启动run-copy，原`Launch`保持默认不变；必要时为baseline/live保留同一run-copy与隔离profile。
  3. 修改 `src/GTBox.App/MainViewModel*.cs` 启动命令与设置ViewModel：显式opt-in开关、两次启动提示/进度/停止/回退/错误展示；可能在 `src/GTBox.App/Views` 新增小状态提示。
  4. `src/GTBox.App/SelfTest*.cs`：Gate/失败回退/不默认改动默认流程/临时目录清理单测。
  5. `tools/compat-godot-native` 打包/调用脚本或把Python脚本重写为C#小host；当前`out`/scripts非发布签名产物，不应直接随主安装默认暴露。
  6. docs/版本选项/诊断日志；主csproj默认不引用experimental产物，若要发布则需正式工程化/签名审计。
- **风险**：只Label::set_text、四精确桶、64条、from/to长度、raw精确与GTBox规范化不一致、控件宽度截断、抽词语言/版本错位导致真实覆盖率低（M14实测Mobhent0.97%事件、Justan29.8%、GoingFlat77.8%但pone0%；均合成测试译文且仅短窗口，不代表全游戏）；启动慢/挂起注入偶发超时（M13 Justan、M14 GoingFlat）、实验suspend/early与强杀/未自动恢复风险（M8/M13）；Python/外部exe分发依赖、防病毒误报/签名；run-copy大磁盘现有流程；未做长稳/FPS/FPS影响整体测试；翻译质量/真人译文未验证。**因此当前明确仍experimental，不能直接发布或默认开启；值得继续作为显式实验原型，不建议现在无条件接主产品。**

## 4. 文件/证据/未验
- 本轮未改任何代码/二进制；M13最终哈希仍DLL `567D88B6…CC3F`、injector `6E58CCD4…C1D2`。证据新归档 [evidence/m14](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m14)：`coverage-summary.json`、`runs/mobhent-real/`(summary/map/map-report/live回执/capture)、`runs/justan-real/`同上、`runs/goingflat-real-failed/`(map7/map-report/summary/迟到injector报告/CLI stdout)。
- 未验：GoingFlat真实项目live成功applied/OCR未实证（本次超时）；Justan匹配changelog行未抓可见OCR；pone未真机运行仅离线；未找到真实人类译文/H项目，仅现有合成测试项目；未测更多Godot真实项目/完整游戏流程/长时间UI遍历；未实现产品接入/experimental helper未新增（只报告，符合ponytail最小）。

> 回执：本轮已重新加载并遵循`ponytail`；只读评估+两次真实run_project成功+一次fail-closed，核心结论“64槽不是覆盖瓶颈、项目抽取/标记/语言对齐与真实译文缺失才是”有逐项证据；未将合成测试译文或未验OCR夸称真实用户覆盖率。
