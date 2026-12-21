# GTBox Godot 原生桥 POC M8 报告：控制器健壮性矩阵、最小修复与产品接线边界（2026-12-22）

> 任务 `task-130`（子智能体 `godot-native-bridge-dev`，承接 [M7 报告](godot-native-bridge-m7-2026-12-22.md)）。**本轮先调用并遵循 `ponytail` skill**：先用旧代码实测矩阵定位真正问题，只做两处最小修复（injector热重载空文件校验、controller孤儿存活可见性）+必要自检，不新增服务/网络/抽象/选项。仅改 `experimental/godot_bridge/`、`tools/compat-godot-native/evidence/m8`、README、本报告；未改主产品/版本/csproj，未 commit/push/Release/签名，未联网上传、未复制商业/GPL、未碰原件/H数据；外部隔离副本未放大进仓库。

## 0. 结论先行

| 健壮性项 | 旧代码基线 | 最小修复 | 最终实测结论 |
|---|---|---|---|
| a 游戏观察期提前退出 | 真实pone外部taskkill后`health`先`degraded(target_alive=false)`后`failed(rc10)`；`stop()`抛`BridgeError`并带报告，不崩溃、无残留 | 无需修改 | **通过（保守失败而非假成功）**：最终代码同结果；`alive_after_observe/module_unloaded/alive_after_unload/worker_clean=false`，injector rc10；不会假装clean，无残留。 |
| b stop未start/超时/重复stop/重启 | 旧控制器未start、重复stop、单次实例语义已工作；未测真实超时 | controller仅修health `target_alive`（非本项） | **通过**：真实pone `stop(timeout_s=0.0001)`抛超时错误且injector原样保留，可随后`stop(15s)`成功；重复stop返回同一报告；未start抛`not started`；同实例restart拒绝；同目录复用拒绝；新实例+新目录连续两轮各182捕获/1应用、均clean。 |
| c 坏/空/缺失map热更新 | **发现真bug**：坏格式/缺失拒绝保留旧表，但**空文件被当有效零映射，清空旧表**（旧表首轮applied4后不再增长；报告maps=[]/reload_success=1） | injector `maybe_reload_maps`：每个被监视文件必须至少解析出1条映射，否则拒绝整次reload保留旧表；启动语义不变 | **通过**：最终代码真实Mobhent运行中坏格式/空/缺失依次3次均`map_reload_errors++`、`map_generation`不变、旧译继续应用；文件恢复有效新表后自动reload成功并应用新译。 |
| d 实例重启/连跑/状态冲突 | 同实例start二次拒绝；同state_dir已有文件拒绝；新实例各自临时/新目录可连续工作 | 无功能改动，文档明确single-use | **通过**：真实pone两个新实例先后 pid176/46976，各运行/安全停止clean、捕获182/1应用，目录互不冲突；同一实例复start/复用旧目录明确报错。 |
| e 强杀controller/injector | 强杀injector后旧`health.target_alive=null`而未暴露实际存活目标；目标/DLL确实仍在 | controller `health`：injector失败且无报告时也探测`target_alive` | **如实风险+可观测修复**：强杀injector→目标活+DLL仍加载+无报告，`state=failed,target_alive=true`；不能自动卸载，只能外部终止目标（实测taskkill后清除）。仅杀controller→injector/目标/DLL继续无报告；手动写`stop.control`可恢复安全卸载并清理（实测）。 |
| 三桶最终回归（不重抓OCR） | M7三桶已通过 | injector仅改热重载分支、controller仅改health查询 | **未破坏**：最终二进制/控制器pone两连跑、Mobhent热重载真实回填、GoingFlat复跑32捕获/1应用均clean。 |

**一句话**：M8 把“正常路径可用”收紧为“异常路径不假装成功、空配置不清空旧表、孤儿目标可见、重启边界清楚”；仍不提供崩溃自动恢复/服务守护/真实Provider，强杀风险如实记录。

---

## 1. 代码变更与最终产物

### 1.1 最小修复

1. **[injector.cpp](../../experimental/godot_bridge/src/injector.cpp) `maybe_reload_maps` 空文件bug**：
   - 旧：`load_map_file(empty)`返回true且不添加映射，rebuilt为空；`encode_maps_utf8`把空表当有效，`write_maps_table`发布`map_count=0/translate_enabled=0`，导致运行中所有旧译文失效。
   - 新：遍历每个被监视文件时记录`before=rebuilt.size()`；若读取失败或解析后大小未增加（空/只注释）则整次reload失败，保留旧共享内存表并计`map_reload_errors`。不改启动加载逻辑（启动空映射仍表示无映射）、不改DLL。
2. **[controller.py](../../experimental/godot_bridge/controller.py) `health()` 孤儿可见性**：
   - 旧：`target_alive`仅在`rc is None`（injector仍运行）时查询；injector被强杀返回rc1/report缺失时显示`null`，调用者看不到目标还活着。
   - 新：`target_alive = _pid_alive(pid) if pid and (rc is None or report is None) else None`，并复用该值判断running/degraded；仅强杀injector后返回`state=failed, target_alive=true, report_ready=false`。不自动杀目标、不伪造报告。
3. **[test_controller.py](../../experimental/godot_bridge/test_controller.py)**：测试由4增到9，覆盖新边界；README更新状态语义/退出码/超时/重启/热重载/强杀边界。

### 1.2 最终二进制哈希（本轮重编后实际测试版本）

| 文件 | 大小 | SHA-256 |
|---|---:|---|
| `experimental/godot_bridge/out/gtbox_godot_bridge.dll` | 26,624 | `D6082F14C88E8B527989DDD28CCBAF85CC4C65A7FE21D3602DC33F312E4BF05A` |
| `experimental/godot_bridge/out/gtbox_inject64.exe` | 421,376 | `63DEE831DCADB0AC2191A49E9C03921DACA86781A24B083E201577FD54AE795F` |

`build.ps1` exit0；DLL源码未改但与其他产物一起重建，哈希与M7不同；以上是最终实际用于M8其余回归的二进制。`verify_bucket.py`三桶哈希/入口校验未改。

---

## 2. 修复前旧代码基线证据（先测）

- 游戏早退：`m8-early-exit/robustness.json`（外部）旧控制器：target被外部taskkill后`degraded x5 → failed(rc10)`，`stop()` `BridgeError`并带失败报告，实际目标死、injector退出、无残留。旧行为已正确，不需改。
- 热重载旧bug：`evidence/m8/mobhent-invalid-hot-reload/robustness.old-code-bug.json`（真实Mobhent `pid18532`，旧injector）：
  - 初始有效映射：captured48、applied4（`08:00 上午`×3+`9月1日 星期一 上午`×1）。
  - 写坏格式→`reload_rejected_lines=1`，applied仍4、health running；
  - 写**空文件**→旧代码`reload_applied_lines=1`，health仍running，但captured涨到51后**applied仍4**；最终报告`translation_maps_configured=[]`、`map_reload_attempts=3, success=1, errors=2, generation=2`，captured57/applied4；
  - 写缺失→rejected计数增，但旧表已被空文件清除无法恢复；`stop()`依然clean。证明仅空文件路径错误，且控制器健康看起来running并不能发现翻译已失效（需读report/maps）。

## 3. 修复后健壮性矩阵（最终代码）

### 3.1 a) 游戏观察期提前退出（最终真实pone）

证据 [early-exit/robustness.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/early-exit/robustness.json)：

- `ctl.start()`→running/pid37400/hooks/target_alive=true；运行约1s后外部`taskkill /F /PID 37400`（仅测试自己的隔离副本）成功rc0。
- `health()`事件序列：`degraded(target_alive=false, injector_exit_code=null)`×5 → `failed(injector_exit_code=10,report_ready=true)`；控制器不崩溃。
- `stop()`抛`BridgeError("injector reported failed or unsafe unload")`，捕获的report字段：`alive_after_observe=false, unload_requested=true, unload_worker_clean=false, module_unloaded=false, alive_after_unload=false, sample_exit_code=1`；injector rc10；之后`health.state=failed`。无injector/target残留。
- 解释：目标已死无法远程卸载；不把`stop()`失败误报成success，由调用方把目标早退视为异常结束并继续清理平台侧子进程（已死无需清）。

### 3.2 b/d) stop超时、重试、重复stop、未start、单实例/状态冲突、新实例连跑

真实证据 [control-semantics/robustness.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/control-semantics/robustness.json)（最终pone4.6，mapping Auto→自动档，隔离目录）：

- **未start**：构造后`health()={state:"not_started",pid:null,...}`；`stop()`→`BridgeError: not started`；无injector启动。
- **stop超时**：start→running pid29984后`stop(timeout_s=0.0001)`立即抛`BridgeError: safe stop timed out after 0.0001s; injector pid=29260 left intact`；紧随`health`仍running/target_alive true/report_ready false，**未谎称停止、未杀injector**。
- **重试**：随后`stop(timeout_s=15)`成功，报告 `alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`；因观察仅约1s且超时后很快停止，捕获/应用0（无伪造计数）。`health`→`stopped_clean`、exit0。
- **重复stop**：再次`stop(timeout_s=5)`返回与首次完全相同的报告（`==` True），幂等，不再次启动/报错。
- **同实例重启**：已停止后`ctl.start()`→`BridgeError: controller already started`；对象单次使用。
- **复用state_dir**：新构造指向同一session→`BridgeError: state_dir already contains receipt.jsonl; use a fresh directory`，不覆盖旧证据。
- **新实例连跑两次**：新目录`session_run2`与`session_run3`连续成功：
  - run2：pid176，running/hooks/target_alive→182捕获/182消费、applied1（`自动档`）、drop0→clean、report_ready。
  - run3：pid46976，同样182/182、applied1、drop0→clean。
  - 两目录不同、各自stop.control/injection/receipt/capture独立，`unique_state_dirs=true`，无目标/injector残留。
- 单测补充 `stop_timeout_then_retry...`使用SlowPopen确认超时后health仍running且重新stop成功。FakePopen只验证控制流；上列是真实Win32进程结果。

### 3.3 c) 坏/空/缺失热更新保留旧表并继续跑（最终真实Mobhent）

证据 [mobhent-invalid-hot-reload/robustness.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/mobhent-invalid-hot-reload/robustness.json)、[原报告](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/mobhent-invalid-hot-reload/injection.json)、[injector错误日志](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/mobhent-invalid-hot-reload/injector.err.log)：

- 目标Mobhent4.7.2 pid43620，初始live.map：`08:00=>08:00 上午`、日期→`9月1日 星期一 上午`。
- 有效初始：captured48、applied4（3+1），旧译生效。
- 覆盖为坏格式`08:00 -> BROKEN MAP FORMAT`（缺`=>`）后1.2s：health仍running/target_alive true；`reload_rejected_lines=1`，applied仍4；旧表保留。
- 覆盖为**空文件**后1.2s：health仍running；rejected=2；captured48→54，**applied4→10全部是旧译**（`08:00 上午`7、日期上午3）；旧表未清空。
- 删除监视文件后1.2s：health仍running；rejected=3；captured54→57，**applied10→13全部旧译**（9+4）；继续运行不崩。
- 恢复写入有效**新译文**文件（`08:00 新译`、`9月1日 新日期`）后：`reload_applied_lines=1`，captured60、applied16（旧13+新3：新时钟2、新日期1）；generation发布并恢复生效。
- `stop()`干净成功；最终报告：`map_reload_attempts=4, map_reload_success=1, map_reload_errors=3, map_generation=2`；`translation_maps_configured`为新译文两条；`ring_produced_captured=60=consumed`、`produced_applied=16=consumed`、`dropped_full=0`、`unconsumed=0`、`bad_events=0`、`write_errors=0`；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`；`health_after=stopped_clean`。
- 归档原错误日志四行：rejected×3 + applied version2 maps2 attempts4。旁证M5/M7有效热重载旧→新切换机制未破坏。

### 3.4 e) 强杀injector / controller 的真实风险与可恢复性（最终代码）

#### 强杀injector（controller仍活）

证据 [kill-injector/robustness.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/kill-injector/robustness.json)：

- start pone：target_pid26352、injector_pid40532；kill前目标模块列表含`gtbox_godot_bridge.dll`。
- 外部`ctl.proc.kill()`仅杀injector→returncode1；**目标仍存活，DLL仍在已加载模块列表**；无injection.json。
- 修复后的`health`：`state="failed", bucket=godot_4_6_0_x64, pid=26352, hooks_installed=true, injector_exit_code=1, target_alive=true, report_ready=false`。旧控制器此处`target_alive=null`（测试时实际目标alive=true），已修。
- 无自动卸载：injector已死不能写报告或恢复入口；手动`taskkill /F /PID 26352`后目标退出、残留清除。**风险**：游戏可能保留被钩过的进程与已加载DLL直到崩溃/退出，宿主必须把injector死亡当作目标会话失败并终止/重建目标，不能继续当正常。

#### 强杀controller（injector/目标继续）

证据 [kill-controller/robustness.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/kill-controller/robustness.json)：

- 独立Python controller子进程pid31548启动pone→injector_pid53376、target_pid33304；kill前DLL已加载。
- `taskkill /F /PID 31548`仅杀controller后：`injector_alive=true`、`target_alive=true`、目标仍加载`gtbox_godot_bridge.dll`、report尚未写。controller自己的日志句柄关闭不终止独立injector。
- **手动恢复**：向`state_dir/stop.control`写控制文件（injector本来每50ms轮询），存活injector检测后正常流程；恢复报告：`alive_after_observe=true, unload_worker_clean=true, module_unloaded=true, alive_after_unload=true, terminated_by_test_harness=true, captured181/consumed181, applied1`；随后injector/target均退出。
- **风险**：controller没有守护/父子死亡通知，若没有其他进程写`stop.control`，injector会继续观察至`--observe-ms`（默认1小时）才自行安全卸载，期间目标保持注入；若产品宿主崩溃需可信服务/JobObject/外部监督者负责调用stop或写控制文件。仅记录限制，本轮未引入守护服务（ponytail: 不扩无关服务）。

### 3.5 单测

`experimental/godot_bridge`: `python -m unittest -v test_controller` → **Ran 9 tests, OK**（归档 [unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m8/unit-tests.txt)）。新增覆盖：stop未start、stop超时后重试/重复stop幂等、强杀injector无报告时health暴露目标存活且stop报without report、单实例/新实例独立目录、早退health degraded。原有未知桶/缺失map/hooks_skipped/正常生命周期仍通过。

## 4. 最终三桶未破坏验证（不重抓OCR）

| 桶 | 最终代码验证 | 结果 |
|---|---|---|
| pone4.6.0 | M8 `control-semantics` 两个新实例（最终injector/DLL/controller） | 两轮各**:182捕获/182消费、applied1/1（text_applied含`自动档`）、drop0、clean** |
| Mobhent4.7.2 | M8 `mobhent-invalid-hot-reload`（最终控制器/injector） | **60捕获/60消费、applied16/16**（旧13+新3）、drop0、bad0、clean |
| GoingFlat4.4.1 | M8 `goingflat-final-check`（最终二进制/控制器，`m5-441-onboard-zh.map`，run20s） | **32捕获/32消费、applied1/1**（`[GTBOX-441] 你是否已年满18周岁？`，seq26）、drop0、`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`，pid24472；无残留、CLI exit0 |

未重新抓屏/OCR；可见中文证据仍M3–M5。三桶最终哈希/入口字节校验未改；本轮新增/修改仅异常路径，不改变Label::set_text路径或回填内容。

## 5. 最小API/退出码/调用边界（README已整理）

- **API**：`GodotBridgeController(game_exe,map_file=None,state_dir=None,game_args="",observe_ms=3_600_000,ready_timeout_s=20.0)`；`start()->health`、`health()->dict`、`stop(timeout_s=20)->report`、`run(duration_s)->report`、`with`。
- **health.state**：`not_started`；`running`（injector+目标活、hooks installed）；`degraded`（skipped hooks或目标早死但injector未退）；`stopped_clean`（exit0+卸载报告正确或测试器清理确认）；`failed`（异常退出/无报告/不安全卸载）。`target_alive`运行中/无报告异常退出时探测真实目标；正常clean后`null`。
- **退出码**：CLI成功0；BridgeError/验证拒绝/启动失败/不安全停止1；argparse使用错误2。`BridgeError.report`保留不健康injector报告（若有）；超时错误不附带谎报成功。
- **stop**：幂等；超时保留injector可重试；未start报错；目标早退或不安全卸载抛错不得继续当clean；`state_dir`每实例新空目录，单实例只start一次，重启用新实例。
- **异常清理**：controller死→手动/监督者写`stop.control`由injector恢复；injector死→目标与DLL可能残留，必须外部终止/重建目标；宿主不要把`health=failed`仅当展示错误而无清理动作。
- **不建议的调用方式**：跨进程共享同一state_dir并发；忽略BridgeError继续当running；强杀任一进程后期望自动无残留；直接用于在线/受保护游戏或产品默认启动。

## 6. 未完成/风险与下一步

1. 修复后的热更新有效文件恢复只测一次，空/纯注释文件均按空拒绝；启动时仍是空文件=无映射的旧语义，未改。未做多文件部分有效半写原子替换回滚（读写可能在文件写一半时轮询，可能短暂reject后待下一次mtime变更；本次空/坏测试稳定）。
2. 强杀测试只在隔离pone真实执行；Mobhent/GoingFlat同机制推断未逐一强杀。无父进程死亡通知/JobObject/守护服务；仅证明手动stop.control可恢复controller死亡场景。injector死亡无自动恢复是设计边界而非本轮修复目标。
3. 超时真实测试用极小timeout在很早期触发，然后重试；未测目标线程卡死导致injector永久不返回的极端情况（injector等待卸载最多短暂停止世界，未加硬总超时）。重复stop只在成功报告后验证幂等。
4. 仍未接真实Provider/网络/产品csproj/默认路径；仍未做CJK字体回填新范围、Font/RichText实际捕获、第四桶；三桶最终回归为单次短测，不是长稳并发压力。
5. 下一步：若产品接入，由宿主/可信服务管理controller生命周期与forced kill后的目标清理；为controller加父进程死亡通知或受监督服务再评估；继续扩展版本/字体前先保留三桶与M8异常单测回归。

## 7. M8 证据索引（`tools/compat-godot-native/evidence/m8/`）

| 路径 | 用途 |
|---|---|
| `unit-tests.txt` | 最终9项单测全OK |
| `early-exit/robustness.json` | 最终代码真实pone外部taskkill早退：degraded→failed、stop抛错带报告、无残留 |
| `control-semantics/robustness.json` + `session_timeout/`,`session_run2/`,`session_run3/` | 真实未start、超时保留injector、重试/重复stop、同实例/目录拒绝、新实例连续两轮报告原始证据 |
| `mobhent-invalid-hot-reload/robustness.json`, `robustness.old-code-bug.json`, `injection.json`, `receipt.jsonl`, `capture.jsonl`, `injector.err.log` | 旧代码空文件清表bug、修复后三类无效均保留旧译并恢复新译、干净卸载 |
| `kill-injector/robustness.json` | 强杀injector：health failed/target_alive=true、DLL仍加载、手动终止目标清理 |
| `kill-controller/robustness.json`, `injection.json`, `receipt.jsonl`, `capture.jsonl`, `ready.json`, `stop.control` | 强杀controller后injector/目标/DLL残留；写stop.control手动恢复clean并写报告 |
| `goingflat-final-check/` | 最终二进制回归GoingFlat4.4.1：32捕获/1应用/clean |

> 回执：本轮加载并遵循`ponytail`；没有新增服务或配置抽象，只修了旧代码真实暴露的空映射清表和孤儿不可见两个问题，并为所有异常路径留下可复核原始证据/最小单测；未实证的极端场景未宣称通过。
