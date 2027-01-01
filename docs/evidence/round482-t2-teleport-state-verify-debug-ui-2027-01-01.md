# Round383 证据：传送状态核对修复的 Debug 构建真实 GTBox UI 复核（sayoko 成功保持；rux 明确失败提示）

- 日期：2027-01-01
- 轮次：Round383（goal round 382 自动轮；审计 **r511 / r512 / r513**）
- 性质：**T2 修复在 Debug 构建上的真实 GTBox UI 复核**（操作入口=GTBox 覆盖层“地图”页真实点击）；**H 未改，仍 1.89.14+ff210578…**；Debug exe（含 Round382 修复，版本字符串仍为 1.89.14，未发布/未安装）仅用于验证。
- 说明：runner 副本（audit 目录内，UTF-8 BOM）仅把 `$hExe` 指向 `G:\AI\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`；`GTBOX_DATA_DIR` 仍由 runner 指定到隔离目录并清理；原 H 安装、真实 APPDATA/GODOT 未动。

## 1. r511：sayoko 成功路径保持（Debug 构建）

- 审计 `r511-t2-rgss-sayoko-map-teleport-18915-debug`（manifest **40** 文件一致）。
- 操作入口：覆盖层“地图”标签 → 滚轮 4 次 → X/Y Edit 输入 **8 / 7** → 真实点击「传送到坐标」。
- 结果：host PID **50592**、game PID **72292**（创建 2027-01-01 23:37:35）、probe base **0x0E8B0000**、HMAC 会话 **`9c957f54bdc7b52f`**、legacy **-2013**；Toast/UIA **“已通过 RGSS 注入传送”**（成功文案不变）；live-map 玩家 **(1,0,d2)→(8,7,d2)**、`movedTo_8_7=true`；overlay UIA 地图文本“玩家：X 8, Y 7”；`hostTestExit=0`、`wmClose=true`、elapsed **174.86s**、无残留；无 `.cmd`、无 `Scripts.gtbox.rvdata2`。

## 2. r512：rux 旧成功 Toast 被抑制（Debug 构建，首次）

- 审计 `r512-t2-rgss-rux-map-teleport-18915-debug`（manifest **44** 文件一致）。
- 流程：真实按键进入 rux map3 → 30 次 ENTER 推进对话 → 覆盖层“地图”标签 → 滚轮 6 次 → X/Y Edit 输入 **10 / 5**（UIA 值读回 `10/5`）→ 真实点击「传送到坐标」；`wait_sec=230`。
- 结果：host PID **69380**、game PID **70524**（创建 2027-01-01 23:41:23）、probe base **0x0B6D0000**、HMAC 会话 **`3a0769344efef0e3`**、legacy **-2013**；**toastHits 不再包含“已通过 RGSS 注入传送”**（仅“传送到坐标”按钮与 footer）；live-map/覆盖层玩家仍 **(20,9,d8)**、`movedTo_10_5=false`；`hostTestExit=0`、`wmClose=true`、elapsed **255.24s**、无残留。
- 说明：新逻辑需等待状态轮询（约 2.5s+）后才显示失败提示；本轮脚本在点击后 1.0s 抓的 `toastSnap` 未捕获失败文案（`afterSnap` 亦无），故需 r513 时间线补验。

## 3. r513：rux 明确失败提示捕获（Debug 构建，时间线）

- 审计 `r513-t2-rgss-rux-map-teleport-18915-debug2`（manifest **48** 文件一致）。
- 与 r512 相同流程（wait_sec=240），点击后 1.5/3.0/4.5/6.0s 抓 UIA：
  - 1.5s：`[]`；
  - **3.0s：`['RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试']`**；
  - 4.5s：`[]`；6.0s：`[]`。
- 结果：host PID **71052**、game PID **75428**（创建 2027-01-01 23:48:07）、probe base **0x0E540000**、HMAC 会话 **`77f7e5bc07002d56`**、legacy **-2013**；X/Y Edit 值读回 **10/5**；live-map 玩家 before/after 均 **(20,9,d8)**、`movedTo_10_5=false`；覆盖层 UIA 地图文本“玩家：X 20, Y 9”；`hostTestExit=0`、`wmClose=true`、elapsed **264.2s**、无残留。
- 这证明 Round382 修复在真实 UI 下：成功路径保持原 Toast；未迁移路径不再显示成功 Toast，而是明确失败提示并给出当前真实坐标。

## 4. 边界与结论

- 本轮验证的是 **Debug 构建**（含修复）在真实 GTBox UI/注入桥上的行为；**尚未发布/安装 1.89.15 到 H**，H 仍为 1.89.14（修复不在 H 中）；下一步需版本 bump/Release/E dist/H 安装/H selftest。
- HeNTeRia 失败路径未用 Debug 构建复测（同一宿主代码路径与相同逻辑；按其 map221 Skip Intro 0/625 可通行+EV001 应同样显示失败提示，待 H 1.89.15 真机复核确认）；sayoko 成功路径已复核一次（r511）。
- 传送仍不写 `bridge-audit` action、无 stateDigest 签名；失败提示不写脚本/不改文件；8 按钮修改器/桥会话行为不受影响（既有 r498–r508 证据 + 全量 selftest 1814/1814）。
- 清理：`new-engines2/data|home|evidence/r433-*` 隔离目录已清理；rux/sayoko 副本缓存已移除，rux 原件最新写入 2026-12-21 13:23、sayoko 2026-12-29 01:47；无 `Scripts.gtbox.rvdata2`；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 未改产品代码（本轮无新提交代码改动，仅沿用 Round382 提交 f3dd6cd2 的修复）；未 Release/未签名；非推送节点（下一 Round385）。
