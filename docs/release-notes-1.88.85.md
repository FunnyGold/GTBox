# GTBox 1.88.85 发布说明（Round133，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**缺陷修复（T4-D 真机发现）**：复制/搬移游戏目录后，随目录带过来的 `.gtbproj` 内 `GameId` 仍是旧路径的 id；此前按新目录 id 加载却用旧 `GameId` 保存，写入目标落到 `data\projects\<旧id>.project.json`，被项目冲突保护判为“外部版本冲突”而拒绝保存（`xunity --sync/--import`、以及其它会保存项目的 CLI/GUI 流程都会受影响）。现改为：加载时若工程文件位于当前注册游戏根目录内且 `GameId` 不一致，按当前目录重绑；显式外部工程（游戏目录外）保持自己的 `GameId`。
产品提交：`da59ab17dbe4d520a6e2595b85df473e2385888a`（1.88.85）；H 安装 `1.88.85+da59ab17dbe4d520a6e2595b85df473e2385888a`。

## 变更（1.88.85）
- `src/GTBox.Core/Storage/Stores.cs`：`ApplyLoadedLease` 末尾调用 `RebindGameIdIfInsideGameRoot(gameId)`（仅当 `loaded.GameId != gameId`、当前 gameId 已注册根目录、`PathFor(gameId)` 位于该根目录内；重绑前记录日志；外部路径不改）。
- `src/GTBox.App/SelfTest.XUnity.cs`：新增回归断言 `[PASS] 项目 GameId 重绑：复制游戏目录后加载按当前目录重绑，保存成功且不误判外部冲突`（Debug **1786/1786**，H **1785/1785**）。
- 版本 1.88.85（六文件）。

## 验证
- 真机（`r277-t4d-unity-sync`，Bastion 工作副本，H 1.88.85 CLI，隔离 data/home）：`xunity --sync` 两次均 exit 0；项目 226→227→227（已译 20→22），导出 16→18 条；重启游戏 OCR 中剧情长句与 `v6d` 补译（`六丁版本`）均显示中文；两轮游戏 exit 0、无残留；原 `bastion-run` 未动。
- 证据：`docs/evidence/round277-t4d-unity-sync-2026-12-30.md`。
- 说明：本轮真机仅验证 CLI 路径；GUI 与 GameId 重绑同源逻辑由单元级回归覆盖，未单独做 GUI 真机复验。
