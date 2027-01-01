# Round382 证据：T2 传送后真实状态核对修复（宿主 `TeleportRgssMapAsync` 轮询 `ReadRgssModifierStateAsync`）——Debug 构建 0 错 + selftest 1814/1814

- 日期：2027-01-01
- 轮次：Round382（goal round 381 自动轮；审计 **r510**）
- 性质：**T2 注入主线产品代码修复（宿主地图页传送结果核对）**；未改探针/HMAC/协议/脚本分支；**H 仍 1.89.14+ff210578…（本修复尚未发布/安装到 H）**；真实 GTBox UI 复核留待下一产品版本轮。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r510-round382-teleport-verify`（manifest **51** 文件一致：修改源码副本、teleport-verify.patch、selftest-debug.log、构建输出、摘要）。

## 1. 背景（承接 Round377–381）

- r505/r508 sayoko 自由地图：Toast“已通过 RGSS 注入传送”与真实坐标 (1,0)→(8,7) 一致（通过）。
- r506/r509 rux、r507 HeNTeRia：`inject.Eval` 返回 0 即显示“已通过 RGSS 注入传送”，但 live-map/覆盖层玩家未迁移（边界/未通过）。
- Round381 设计（`docs/计划-T2-传送状态核对与M4边界-2027-01-01.md`）：Eval 0 只代表 Ruby 执行成功；必须核对真实 PlayerX/PlayerY 后才报成功。

## 2. 本轮产品代码改动（未提交到 H 发布）

- `src/GTBox.App/NativeHostWindow.xaml.cs`（+20/-2 行）：
  - `TeleportRgssMapAsync` 的注入分支：`inject.Eval(...)` 返回非 0 时仍 `RGSS 注入传送失败：<rc>`；
  - 返回 0 后不再直接报成功，改为最多 10 次轮询 `await ReadRgssModifierStateAsync()`（每次间隔 250ms）：
    - `IsTeleportReached(st, x, y)` 为真 → `(true, "已通过 RGSS 注入传送")`（成功文案保持不变）；
    - 否则返回 `(false, $"RGSS 注入已执行，但未观察到玩家到达 ({x},{y})（{where}；可能在对话/事件中），请结束对话后再试")`，`where` 为当前真实 `X {st.PlayerX}, Y {st.PlayerY}` 或“状态暂不可读”。
  - 新增 `internal static bool IsTeleportReached(RuntimeModifierState? st, int x, int y)`：要求 `x>=0 && y>=0 && st.Ok && st.PlayerX>=0 && st.PlayerY>=0 && st.PlayerX==x && st.PlayerY==y`（非负守卫防止 ParseState 缺失字段的 -1 与非法目标误判）。
  - 脚本/`_rgssInject is null` 分支保持不变；`reserve_transfer` 调用不变；不新增探针能力/不改 HMAC/协议。
- `src/GTBox.App/SelfTest.RgssMap.cs`（+13 行）：新增 `TestRgssTeleportReached()`，3 项 `Check`：
  1. `真实状态 Ok 且 PlayerX/Y 匹配才算到达`；
  2. `PlayerX/Y 任一不匹配不算到达`；
  3. `Ok=false/null/负坐标不算到达`。
- `src/GTBox.App/SelfTest.cs`（+1 行）：`TestRgssMapProbe();` 后调用 `TestRgssTeleportReached();`。

## 3. 构建与自测结果（隔离数据目录）

- **Debug 构建**（`dotnet build src/GTBox.App/GTBox.App.csproj -c Debug`）：**0 错误**（91 个既有警告）；首轮 60,776ms、修订后 24,806ms。
- **selftest**（Debug `GTBox.exe --selftest`，`GTBOX_DATA_DIR=…\r510\selftest-data*` 隔离）：
  - **首轮**：通过 **1813 / 1814，失败 1**——新增第 3 项 `Ok=false/null/负坐标不算到达` 失败，原因是 `IsTeleportReached(Ok=true, PlayerX=-1, PlayerY=-1, 目标 -1,-1)` 返回 true（ParseState 缺字段时 PlayerX/Y=-1）；已给 helper 增加 x/y 与 PlayerX/PlayerY 非负守卫。
  - **修订后**：**通过 1814 / 1814，全部通过（exitcode=0）**；日志确认：
    - `[PASS] T2 地图页传送：真实状态 Ok 且 PlayerX/Y 匹配才算到达 — ok`
    - `[PASS] T2 地图页传送：PlayerX/Y 任一不匹配不算到达 — ok`
    - `[PASS] T2 地图页传送：Ok=false/null/负坐标不算到达 — ok`
  - 原基线为 1811 项（新增 3 项后共 1814）；既有全量自测用例全部通过。
- 说明：selftest 日志来自 Debug 运行，中间含一次真实临时读写（`r510\selftest-data2`）；真实 `%APPDATA%\Godot` 未改；无残留进程。

## 4. 尚未完成（必须诚实记录）

- **H 未发布/未安装**：H 仍 `1.89.14+ff210578…`（app 74,707,298B / CLI 76,562,345B）；本修复尚未进入版本号/Release/dist/H，需要下一产品版本轮完成版本 bump、Release 构建、E dist、H 安装与 H selftest。
- **真实 GTBox UI 复核尚未执行**：需按 Round381 设计计划验证：
  - sayoko 自由地图 X/Y=8/7 → 仍 Toast“已通过 RGSS 注入传送”、live-map (1,0)→(8,7)；
  - rux 开场对话/事件占用 X/Y=10/5 → 新逻辑应显示“未观察到玩家到达 (10,5)（当前 X 20, Y 9…）”，而不是成功 Toast；
  - HeNTeRia Skip Intro X/Y=12/12 → 类似失败提示，玩家仍 (10,13)；
  - 失败路径不写脚本/不改文件/不影响 8 按钮修改器与桥会话；自由地图下再传成功。
- 尚未改 `bridge-audit`（传送仍不写 action/无 stateDigest）；`RgssInjectionClient` 软禁用边界、M4/Core、G1 命名管道、看门狗故障注入均未变（见 Round381 设计）。

## 5. 边界与清理

- 本轮只完成宿主逻辑修复 + 纯校验自测 + 全量 Debug selftest；**未在真实游戏上验证新提示/成功路径**，不能宣称修复已验收；H/真实游戏/APPDATA 未改。
- 未 Release/未签名；未改探针/资产；未改 `RgssModifier`/`RgssAudit`/`RgssInjectionClient`；传送成功文案保持；提交后 G/E 将领先远端（非推送节点，下一 Round385）。
- 清理：r510 内保留 selftest 隔离数据目录（排除在 manifest 外）供追溯；无残留 GTBox/Game 进程；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55。
