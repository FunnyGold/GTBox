# Round394 证据：Round395 推送前最终核对（2027-01-02）

- G/E HEAD `8d23f312` clean、ff 同步；领先远端 10（本轮文档提交后 11）；远端 main `14461061a6bcf8d1f767629b1c8987c2ffd86b2a`。
- H 1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31（app 74,708,162B / CLI 76,562,345B）；E dist 1.89.11–1.89.15；Godot APPDATA 2026-12-30 17:55；无残留进程。
- 1.89.15 发布状态：本地 dist/Setup/zip 与 H 安装完成，H 验证矩阵齐（r516 selftest 1813/1813、r518 rux 失败提示、r519 sayoko 传送成功、r520 hent 旧成功消失、r522 8 按钮 8/8+ALL_MATCH）；**dist/gtbox-update.json 官方清单未更新、GitHub Release/tag/签名未做**（Release 上传需单独授权；release_github.py commit 参数须等于当前 HEAD，官方构建提交 1146ff12 已落后于文档 HEAD，需 release 轮按流程处理）。
- **下一轮 Round395 推送节点**：从 E 推送 GitHub main；推送后创建记录（留待 Round405）；随后 Round396 再处理 1.89.15 update 清单/Release（如需授权）。
