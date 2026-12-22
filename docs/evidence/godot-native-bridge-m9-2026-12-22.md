# GTBox Godot 原生桥 POC M9 报告：第四版本桶 JustanNPC（Godot 4.7.0）clean-room 定位、真实捕获与可见中文回填（2026-12-22）

> 任务 `task-134`（子智能体 `godot-native-bridge-dev`，承接 [M8 报告](godot-native-bridge-m8-2026-12-22.md)）。**先调用并遵循 `ponytail` skill**：复用现有verify/injector/DLL/controller，只新增第四精确桶必要项与一个按桶自动选择注入模式的极小改动；不写服务/抽象/新功能。仅改 `experimental/godot_bridge/`、`tools/compat-godot-native/`、本报告；未改主产品/版本/csproj，未commit/push/Release/签名，未联网上传、未复制商业/GPL、未碰原件/H数据；外部隔离副本未放大进仓库（仓库仅收报告/截图/JSON）。

## 0. 结论先行

| 目标 | 状态 | 实证摘要 |
|---|---|---|
| ① **第四版本桶 JustanNPC 4.7.0：clean-room定位** | **通过** | 隔离副本 `JustanNPC_0.2.exe` 109,387,776 B SHA-256 `5AD34BCF…D723` + `JustanNPC_0.2.pck` 89,233,092 B SHA-256 `37247EB0…C1C3`，引擎 `Godot Engine v4.7.stable.official` x64，映像 `0x69D3000`=110,964,736 B。独立定位 Label绑定函数RVA `0x18880a0`、成员指针lea`0x1888457`→**`Label::set_text` RVA `0x188d1c0`**、`set_text`字符串RVA`0x5340b22`、**text偏移`this+0x860`**、函数区间`0x188d1c0..0x188d3fb` size0x23b、入口前14B `41 57 41 56 57 56 53 48 83 ec 40 48 89 cb`、现代CowData/String ABI（`string_abi=0`）。地址不是Mobhent4.7.2的`0x18911d0`，独立字节验证。 |
| ① **扩桶校验/真实注入捕获** | **通过（但必须early运行注入）** | `verify_bucket.py`新增`godot_4_7_0_justan_x64` exit0；bridge第10槽+独立统计+injector names。**`--suspended-inject`失败**：远程LoadLibraryW线程等待超时`STILL_ACTIVE(259)`、module_loaded=false、无hooks。现有`--early-inject`（非挂起）真实成功，最终controller对该桶自动选early。最终真实控制器捕获 **100/100**、47非空/35唯一、drop0、bad0、安全卸载存活。 |
| ① **applied/可见中文回填OCR** | **通过** | 映射5条主菜单词（Start/Load/Gallery/Options/Exit）→`[GTBOX-M9] 开始/读取/画廊/设置/退出`。真实运行**applied7=消费7**（开始1、读取1、画廊2、设置2、退出1）；`PrintWindow`抓取目标窗口（避免并行窗口遮挡）RapidOCR：基线英文→回填后五个中文菜单全部被OCR识别，带`[GTBOX-M9]`标记；主标题/版本等未映射文本保留。 |
| 不破坏旧桶 | **通过（pone真实回归；另两桶校验+未改路径）** | 四桶`verify_bucket`全部exit0；最终controller/binary真实回归pone4.6：仍suspended注入、182/182捕获、applied1（自动档）、drop0、clean。Mobhent4.7.2/GoingFlat4.4.1本轮未重跑原生运行/OCR，仅verify exit0与桶分支未改，不夸称三旧桶全部实机复测。 |
| RichText/Font | **仅保留既有只读结果，无新增捕获** | JustanNPC4.7.0的RichText绑定函数0x193c6e0..0x1948d88静态看到add_text/append_text/set_text/get_parsed_text引用（与4.7闭包风格类似），未定位目标/未安装；本轮只安装Label。Font无新进展；不改渲染。 |

**一句话**：第四桶已真实可用——独立找到并验证JustanNPC4.7.0的Label::set_text，不盲套4.7.2；发现该游戏挂起注入不可用，复用既有early模式并在controller按桶自动选择；真实捕获100调用并把主菜单五项变成可见中文，OCR确认，同时pone旧桶最终回归未破。

---

## 1. 样本与隔离

- 原件只读哈希/版本，不启动/不修改：`E:\Other\Game\F95Zon\未玩\JustanNPC0.2\JustanNPC_0.2.exe` 与同目录`.pck`。
- 外部隔离副本：`E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\m9-justan\`，复制exe+pck；AppData/LocalAppData指向`m9-justan\appdata`、`localappdata`。仓库未复制exe/pck。
- `JustanNPC_0.2.exe` 109,387,776 B，SHA-256 `5AD34BCFC729B27FCC24302E759C040C1823D347925D154379B0C63E8670D723`；`JustanNPC_0.2.pck` 89,233,092 B，SHA-256 `37247EB02573651176BA46B0299BA3B2FB7B657E1E9D626072B11E3D3499C1C3`。引擎版本串`Godot Engine v4.7.stable.official`（任务所称4.7.0普通版；非4.7.2）。
- 首次controller默认suspended探测：超时20s且日志显示远程线程未返回；随后raw injector不修改样本仅真实运行测试early成功与最终回归。原件未启动。

## 2. clean-room逐字节静态定位（独立证据，不沿用4.7.2 RVA）

只读自研Capstone/PE解析；完整上下文归档 [justan-label-richtext-binding-context-470.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/justan-label-richtext-binding-context-470.txt)。

- PE：`.text` raw `0x400`↔RVA`0x1000`；`.rdata` raw`0x5048400`↔RVA`0x504a000`（差`0x1c00`）；`.pdata` raw`0x63b6200` size`0x1dee00`。
- 字符串RVA（raw+0x1c00）：`set_label_settings` RVA`0x5340b34`；`set_text`候选之一 raw`0x533ef22`→RVA**`0x5340b22`**；RichText `get_parsed_text` RVA`0x534cb46`、`add_text` RVA`0x534cb56`、`set_text` RVA`0x534cb5f`、`append_text` RVA`0x534d18c`。
- `.pdata` Label绑定函数 **`0x18880a0..0x188d1bd`**（size`0x511d`）。`set_text`字符串引用位于`0x18884aa`与`0x188a557`；`set_label_settings`引用`0x188864f`/`0x188a66a`。
- 关键绑定上下文（RVA）：
```text
01888457: lea rax, [rip + 0x4d62]    ; next=0x188845e -> target RVA 0x188d1c0
0188845e: mov qword ptr [rsi + 0x48], rax   ; MemberBind 成员函数指针
01888462: mov qword ptr [rsi + 0x50], 0     ; this adjust 0
0188846a: call 0x142fb08f0                  ; MethodBind 构造/初始化 helper
018884aa: lea r9, [rip + 0x3ab8671]  ; RVA 0x5340b22 = "set_text"
018884ba: call 0x142fa5e00                  ; ClassDB::bind_methodfi
```
- 目标 **`Label::set_text` RVA `0x188d1c0`**；`.pdata`函数区间`0x188d1c0..0x188d3fb`，size`0x23b`。入口原始字节前14B：
```text
41 57 41 56 57 56 53 48 83 ec 40 48 89 cb
```
反汇编：`push r15; push r14; push rdi; push rsi; push rbx; sub rsp,0x40; mov rbx,rcx; lea rcx,[rcx+0x860]; mov rsi,rdx; call 0x143029350; test al,al; jne ...`；后续`mov rax,[rsi]; cmp [rbx+0x860],rax`。故`rcx=this`，`rdx=&String`临时对象指针，**text成员偏移`this+0x860`**。
- ABI：4.7.0为现代CowData布局，`g_string_abi=0`（读size在data-16、自建pinned String头32B，卸载归还偏移32）。与M5 4.4.1旧布局不同。
- 与Mobhent4.7.2对比：绑定函数/目标RVA不同（Justan0x188d1c0 vs Mobhent0x18911d0），但绑定锚点结构/入口字节/字段偏移相同。按照任务“不盲套”，桶校验同时要求exe名`JustanNPC_0.2.exe`+映像大小`0x69D3000`+exe SHA-256+入口原始14B；**未接受**Mobhent RVA直接当Justan地址。
- RichTextLabel4.7.0：字符串引用集中在函数`0x193c6e0..0x1948d88`（含`get_parsed_text` at0x193cb65、`add_text` at0x193cbbf、`set_text` at0x193cbdd、`append_text` at0x193ff84）；与4.7.2闭包注册相似。未继续提取/安装目标，本轮没有RichText新捕获；Font::draw_string*无新增。

## 3. 扩桶与最小代码改动

- **[verify_bucket.py](../../tools/compat-godot-native/verify_bucket.py)**：追加`godot_4_7_0_justan_x64`，sample/hash/file_size/image_size/hook Label RVA0x188D1C0 stolen14 expected bytes。四桶均通过（exit0）：
  - `bucket=godot_4_6_0_x64 known_bucket=True header_matches=True`
  - `bucket=godot_4_7_2_mobhent_x64 ...`
  - `bucket=godot_4_4_1_goingflat_x64 ...`
  - `bucket=godot_4_7_0_justan_x64 ...`，Justan输出`Label::set_text: rva=0x188d1c0 raw=0x188c5c0 stolen=14 bytes=415741565756534883ec404889cb matches_bucket=True`。
- **[bridge.cpp](../../experimental/godot_bridge/src/bridge.cpp)**：`kHookCount`9→10，唯一新增槽9指向0x188d1c0并复用已验证的现代14B序言数组；新增`kJustan470ImageSize=0x69D3000`，按exe名+映像大小选`bucket=3`；仅安装槽9，失败回滚；事件`bucket="godot_4_7_0_justan_x64","label_set_rva":"0x188d1c0","image_size":110964736`；新增`HookJustanLabelSetText`调用同一`capture_prepare`；`hook_stats`新增`justan_label_set_text_calls`。其他桶安装分支/字节/RVA未改，g_string_abi对bucket3保持0。
- **[injector.cpp](../../experimental/godot_bridge/src/injector.cpp)**：`hook_names`由9→10，槽9名`Label::set_text`，flags上限<10；旧桶计数/布局未改。
- **[controller.py](../../experimental/godot_bridge/controller.py)**：在`_verify_bucket()`成功之后，仅当bucket为`godot_4_7_0_justan_x64`时命令用现有`--early-inject`，其余桶继续`--suspended-inject`；API/返回结构/退出码不变。理由见§4.1真实失败证据。没有新增用户选项或绕过verify。
- **[test_controller.py](../../experimental/godot_bridge/test_controller.py)**：新增`test_justan_bucket_uses_early_running_injection`断言Justan桶early且不再suspended；原4.6正常生命周期仍断言`--suspended-inject`。共**10 tests OK**（归档[unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/unit-tests.txt)）。
- **[m9-justan-menu-zh.map](../../tools/compat-godot-native/examples/m9-justan-menu-zh.map)**：5条主菜单测试字典。
- 最终二进制（本轮重建后实际测试）：

| 文件 | 大小 | SHA-256 |
|---|---:|---|
| `gtbox_godot_bridge.dll` | 27,648 | `6C47D3DF92F744425148EF439264F840557FC784AF968262E0CB9D6ADD776393` |
| `gtbox_inject64.exe` | 421,376 | `3CB2BB939D93036A82B1DA7B4D92F02A2FF2C3A4DECB701FF5B50B5C222646AC` |

## 4. 真实注入证据：suspended失败→early成功→controller自动模式

### 4.1 `--suspended-inject`在JustanNPC上失败（如实记录，不硬改）

首次用M8 controller（当时强制suspended）对隔离Justan运行；归档 [suspended-mode-failure/injection.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/suspended-mode-failure/injection.json)、[injector.out.log](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/suspended-mode-failure/injector.out.log)：

- controller `start()`等待hooks超时20s→`BridgeError: bridge not ready within 20.0s`，exit1；写stop.control。injector最终写报告，无receipt/capture。
- 报告：`requested_suspended_injection=true, hooks_bootstrap_seen_before_resume=false, primary_thread_resumed=true, resume_previous_suspend_count=1, remote_loadlibrary_thread_ok=false, remote_loadlibrary_exit=259 (STILL_ACTIVE), module_loaded=false, module_base="0x0", hooks_bootstrap...false, remote_probe_ok=false, unload_worker_clean=false, module_unloaded=false, alive_after_unload=false, terminated_by_test_harness=true`。
- 日志：`CREATE_SUSPENDED bootstrap_seen=0 ResumeThread(prev_count=1)`；捕获0。说明挂起状态远程LoadLibraryW线程未在等待窗口内返回，DLL未加载、无钩子。目标最终清理，无残留。
- **边界**：这是该Justan构建在CREATE_SUSPENDED下的真实限制；未改injector远程调用超时/强行等待/修改目标以“硬修”。改用已有非挂起early模式（进程运行后立即LoadLibrary），代价是放弃“主线程恢复前已装钩”的强保证；本次真实运行在标签设置前成功安装并捕获全部100调用，不保证其他慢/快配置永远零漏钩。

### 4.2 raw `--early-inject`真实验证

直接运行现有injector（无suspended）`--early-inject --graceful-unload --observe-ms12000`，证据[raw-early-inject-check](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/raw-early-inject-check)：

- exit0；target_pid24356、module_base`0x7FFE1CC00000`、module_loaded=true、requested_suspended=false；receipt `hooks_installed` bucket`godot_4_7_0_justan_x64`, label_set_rva`0x188d1c0`, image_size110964736；`hook_stats` `justan_label_set_text_calls=100`,其他桶调用0,string_abi0。
- 捕获100/100消费、47非空/35唯一、drop0；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`。非空首屏词：Start/Load/Gallery/Options/Exit/Full screen:/SFX:/Music:/Controls:/Changelog等；其余为版本/changelog label。

### 4.3 最终controller自动early：基线（无映射）

证据[baseline-controller](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/baseline-controller)：

- CLI `controller.py --game ...\m9-justan\JustanNPC_0.2.exe --state-dir ...\m9-justan-baseline2 --run-ms15000 --game-args "--windowed --resolution 1024x576"`；`start`→`state=running,bucket=godot_4_7_0_justan_x64,pid32376,hooks_installed=true,target_alive=true`。
- 报告：requested_suspended=false；module_base`0x7FFE31A90000`,module_loaded true,remote_probe_ok true；`ring_produced_captured=100=consumed`，`produced_applied=0=consumed`，drop0,bad0,write_errors0；Hook关键路径均值等未特别用于结论（可用报告）；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`；hook_stats `justan_label_set_text_calls=100`,`restore_threads_suspended=54,restore_quiesce_attempts=1`；controller正常停止退出。
- 真实窗口取证：并行其他窗口在前台导致屏幕抓取抓到无关窗口；改用仓库已有`capture_window.ps1`的**PrintWindow(PW_RENDERFULLCONTENT)**只抓目标Engine窗口`hwnd0xCA0B58 rect=(440,221,1040,615)`，`PrintWindow=True`，保存[baseline-window.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/baseline-controller/baseline-window.png)。未采用错误的前台帧。
- RapidOCR基线全文：`JustanNPC`0.83、`Just an NPC`0.86、`Start`0.68、`Load`0.78、`Gallery`0.82、`options`0.83、`Eit`0.75（Exit识别少字母）、`yer: 0.2`0.81（版本行噪声）。3×右菜单裁剪OCR也识别Start/Gallery/options等（Load个别误读Peo7），见[justan-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/justan-ocr.json)。

### 4.4 最终controller自动early + 中文映射：真实回填与OCR

证据[mapped-controller](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/mapped-controller)、[justan-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/justan-ocr.json)：

- CLI同上加`--map-file tools\compat-godot-native\examples\m9-justan-menu-zh.map`；start→running/bucket justan/pid14772/hooks_installed/target_alive。
- 报告：`requested_suspended_injection=false`, module_base`0x7FFE31A90000`, remote_probe_ok=true；`translation_maps_configured`五条正确UTF-8：`Start→[GTBOX-M9] 开始`、`Load→[GTBOX-M9] 读取`、`Gallery→[GTBOX-M9] 画廊`、`Options→[GTBOX-M9] 设置`、`Exit→[GTBOX-M9] 退出`。
- 捕获 **100/100**、非空47/唯一35；应用 **produced7=consumed7**、drop0、unconsumed0、bad0、write_errors0；QPC均值**7.899µs**/最大**50.7µs**（100样本，不含原函数）。
- 7条`text_applied`：seq2 `[GTBOX-M9] 开始`(map0)；seq5 `读取`(map1)；seq8 `画廊`(map2)；seq11 `设置`(map3)；seq14 `退出`(map4)；seq23 `设置`(map3，第二Label)；seq40 `画廊`(map2，第二Label)。计数：开始1、读取1、画廊2、设置2、退出1=7。
- hook_stats：`justan_label_set_text_calls=100`,旧桶各调用0,`string_abi=0`, `pinned_allocations=5,pinned_reuses=2,pinned_release_decremented=5,pinned_release_zero_freed=0,pinned_release_left_to_engine=5`（5个映射缓冲各分配1次，再复用2次达7应用；卸载桥归还5份初始引用，当前5缓冲仍被Label/引擎持有，未误free）。`restore_threads_suspended=54,restore_quiesce_attempts=1`。
- `alive_after_observe=true,unload_worker_clean=true,module_unloaded=true,alive_after_unload=true`；controller clean退出；目标/injector无残留。
- 窗口取证：PrintWindow目标`hwnd0x84097E rect=(440,221,1040,615)`，`PrintWindow=True`，保存[mapped-window.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/mapped-controller/mapped-window.png)。
- **OCR对照**（本地离线RapidOCR，原图/3×右菜单裁剪，全部结果 [justan-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/justan-ocr.json)；裁剪图`ocr-crops/`）：

| 主菜单行（基线原图→回填原图/裁剪） | 基线OCR | 回填后OCR（真实可见中文） |
|---|---|---|
| Start | `Start`0.68 | 全图`[GTBOX-M9] 开始`0.90；裁剪`开始`0.67+marker约0.71（OCR字形轻微C→[） |
| Load | `Load`0.78 | 全图`[GTBOX-M9] 读取`0.83；裁剪`读取`0.67 + `[GTBOX-M9]`0.82 |
| Gallery | `Gallery`0.82 | 全图模式漏检此行；3×裁剪`画廊`0.67 + `[GTBOX-M9]`0.78，fullmenu裁剪`画廊`0.62 |
| Options | `options`0.83 | 全图`[GTBOX-M9] 设置`0.86；裁剪`设置`0.59 + marker约0.71~0.73 |
| Exit | `Eit`0.75（漏x） | 全图`[GTBOX-M9] 退出`0.82；裁剪`退出`0.66 + `[GTBOX-M9]`0.80 |

- 未映射主标题`JustanNPC`/`Just an NPC`与版本行仍保持；映射覆盖主菜单五Label，Gallery/Options可见各2个Label所以applied各2。OCR对装饰字体/背景有噪声（个别marker误识），但五个中文菜单名均可从真实截图识别，非只依赖回执；Gallery行的全图漏检已用裁剪补证并如实列明。

## 5. 旧桶回归（最终代码）

- `verify_bucket.py`四桶全部exit0（见§3）。
- 真实pone4.6最终回归（证据[pone-regression](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m9/pone-regression)，最终二进制与controller）：`target_pid41748`, `bucket=godot_4_6_0_x64`, `requested_suspended_injection=true,hooks_bootstrap_seen_before_resume=true,primary_thread_resumed=true,resume_previous_suspend_count=1`；`ring_produced_captured=182=consumed`, `applied1=consumed1`（`Auto→自动档`）、drop0；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`；hook_stats `label_set_text_calls=182`, `justan_label_set_text_calls=0`，旧桶计数正常。说明新增第10槽未改变pone路径/未重复计数。
- Mobhent4.7.2与GoingFlat4.4.1：本轮只运行了`verify_bucket` exit0；未重新原生启动/截图/OCR。其bridge安装分支/字节/ABI选择未改，理论上仅共享新增槽数组/格式字符串，存在未重跑风险，**不宣称本轮三旧桶全部实机通过**。M8报告有先前三桶最终旧版证据。

## 6. 边界与风险

1. 四桶是四个精确hash/入口构建，不是通用Godot4.7支持；Justan原样exe哈希+入口字节+映像大小匹配才启用。verify_bucket只校验exe，不校验同目录外置`JustanNPC_0.2.pck`；pck缺失/改动会导致游戏行为/捕获文本不同（本报告pck哈希仅记录样本身份，未写校验）。控制器不阻止替换pck。
2. Justan仅Label::set_text实际捕获；RichTextLabel绑定仍闭包式仅静态看到名称引用，未安装/未验证；Font无新进展；未捕获非Label自绘文字/图片标题等。主标题`Just an NPC`是Logo/图片或非Label，未替换。
3. Justan必须使用early运行注入，放弃suspended的恢复前安装保证；本次100次调用完整读到菜单/设置/changelog等，但未做更早注入竞态/跨机器稳定性/长时多场景压力。当前controller按桶硬编码自动early，未暴露手动注入模式选项（ponytail: 不扩无关选项）。
4. 静态字段/ABI来自Capstone反汇编与公开布局理解；当前真实100调用可读、5映射7应用、卸载存活且pinned释放计数平衡；仍属实验手动内存/String布局，不保证引擎所有版本/优化/压力下安全。
5. OCR为本地离线取证，字体Stylized/装饰导致部分置信度0.59~0.69/个别marker误识，已用裁剪图补证；未做人工视觉审核（当前模型无图像输入）；未重拍/重验其他桶OCR。
6. 热重载M8空文件修复沿用；本轮未在Justan上测试热重载，只启动加载映射；未接真实Provider/网络/产品csproj/默认路径，未长稳压测/签名。

## 7. 下一步

- 若继续第四桶，补同一Justan实际热重载/异常关闭/长稳，或对RichText绑定做只读目标定位（不盲装）；若回归全部三旧桶，建议在最终二进制下至少各跑一次控制器短测（本轮资源时间优先Justan真实OCR+pone回归）。
- 产品接线前仍需解决主线程安装/签名/父进程监督/外置pck完整性等；保持四桶fail-closed，不据Justan off推及其他Godot4.7构建。

## 8. 证据索引（`tools/compat-godot-native/evidence/m9/`）

| 路径 | 内容 |
|---|---|
| `justan-label-richtext-binding-context-470.txt` | Justan4.7.0 Label绑定点/目标/入口/RichText引用只读反汇编上下文 |
| `suspended-mode-failure/` | 旧controller+suspended真实失败报告（remote thread exit259，module_loaded=false，无hooks/capture）与日志 |
| `raw-early-inject-check/` | raw injector `--early-inject`真实成功：100/100、类型/哈希/报告/回执/摘要 |
| `baseline-controller/` | 最终controller自动early无映射基线：报告/回执/捕获/`baseline-window.png`/capture.txt |
| `mapped-controller/` | 最终controller自动early+中文映射：报告/回执/捕获/`mapped-window.png`/summary/stop.control |
| `justan-ocr.json`、`ocr-crops/` | 基线/回填原图OCR+3×右菜单裁剪OCR及裁剪图，Gallery漏检补证 |
| `unit-tests.txt` | 最终10项controller单测全OK（含Justan auto-early与新桶验证） |
| `pone-regression/` | 最终二进制真实pone4.6旧桶回归：suspended/182捕获/1应用/clean/Justan计数0 |

> 回执：本轮已加载并遵循`ponytail`；在现有注入器/控制器上做最小扩桶与early模式自动选择，没有新增服务或重写框架；未实测的旧桶/新注入模式边界已如实列出。
