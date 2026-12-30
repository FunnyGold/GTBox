# Round220 证据：用户授权许可变更 MIT → MITNC-1.0（GitHub main 27050d81）

日期：2026-12-30 23:0x；性质：用户直接请求（“能把 GitHub 上的 MIT 换成 MITNC-1.0 吗？能的话你就换”）；非注入/非作弊；未启动游戏/未碰 APPDATA。
- 依据官方 [the-shop/mitnc v1.0 LICENSE](https://github.com/the-shop/mitnc/blob/v1.0/LICENSE)（tag v1.0，commit `5230ebdd…`）逐字复制，仅保留 `Copyright (c) 2026 FunnyGold`；`SPDX-License-Identifier: LicenseRef-MITNC-1.0`。MITNC-1.0 = MIT + NO CLAUDE License（source-available，排除 Anthropic, PBC 及其关联方/代理；保留 TDM 权；非 OSI 开源）。
- 更新提交 `27050d81`：`LICENSE`（5,169B，SHA-256 `8F113FAFF00DC5C28714F23319DF81FB8E33B89F34D72EC0F653604C294F6490`）、README（简介/徽章/许可段/底部 License 段）、`THIRD-PARTY-NOTICES.md`、`docs/legal/third-party-notices.md`、`docs/T5-Godot原生桥-许可与第三方声明-2026-12-30.md`、`docs/README-rewrite-draft-2026-12-25.md`；第三方组件表 MIT/LGPL 未改。
- 已同步 E 并从 E 推送 GitHub：`44d703ab..27050d81 main -> main`；远端 main=`27050d8118cafb636347882e7afd86eaf8b9969f`。
- GitHub `/repos/FunnyGold/GTBox/license` 现返回 `name=Other, key=other, spdx_id=NOASSERTION`（不再显示 MIT；因 MITNC-1.0 非 GitHub 内置标准许可，侧栏显示 Other/View license，文件原文为 MITNC-1.0）；`raw.githubusercontent.com/.../main/LICENSE` 首行 `MIT + NO CLAUDE License (MITNC-1.0)`、版权 `Copyright (c) 2026 FunnyGold`。
- README 注明：许可自本次变更起适用于新提交/新版本；此前 tag/Release 仍按当时随附的 MIT 许可。未 Release/tag/签名。
- 状态：G/E HEAD `27050d81` clean；远端 main 同步（领先 0）；H 仍 `1.88.97+0aca8882…`；E dist 1.88.93–1.88.97；无残留/无 in_progress；下一次常规推送节点 **Round225**。
