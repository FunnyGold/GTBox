# Round154 证据（注入主线，T5-B 门槛①②静态核对）：Godot 原生桥 clean-room/哈希单一真值/产品未嵌入实验二进制（1.88.96，无产品改动）

日期：2026-12-30 18:0x（Asia/Shanghai）
轮次：Round 154（Round155 推送前最后一轮准备；非推送节点）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r297-t5c-cleanroom-integrity`（`audit.json`）
产品：保持 **1.88.96**（`4a970c4f2dc79a775b4c367ae0ba79194e73b81c`，无代码改动；H `1.88.96+4a970c4f…`）
性质：**注入主线（T5-B 门槛①②静态核对）**；仅只读扫描 git/文件/哈希，**不启动游戏、不注入、不触碰 APPDATA/样本**。

## 1. 实验二进制哈希（`experimental/godot_bridge/out`，与历史 M13/M14 一致、未改动）
| 文件 | 大小 | SHA-256 |
|---|---|---|
| `gtbox_godot_bridge.dll` | 27,648B | `567d88b6fc5f02f3007c28a43baac38649e65fa6130f42443fe3dd3f551ccc3f` |
| `gtbox_inject64.exe` | 421,888B | `6e58ccd49c90066d11c73d78e7386c7aa6e25a1c9858f610f8563474afb0c1d2` |
| `host_stub.exe` | 9,216B | `42d0b684c70bd045d05cebaa11e30a1f3577b26ee53544f64e1fc2be47f5f83c` |
- 源码哈希（`experimental/godot_bridge/src`）：`bridge.cpp` 46,226B `416ba30d…1eef`；`injector.cpp` 37,690B `cfdd2d0c…68e5`；`shm_ring.h` 3,909B `55d99031…a8`；`host_stub.cpp` 149B `ccf773ac…8a55`。

## 2. clean-room / 第三方 hook 库核对
- 在 `experimental/godot_bridge/src/*` 与产品 `src/GTBox.Core/Engines/GodotNative*.cs`、`CommandLine/GodotNative*.cs` 中扫描第三方 hook/注入库标记（minhook/mhook/detours/biblioteka/textractor/frida/polyhook/easyhook/subhook/hde64/x64dbg/cheatengine 等）：**0 命中**（`thirdPartyMarkers={}`）。
- 实验源码 `#include` 仅系统/标准头 + 自有头：`bridge.cpp`（cstdio/cstdlib/cstring/intrin.h/shm_ring.h/tlhelp32.h/windows.h/winternl.h）、`injector.cpp`（atomic/chrono/cstdio/cstdlib/cwchar/shm_ring.h/string/thread/tlhelp32.h/vector/windows.h）、`host_stub.cpp`（windows.h）、`shm_ring.h`（stdint.h/windows.h）。
- 根 `LICENSE` 文件存在；`experimental/godot_bridge/README.md` 明示 clean-room 自研原型、不复制商业/GPL 组件、实验代码不接入默认构建/发布；实验 `out/` 三二进制为 git 跟踪（仅实验目录，不在产品/安装包）。
- 说明：本轮为静态核对，不构成法律意见；许可/第三方声明文本形式化仍属门槛①待办。

## 3. 常量/桶单一真值核对
- 四精确桶 SHA-256 常量 `verify_bucket.py` 与产品 `GodotNativeBuckets.cs`：**4/4 一致**（`godot_4_4_1_goingflat_x64`、`godot_4_6_0_x64`、`godot_4_7_0_justan_x64`、`godot_4_7_2_mobhent_x64`）。
- `shm_ring.h`：`GTBOX_MAP_MAX=64`、`GTBOX_MAP_FROM_MAX=128`、`GTBOX_MAP_TO_MAX=256`；产品 `GodotNativeMap` `MaxEntries=64`、`MaxFromBytes=127`（FROM_MAX-1，含 NUL）、`MaxToBytes=255`（TO_MAX-1）——语义一致（Round147 差分 12 组 map 字节全等为运行期佐证）。

## 4. 产品未嵌入实验二进制核对
- `src/**/*.csproj` 无 `gtbox_inject64`/`gtbox_godot_bridge`/`host_stub` 引用（`csprojExperimentalRefs={}`）；发布目录 `dist/GTBox-1.88.96-win-x64` 递归扫描无上述三二进制（`distHasExperimentalBinaries=[]`）。
- 产品源码对 `gtbox_inject64`/`gtbox_godot_bridge` 的引用仅出现在 `GodotNativeCommand.cs` 的帮助/提示/参数示例文字与 `GodotNativeBuckets.cs`/`GodotNativeMap.cs` 的注释/tool 字符串；无文件嵌入/自动下载/路径硬编码复制；`--run`/`--run-project` 需显式 `--injector/--dll`。
- `src/` 下 git 跟踪的二进制仅既有 GTBox 组件（`GTBoxRgssProbe32.dll`、`GTBoxAgent32.dll`、`GtboxTmpCjkPoc2.dll`），非 Godot 实验桥二进制。

## 5. 结论与未完成（门槛①②）
- 已核对：clean-room 源码无第三方 hook 库标记、许可文件/README 声明存在；实验二进制哈希稳定且未进产品/csproj/dist；三处常量（桶 SHA、map 容量/字节上限）单一真值一致。
- 未完成：①**构建可复现性**未在本轮重跑 bit-for-bit 复现（仅确认现有产物哈希与历史记录一致；`build.ps1` 存在）；①许可/第三方声明正式清单未落为独立文件；②**资源嵌入/完整性**方案（未来若产品化如何嵌入/校验实验二进制）尚未设计/实现；③显式 opt-in/默认关闭/回退已有；④C# 控制面/两阶段已做（Round146–151）；⑤安全复核需随启动等待/超时稳定性（GoingFlat 40.9s、M14 20s 超时史）继续；⑥隔离清理验收矩阵已有多次记录但脚本事故教训（Round151）需制度化。
- 边界：不改变产品默认/`godotscript`；不把实验二进制接入构建；无 Release/tag/签名；本轮未启动游戏、未写 APPDATA。

## 6. 门禁与状态
- 产品保持 **1.88.96**（`4a970c4f…`）；H `1.88.96+4a970c4f…`；Debug1797/H1796 沿用 Round150 门禁（本轮无代码改动）。
- G/E HEAD `5dc5268d`（本轮 docs 提交后更新）clean；E dist **1.88.92–1.88.96**；远端 main 仍 `ac791ef52fc494de86928e1472cc9d6482a33fcf`；本地/E 领先 **11**（本轮 docs 提交后）；**下一节点 Round155 推送**。
- 下一步 Round155（推送节点）：核对 G/E clean、ff 同步、ls-remote；仅从 E `git push origin main`；记录远端新 SHA/范围并同步 E；不 Release/tag/签名。推送后继续 T5-C 余项（热更新/坏 map/强杀超时、六项门槛、字体/文本覆盖）。
