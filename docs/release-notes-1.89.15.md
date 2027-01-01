# GTBox 1.89.15 发布说明（2027-01-02，草稿/待打包安装）

## 修复

- **悬浮层“地图”页传送不再假成功**：`TeleportRgssMapAsync` 在注入桥 `Eval` 返回 0 后，轮询 `ReadRgssModifierStateAsync()`（最多 10×250ms）核对真实 `PlayerX/PlayerY`；仅当 `Ok=true` 且玩家到达目标坐标时显示原“已通过 RGSS 注入传送”；否则提示“RGSS 注入已执行，但未观察到玩家到达 (x,y)（当前 X…, Y…；可能在对话/事件中），请结束对话后再试”。
- 适用边界：sayoko 自由地图传送成功路径保持不变；rux 开场对话/事件占用、HeNTeRia Skip Intro 事件地图等无法迁移的场景不再误报成功。
- 仅宿主逻辑改动；未改 RGSS 探针/HMAC/协议/脚本安装分支；新增 3 项传送校验 selftest。

## 验证（发布前）

- Debug 构建 0 错误；隔离 selftest **1814/1814 PASS**（r510）。
- Debug 构建真实 GTBox UI：sayoko X/Y=8/7 → 原成功 Toast + live-map (1,0)→(8,7)（r511）；rux X/Y=10/5 → 3.0s 捕获新失败提示、玩家仍 (20,9)（r513）。

## 状态与边界

- 本版本打包/安装 H 尚未完成（H 仍 1.89.14）；完成安装后需在 H 1.89.15 上复核 sayoko 成功保持、rux/HeNTeRia 失败提示与 8 按钮回归。
- 未创建 GitHub Release/tag、未签名；相关发布上传需单独授权。
