# Round144 证据（注入主线，T5-B）：安全评审清单 + 实验 Godot 原生桥当前二进制真机冒烟（1.88.93，无产品改动）

日期：2026-12-30 15:4x–16:0x（Asia/Shanghai）
轮次：Round 144（承接 Round143；非推送节点，**下一节点 Round145 推送**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r288-t5b-native-smoke`
产品：保持 **1.88.93**（`44c30c2e31e9f6e9f4016b20e2dbd6553c196dfe`，无代码改动）；H 安装 `1.88.93+44c30c2e31e9f6e9f4016b20e2dbd6553c196dfe`
性质：**注入主线（T5-B 安全评审）**：对 `experimental/godot_bridge` 自研原生桥做安全评审清单 + 当前二进制（DLL 567D88B6…/injector 6E58CCD4…，2026-12-22）在隔离副本上的真实 start→observe→safe-stop 冒烟；**不把实验二进制接入产品**。

## 1. 真机冒烟（pone.exe / Godot 4.6.0 x64 / suspended 注入；只操作隔离副本）
- 样本原目录 `E:\Other\Game\F95Zon\完结\ponedec-pinkie`（`pone.exe` 104,437,248B SHA-256 `5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8` + `pone.pck` 26,738,624B，2 文件/131,175,872B）→ 复制 `r288-t5b-native-smoke\work\pone\`；原样本未动（结束后 2 文件/131,175,872B、exe SHA 不变）。
- 命令：`python controller.py --game work\pone\pone.exe --state-dir work\state --game-args "--windowed --resolution 1024x576" --run-ms 9000`（实验 controller 自动 verify_bucket → injector `--suspended-inject --graceful-unload --control-file …`）。
- 结果（`controller-pone.out.txt`；exit **0**；14.5s）：
  - `starting: {"state":"running","bucket":"godot_4_6_0_x64","pid":43096,"hooks_installed":true,"skipped_reason":null,"injector_exit_code":null,"target_alive":true,"report_ready":false,…}`
  - `result: {"target_pid":43096,"module_base":"0x7FFAF9900000","translation_maps_configured":[],"ring_produced_captured":182,"ring_consumed_captured":182,"ring_produced_applied":0,"ring_consumed_applied":0,"ring_dropped_full":0,"map_reload_attempts":0,"map_reload_success":0,"alive_after_observe":true,"unload_worker_clean":true,"module_unloaded":true,"alive_after_unload":true}`
  - 状态目录文件：`capture.jsonl`（182 捕获事件）、`receipt.jsonl`、`injection.json`（report）、`injector.out.log`、`injector.err.log`、`stop.control`；evidence 保留 `controller-pone.out.txt`、`receipt.jsonl`。
  - 残留：`pone.exe`/`gtbox_inject64.exe` 进程列表均空；控制器退出后目标已结束（alive_after_unload=true 为卸载时目标仍存活，随后 controller 清理）。
- 防护：运行前快照真实 `C:\Users\Administrator\AppData\Roaming\Godot\app_userdata\Pone`，结束后恢复并哈希比对 `userRestoredSame=True`（`smoke-result.json`）；隔离副本/状态目录/快照删除；无残留进程。

## 2. T5-B 安全评审清单（针对实验 `experimental/godot_bridge`；产品接入前置门槛）
### 2.1 范围/合规
- 仅用户本机单机离线自有游戏；不涉及联机/竞技/反作弊/DRM/保护进程；不复制闭源/GPL；clean-room 自研（自研 injector/DLL/hook，无 MinHook/Detours/Textractor 等）；产物仅实验目录 `out/`，**不在产品/默认构建/发布**；不打包第三方；用户数据（项目/捕获）不联网/不上传。
### 2.2 注入与版本门
- 仅四精确桶（exe 名+文件/映像大小+SHA-256+入口字节）；未知哈希/入口 fail-closed（controller `verify_bucket` 先拒；bridge 对 exe 名+映像大小未知 fail-closed）。产品侧 `godotnative --check`（1.88.93）只读校验同四桶，不加载 DLL。
- 注入方式：pone/Mobhent/GoingFlat `--suspended-inject`（CREATE_SUSPENDED→LoadLibrary→hooks_installed→Resume）；Justan 4.7.0 `--early-inject`（suspended 远程线程等待超时）；无进程注入以外的持久化改动；不改 exe/pck/存档。
### 2.3 内存改写/生命周期安全
- 入口改写 14–19B（`FF 25 00 00 00 00 <addr64>`+NOP 或等价搬迁），独立 RWX 跳板；仅安装已校验入口；DLL 桶常量与 injector verify 一致性需在 C# 控制面接线下保持单一真值。
- 文本回填：仅预装映射命中（raw 精确）→ 构造独立 Godot `String`（CowData refcount/capacity/size）+ 每槽复用 pinned 缓冲（旧缓冲 retired，上限 1024；M13 已修饱和泄漏）；只挂 Label/RichTextLabel 文本入口，不做内存扫描/任意地址写。
- 卸载：等 `g_in_hook` 归零→挂起其它线程→恢复原入口字节+Flush→恢复线程→FreeLibrary（停止世界实验级，**未产品 SLA**）；M6/M7/M13 证据 `module_unloaded/alive_after_unload/unload_worker_clean` 均真；本轮 pone 冒烟同样全部 true。
### 2.4 异常/强杀与恢复（M8/M13 证据 + 本轮复核）
- 强杀 controller（Python）→ injector/目标继续、无报告；可写 `state_dir/stop.control` 让存活 injector 安全卸载（M8 实测恢复）。
- 强杀 injector → 目标与 DLL 残留、无报告，controller health `state=failed,target_alive=true`；不得自动伪造 clean，必须提示用户终止/重建目标；无自动远程注入清理（未实现）。
- 坏 map/热重载：坏 UTF-8/缺 `=>`/重复 key/超限/空/缺失→拒绝并保留旧表（M13 10 类畸形矩阵 errors 计数）；热更新有界；重试/恢复不崩溃。
- 超时/失败：controller `stop()` 超时抛 BridgeError（可带 report）；状态语义 `not_started/running/degraded/stopped_clean/failed`；退出码 0/1；产品接入必须原样暴露失败/降级、不把 0 命中当失败也不伪造成功。
### 2.5 数据/隐私/清理
- 仅读取项目 JSON，生成 map 到宿主状态目录；捕获文本（capture.jsonl）含游戏原文（可能剧透/隐私）——只写隔离 state_dir，不联网/不上传；产品接入默认不留存/需用户知情，清理策略明确。
- 仅操作用户显式指定的隔离副本/审计副本；不复制 H/真实存档；本轮真实 Godot 用户数据快照→还原 same；原样本未动。
### 2.6 产品化前置门槛（未满足前不得默认启用）
1. 二进制来源/构建可复现（build.ps1 工具链/编译参数/哈希清单）+ clean-room/许可声明；2. 资源嵌入/版本管理/完整性校验（DLL/injector 与桶常量单一真值）；3. 显式 opt-in（默认关闭）、未知 fail-closed、回退 `godotscript`/覆盖包/OCR；4. C# 会话控制面（start/health/stop/receipt/超时/强杀提示）与 `project→map`/两阶段编排；5. 安全评审复核（含停止世界卸载 FPS/长稳、Justan early 竞态、强杀恢复、反病毒误报评估）；6. 隔离副本/清理/用户数据还原与真机验收矩阵。
### 2.7 残余风险（当前）
- 停止世界卸载无产品级 SLA/FPS 长稳；早期注入仅 Justan 且竞态未完全消除；injector 被强杀无法自动清理；仅 Windows x64、四精确桶；无字体 hook/RichText 覆盖不全/raw 精确/Label/64 槽/127B-255B；无 HMAC/IPC token（仅本地共享内存）；capture 数据留存需治理；实验未入产品故不计用户 UI 作弊验收。

## 3. 结论
- **T5-B 评审结论**：实验原生桥在“显式、隔离、四精确桶、安全卸载”的受控审计条件下通过当前二进制冒烟与既有 M3–M14 证据；**不批准默认/产品化启用**，需先满足 §2.6 六项门槛。产品保持 1.88.93 的 `godotnative --check` 只读校验（安全、无注入）；本轮无产品代码改动。
- 下一步 Round145：**推送节点**（G/E clean/ff 同步/ls-remote；仅从 E push origin main；不 Release/tag/签名；记录远端 SHA/范围/文档同步）；Round146 起按门槛推进 T5-C（C# 会话控制面/资源嵌入设计）。

## 4. 门禁与状态
- 产品保持 **1.88.93**（`44c30c2e…`，无代码改动）；H `1.88.93+44c30c2e…`；Debug **1792/1792**、H **1791/1791** 复用 Round143。
- E dist **1.88.89–1.88.93**；G/E 提交同步后 clean；未 push（远端 main `57380a42…`；提交后领先 **18** 提交；**下一节点 Round145 推送**）；无残留进程；共享任务无 in_progress。
- 文档：本证据、`计划-T5-Godot原生桥-2026-12-30.md` §8；README/交接/目标 §5.65/路线图/P0/主计划 §59。
