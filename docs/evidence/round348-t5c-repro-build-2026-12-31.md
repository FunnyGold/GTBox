# Round252 证据：native 实验二进制同工具链重编对比——仅 PE TimeDateStamp 2 字节不同，bit-for-bit 尚未达成

日期：2026-12-31 06:0x；轮次：Round252；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验二进制与源码未改；审计 `r348-t5c-repro-build`。

## 1. 目的
推进门槛①（bit-for-bit 构建复现）：用相同工具链（llvm-mingw clang 23.1.8）与相同 `experimental/godot_bridge/build.ps1`，在独立输出目录重新构建三产物，与仓库 `experimental/godot_bridge/out/` 当前产物逐 SHA-256 比较。

## 2. 结果
- 重编命令：`build.ps1 -OutDir r348-t5c-repro-build/out2`（PowerShell 7.7.1，exit0；日志 `rebuild.log`）。
- 大小：`gtbox_godot_bridge.dll` 27,648B、`gtbox_inject64.exe` 421,888B、`host_stub.exe` 9,216B，均与仓库产物一致。
- SHA-256 不一致：仓库 vs 重编：
  - DLL `E9E3B472…CD0F` vs `E974BCBA…AFC9`
  - injector `F1FC82C1…9C2E` vs `78563D96…90DE`
  - host_stub `AB087FC3…7479` vs `AE170C3C…B348`
- 逐字节差异：三产物 **各仅 2 个字节不同**（偏移 **128、129**）；无其它字节差异；PE offset 120，COFF `TimeDateStamp` 位于 128–131（仓库 DLL ts `1798665176` vs 重编 `1798668238`；injector `1798665181` vs `1798668242`；host_stub `1798665182` vs `1798668243`），PE checksum 双方均 0。
- 结论：当前源码/工具链下内容字节完全一致，差异仅来自 PE COFF 时间戳（编译时刻）；**尚不能 bit-for-bit 复现**，需在 `build.ps1` 链接阶段固定 PE 时间戳（例如 `-Wl,--no-insert-timestamp` 或等价确定性选项）后重复构建验证；确认后再更新 gate① 结论与发布声明。

## 3. 边界与下一步
- 本轮只比较同机同工具链两次构建；未做跨机器/跨工具链复现；未修改 build.ps1 与实验产物（当前仓库 out 与新 injector 哈希保持 Round242 核对值）。
- 下一步 Round253 可试点 `--no-insert-timestamp` 固定时间戳并验证两次重编 SHA 完全一致，然后决定是否正式修改 build.ps1/重编/更新声明哈希。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round255，记录提交领先8）。
