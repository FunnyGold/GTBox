# GTBox 1.88.35 更新说明（Round204；本地构建，未 push/未 Release）

## G1：OwnedJob 脱离语义基础（为 NativeEmbedSession 接线铺路）
- `OwnedJob.SetKillOnClose(bool)`：通过 `QueryInformationJobObject` 读取当前扩展限制，再 `SetInformationJobObject` 设置/清除 `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`；已释放 Job 抛 `ObjectDisposedException`，Win32 失败抛 `Win32Exception`。
- `OwnedChildProcess.DetachAndRelease(out error)`：先清除 `KILL_ON_JOB_CLOSE`，再关闭 Job/Process 句柄；**不等待、不杀**自有进程，成功即本对象已释放，游戏进程树可独立继续运行；若清除失败保留所有权并返回原因。
- 新增 2 条 G1 自测：
  1) `SetKillOnClose(false)` 后释放 Job 句柄，自有子进程仍存活（再显式 Kill 清理）；
  2) `DetachAndRelease` 后自有进程继续独立运行。
- Debug selftest **1737/1737 PASS**；H 1.88.35 安装/release selftest 见补记。
- 边界：本轮只有底座能力 + 合成自测，**`NativeEmbedSession`/`NativeHostWindow` 默认启动/嵌入路径未改**；不杀外部进程；未测真实“脱离窗口”UI；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。

## 最终门禁/安装补记
- 从干净HEAD ae22e13a重建publish+setup成功；H安装`1.88.35+ae22e13a26a8b889327b1f5348b85c5c8b48f3a4`；H release selftest **1736/1736 PASS**（含SetKillOnClose/DetachAndRelease断言；日志r204-g1-job-detach\h-selftest\logs\selftest-20261228-131914.log）；Debug selftest **1737/1737**；本地镜像/dist同步1.88.35；GitHub保持45d74f8f（新提交未push）；未Release/签名。
