# GTBox Godot Native Bridge POC（实验，不接入默认构建）

本目录只存放 clean-room 自研的可验证原型，不复制任何商业或 GPL 组件。**实验代码，未接入主产品/默认构建/发布流程。**

- `src/bridge.cpp`：x64 DLL。`DllMain` 只创建工作线程；工作线程写本地 JSONL 回执，记录进程/线程/模块基址/PEB/模块列表。导出 `GodotBridgeProbe`（可由外部线程调用并追加回执）以及 `GodotBridgeRequestUnload`（先恢复入口字节，再通知工作线程退出，随后可 `FreeLibrary`）。
- 当注入器传入 `--capture <jsonl>` 且主程序是已登记的 `pone.exe`（Godot 4.6.0 x64 release 模板，镜像大小 105,877,504 B）时，在**观测模式**安装 4 个入口（严格校验原始入口字节，任一不符即全部拒绝）：
  - `RichTextLabel::add_text` RVA `0x17c1070`（搬迁 19 B）
  - `RichTextLabel::append_text` RVA `0x17d88d0`（搬迁 19 B）
  - `RichTextLabel::set_text` RVA `0x17e1ed0`（搬迁 14 B）
  - `Label::set_text` RVA `0x170be30`（搬迁 19 B）
- 四个替换入口使用自研最短 14 字节绝对跳转 `FF 25 00 00 00 00 <addr64>` + NOP；目标入口前若干条无 RIP 相对寻址的序言搬到独立 RWX 跳板，末尾 `FF 25` 绝对跳回原函数。没有引入 MinHook/Detours/Textractor 等第三方代码。只读捕获 `String` 参数（CowData<char32_t>：数据指针、`[ptr-16]=size`），用 `VirtualQuery` 校验读范围，防重入，之后调用原跳板转发；**不修改参数、不修改绘制结果**。
- `src/injector.cpp`：自研 x64 注入器。`CreateProcessW` 启动隔离样本，`OpenProcess` + `VirtualAllocEx` + `WriteProcessMemory` + `CreateRemoteThread(LoadLibraryW)`，用 Toolhelp32 读回模块基址，支持远程调用导出探针、请求卸载、远程 `FreeLibrary` 并检查模块消失/进程仍存活。`--early-inject` 启动后立即注入（在窗口出现前装好观测钩子）；`--args` 传样本启动参数；`--graceful-unload` 恢复入口并卸载；`--keep-running` 留给人工检查。
- `src/host_stub.cpp`：无害占位宿主，自测 DLL 生命周期，不参与真实样本实验。
- `build.ps1`：使用本机已有 llvm-mingw 编译。
- `out/`：本轮编译产物（可复现重建；不属于主产品发布物）。

边界：只针对用户本机的单机离线样本副本；不改 exe/pck；不联网；不涉及保护进程。报告见
`docs/evidence/godot-native-bridge-poc-2026-12-21.md`；辅助脚本/证据在 `tools/compat-godot-native/`。

已知限制（详见报告）：目前只验证了该 4.6.0 x64 样本的一个版本桶；真实文本由 `Label::set_text` 抓到，RichTextLabel 三个钩子实机命中 0 次；未做译文本回填/字体、未实现 127.0.0.1/共享内存通道（当前为本地 JSONL 回执）；钩子安装/卸载由 DLL 工作线程/注入器远程线程触发，尚非 Godot 主线程派发；仅适合作为下一轮硬化基础。
