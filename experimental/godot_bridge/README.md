# GTBox Godot Native Bridge POC M9（实验，不接入默认构建）

本目录只存放 clean-room 自研的可验证原型，不复制任何商业或 GPL 组件。**实验代码，未接入主产品/默认构建/发布流程。**

## M6–M8 最小宿主控制器（产品化接线原型，M8健壮性收紧）

> 本轮已先加载并遵循 `ponytail`：最小完整改动、复用现有 injector/DLL/verify_bucket、不写无关抽象；控制器中已知限制以 `shortcut:` 注释。只做实验目录，不改主产品 csproj/启动流程。

- `controller.py`：标准库 Python（Windows）最小 API/CLI。不重复实现注入或哈希表，只组合已有产物：
  - `GodotBridgeController(game_exe, map_file=None, state_dir=None, game_args="", observe_ms=3_600_000, ready_timeout_s=20.0)`
  - `start() -> health`：先跑现有 `verify_bucket.py`，未知哈希/入口字节直接 `BridgeError` 且不启动；创建 injector 子进程 `--suspended-inject --graceful-unload --control-file <state_dir/stop.control>`；等 `receipt.jsonl` 的 `hooks_installed.bucket` 匹配预期后返回。
  - **M9注入模式**：默认/已验pone4.6、Mobhent4.7.2、GoingFlat4.4.1仍用`--suspended-inject`；新第四桶`godot_4_7_0_justan_x64`自动改用现有`--early-inject`（进程运行后立即LoadLibrary）。原因：JustanNPC在CREATE_SUSPENDED时远程LoadLibraryW线程等待超时`STILL_ACTIVE(259)`，挂起注入不适用；同一最终DLL在early运行注入下成功。Controller API无新增必填参数，自动按已校验桶选择，其他桶行为未改。
  - `health() -> dict`：不阻塞快照 `{state, bucket, pid, hooks_installed, skipped_reason, injector_exit_code, target_alive, report_ready, state_dir}`；`state` 为 `running/degraded/stopped_clean/failed/not_started`。只读 receipt/report，必要时用 Win32 `OpenProcess` 查目标存活。`target_alive` 语义：运行中为真实存活；injector无报告异常退出时仍探测真实目标（M8修复：强杀injector后应显示`true`而非`null`）；干净停止有报告或未start为`null`。
  - **状态语义**：`not_started`未start；`running` injector/目标均活且hooks已装；`degraded` hooks skipped或目标观察期提前死亡但injector仍活；`stopped_clean`报告确认卸载且进程存活后测试器清理；`failed`注入器异常退出/报告不健康/目标早退导致无法安全卸载。
  - `stop(timeout_s=20.0) -> report`：幂等；写控制文件请求injector提前结束观察并走原安全卸载。成功仅当injector退出0且`module_unloaded/alive_after_unload/unload_worker_clean`均真，否则`BridgeError`可带`.report`。超时抛`BridgeError("safe stop timed out ... injector ... left intact")`，**不杀injector、不谎报已停**，调用方可随后重试`stop`（M8真实测超时→重试成功→重复stop返回同一报告）。`stop()`在未start抛`BridgeError("not started")`。目标在观察期被外部关闭时`stop`会以`BridgeError`报告`alive_after_observe/alive_after_unload/module_unloaded=false`（injector退出10，无法对已死目标安全卸载），不会崩溃或假装clean。
  - `run(duration_s) -> report` 与 `with` 上下文快捷用法。
  - **单次会话/重启**：一个`GodotBridgeController`实例只能`start()`一次；`start→stop`后再次`start`抛`BridgeError("controller already started")`。重启/连跑请创建新实例并使用**新的空state_dir**；复用含旧receipt等文件目录在构造时抛`BridgeError("state_dir already contains ...")`。默认自动临时目录每实例唯一。
  - CLI：`python controller.py --game <隔离game.exe> --map-file <utf8.map> --state-dir <freshdir> --game-args "--windowed --resolution 1024x576" --run-ms 9000`。输出 state_dir/report 路径/摘要；成功0、`BridgeError`/参数/启动拒绝1（argparse缺必填参数通常2）；不返回其他业务码。
  - **自检**：`python -m unittest -v test_controller`（**9 tests**：原4项+stop未start拒绝、stop超时后重试/幂等重复stop、强杀injector无报告时health暴露目标存活、单次会话+新实例独立目录、目标早退health degraded；FakePopen不启动真实游戏）。真实M6/M7/M8证据见`tools/compat-godot-native/evidence/m6,m7,m8`。
  - **M7 真实回归（controller.py/二进制未改动）**：同一最终 controller 依次跑通三个精确桶——pone4.6（M6：181捕获/1应用）、Mobhent4.7.2（`m4-472-clock-zh.map`，run16s：78捕获/34应用：`08:00 上午`23次+`9月1日 星期一 上午`11次，stop clean）、GoingFlat4.4.1（`m5-441-onboard-zh.map`，run20s：32捕获/1应用 `[GTBOX-441] 你是否已年满18周岁？`，stop clean）。两轮M7均 `hooks_installed=true,target_alive=true`→写stop.control→exit0→`module_unloaded/alive_after_unload/unload_worker_clean=true`。证据 `tools/compat-godot-native/evidence/m7`；报告 `docs/evidence/godot-native-bridge-m7-2026-12-22.md`。
  - **局限/shortcut**：仅Windows；只包装固定三桶；控制文件50ms轮询而非内核事件；控制器若被强杀不会代替 injector安全卸载；无服务守护/HTTP/RPC/真实Provider；仍未解决产品级主线程安装与签名。未来GTBox接入建议由宿主管理会话对象与状态目录，仅显式实验开关启用，非默认路径。
  - **M8强杀/异常边界**：仅强杀controller Python进程时，injector与目标继续、DLL仍加载、无报告；可手动写`state_dir/stop.control`让存活injector安全卸载（实测恢复成功）。仅强杀injector时，目标与已加载DLL残留、无报告，控制器`health`显示`state=failed,target_alive=true`；无法自动远程卸载，需由宿主终止/重启该目标。产品化需父进程死亡检测/JobObject或把停止权交给可信服务。
  - **M8热重载校验**：监视的`--map-file`变为坏格式/空或纯注释/缺失时，injector计数`map_reload_errors`并保留上一有效映射表继续运行；文件恢复为有效非空后自动重新加载。启动时仍允许空映射文件表示不翻译（只热重载强制非空），无新Provider/网络。

- `src/shm_ring.h`：自有共享内存布局（magic `GTB3`，1024×576B 有界无锁环，header4096B，8 条 UTF-8 映射配置，总映射1MiB），注入器与 DLL 共用，`static_assert` 锁布局。
- `src/bridge.cpp`：x64 DLL。`DllMain` 只创建工作线程；生命周期/环境/模块/`hook_stats` 仍写 receipt JSONL，**文本事件不再写文件**。注入器提供自有共享内存 `GTBOX_GODOT_SHM` 时按 **exe名 + 运行时映像大小** 分桶（未知组合 fail-closed）：
  - **Godot 4.6.0 x64 / `pone.exe`（映像 105,877,504 B）** 安装以下 4 个入口（与 M3 相同）：
  - `RichTextLabel::add_text` RVA `0x17c1070`（搬迁 19 B）
  - `RichTextLabel::append_text` RVA `0x17d88d0`（搬迁 19 B）
  - `RichTextLabel::set_text` RVA `0x17e1ed0`（搬迁 14 B）
  - `Label::set_text` RVA `0x170be30`（搬迁 19 B）
  - **Godot 4.7.2.stable.official x64 / `Mobhent.exe`（映像 110,854,144 B，SHA-256 6908C8C7…8CE5）** 安装 `Label::set_text` RVA `0x18911d0`（搬迁14 B）；已验证真实72~315次捕获和可见中文回填。4.7.2 RichTextLabel 改用闭包/不同注册 helper，本桶未安装/未验证。
  - **Godot 4.4.1.stable.official x64 / `GoingFlat.exe`（映像 98,934,784 B，SHA-256 6E1B3B97…A23A）** 安装 Label `set_text` RVA `0x1621f90`（搬迁17B，`text` 偏移 `this+0x968`）及 RichTextLabel `add_text` `0x16b6a60`、`append_text` `0x16c53d0`、`set_text` `0x16cd600`（静态定位并安装；真实样本启动阶段命中 Label32次、RichText三钩子0次）。**4.4.1 String/CowData 为旧布局**（ref@ptr-16,size@ptr-8,data@ptr），DLL 按版本选择 `g_string_abi`；不可用4.6/4.7的 size@ptr-16，否则只会按引用计数截出短前缀。
  - **M9第四桶 Godot 4.7.stable.official x64 / `JustanNPC_0.2.exe`（文件109,387,776 B，映像110,964,736 B，SHA-256 `5AD34BCF…D723`，旁边`JustanNPC_0.2.pck` SHA-256 `37247EB0…C1C3`）**：clean-room独立定位 `Label::_bind_methods` RVA `0x18880a0`；成员指针lea`0x1888457`→**`Label::set_text` RVA `0x188d1c0`**，查字符串RVA`0x5340b22`，`this+0x860`为text字段；入口前14B `41 57 41 56 57 56 53 48 83 ec 40 48 89 cb`，现代CowData ABI（`string_abi=0`），函数区间`0x188d1c0..0x188d3fb` size0x23b。该地址不是4.7.2 Mobhent的`0x18911d0`，仅字节/结构类似，已独立验证。仅安装Label（第10槽）；未安装其RichText/Font。真实100/100捕获、47非空/35唯一；5条主菜单映射applied7次、真实窗口OCR识别五个中文菜单，详见M9报告。
- 四个替换入口使用自研最短 14 字节绝对跳转 `FF 25 00 00 00 00 <addr64>` + NOP；目标入口前若干条无 RIP 相对寻址的序言搬到独立 RWX 跳板，末尾 `FF 25` 绝对跳回原函数。没有引入 MinHook/Detours/Textractor 等第三方代码。
- **M3 捕获**：游戏线程在 `capture_prepare` 中只做 `VirtualQuery` 校验/UTF-32→UTF-8、CAS 占槽、memcpy、发布 seq、原子计数；无文件 I/O、无等待消费者。消费由注入器独立 `std::thread` 完成并写 JSONL。
- **M4 回填（默认关闭，缓存/释放优化）**：仅当注入器 `--map` 或 `--map-file` 预装映射且原文 UTF-8 完全匹配时，构造独立 Godot `String`（`CowData<char32_t>`：32B头 refcount=1/capacity/size含NUL，后接UTF-32数据），把栈上指向它的临时 String 指针作为 `rdx` 传给原跳板；原参数对象不改，未命中原样转发。
  - **每个映射槽只分配1个缓冲区并复用**（M4 压力：315 次调用/271次应用，`pinned_allocations=2, pinned_reuses=269`），修复 M3 每次命中都 pinned 泄漏。
  - 卸载停止世界阶段（其他线程挂起、入口已恢复）**归还本桥持有的那份初始引用**：原子减 `CowData` refcount；若减后仍>0（Label仍持有）由引擎最后引用释放，若减到0由本桥 `free(base)`。实测 Mobhent 两缓冲区 `release_decremented=2,left_to_engine=2,zero_freed=0`；pone回归 `1/1/0`。**未调用引擎内部 String 构造/析构符号**（二进制无导出符号；手动布局仍属 POC 风险边界），未做>315次长稳/多文本并发。
- **M4 本地映射文件**：`--map-file <utf8.txt>` 每行 `原文=>译文`，`#`注释，BOM支持，最多8条；注入器读入后写入自有共享内存配置表。M4仅启动加载，M5已升级运行中热重载（见下）；仍无真实 Provider/网络。
- **M5 运行中热重载**：共享头升级 version2，映射表加偶数稳定/奇数写入中的 `map_generation` seqlock；注入器消费者线程每约100ms检查被监视 `--map-file` 的 size+LastWriteTime，变化即重建/校验整表并经共享内存发布（无效文件保留旧表）。DLL 无锁快照，按目标译文 FNV-1a 校验缓存，改译文时旧缓冲区移入 retired、新缓冲区生效；卸载时统一归还桥引用（先释放已无引擎引用的旧缓冲）。仅 `--map-file` 监视，纯 `--map` 命令行不热改。
- **M9四桶**：`verify_bucket.py`现支持pone4.6、Mobhent4.7.2、GoingFlat4.4.1、JustanNPC4.7.0四个精确哈希桶；`bridge.cpp` `kHookCount=10`和injector`hook_names[10]`，DLL hook_stats新增`justan_label_set_text_calls`，旧桶按原桶只安装原钩子。最终pone4.6真实回归（suspended）182捕获/applied1/clean，未破坏旧桶；Mobhent/GoingFlat实现路径未改，仅四桶verify全部exit0，本次未重跑其原生运行/OCR。
- **M3 安装/卸载安全**：推荐注入器 `--suspended-inject`（`CREATE_SUSPENDED`→LoadLibrary→等 `hooks_installed`→ResumeThread）；卸载先等 `g_in_hook`（覆盖整个 detour 含原函数执行期）归零，再挂起同进程其它线程复核、恢复原入口字节并 Flush、恢复线程，之后 `FreeLibrary`。仍为实验级停止世界，不是产品级主线程消息派发。
- `src/injector.cpp`：自研 x64 注入器。`CreateProcessW` 启动隔离样本，`OpenProcess` + `VirtualAllocEx` + `WriteProcessMemory` + `CreateRemoteThread(LoadLibraryW)`，Toolhelp32 读模块。M3 新增 `--suspended-inject`、`--map`、共享内存创建与独立消费者线程、回执/性能报告。`--capture <jsonl>` 开启通道；`--args`、`--graceful-unload`、`--report` 沿用；`--keep-running` 仍保留供人工检查（会先停消费者）。**M6：`--control-file <path>`**——观察期每50ms轮询，该文件出现或游戏提前退出即结束观察并走正常安全卸载；控制器 `stop()` 即写此文件。控制文件路径由控制器保证启动前不存在。
- `src/host_stub.cpp`：无害占位宿主，自测 DLL 生命周期，不参与真实样本实验。
- `build.ps1`：使用本机已有 llvm-mingw 编译。
- `out/`：M3 编译产物（可复现重建；不属于主产品发布物）。

边界：只针对用户本机的单机离线样本副本；不改 exe/pck；不联网；不涉及保护进程。报告见
`docs/evidence/godot-native-bridge-m9-2026-12-22.md`（M9第四桶JustanNPC）；历史 M3–M8 报告在 `docs/evidence/godot-native-bridge-*.md`。辅助脚本/证据在 `tools/compat-godot-native/`。

已知限制（详见 M3 报告）：仍只验证该 4.6.0 x64 样本的 `Label::set_text` 路径；映射是启动前硬编码假翻译，不是真实 Provider；自建 String 的 pinned 分配/释放只做了每轮1次命中，未做高频/多标签压力；卸载采用全进程挂起，无 FPS/长稳数据；未实现 127.0.0.1 回环网络（用的是仅本地内存共享环），未接入主产品。
