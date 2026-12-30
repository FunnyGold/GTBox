# Round253 证据：固定 PE 时间戳后同工具链 bit-for-bit 构建复现达成（三产物 SHA-256 完全一致）

日期：2026-12-31 06:1x；轮次：Round253；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验构建脚本/产物更新；审计 `r349-t5c-repro-timestamp`。

## 1. 试验与正式修改
- Round252 发现同 llvm-mingw 重编三产物仅 PE COFF `TimeDateStamp` 字节不同。
- Round253 先手动在 `-std=c++17 -O2 -Wall -Wextra -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0601 -static -Wl,-s` 基础上增加 `-Wl,--no-insert-timestamp`，独立构建两份 `outA`/`outB`（clang 23.1.8，PowerShell 7.7.1）；三产物在两次构建间 SHA-256 **完全一致**。
- 正式修改 `experimental/godot_bridge/build.ps1`：`$common` 增加 `'-Wl,--no-insert-timestamp'`（并保持 UTF-8 BOM）；运行正式 `build.ps1` 重建 `experimental/godot_bridge/out/`（exit0，日志 `official-rebuild.log`）。
- 正式 `out/` 三产物 SHA-256 与 `outA`、`outB` **逐一完全一致**（bit-for-bit，同机/同工具链）：
  - `gtbox_godot_bridge.dll` 27,648B **`8BBDF214460DB41CA335F8ACA00FD421BF46058179B1AD8D0FA45BB5B717954D`**
  - `gtbox_inject64.exe` 421,888B **`E98D542AB82F511C9184C1A3366EE6DEBBB0D885B546211826A9CFD7C91F99AD`**
  - `host_stub.exe` 9,216B **`E8900DB46C010317374B7D7EFAFF56DA1958ECCFFD8D3356FADBA6AC365E535E`**
- 与 Round252 `r348/out2` 同源码构建逐字节比较：三产物 **仅偏移 128–131（PE TimeDateStamp 4 字节）不同**，其余字节完全一致；即固定时间戳未改变代码行为。
- 只读校验：`gtboxnative --check --game "E:\\Other\\Game\\F95Zon\\完结\\Going Flat\\GoingFlat.exe"` → exit0 `已知精确桶 godot_4_4_1_goingflat_x64 校验通过`（`check-goingflat.txt`；仅只读，未注入/未启动/未改）。
- 更新 `docs/T5-Godot原生桥-许可与第三方声明-2026-12-30.md` 与 `docs/计划-T5-Godot原生桥-2026-12-30.md` §2 的当前二进制哈希；旧哈希保留为历史。

## 2. 结论与边界
- 门槛①（bit-for-bit 构建复现）在 **同机器、同 llvm-mingw 工具链、同脚本** 条件下已达成：两次独立构建 + 正式 out 三产物 SHA-256 完全一致。
- 仍未验证跨机器、跨工具链复现；未对更新后的三产物重跑四桶真机（相对 r348 仅时间戳 4 字节不同，代码字节一致；Round242/243/251 行为测试基于相同代码字节的旧时间戳产物）。实验二进制仍仅实验目录 git 跟踪、不入产品/发布；产品/H 1.88.99 不嵌入，不需要重装 H。
- 非作弊 UI 验收；未升版、未 push（下一节点 Round255，记录提交领先9）。
