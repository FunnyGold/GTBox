# Round157 证据（注入主线，T5-C 计划）：热更新/坏 map/强杀/超时测试矩阵与数据保护规范（1.88.96，无产品改动）

日期：2026-12-30 18:3x
轮次：Round 157（Round155 推送后；非推送节点，下一节点 Round165）
性质：文档/计划（未启动游戏、未注入、未触碰 APPDATA、无代码改动）；产品保持 1.88.96（`4a970c4f…`）。
- 新增 `docs/计划-T5-C-热更新坏map强杀超时-2026-12-30.md`：§1 数据保护硬规则（快照置于 work 外/保留至校验；先还原并整树哈希 `userRestoredSame=true` 再删 work；残留进程0；单会话）；§2 坏 map 矩阵（重复key/65行/from128B/to256B/缺分隔/控制符/NUL/`=>`/`#`/非法UTF-8/缺失或空map，fail-closed 不伪造 clean）；§3 运行中热更新（观察窗口内原子替换 map，验证 reload attempts/success 与新译文 applied；Python 线程写入，遵守§1）；§4 强杀 A 杀宿主/B 杀 injector/C 杀目标（真实状态、不伪造 clean、清理副本）；§5 C# 超时/失败语义（ready-timeout 1/100ms、stop-timeout 100ms、坏项目触发 map_failed/map_empty）；§6 交付物与判定（失败如实记录，未实测不宣称通过）。
- 说明：本轮仅固化计划与规范，未执行这些新用例；已有实测为 Round146–151（四桶 `--run` clean、Justan/Mobhent/GoingFlat C# map applied>0、两阶段编排复用/launch 分支）。
- 状态：G/E clean（本轮 docs 提交后）；远端 main `137b27b636cc738abb9a98f88af9cb6d2fe49ea6`（Round155 推送）；下一节点 Round165；H `1.88.96+4a970c4f…`；E dist 1.88.92–1.88.96；无残留/无 in_progress。
