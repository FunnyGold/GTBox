# GTBox 1.87.98 更新说明（Round135；本地构建，未 push/未 Release）

## G1：自有 Windows Job Object 所有权（纯合成地基，未原生注入）
- 新增`OwnedJob`（CreateJobObjectW+SetInformationJobObject KILL_ON_JOB_CLOSE、Assign、IsProcessInJob、Terminate只针对本Job、Dispose关闭清自有树）与`OwnedChildProcess`（启动→绑定Job→OwnedProcessIdentity捕获；构造失败只清自有Process）；非Windows/失败明确不误杀。
- `SelfTest.G1OwnedJob.cs`新增10条断言（自有cmd子进程Job内、身份匹配/不匹配、当前进程不受影响、Terminate/Dispose杀自有树、Dispose幂等、释放后Assign拒绝、无效启动失败不抛）；Debug selftest **1686/1686**；H release selftest预期见最终补记。仍无DLL注入/原生桥/真实引擎/UI接线/管道子进程绑定，G1未完成；报告`docs/evidence/g1-owned-job-2026-12-27.md`。
## G0/G5 只读triage（文档）
- 温柔妹妹首次triage：Godot4.6.3线索、403MB exe嵌入PCK约298MB(flags2)、APK269MB、官中线索、未运行未GTBox解析；其他新游戏矩阵与G7字体优先建议见`docs/evidence/new-games-r134-triage-2026-12-27.md`。未改原件/真实H数据；未push/签名。

## 最终门禁/安装补记
- 从干净HEAD 023373af重建publish+setup成功；H安装`1.87.98+023373af00e13b49fd473b0f79ae641fce9d2ac6`；H release selftest **1685/1685 PASS**；Debug selftest **1686/1686**（1676+10）；H/镜像dist同步为1.87.98；未push/Release/签名。
