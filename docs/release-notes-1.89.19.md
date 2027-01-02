# GTBox 1.89.19 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**M4-2 G1 产品接线（默认 OFF；`GTBOX_RGSS_G1=1` + `GTBOX_RGSS_INJECT=1` 才启用 G1 命名管道会话）**。OFF 时完全保持现有 Stage1 远程线程 HMAC 行为；G1 ON 时仅“修改”页按钮（D8：移速 2×/4× + restore_all，不暴露 1×）与状态读回走 G1，实时地图/传送按 D17 禁用并提示。

## 变更（1.89.19）
- **Core 审计扩展（D16）**：`RgssAudit.BuildLine/Write/WriteTo` 增加可选 `transport`（默认仍 `remote-thread-hmac-sha256`）、`seq`、`code`、`ok` 字段（仅 G1 行携带）；新增 `GTBox.Core.Injection.RgssAuditG1Sink : IRgssG1AuditSink`，把 `g1_attach/ping/capabilities/action/state/stop/fail` 映射为 `attach/ping/capabilities/action/state/stop/fail` 写入 `bridge-audit.jsonl`（`transport=g1-named-pipe`；只记 sid/seq/action/code/ok/stateDigest/probeVersion/pid/note；不写 key/HMAC/nonce/payload/状态原文/地图名）。
- **App 新增 `RgssG1Client`（M4-2）**：
  - `RgssG1Mode`：`GTBOX_RGSS_G1` 仅精确 `"1"` 启用（默认 OFF；首次读取后不热切换）。
  - 仅 WOW64 且目标模块含 `RGSS300.dll`/`RGSS301.dll`（D13）时启用；远程 LoadLibraryW 加载产品探针（9 导出，未改资产 239,616B sha `2caca193…`）；调用 `GTBoxRgssG1IsStub` 必须为 0（D12）。
  - 构建 1092B `G1InitV2` 配置（magic `0x31475447`、Version=2、PipeName、Sid16、Key32、StatePath≤255、Flags=0）；远程 `GTBoxRgssG1InitV2` 与宿主 `BridgeOutboundPipeServer` accept 并行 → ping → capabilities → `RgssG1CommandChannel` Ready。
  - 动作映射（D8）：`gold_add_10000`/`toggle_god`/`toggle_wall`/`toggle_no_encounter`/`restore_all`/`speed_set:2|4`；`speed_set:1`、3、未知动作拒绝（G1 模式覆盖层隐藏“移速 1×”按钮，由“全部恢复默认”复位）。
  - **D14 回退策略**（结合探针 `G1ModeUsed` 锁与实验断言“G1 使用后 AuthInit=-2019”）：只有 `G1InitV2` 未被调用（本地预检/注入/管道/IsStub 失败）或探针在写任何 G1 状态前拒绝配置（`-2100`）时才算 G1 未建立 → 允许 legacy 回退（新 AuthInit 会话密钥）并写 `g1_fallback`；其余任何返回码（-2103/-2104/-2105/-2106/-2110/-2111/-2112 等）或已建立后的首 ping/能力失败 → 不自动回退（不双发），诚实失败并提示重启取消 `GTBOX_RGSS_G1`；`unknown` 阻断变更直至 `state_read` 成功；`busy/timeout_not_started` 不置 Unknown、可显式重试、不自动重试。
  - **D15 释放**：`GTBoxRgssG1Stop`（有界 6s，失败记 `g1_stop_fail`）→ `GTBoxRgssDisable`（2s；ok 记 `disable`，失败记 `disable_fail`，transport=g1-named-pipe）→ 清托管 key/句柄/释放通道（`g1_stop` 审计）；不远程 FreeLibrary。
- **`NativeHostWindow` 接线**：G1 分支在原有首帧 15s 等待/亮度稳定检查之后、legacy 注入之前；自带 30s 注入后稳定性看门狗（连续 5 次近黑→`watchdog_abort`+Stop→Disable 回滚）；修改器按钮/状态回读走 G1 固定命令与 `state_read`；`PollRgssMap`/传送在 G1 下返回“G1 灰度模式暂不支持实时地图/传送（需切回默认 Stage1 并重启游戏）”（D17），不偷偷调用 legacy Eval；`OverlayDetails`/`OverlayCheatText` 显示 G1 transport 与 D17 边界；G1 会话失败后不自动回退，错误信息诚实提示。
- **`ConstructivistHostOverlayWindow`**：新增 `rgssG1` 参数（G1 模式隐藏“移速 1×”按钮、初始/等待文案标注 G1 灰度与 D17）。
- **`SelfTest.RgssG1Product`（新增 6 项）**：开关解析、G1InitV2 1092B 配置布局与 6 类越界拒绝、动作→固定命令映射（7 valid+5 rejected）、D14 回退策略表、G1 审计 sink 7 种 kind/transport/seq/code/ok/无敏感字段 + legacy 行不变、G1 状态→RuntimeModifierState/StateDigest 同口径。Debug 隔离 selftest **1919/1919 PASS**（1.89.18 的 1913 + 6）。
- 版本 5 文件升 **1.89.19**（3 csproj + GTBox.iss + publish.ps1 默认版本）；探针资产未变（239,616B sha `2caca193…`）。

## 验证（构建后填写）
- PENDING

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14（不指向本地发布资产）。真实 Release 上传需用户明确授权并重跑 DryRun。
- 1.89.18 及更早已发布/安装记录中除 H 外不变；1.89.15/16/17/18 发布说明与产物未变。
- G1 为首版灰度：仅“修改”页固定命令 + 状态读回；地图页/传送禁用（D17）；不支持任意 Ruby/teleport/MapProbe；G1 失败后的进程内 legacy 回退受探针 `G1ModeUsed` 限制（见 D14 口径），请重启并取消 `GTBOX_RGSS_G1` 使用默认 Stage1。
- 默认 OFF 路径应保持与 1.89.18 一致（H 默认 OFF 回归见验证）。
