# GTBox 1.87.99 更新说明（Round136；本地构建，未 push/未 Release）

## G1：跨进程合成桥夹具（OwnedChildProcess + Job + 命名管道 + 响应HMAC）
- 新增CLI `bridge-selftest`/`bridge-child`：父进程用OwnedChildProcess(Job)启动自身合成子进程，捕获OwnedProcessIdentity，读随机管道名，经BridgePipeClient发signed ping/capabilities/shutdown并验证响应HMAC；子进程只承载BridgePipeServer，shutdown后自行退出0；退出后身份不再匹配；Dispose幂等；异常只清理自有子进程。
- `gtbox-cli bridge-selftest` 实测 **9/9 PASS**；新增App selftest `SelfTest.G1BridgeChild` 调用同一夹具（真实拉起自身 `--cli bridge-child`），Debug selftest **1687/1687**；H release selftest见最终补记。**仍为纯合成夹具，无DLL注入/原生桥/真实引擎/UI接线**；报告`docs/evidence/g1-bridge-e2e-child-2026-12-27.md`。未push/未签名；未改原件/H数据。

## 最终门禁/安装补记
- 从干净HEAD 520422f2重建publish+setup成功；H安装`1.87.99+520422f23f3348402ec63f6c53ad884dbf742375`；H release selftest **1686/1686 PASS**；Debug selftest **1687/1687**；安装版`gtbox-cli.exe bridge-selftest`实测 **9/9 PASS**（无残留子进程）；H/镜像dist同步为1.87.99；未push/Release/签名。
