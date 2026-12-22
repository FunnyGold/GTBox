# GTBox Godot 原生桥 M11 报告：单命令两阶段编排 run_project.py 与真实 Mobhent 端到端验证（2026-12-22）

> 任务 `task-154`（子智能体 `godot-native-bridge-dev`，承接 [M10b 报告](godot-native-bridge-m10b-2026-12-22.md)）。**已重新加载并遵循 `ponytail` skill**：只新增一个标准库Python编排脚本+自检/文档/证据，复用`GodotBridgeController`与`project_to_map.generate`，没有新增服务/网络/UI自动化框架/选项堆叠；未改DLL/injector/controller/主产品/版本/csproj，未commit/push/Release/签名，未碰原件/H真实数据、未联网上传、未复制商业/GPL，未将完整外部项目/样本复制入仓库。

## 0. 结论先行

| 目标 | 状态 | 实测摘要 |
|---|---|---|
| ① `run_project.py` 两阶段编排 | **通过** | 新 [run_project.py](../../experimental/godot_bridge/run_project.py)：预检坏项目/无候选→阶段1无映射定时基线（可`--baseline`复用已有capture，不启基线游戏）→`project_to_map.generate --capture`只由真实观察生成map→仅`map≥1`才新实例+新目录live应用→汇总health/stop/report/clean/applied/退出码。输出目录fresh不覆盖旧证据；每实例独立目录。 |
| ② 单测 | **9 tests OK（整套24 tests OK）** | [test_run_project.py](../../experimental/godot_bridge/test_run_project.py) FakeController覆盖：两阶段成功目录/映射/摘要、坏JSON/schema不启动、Excluded/Failed-only不启动、0命中停基线不启live、复用baseline仅启live、baseline/live BridgeError不冒充成功、start失败仍清理仍存活子进程、live applied0=exit4、非空输出目录不覆盖/非法秒数/缺文件。 |
| ③ 真实Mobhent自动端到端 | **通过（第二次尝试）** | 真实只读Mobhent项目8849条→eligible6890；自动phase1基线14s：58捕获/58消费、非空39事件/18唯一、SYSTEM观察1次；真实生成observed map仍**1条**`SYSTEM=>【中】汉化测试文本：SYSTEM`45B同SHA；新实例live14s：**64捕获/64消费、applied1/1、drop0、clean、exit0**。耗时约38.8s。 |
| ③ 真实UI OCR / clean（最终代码） | **通过（复用M10真实基线）** | `--baseline M10真实UI基线`跳过基线游戏，仅新live实例：pid24440，**90捕获/90消费、applied1/1**完整中文回执、drop0、所有卸载/存活字段true、无残留；M11新PrintWindow截图RapidOCR底栏同位置**`【中】汉化测试..`0.77 / 4×裁剪`【中】汉化测试`0.838**；M10基线同位置SYSTEM0.85。长译文被控件宽度截断，不夸称全句可见。 |
| ③ 失败 fail-closed | **通过且加固** | 首次自动尝试真实遇到一次瞬时suspended远程LoadLibrary超时（remote exit259/module_loaded=false）：工具**exit1 `baseline_failed`，未生成map、未启动live、未冒充成功**。暴露`controller.start`抛错后子进程仍短暂退出的清理空档，已最小修`_observe`异常时始终调用`_cleanup(ctl,stop_timeout)`（含start失败）；新增单测。随后重试自动两阶段成功。 |

**一句话**：M11 把 M10 分散的手动步骤收成一个实验CLI：真实Mobhent项目自动“无映射基线→生成1条SYSTEM→新实例应用applied1→clean”，并提供退出码/摘要/失败回执；UI OCR由复用真实基线的新live运行补证；未接产品，仍是容量8/只Label的实验边界。

---

## 1. `run_project.py` 设计与API

```powershell
python experimental\godot_bridge\run_project.py `
  --project <真实GTBox id.project.json只读> --game <隔离game.exe> `
  --output-dir <fresh目录> [--baseline <已有capture.jsonl>] `
  [--observe-seconds 12] [--game-args "--windowed --resolution 1024x576"]
```

标准库Python；调用现有`controller.GodotBridgeController`和`project_to_map.generate`，无新依赖/服务/网络。调用方仍需按前几轮隔离APPDATA/LOCALAPPDATA等环境；工具不会碰原件/H数据。

### 1.1 阶段与文件

1. **输入/坏项目预检（不启动任何进程）**：`--output-dir`必须不存在或为空且非文件；拒绝非空目录覆盖旧证据（原地`summary.json` sentinel验证不被覆盖）。`--project/--game/--baseline`必须存在；`observe_seconds`必须有限且>0。先用`project_to_map.generate(project,None)`只读解析schema/JSON/计算eligible。坏JSON/schema→exit2；eligible0（全Excluded/Failed/无wire候选）→exit3 `no_eligible_entries`，不调用controller。
2. **阶段1无映射基线**：除非`--baseline existing.jsonl`复用，否则创建新controller(`map_file=None`,`state_dir=output_dir/baseline`)→`start()`→`sleep(observe_seconds)`→`stop(timeout_s=20)`。controller自己执行verify_bucket/Justan early或其余suspended/卸载检查。输出`baseline/capture.jsonl`,`injection.json`,`receipt.jsonl`等。复用已有基线时`baseline.source="reused"`, `controller_started=false`，只读取该capture供阶段2，**不启动基线游戏**。
3. **阶段2生成map**：`project_to_map.generate(project,capture_path)`（M10b已跳过Excluded/Failed），原子写`generated.map`（UTF-8无BOM/LF）与`map-report.json`。若`map_entries<1`→exit3 `no_observed_matches`，写汇总，不创建live controller/目录。map≥1才继续。
4. **阶段3新实例live应用**：新controller实例(`map_file=generated.map`,`state_dir=output_dir/live`新空目录)，`start()`→同样`observe_seconds`→`stop()`。汇总live健康/报告字段/停止clean/applied。输出`live/capture.jsonl`,`injection.json`,`receipt.jsonl`等。
5. **汇总**：`output_dir/summary.json`原子写入，包含schema/tool/ok/status/exit_code/project/game/output_dir/observe_seconds/project_info/baseline/map/live/errors（成功时totals）。CLI stdout最后一行打印紧凑JSON（ok/status/exit_code/baseline_source/map_entries/live_applied/live_stopped_clean/errors），退出码同流程。

### 1.2 退出码/语义（明确）

| 退出码 | status | 含义 |
|---:|---|---|
| **0** | `ok` | 基线正常/复用，map_entries≥1，live新实例停止clean，`ring_produced_applied=ring_consumed_applied>0`；summary `ok=true`。 |
| **1** | `baseline_failed` / `live_failed` / `applied_count_mismatch` / `map_generation_failed` | BridgeError/不安全停止/计数异常等runtime failure；`ok=false`、errors记录、若有controller报告保留在summary/原injection。不冒充成功。 |
| **2** | `input_error` | 坏项目JSON/schema、缺文件、非空/非fresh输出目录、非法observe_seconds等；不启动controller。 |
| **3** | `no_eligible_entries` / `no_observed_matches` | 项目无可用wire条目（不启动任何阶段），或基线真实观察到0匹配生成空map（阶段1已clean stop、阶段2未启动）；`ok=false`，不是成功。 |
| **4** | `no_applied` | map≥1且live正常clean停止，但实际applied=0；明确区别于成功（`ok=false`）。 |

### 1.3 清理自己进程/异常处理（含M11真实暴露的最小加固）

- `_observe(ctl,seconds,...)`统一生命周期：start→sleep→stop；任何`BaseException`（含BridgeError/超时/中断）均调用`_cleanup(ctl,stop_timeout_s)`：仅当该controller自己的`proc`仍存活时再请求`ctl.stop(timeout_s=...)`，不按进程名杀其它任务/用户进程；清理失败被吞但不改变原异常/成功判定。
- **真实失败暴露的小空档**：第一次自动运行`controller.start()`在20s ready超时报错后，其内部已写stop但只额外等待5s；底层injector这时仍耗在suspended远程LoadLibrary等待（exit259）并短暂存活。旧`_observe`仅`if started: cleanup`，start抛错时未再请求stop，编排器返回exit1时子进程还剩数秒。**最小修复**：无论start是否已抛错，异常路径都调用`_cleanup(ctl,stop_timeout_s)`（默认20s），让仍存活的自有injector有机会走完stop/报告；新增单测`test_start_failure_with_live_child_still_requests_cleanup`确认start抛错但proc仍活→stop被调用、子进程退出码0后才结束。未改controller/injector；若底层injector自身被强杀/不响应stop，M8风险仍如实保留，不声称自动恢复。
- 输出目录fresh避免两次run状态串；每次baseline/live各自新目录。未启动UI自动化：阶段1只是有限时间观察（默认12s），需要菜单交互的用户/测试方可外部驱动隔离窗口，或传`--baseline`复用已有真实capture。

## 2. 单测（全mock，不启动真实游戏）

[test_run_project.py](../../experimental/godot_bridge/test_run_project.py)使用FakeController/DummyProc/临时目录/假项目：

1. `test_success_two_stage_clean_summary_and_artifacts`：baseline无map、live有map、stop各一次、sleep两次、字节`Hello=>你好\n`、baseline/live目录独立、summary.json与返回值一致、选择`Hello observed1`、totals applied1。
2. `test_bad_project_rejected_before_any_launch`：坏JSON/schema→exit2，无controller实例、无sleep。
3. `test_excluded_only_project_exit3_without_launch`：Excluded/Failed旧译文项目（M10b排除）→eligible0 exit3，不启动。
4. `test_zero_observed_matches_stops_baseline_never_starts_live`：baseline只观察Noise→baseline stop1、map0、exit3、无live目录/controller。
5. `test_reused_baseline_skips_baseline_controller`：传已有capture（Hello两次）→只构造live；observed_count2；sleep仅一次。
6. `test_bridge_errors_fail_closed_and_cleanup_attempted`：baseline start失败→exit1无live；live start失败→baseline已clean、exit1不成功；live stop不安全BridgeError带report→exit1 live_failed，不clean不成功。
7. `test_start_failure_with_live_child_still_requests_cleanup`：start抛错但假proc仍活→cleanup调用stop1次、proc退出0。
8. `test_clean_but_zero_applied_is_exit4_not_success`：live clean但applied0→exit4 okfalse。
9. `test_output_dir_nonempty_not_overwritten_and_bad_inputs`：非空目录sentinel不覆盖、0/-1/NaN/Inf秒数exit2、缺项目exit2且无controller。

实际重跑：`python -m unittest -v test_run_project` → **9 tests OK**；全套`test_run_project test_project_to_map test_controller` → **Ran 24 tests in 0.591s, OK**。日志归档[evidence/m11/unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/unit-tests.txt)。

## 3. 真实 Mobhent 端到端（真实GTBox项目，只读外部）

项目同M10b：`...\new-godot-i18n-verify\data-mobhent\projects\7449be18...project.json`（SHA `C5B2A43A…02A4`，只读未复制入仓库）；游戏隔离`godot-native\m4-mobhent\Mobhent.exe`；DLL/injector/controller未改，最终哈希见§5。

### 3.1 首次自动尝试：真实瞬时基线失败被如实报告（exit1）

证据[runs/mobhent-auto-baseline-failed](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/runs/mobhent-auto-baseline-failed)：CLI首次执行自动两阶段（`--observe-seconds 14`）：

- stdout摘要：`{"ok":false,"status":"baseline_failed","exit_code":1,"baseline_source":"captured","map_entries":null,"live_applied":null,"errors":["baseline BridgeError: bridge not ready within 20.0s: "]}`；summary写入，**无generated.map、无live阶段、未冒充成功**；调用工具退出码1。
- baseline/injection.json（底层injector迟到的最终报告）：target_pid23896,injector_pid10156,requested_suspended=true,remote_loadlibrary_thread_ok=false,remote_loadlibrary_exit259(STILL_ACTIVE),module_loaded=false,hooks_bootstrap_seen_before_resume=false,primary_thread_resumed=true,unload_worker_clean=false,module_unloaded=false,alive_after_unload=false,terminated_by_test_harness=true；无receipt/capture。与M9 Justan固定suspended失败表现相似，但Mobhent此前/之后多次suspended成功，这是**一次瞬时/负载相关等待超时**，未修改controller强行重试/延长掩盖；工具记录真实失败，重试另起fresh目录成功。
- 该失败同时暴露异常路径清理等待不足，已做§1.3最小`_observe`加固并用Fake单测锁住；归档是加固前返回的即时summary/迟到injector报告，最终代码由后续真实UI成功运行+单测验证。未改DLL/controller/injector。

### 3.2 第二次自动尝试：无映射基线→生成map→新实例live，全自动 exit0

证据[runs/mobhent-auto-success](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/runs/mobhent-auto-success)（外部原目录`m11-mobhent-auto2`，耗时约38.8s）：

```powershell
python experimental\godot_bridge\run_project.py --project <真实Mobhent项目> `
  --game ...\godot-native\m4-mobhent\Mobhent.exe `
  --output-dir ...\evidence\m11-mobhent-auto2 --observe-seconds 14 `
  --game-args "--windowed --resolution 1024x576"
```

- CLI stdout：`{"ok":true,"status":"ok","exit_code":0,"baseline_source":"captured","map_entries":1,"live_applied":1,"live_stopped_clean":true,"errors":[]}`。
- **阶段1 baseline**（真实新启动，`map_file=None`）：target_pid15316，suspended/bootstrap=true/primary_resumed=true；捕获58=消费58、applied0（无映射）、drop0、unconsumed0、bad0/write0；QPC均值8.997µs/最大30.1µs；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`，clean停止。原始`baseline/capture.jsonl`真实观察：总58、非空事件39、唯一非空18；`SYSTEM`出现1次；`map-report.json` capture: `captured_event_count=39, distinct_nonempty_captured_texts=18, matched_project_distinct_keys=1, matched_project_captured_events_before_cap=1, selected_keys_observed_events=1, selected_unique_event_coverage=1/39=2.564%`。
- **阶段2 map**：`project_segments=8849, excluded=156, failed=0, semantic_valid=8693, eligible_unique_keys=6890, map_entries=1`；为`SYSTEM`→`【中】汉化测试文本：SYSTEM`，first_index6300,pck\|data/hack_words.json locator6300；45B map SHA-256 `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC`，与M10/M10b产物相同。`selected=[{"key":"SYSTEM","observed_captured_count":1}]`。无capture默认first8未使用（编排器强制`--capture`）。
- **阶段3 live**（新controller实例、新`live/`目录、map文件）：target_pid22768，requested_suspended=true,hooks_bootstrap_seen_before_resume=true,primary_thread_resumed=true；`translation_maps_configured=[{from:"SYSTEM",to:"【中】汉化测试文本：SYSTEM"}]`；**ring_produced/consumed captured=64/64，applied=1/1**，drop0,unconsumed0,bad0/write0；QPC均值11.41µs/最大39.8µs；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`，clean停止。`summary.live.applied=1`、`totals.project_segments=8849,eligible_unique_keys=6890,map_entries=1,captured=64,consumed=64,applied=1,dropped_full=0`。归档live capture核对：总64、非空45事件（唯一18、empty19），原文SYSTEM出现1次并applied1（非空事件命中1/45=2.22%，唯一文本1/18=5.56%；仅本次基线观察样本）。
- 两个阶段PID不同、baseline/live目录不同；核对无自己启动的Mobhent/injector残留（系统历史并行任务进程不在本次管）。此成功运行发生时仅有一处后续异常清理加固未加入；成功路径/摘要/map未变。最终代码另做下述真实UI运行验证。

### 3.3 最终代码真实UI运行（复用M10真实基线）+ M11新OCR/clean

证据[runs/mobhent-ui](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/runs/mobhent-ui)（外部原目录`m11-mobhent-ui`）：

```powershell
python experimental\godot_bridge\run_project.py --project <真实Mobhent项目> `
  --game ...\Mobhent.exe --output-dir ...\evidence\m11-mobhent-ui `
  --baseline tools\compat-godot-native\evidence\m10\runs\mobhent-baseline-ui\capture.jsonl `
  --observe-seconds 36 --game-args "--windowed --resolution 1024x576"
```

- 复用M10真实无映射UI基线capture（81总/62非空/18唯一，observed `SYSTEM`1次），**跳过基线游戏**：summary.baseline=`source:"reused",controller_started:false,stopped_clean:null,capture:<M10真实capture>`；只启动新live实例。
- CLI stdout最终：`{"ok":true,"status":"ok","exit_code":0,"baseline_source":"reused","map_entries":1,"live_applied":1,"live_stopped_clean":true,"errors":[]}`（脚本退出码0，归档stdout/stderr）。
- map仍45B同SHA `1A8648…075BC`。live target_pid24440，suspended/bootstrap/resumed true；归档capture核对总捕获**90**、非空68事件（唯一21、empty22）、原文SYSTEM出现1次；applied产生=消费**1**（seq18,map_index0,完整中文`【中】汉化测试文本：SYSTEM`；非空事件命中1/68=1.47%，唯一文本1/21=4.76%）、drop0/unconsumed0/bad0/write0；QPC均值16.10µs/最大58.1µs；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload/terminated_by_test_harness=true`；summary `live.stopped_clean=true, applied=1`；无本次目标/injector残留。
- 本轮在真实隔离窗口执行Continue→点击锁屏→跳过教程（测试自有副本），用已有`capture_window.ps1` PrintWindow抓目标窗口（1616×939）。M11新截图[screenshot](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/runs/mobhent-ui/m11-after-skip.png)、新OCR [m11-ocr.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/runs/mobhent-ui/m11-ocr.json)、裁剪[m11-bottom-row-4x.png](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m11/runs/mobhent-ui/m11-bottom-row-4x.png)：
  - 整图底栏同位置[753,595,867,612]识别 **`【中】汉化测试..` score0.77**；4×裁剪识别 **`【中】汉化测试` score0.8378**。
  - M10真实基线同位置[776,595,840,612]原`SYSTEM` score0.85/裁剪0.819；其他`SHOPPING/GAMES/RELATIONS`等保持原文。长译文`…文本：SYSTEM`被Label控件宽度截断，OCR只读前缀，回执保留完整译文；不宣称完整译文全部可见。
- 这是M11最终代码的真实编排UI端到端：run_project自身复用真实基线→生成同一map→新live实例应用→真实UI中文可读/applied1/clean/exit0。没有新基线阶段（基线复用是任务允许的模式），全自动新基线成功见§3.2。
- 本轮没有新造真实无映射基线OCR截图；基线中文对照沿用M10同位置基线截图/OCR（证据链接为M10真实运行，`m11`本身有新映射后OCR）。

### 3.4 本轮真实命中数据汇总

| 运行 | map条数 | 捕获总/非空 | 唯一非空 | applied | drop/bad | clean/退出 |
|---|---:|---:|---:|---:|---:|---|
| 自动成功 baseline（无映射） | 0 | 58 / 39 | 18 | 0 | 0/0 | true（阶段1） |
| 自动成功 live（真实项目map） | 1 | 64 / 45 | 18 | **1** | 0/0 | true / 总exit0 |
| 最终代码UI live（复用基线map） | 1 | 90 / 68 | 21 | **1** | 0/0 | true / exit0 |

（分母来自归档capture.jsonl逐行统计；summary中captured为总捕获含空串，map-report capture统计baseline非空39/唯一18。applied1对应SYSTEM观察1次，映射命中后100%回填。）

## 4. 边界/未做

1. 未改DLL/injector/controller/主产品；controller既有M8风险仍在（强杀/早退不自动恢复、目标残留需终止等）。编排器只管理并清理自己创建的controller子进程，不按进程名杀其它任务。
2. 真实自动成功只重试一次成功（首次瞬时suspended LoadLibrary超时失败已保留证据，非确定性复现）；未做多次循环稳定性/高负载基线超时重试策略；工具不自动重试，保持fail-closed由调用方决定fresh rerun。
3. 阶段1无UI自动驱动，默认仅观察计时秒；真实自动成功基线在免责声明/启动界面捕获到SYSTEM标签（非视觉可见），真实UI可见中文由复用既有真实基线+新live+外部交互OCR验证。产品若要保证采集到用户关心的界面文本，需由宿主在阶段1驱动/等待实际界面或复用已采集基线。
4. 映射/容量/覆盖边界同M10b：真实项目eligible6890但observed map1；本次applied1不代表全项目覆盖；长译文截断、仅Label、未接真实Provider/网络/产品csproj/默认开启。
5. 成功auto2运行在清理加固前完成（成功路径未变）；最终代码由真实UI复用基线运行+9项单测（含start失败清理）验证，未再次跑全自动新基线；不夸称加固后已重跑所有模式。
6. 未做自动OCR/截图：M11 OCR为测试方外部抓图工具+本地RapidOCR独立取证，不在run_project产品API内；未接主产品。

## 5. 交付物/哈希/证据索引

### 5.1 文件哈希（本轮最终）

| 文件 | SHA-256 |
|---|---|
| `experimental/godot_bridge/run_project.py` | `E7DF74D1B773B60C4119A5F9AF694454E62D24384CB8FFE20E0009D950B3879A` |
| `experimental/godot_bridge/test_run_project.py` | `BA292E649DA7E4F9290D2F335A13505E2CB880CF7514F3F509AB3B46A9F67224` |
| 生成map（两次真实live） | `1A864879C81D3081025A6CFC638CBF5CE55135BFCA85251898C0588B9D6075BC`（45B，与M10同） |
| DLL（未改未重编） | `6C47D3DF92F744425148EF439264F840557FC784AF968262E0CB9D6ADD776393` |
| injector（未改未重编） | `3CB2BB939D93036A82B1DA7B4D92F02A2FF2C3A4DECB701FF5B50B5C222646AC` |

完整项目JSON不在仓库；证据目录只含摘要/脚本输出/生成map45B/回执/截图OCR，总计约2.1MB。

### 5.2 证据索引 `tools/compat-godot-native/evidence/m11/`

| 路径 | 内容 |
|---|---|
| `unit-tests.txt` | run_project9项+project_to_map5项+controller10项共**24 tests OK** |
| `runs/mobhent-auto-success/` | 真实自动两阶段成功：`summary.json`,`generated.map`,`map-report.json`,`run_project.stdout.txt`,`baseline/`,`live/`原始injection/receipt/capture/log |
| `runs/mobhent-auto-baseline-failed/` | 首次真实基线瞬时suspended超时：`summary.json` exit1/okfalse、stdout、baseline迟到的injection(exit259/module_loadedfalse)、日志/capture0；无live/map |
| `runs/mobhent-ui/` | 最终代码复用M10真实基线：`summary.json` exit0/applied1/clean、`generated.map`,`map-report.json`, `run_project.stdout.txt`, `live/`原始回执/捕获、`m11-after-skip.png`, `m11-ocr.json`, `m11-bottom-row-4x.png` |

> 回执：本轮已重新加载并遵循`ponytail`，只加一个编排脚本/测试，无新服务/框架；真实自动两阶段成功/瞬时失败fail-closed/复用基线UI OCR三种实证分开列明，没做或只由单测覆盖的部分未冒充真实运行。
