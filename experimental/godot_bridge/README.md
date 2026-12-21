# GTBox Godot Native Bridge POC M3（实验，不接入默认构建）

本目录只存放 clean-room 自研的可验证原型，不复制任何商业或 GPL 组件。**实验代码，未接入主产品/默认构建/发布流程。**

- `src/shm_ring.h`：自有共享内存布局（magic `GTB3`，1024×576B 有界无锁环，header4096B，8 条 UTF-8 映射配置，总映射1MiB），注入器与 DLL 共用，`static_assert` 锁布局。
- `src/bridge.cpp`：x64 DLL。`DllMain` 只创建工作线程；生命周期/环境/模块/`hook_stats` 仍写 receipt JSONL，**文本事件不再写文件**。当注入器提供自有共享内存 `GTBOX_GODOT_SHM` 且主程序是已登记的 `pone.exe`（Godot 4.6.0 x64 release 模板，镜像大小 105,877,504 B）时安装 4 个入口（严格校验原始入口字节，任一不符即全部拒绝）：
  - `RichTextLabel::add_text` RVA `0x17c1070`（搬迁 19 B）
  - `RichTextLabel::append_text` RVA `0x17d88d0`（搬迁 19 B）
  - `RichTextLabel::set_text` RVA `0x17e1ed0`（搬迁 14 B）
  - `Label::set_text` RVA `0x170be30`（搬迁 19 B）
- 四个替换入口使用自研最短 14 字节绝对跳转 `FF 25 00 00 00 00 <addr64>` + NOP；目标入口前若干条无 RIP 相对寻址的序言搬到独立 RWX 跳板，末尾 `FF 25` 绝对跳回原函数。没有引入 MinHook/Detours/Textractor 等第三方代码。
- **M3 捕获**：游戏线程在 `capture_prepare` 中只做 `VirtualQuery` 校验/UTF-32→UTF-8、CAS 占槽、memcpy、发布 seq、原子计数；无文件 I/O、无等待消费者。消费由注入器独立 `std::thread` 完成并写 JSONL。
- **M3 回填（默认关闭）**：仅当注入器 `--map "原文=>译文"` 预装映射且原文 UTF-8 完全匹配时，构造独立的 pinned Godot4.6 `String`（`CowData<char32_t>`：32B头 refcount=1/capacity/size含NUL，后接UTF-32数据），把栈上指向它的临时 String 指针作为 `rdx` 传给原跳板；**原参数对象不改**，未命中时原样转发。自建缓冲区故意保持初始引用不释放（POC小泄漏）。仅有内置假翻译映射，无真实 Provider/网络。
- **M3 安装/卸载安全**：推荐注入器 `--suspended-inject`（`CREATE_SUSPENDED`→LoadLibrary→等 `hooks_installed`→ResumeThread）；卸载先等 `g_in_hook`（覆盖整个 detour 含原函数执行期）归零，再挂起同进程其它线程复核、恢复原入口字节并 Flush、恢复线程，之后 `FreeLibrary`。仍为实验级停止世界，不是产品级主线程消息派发。
- `src/injector.cpp`：自研 x64 注入器。`CreateProcessW` 启动隔离样本，`OpenProcess` + `VirtualAllocEx` + `WriteProcessMemory` + `CreateRemoteThread(LoadLibraryW)`，Toolhelp32 读模块。M3 新增 `--suspended-inject`、`--map`、共享内存创建与独立消费者线程、回执/性能报告。`--capture <jsonl>` 开启通道；`--args`、`--graceful-unload`、`--report` 沿用；`--keep-running` 仍保留供人工检查（会先停消费者）。
- `src/host_stub.cpp`：无害占位宿主，自测 DLL 生命周期，不参与真实样本实验。
- `build.ps1`：使用本机已有 llvm-mingw 编译。
- `out/`：M3 编译产物（可复现重建；不属于主产品发布物）。

边界：只针对用户本机的单机离线样本副本；不改 exe/pck；不联网；不涉及保护进程。报告见
`docs/evidence/godot-native-bridge-m3-2026-12-21.md`（M3）；上一轮 [godot-native-bridge-poc-2026-12-21.md](E:/Downloads/DeepSeek/GTBox/docs/evidence/godot-native-bridge-poc-2026-12-21.md)。辅助脚本/证据在 `tools/compat-godot-native/`。

已知限制（详见 M3 报告）：仍只验证该 4.6.0 x64 样本的 `Label::set_text` 路径；映射是启动前硬编码假翻译，不是真实 Provider；自建 String 的 pinned 分配/释放只做了每轮1次命中，未做高频/多标签压力；卸载采用全进程挂起，无 FPS/长稳数据；未实现 127.0.0.1 回环网络（用的是仅本地内存共享环），未接入主产品。
