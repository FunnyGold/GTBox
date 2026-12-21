# GTBox Godot 原生桥 POC M6 报告：最小可调用控制器 + Font/RichText 只读探索（2026-12-22）

> 任务 `task-113`（子智能体 `godot-native-bridge-dev`，承接 [M5 报告](godot-native-bridge-m5-2026-12-21.md)）。**本轮先调用并遵循 `ponytail` skill**：复用现有 injector/DLL/verify_bucket，只写最小完整改动与必要自检，控制器已知限制用 `shortcut:` 注释；未写无关服务/网络/抽象。仅修改 `experimental/godot_bridge/`、`tools/compat-godot-native/`、本报告。未改主产品/版本/csproj，未 commit/push/Release/签名，未联网上传、未复制商业/GPL、未碰原件/H数据。

## 0. 结论先行

| M6 目标 | 状态 | 实测摘要 |
|---|---|---|
| ① **最小可调用桥接控制器/服务原型** | **通过（真实pone4.6 + mock自检）** | 新增 [controller.py](../../experimental/godot_bridge/controller.py)：标准库Python包装现有 injector/DLL，输入隔离游戏exe+映射文件→复用 verify_bucket 校验已知桶→启动注入→health→stop写控制文件安全卸载→report。真实CLI pone4.6 + `Auto=>自动档`：ready `running/hooks_installed=true/target_alive=true`，按需stop后**181/181捕获、applied1/1、drop0、unload_worker_clean/module_unloaded/alive_after_unload全true**；4个mock单测全过；未知桶host_stub在启动前被拒。 |
| ② **RichTextLabel/Font 路径** | **仅只读定位/观测；未新增捕获/回填** | M6真实pone控制器轮 RichTextLabel add/append/set 三钩子计数**均0**，只有Label::set_text 181次。新增 **Font::draw_string 在pone4.6的只读静态定位**：绑定字符串RVA `0x4f4fcb7`，绑定点写入目标候选 `0x14c3d40`（多栈参/浮点参数+间接分派的wrapper），风险高**未安装/未捕获/不改渲染**。没有把静态定位说成捕获。 |
| ③/④ 第四桶 | **未做** | 时间优先保证①真实闭环及文档；未启动/定位JustanNPC或BDCC，不宣称第四桶。 |

**一句话**：M6 交付了一个真正可被未来宿主调用的最小会话控制器（有真实闭环与负向/单元自检），并把 Font 路径推进到有地址有反汇编锚点但尚未验证ABI的只读边界；未扩版本桶、未接真实Provider/产品默认流程。

---

## 1. 交付物与最终产物哈希

| 路径 | 说明 |
|---|---|
| [experimental/godot_bridge/controller.py](../../experimental/godot_bridge/controller.py) | M6最小控制器 API+CLI（标准库，无第三方依赖） |
| [experimental/godot_bridge/test_controller.py](../../experimental/godot_bridge/test_controller.py) | 4个FakePopen单测：未知桶不启动、缺失map拒绝、start/health/stop clean、hooks_skipped拒绝并请求停 |
| [experimental/godot_bridge/src/injector.cpp](../../experimental/godot_bridge/src/injector.cpp) | 仅新增 `--control-file <path>`：观察期每50ms轮询，文件出现或游戏退出即结束观察，走原安全卸载；其余 M5 行为未改 |
| [experimental/godot_bridge/README.md](../../experimental/godot_bridge/README.md) | 控制器 API/CLI/状态含义/自检/shortcut边界/未来GTBox接线说明 |
| [evidence/m6](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m6) | 真实pone控制器会话原文件、mock单测输出、未知桶拒绝日志、Font静态笔记 |

- 最终 Dll 未改源码重编哈希：`gtbox_godot_bridge.dll` 26,624 B，SHA-256 `021B8D55315F97D198D5F34036CB526848B5CE38CB565CB4B87D4BBB1E3ECA24`。
- 最终注入器：`gtbox_inject64.exe` 420,864 B，SHA-256 `6FB98AC1F24476D0B168D21ED79B1B57A28F80B76DC68CCF182216F3E9F76D29`。
- 构建：本机已有 llvm-mingw `build.ps1` exit0；Python3.13标准库运行。

## 2. ① 控制器设计（最小完整接口）

```python
from controller import GodotBridgeController, BridgeError
ctl = GodotBridgeController(game_exe, map_file, state_dir=fresh_dir,
                            game_args="--windowed --resolution 1024x576")
health = ctl.start()      # 校验失败/hooks_skipped/退出/超时 -> BridgeError；成功 running
health = ctl.health()     # 只读快照，不阻塞
report = ctl.stop()       # 写 stop.control；等待injector恢复入口/卸载/报告；失败抛错
# 或 report = ctl.run(9.0)；或 with GodotBridgeController(...) as ctl: ...
```

- `start()` **先验证**：调用 `subprocess.run([python, verify_bucket.py, game_exe])`，仅 exit0且解析到 `bucket=` 才启动；只接受已有三桶精确哈希/入口字节，不复制校验规则。若哈希未知，抛 `BridgeError("known_version_bucket_rejected...")`，不创建injector/游戏进程。
- 子进程命令复用已构建二进制：`gtbox_inject64.exe --exe <game> --dll <dll> --receipt <state>/receipt.jsonl --capture <state>/capture.jsonl --report <state>/injection.json --observe-ms <long> --suspended-inject --graceful-unload --control-file <state>/stop.control [--map-file map] [--args game_args]`。
- `start()` 轮询 receipt：看到 `hooks_installed.bucket == verify得到的bucket` 才 ready；若 `hooks_skipped`/提前退出/超时，则写控制文件并停子进程、抛错，不假装成功。日志写 `state_dir/injector.out.log`/`injector.err.log`，stdout不继承终端。
- `health()`：无阻塞读 receipt/report，pid来自回执；Windows API查询目标是否存活；返回 `state`：
  - `running`：injector仍运行、hooks_installed且目标存活；
  - `degraded`：跳过钩子或目标提前死亡而injector未退出；
  - `stopped_clean`：injector exit0且报告 module_unloaded+alive_after_unload；或测试器确认终止后的清理；
  - `failed`：其它退出/缺报告；`not_started`。
- `stop()`：若injector仍活，写 `stop.control`；injector新增观察循环每50ms检查该文件（或游戏退出）→走既有 graceful unload/FreeLibrary/report；默认20s超时，超时不杀injector并报错留诊断。成功后校验 exit0+module_unloaded+alive_after_unload+unload_worker_clean才返回报告，否则 `BridgeError(report=...)`。
- `state_dir`：默认 `tempfile.mkdtemp(prefix="gtbox-godot-bridge-")`；调用方指定时须不含旧 receipt/capture/report/control，避免旧回执误判。没有服务守护、HTTP/命名管道RPC、真实Provider或重试策略；这些被有意跳过（ponytail: YAGNI，本轮只需可调用最小API）。
- **已知限制 `shortcut:`**：仅Windows；仅固定三桶；控制文件50ms轮询非内核事件；控制器被强杀不能代injector卸载；injector仍是实验级CREATE_SUSPENDED/SuspendThread，不等于产品级主线程派发/签名。若未来产品接线：宿主只持有会话对象+显式实验开关+状态目录，关闭窗口时调用stop；不默认启用/不改现有启动回退。

## 3. ① 真实与mock自检证据

### 3.1 真实pone4.6会话

隔离目标：`E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-native\poc-pone\pone.exe`（SHA `5DC964…718BB8`）；映射：`tools/compat-godot-native/examples/m4-460-auto-zh.map`（`Auto=>自动档`）；APPDATA/LOCALAPPDATA指向隔离目录。CLI：

```powershell
python experimental/godot_bridge/controller.py --game ...\poc-pone\pone.exe `
  --map-file tools\compat-godot-native\examples\m4-460-auto-zh.map `
  --state-dir ...\evidence\m6-controller-pone --run-ms 9000 `
  --game-args "--windowed --resolution 1024x576"
```

- 输出 `starting: {"state":"running","bucket":"godot_4_6_0_x64","pid":50208,"hooks_installed":true,"skipped_reason":null,"injector_exit_code":null,"target_alive":true,"report_ready":false,...}`；CLI exit0。
- `stop.control`已生成（6B），injector主动结束观察并安全卸载；最终报告（[pone-controller/injection.json](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m6/pone-controller/injection.json)）：
  - target_pid50208，module_base `0x7FFE32F60000`，`requested_suspended_injection=true, hooks_bootstrap_seen_before_resume=true, primary_thread_resumed=true`。
  - maps `[{from:Auto,to:自动档}]`；`ring_produced_captured=181, ring_consumed_captured=181`，`produced_applied=1, consumed_applied=1`，`dropped_full=0, unconsumed/bad/write_err=0`。
  - Hook关键路径：QPC均值7.57µs/最大77.6µs（181样本，不含原函数）。
  - `alive_after_observe=true, unload_worker_clean=true, module_unloaded=true, alive_after_unload=true, terminated_by_test_harness=true`（卸载确认存活后测试器清理）。
  - `hook_stats`: `label_set_text_calls=181`；`add_text_calls=0, append_text_calls=0, set_text_calls=0`；`pinned_allocations=1,reuses=0,release_decremented=1,left_to_engine=1`；`restore_threads_suspended=54,restore_quiesce_attempts=1,hooks_installed=0`。
  - `capture.jsonl` 中 `text_applied`：`seq=30, hook=Label::set_text, pid=50208, text="自动档", length9`（[原回执](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m6/pone-controller/capture.jsonl)）；原文 `Auto` 此前仍保留。未在M6重拍OCR，4.6可见中文证据见M3/M4既有截图，这里验证的是控制器/映射回执链路。

### 3.2 Mock单测与负向

- `python -m unittest -v test_controller`（在 `experimental/godot_bridge`）：**4 tests OK / 0.070s**，输出归档 [unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m6/unit-tests.txt)。覆盖：
  1. 未知桶 `verify_bucket` exit1→BridgeError，`Popen`未调用；
  2. 映射文件不存在→构造时拒绝；
  3. FakePopen：start→running/bucket/pid/hooks、命令含suspended/graceful/map-file/game-args；stop前无控制文件，stop写control→报告consumed_applied1→health stopped_clean；
  4. hooks_skipped→BridgeError并写control停 injector。
- 真实负向：`controller.py --game experimental/godot_bridge/out/host_stub.exe ...` → **exit1**、`bridge error: known_version_bucket_rejected...`、state_dir无文件、无残留injector/game进程；日志 [unknown-bucket.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m6/unknown-bucket.txt)。

## 4. ② RichTextLabel / Font 只读探索

### 4.1 RichTextLabel

- 已有桶实现：pone4.6安装4入口（RichText add_text/append_text/set_text + Label），Mobhent4.7.2仅Label，GoingFlat4.4.1额外安装RichText三入口（M5）。M6真实pone控制器轮 `hook_stats` 再次实测 RichText三钩子计数均0，只有Label::set_text 181次；不把安装等同命中。
- 4.7 RichText闭包注册（M4已记录）仍未攻克；4.4.1 RichText真实样本启动0命中；无新增RichText捕获或回填证据，本轮不改渲染。

### 4.2 Font::draw_string（pone4.6，新只读静态）

只读Capstone/PE解析（完整笔记 [font-draw-string-static-461.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m6/font-draw-string-static-461.txt)）：

- `.rdata` RVA：`draw_string` `0x4f4fcb7`、`draw_multiline_string` `0x4f4fcc3`、`draw_string_outline` `0x4f4fcd9`。
- 含 Font 绘制注册的函数区间 `.pdata` `0x14cdbe0..0x14d529d`（size `0x476bd`）；内联 MethodBindT + `call 0x142d83d40`（bind_methodfi）。
- `draw_string` 绑定上下文：`0x14cff8c lea rax,[rip-0xc253]`→**0x14c3d40**；`0x14cff93 mov [r14+0x48],rax`、`[r14+0x50]=0`；`0x14cffde lea r9 -> RVA0x4f4fcb7 "draw_string"`；`0x14cffea call bind_methodfi`。
- 候选目标 `0x14c3d40` 入口原始字节 `55 57 56 53 f3 0f 10 44 24 50 44 8b 54 24 58 4c 8b 5c 24 60 48 8b 5c 24 68...`；反汇编先取 `[rsp+0x48/+0x50/+0x58/+0x60/+0x68/+0x70]` 多个栈参数、xmm0，随后 `[rax+0x2e0]` 间接分派/jmp。它明显比 `Label::set_text(this, &String)` 复杂，可能是编译器适配wrapper，文本String参数位置/ABI未校准。
- **决定：只记录静态定位，不安装Font钩子、不读取参数、不改绘制**。下一步需读公开Godot4.6 font.cpp完整签名+自建测试工程校准;高ABI风险不盲套。

## 5. 未完成/风险/下一步

1. **控制器是实验产品化接口原型，不是产品集成**：未改主csproj/GTBox UI/默认路径；只在Windows用标准库包装外部exe，依赖当前out二进制与verify_bucket三桶。未实现IPC/HTTP服务、自动重启/异常恢复回退、日志轮转、崩溃转储、安装器/签名。控制器自身被强杀时不会自动卸载游戏内DLL。
2. **真实自检只覆盖pone4.6一个桶**；Mobhent/GoingFlat控制器命令同构但本轮未跑，不宣称控制器已三桶回归。Mock单测只验证控制流/文件协议，不等价真实Win32注入的异常路径全覆盖（例如timeout kill/损坏report）。
3. **RichText/Font未取得新捕获**：RichText实际仍只有Label生效；Font仅静态候选地址/wrapper入口，无hook/文本捕获/OCR。第四桶未做。
4. **真实翻译链路仍未接**：控制器接受现有本地map-file（含M5热重载），无真实Provider/网络/字体缺字回填；回填仍依赖M5三版本桶手动布局边界，未见长稳。
5. **下一步**：让控制器跑三桶回归及“游戏提前退出/坏映射/停止超时”异常测试；产品接线仅作为显式实验选项并把安全卸载放Godot主线程派发；若继续Font线，以4.6公开源码+测试工程校准参数后再考虑只读捕获；再评估JustanNPC/BDCC第四桶。

> 回执：本轮已加载并遵循 `ponytail`；最大取舍是跳过自建服务/网络/配置抽象，把精力放在真实可调用控制器闭环、负向校验和只读Font定位；未实证项均未宣称成功。
