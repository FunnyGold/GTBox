# Round156 证据（注入主线，T5-B 门槛①配套）：独立许可与第三方声明 + 构建输入说明（1.88.96，无产品改动）

日期：2026-12-30 18:2x（Asia/Shanghai）
轮次：Round 156（Round155 推送后首轮；非推送节点，下一节点 Round165）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计参考：`G:\AI\DeepSeek\gtbox-audit-20261224\r297-t5c-cleanroom-integrity`（Round154 静态审计）
产品：保持 **1.88.96**（`4a970c4f…`，无代码改动）；H `1.88.96+4a970c4f…`
性质：**注入主线（T5-B 门槛①配套文档）**；只读资料整理，**未启动游戏、未注入、未触碰 APPDATA/样本**。

## 1. 交付
- 新增 `docs/T5-Godot原生桥-许可与第三方声明-2026-12-30.md`：范围（实验 src/Python/out 三二进制，不接入默认构建/发布）；自有许可（仓库根 `LICENSE` 为 MIT，Copyright (c) 2026 FunnyGold；实验文件随仓库 MIT）；第三方（无 MinHook/mHook/Detours/Textractor/Frida/PolyHook/EasyHook/subhook/hde64 等代码/二进制；include 仅系统/标准头+自有 shm_ring.h；构建工具链 llvm-mingw 未打包）；实验二进制哈希与分发边界（仅实验目录 git 跟踪，csproj 无引用，dist 无实验二进制，产品仅帮助文字/注释提及）；数据与测试素材（`【中】汉化测试文本：` 合成测试译文、非用户数据、真机用户数据先快照后还原整树哈希、Round151 事故硬规则）；使用边界（单机离线自有游戏、四桶 fail-closed、显式 opt-in、默认关闭、失败回退）。
- 构建输入说明：`experimental/godot_bridge/build.ps1` 参数（Toolchain 默认 llvm-mingw 路径、OutDir；编译 `x86_64-w64-mingw32-clang++`，flags `-std=c++17 -O2 -Wall -Wextra -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0601 -static -Wl,-s`；产物 DLL/injector/host_stub）；源哈希与产物哈希引用 Round154 审计。

## 2. 未完成（门槛①②）
- bit-for-bit 构建复现仍未重跑（本声明引用现有哈希与 build 输入，不声称复现）；许可/第三方声明已独立成文，但未随产品分发/未做法律审查（非法律意见）；资源嵌入/完整性校验方案仍未设计实现（若产品化需先完成门槛②）。
- 边界与全局一致：不改变默认 `godotscript`；无 Release/tag/签名；未 push。

## 3. 门禁与状态
- 产品保持 1.88.96（`4a970c4f…`）；H `1.88.96+4a970c4f…`；Debug1797/H1796 沿用（无代码改动）；E dist 1.88.92–1.88.96；G/E 同步 clean（本轮 docs 提交后 G/E 同一提交）；远端 main `137b27b636cc738abb9a98f88af9cb6d2fe49ea6`（Round155 推送）；本地/E 领先 **2**（推送记录 `0230a810` + 本轮 docs，下一节点 Round165）。
- 下一步（Round157+）：T5-C 余项——pone `--run-project` 复测；`--map-file` 运行中热更新/坏 map/强杀超时审计（先快照、还原校验整树哈希后再删 work）；bit-for-bit 构建复现场景；T5-D 文本覆盖、T5-E 字体 hook。
