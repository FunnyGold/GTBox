# GTBox Godot 原生桥 POC M7 报告：M6 控制器三版本桶真实回归（2026-12-22）

> 任务 `task-117`（子智能体 `godot-native-bridge-dev`，承接 [M6 报告](godot-native-bridge-m6-2026-12-22.md)）。**本轮先调用并遵循 `ponytail` skill**：不写新抽象、不改已工作的控制器/注入器/DLL；M6 最终产物原样用于真实回归，只有新证据/README/本报告。仅改 `experimental/godot_bridge/` README、`tools/compat-godot-native/` README/evidence、本报告；未改主产品/版本/csproj，未 commit/push/Release/签名，未联网上传、未复制商业/GPL、未碰原件/H数据。外部隔离副本，未放大样本进仓库。

## 0. 结论先行

| 目标 | 状态 | 真实结果 |
|---|---|---|
| ① Mobhent4.7.2 经 M6 最终 controller 回归 | **通过，无代码修改** | `verify_bucket`→start `running/bucket=godot_4_7_2_mobhent_x64/pid44936/hooks_installed=true/target_alive=true`；真实运行捕获 **78/78**、回填 **34/34**（`08:00 上午`23次、`9月1日 星期一 上午`11次）、drop0、坏0→写 `stop.control`→exit0，`module_unloaded/alive_after_unload/unload_worker_clean=true`、目标进程无残留。 |
| ① GoingFlat4.4.1 经 M6 最终 controller 回归 | **通过，无代码修改** | `verify_bucket`→start `running/bucket=godot_4_4_1_goingflat_x64/pid25488/hooks_installed=true/target_alive=true`；捕获 **32/32**、回填 **1/1**（`Are you 18 or older? → [GTBOX-441] 你是否已年满18周岁？`）、drop0→`stop.control`→exit0，卸载后存活/模块消失/目标无残留。 |
| 三桶统一调用面 | **通过（pone4.6 为M6真实证据 + M7两桶）** | 同一未修改 `controller.py` 和同一最终二进制已对4.6.0/4.7.2/4.4.1三个精确桶实际 start/health/stop clean；无需修 bucket 选择/映射/control 文件。 |
| ② RichTextLabel/Font 或④第四桶 | **本轮未继续扩** | 时间用于完成①真实回归与归档。Go​​ingFlat4.4.1回归中 RichText三钩子仍安装但启动阶段计数0，只有Label32次；Mobhent只有Label78次。M6 Font::draw_string仅静态定位仍未安装/未捕获；第四桶未做。不宣称新捕获或新版本支持。 |

**一句话**：M6 控制器不再只在pone单桶自检——同一最终二进制/脚本现已真实验证 Mobhent4.7.2 的持续时钟回填和 GoingFlat4.4.1 的年龄确认回填，均通过 `verify→running→stop control→clean unload→no residual`；未改一行控制器代码。仍为实验原型，不是产品集成/通用版本方案。

---

## 1. 本轮改动/最终产物

- **生产代码无改动**：`controller.py`、`test_controller.py`、`src/injector.cpp`、`src/bridge.cpp`、`src/shm_ring.h`、out二进制均保持 M6 最终版；本轮只执行真实回归+归档+文档。
- 最终二进制（与M6一致，未重编）：
  - `gtbox_godot_bridge.dll` 26,624 B SHA-256 `021B8D55315F97D198D5F34036CB526848B5CE38CB565CB4B87D4BBB1E3ECA24`
  - `gtbox_inject64.exe` 420,864 B SHA-256 `6FB98AC1F24476D0B168D21ED79B1B57A28F80B76DC68CCF182216F3E9F76D29`
- 沿用控制器实现：verify_bucket先行→`--suspended-inject --graceful-unload --control-file`→等hooks_installed桶匹配→health→stop写控制文件→校验报告。未加新选项/服务/依赖。
- 新增证据：[evidence/m7](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7)，含 `mobhent-controller/`、`goingflat-controller/` 原报告/回执/捕获/摘要/stop.control/日志；README更新三桶回归记录。

## 2. ① Mobhent4.7.2 真实控制器回归

### 命令/样本/映射

```powershell
python experimental/godot_bridge/controller.py `
  --game E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\m4-mobhent\Mobhent.exe `
  --map-file tools\compat-godot-native\examples\m4-472-clock-zh.map `
  --state-dir ...\evidence\m7-controller-mobhent `
  --game-args "--windowed --resolution 1024x576" --run-ms 16000
```

- 样本：`Mobhent.exe` 477,538,104 B，SHA-256 `6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5`（外部隔离 `m4-mobhent`；Godot4.7.2.stable.official；APPDATA/LOCALAPPDATA隔离）。
- 映射 `m4-472-clock-zh.map`：`08:00=>08:00 上午`、`Monday, 1 September · morning=>9月1日 星期一 上午`；`map_hot_reload_enabled=true`（本轮文件未改，reload attempts0/success0）。

### 启动/健康/停止实测

- CLI stdout（原归档 [controller.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/mobhent-controller/controller.txt)）：
  - `starting: {"state":"running","bucket":"godot_4_7_2_mobhent_x64","pid":44936,"hooks_installed":true,"skipped_reason":null,"injector_exit_code":null,"target_alive":true,"report_ready":false,...}`
  - `report: ...\m7-controller-mobhent\injection.json`；`controller_exit=0`，整个CI运行约21.6s（verify 477MB哈希+启动+16s观察+stop clean）。
- `stop.control`（6B）已由控制器写、injector观察循环检测；原始回执 [injection.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/mobhent-controller/injection.json)、[receipt.jsonl](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/mobhent-controller/receipt.jsonl)：

| 字段 | 实测 |
|---|---|
| injector_pid / target_pid | 38812 / 44936 |
| suspended/bootstrap/resume | true / true，resume_previous_suspend_count=1 |
| module_loaded / module_base / remote_probe | true / `0x7FFE32F60000` / ok=true calls=1 |
| maps configured | `08:00→08:00 上午`；`Monday, 1 September · morning→9月1日 星期一 上午` |
| 捕获产生=消费 | **78=78**；非空55、唯一22；消费者bad0、write_errors0 |
| 应用产生=消费 | **34=34**：`08:00 上午` **23次**，`9月1日 星期一 上午` **11次**；seq首32、末111 |
| dropped_full / unconsumed | 0 / 0 |
| 最大消费读取滞后 / Hook关键路径 | 0ms（本次轮询赶上） / 均值 **9.34µs**、最大 **39.4µs**（78样本，不含原函数） |
| `hook_stats` | `mobhent_label_set_text_calls=78`；`restore_threads_suspended=70,restore_quiesce_attempts=1,hooks_installed=0`；`string_abi=0`；`pinned_allocations=2,pinned_reuses=32,pinned_release_decremented=2,pinned_release_left_to_engine=2,zero_freed=0`（2映射缓冲+32复用=34应用；当前2个仍由Label持有） |
| 退出/卸载 | `alive_after_observe=true, unload_requested=true, unload_worker_clean=true, freelibrary_exit=1, module_unloaded=true, alive_after_unload=true, alive_after_unload_before_cleanup=true, terminated_by_test_harness=true` |

- `text_applied` 样例（完整在[捕获](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/mobhent-controller/capture.jsonl)）：
```json
{"schema":1,"event":"text_applied","channel":"shm_ring","seq":32,"hook":"Label::set_text","pid":44936,"tid":42672,"tick_ms":103548828,"this":"0x2BD5EA949C0","arg_object":"0xD539BFDF58","map_index":0,"applied":true,"length":12,"text":"08:00 上午"}
```
- 首条译文seq32、日期类首批seq34；`08:00 上午`共23、日期译文共11，与2缓冲区+32复用计数一致。回填在游戏运行中真实生效，游戏随后按控制器请求安全结束，不是超时自动结束。
- 残留：本次目标pid44936与injector pid38812均已退出，无gtbox_inject64、无本次Mobhent。检查时系统另有 `Mobhent.exe pid31476`（同外部副本路径，创建于03:47:28），不是本次controller报告的目标pid（44936），未擅自终止，可能是并行任务启动；不计入本次闭环残留。

## 3. ① GoingFlat4.4.1 真实控制器回归

### 命令/样本/映射

```powershell
python experimental/godot_bridge/controller.py `
  --game E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\m5-goingflat\GoingFlat.exe `
  --map-file tools\compat-godot-native\examples\m5-441-onboard-zh.map `
  --state-dir ...\evidence\m7-controller-goingflat `
  --game-args "--windowed --resolution 1024x576" --run-ms 20000
```

- 样本：`GoingFlat.exe` 682,295,936 B，SHA-256 `6E1B3B97655176F1E3FF6852F82CE4ED868DE1A7E1715813DBE575DEA190A23A`（外部隔离 `m5-goingflat`；Godot4.4.1.stable.official；隔离AppData）。
- 映射 `m5-441-onboard-zh.map`：`Are you 18 or older?=>[GTBOX-441] 你是否已年满18周岁？`。

### 启动/健康/停止实测

- CLI stdout（[controller.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/goingflat-controller/controller.txt)）：
  - `starting: {"state":"running","bucket":"godot_4_4_1_goingflat_x64","pid":25488,"hooks_installed":true,"skipped_reason":null,"injector_exit_code":null,"target_alive":true,"report_ready":false,...}`
  - `controller_exit=0`，CI约25.6s（verify 682MB哈希+启动+20s观察+stop clean）；stop.control6B已写。
- 原始 [injection.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/goingflat-controller/injection.json)、[receipt.jsonl](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/goingflat-controller/receipt.jsonl)：

| 字段 | 实测 |
|---|---|
| injector_pid / target_pid | 33212 / 25488 |
| suspended/bootstrap/resume | true / true，resume_previous_suspend_count=1 |
| module_loaded / module_base / remote_probe | true / `0x7FFE32F60000` / ok=true calls=1 |
| maps configured | `Are you 18 or older?→[GTBOX-441] 你是否已年满18周岁？`（报告/捕获UTF-8中文正确） |
| 捕获产生=消费 | **32=32**；非空9、唯一9；bad0、write_errors0 |
| 应用产生=消费 | **1=1**：`[GTBOX-441] 你是否已年满18周岁？`，seq26 |
| dropped_full / unconsumed | 0 / 0 |
| 最大消费读取滞后 / Hook关键路径 | 16ms / 均值 **7.41µs**、最大 **26.4µs**（32样本，不含原函数） |
| `hook_stats` | `string_abi=1, flat_label_set_text_calls=32`；`add_text_calls=0, append_text_calls=0, set_text_calls=0`（4.4.1 RichText三钩子仍挂但本轮启动阶段0命中）；`restore_threads_suspended=52,restore_quiesce_attempts=1,hooks_installed=0`；`pinned_allocations=1,pinned_reuses=0,pinned_release_decremented=1,pinned_release_left_to_engine=1,zero_freed=0` |
| 退出/卸载 | `alive_after_observe=true, unload_requested=true, unload_worker_clean=true, freelibrary_exit=1, module_unloaded=true, alive_after_unload=true, alive_after_unload_before_cleanup=true, terminated_by_test_harness=true` |

- `text_applied`（[capture.jsonl](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m7/goingflat-controller/capture.jsonl)）：
```json
{"schema":1,"event":"text_applied","channel":"shm_ring","seq":26,"hook":"Label::set_text","pid":25488,"tid":29644,"tick_ms":103612734,"this":"0x1CE87CDC050","arg_object":"0x6AEFFC398","map_index":0,"applied":true,"length":41,"text":"[GTBOX-441] 你是否已年满18周岁？"}
```
- 该轮真实经控制器把4.4.1年龄确认Label回填中文；可见中文OCR证据为M5同映射截图（[M5报告](godot-native-bridge-m5-2026-12-21.md)），M7本轮未重新抓屏，不重复宣称新OCR。
- 残留：目标pid25488、injector pid33212均已退出；无GoingFlat/gtbox_inject64残留。

## 4. ① 三桶控制器真实回归总表

| 版本桶 | 目标样本 | 来源 | start health | 捕获=消费 | 应用=消费 | stop clean/退出 |
|---|---|---|---:|---:|---:|---|
| `godot_4_6_0_x64` | pone4.6.0 | M6同最终controller（181样本） | running/pid50208/hooks | 181=181 | 1=1 Auto→自动档 | exit0/unloaded/alive/no residual |
| `godot_4_7_2_mobhent_x64` | Mobhent4.7.2 | **M7真实**（pid44936） | running/hooks/target_alive | **78=78** | **34=34** 时钟/日期中文 | **exit0/unloaded/alive/本次无残留** |
| `godot_4_4_1_goingflat_x64` | GoingFlat4.4.1 | **M7真实**（pid25488） | running/hooks/target_alive | **32=32** | **1=1** 年龄确认中文 | **exit0/unloaded/alive/无残留** |

三桶控制器公开方法一致；未修改 `controller.py` 即通过M7两桶。`verify_bucket`在两次CLI启动前实际校验样本哈希/PE/入口字节（M6已展示未知host_stub被拒；M7输出可复核已识别桶）。控制器输出摘要中中文以`\uXXXX`转义（Windows终端兼容），写入的 JSON 报告与 capture UTF-8中文正确。

## 5. ② RichTextLabel/Font 或第四桶（本轮边界）

- Mobhent4.7.2本轮只安装Label，`mobhent_label_set_text_calls=78`；未新增RichText定位。
- GoingFlat4.4.1本轮RichTextLabel add/append/set三钩子仍已安装并字节校验（`restore_threads_suspended=52`来自同轮整套钩子），但真实启动阶段均0命中，只有Label32次。不能把“装钩成功”说成“RichText捕获成功”。
- Font::draw_string*：M6只读静态笔记仍为未安装/未校准wrapper ABI状态；M7未继续尝试，不宣称捕获。
- 第四桶（JustanNPC4.7 stable/BDCC3.6.2）未做；仍只有三个精确桶。无真实Provider/网络/产品csproj接入。

## 6. 风险与下一步

1. 回归覆盖为每个M7桶一次真实短时运行：Mobhent约16s观察/78调用/34回填；GoingFlat约20s/32捕获/1回填；不是长稳压测/多实例并发/异常恢复矩阵。停止路径已验证，但未测游戏提前退出、controller强杀、磁盘满/报告损坏等。
2. 仍有实验级CREATE_SUSPENDED+卸载时SuspendThread；控制器依赖Windows/外部成熟out产物/精确三桶；未签名、未Godot主线程派发、未接入产品UI或默认流程。
3. 回填仍仅Label路径；对白/时钟之外富文本、按钮、自绘Font未覆盖；中文可见性证据依赖M3~M5截屏OCR，M7只验证同一映射经控制器产生应用回执与进程安全生命周期。
4. 未被本次启动的并行Mobhent进程（pid31476）不是本次目标，未清理；生产宿主需按自己的子进程PID/作业对象管理残留而非按进程名杀。
5. 下一步：给控制器补异常路径真实测试/多轮重复回归；再选一方向——Font wrapper ABI测试工程校准、RichText4.4命中测试工程或第四桶；然后才考虑把controller作为显式实验接点评估接入宿主（不改默认路径）。

## 7. 证据索引（`tools/compat-godot-native/evidence/m7/`）

| 路径 | 内容 |
|---|---|
| `mobhent-controller/injection.json,receipt.jsonl,capture.jsonl,summary.json` | Mobhent4.7.2 M7真实控制器结果：78捕获/34应用/2 map/stop clean（pid44936，injector38812） |
| `mobhent-controller/controller.txt,injector.out.txt,injector.err.txt,stop.control` | CLI stdout、注入器日志、6B停止控制文件 |
| `goingflat-controller/injection.json,receipt.jsonl,capture.jsonl,summary.json` | GoingFlat4.4.1 M7真实控制器结果：32捕获/1应用/stop clean（pid25488，injector33212） |
| `goingflat-controller/controller.txt,injector.out.txt,injector.err.txt,stop.control` | CLI stdout、注入器日志、6B停止控制文件 |

复跑即用本报告 §2/§3 的 `controller.py` 命令（state-dir给新空目录，环境APPDATA/LOCALAPPDATA指向外部隔离目录，勿改原件）。报告仅声称列明样本/时间/次数内的事实；未实测项未宣称。
