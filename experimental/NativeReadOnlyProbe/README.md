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

退出码：0 已只读打开并检查，2 参数错误，3 OpenProcess 失败。句柄在 finally 中关闭。
