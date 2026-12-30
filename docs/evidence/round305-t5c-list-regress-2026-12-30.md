# Round166 证据：H 1.88.96 `godotnative --list` 只读回归（无产品改动；未启动游戏/未碰 APPDATA）

日期：2026-12-30 19:0x；审计 `r305-t5c-list-regress/list.out.txt`；Round165 推送后首轮（下一节点 Round175）。
- `H:\Game\Other\GTBox\gtbox-cli.exe godotnative --list` → **exit0**，19 行，列出四精确桶（首两行 `Godot 原生桥已知精确版本桶（只读）：`、`godot_4_6_0_x64 sample=pone.exe (Godot 4.6.0) file=104437248 image=0x64f9000 early=no`）；只读不启动/不注入/不写盘。
- 状态：G HEAD `979d8a82` clean；H `1.88.96+4a970c4f2dc79a775b4c367ae0ba79194e73b81c`；远端 main `ff9b5766…`（Round165 推送）；E dist 1.88.92–1.88.96；未 push（本轮 docs 提交后领先 2，下一节点 Round175）；无残留/无 in_progress。
