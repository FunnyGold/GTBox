# P2-5 B / Phase 1 · NativeReadOnlyProbe

> 实验工具，**只读**。不加入默认构建、不集成覆盖层、不写游戏进程/文件/存档。当前仅在用户授权测试的单个 RPG Maker MV 样本上验证。

## 安全边界

- 只申请 `PROCESS_QUERY_INFORMATION | PROCESS_VM_READ`。
- 只调用 `QueryFullProcessImageNameW`、`EnumProcessModules`、`GetModuleFileNameExW`、`GetModuleInformation`、`VirtualQueryEx`、`ReadProcessMemory`。
- 不调用 `WriteProcessMemory` / `VirtualProtectEx` / `CreateRemoteThread` / `CreateProcess` / 注入 / 驱动加载；不修改目标。
- 只输出模块基址/大小、可读区域统计和一次 4096 字节可读性抽样的非零计数，不保存原始内存内容。
- 样本：`A Nursery Tale Story`（RPG Maker MV / NW.js）。选择依据：本地标准 NW.js 目录、package.json 指向 `www/index.html`，常见 EAC/BattlEye/Denuvo/Steam/反作弊标记文件名扫描无命中；这只是本地预检，不构成通用安全保证。

## 构建与用法

```powershell
dotnet build experimental\NativeReadOnlyProbe\NativeReadOnlyProbe.csproj -c Debug
# 先由用户/测试脚本启动单个游戏，拿到 PID，然后：
& .\experimental\NativeReadOnlyProbe\bin\Debug\net10.0-windows\NativeReadOnlyProbe.exe <pid>
```

只读模式扫描（2026-12-16 追加）：

```powershell
# UTF-16/UTF-8 文本模式：扫描所有已提交可读区域，打印前20命中地址+总命中数
& .\experimental\NativeReadOnlyProbe\bin\Debug\net10.0-windows\NativeReadOnlyProbe.exe <pid> --scan-utf16 "一个童谣故事"
# int32 值模式：仅扫描 MEM_PRIVATE 可写区域，打印前20候选地址+候选总数（只读，不写目标）
& .\experimental\NativeReadOnlyProbe\bin\Debug\net10.0-windows\NativeReadOnlyProbe.exe <pid> --scan-int32 450
# 运行时成对重定位（私有可写区；金币 Smi 与最近步数 Smi 配对）
& .\experimental\NativeReadOnlyProbe\bin\Debug\net10.0-windows\NativeReadOnlyProbe.exe <rendererPid> --locate-pair 78701 44805 --no-modules
# 3次真实重载定位验证（自动启动 Sana→Continue→File24→Load→找 renderer→locate→关进程）
powershell -NoProfile -ExecutionPolicy Bypass -File .\experimental\NativeReadOnlyProbe\scripts\Test-LocatePair.ps1 -Rounds 3
```

**NW.js / RPG Maker MV 提示（2026-12-16 实测）**：游戏状态 JS 在 renderer 子进程，不在主进程；数值常为 32 位 V8 Smi = `value << 1`。例如第24号存档 `_gold=78701` 在 renderer 中命中 `int32 157402`（0xBDF4010），裸 `78701` 为 0 命中；`_steps=44805 → 89610` 命中包含相邻地址 0xBDF404C。扫描时应同时尝试 `value` 与 `value << 1`，不能把 raw int32 0 命中当成“没有值”。

退出码：0 已只读打开并检查，2 参数错误，3 OpenProcess 失败。句柄在 finally 中关闭。
