# P2-5 B · 受控写入探针（首个写入实验）

> 用户 2026-12-16 已明确授权在 `E:\Other\Game` 内进行注入和此前未允许的测试，不需要再等批准。
> 本工具仍只做**单个 4 字节 V8 Smi 槽位**的事务式写入，用于验证 Sana v1.2 第24号存档的 `$gameParty._gold` 候选地址，并立即 Undo。不做 DLL 注入/内核驱动/anti-cheat/DRM。

## 安全流程

1. `OpenProcess` 申请 `QUERY_INFORMATION | VM_OPERATION | VM_READ | VM_WRITE`。
2. 读取目标地址 4 字节，必须等于 `expectedOldGameValue << 1`，否则拒绝写入（exit 4）。
3. `WriteProcessMemory` 写入 `newGameValue << 1`。
4. `ReadProcessMemory` 读回验证；失败或不一致尝试写回旧值并 exit 5。
5. 打印 `UndoHint`；用旧值/新值互换再次运行即为 Undo（单独再验证读回）。
6. `finally CloseHandle`。

## 用法（只对已加载第24号存档的、经重扫确认的地址使用）

```powershell
dotnet build experimental\NativeControlledWriteProbe\NativeControlledWriteProbe.csproj -c Debug --nologo
$probe = '.\experimental\NativeControlledWriteProbe\bin\Debug\net10.0-windows\NativeControlledWriteProbe.exe'
# gold: 78701 -> 78702 （Smi 157402 -> 157404）
& $probe <pid> <0xaddress> 78701 78702
# Undo: 78702 -> 78701
& $probe <pid> <0xaddress> 78702 78701
```

只读扫描仍使用 `NativeReadOnlyProbe.exe`；本工具不替代只读探针。
