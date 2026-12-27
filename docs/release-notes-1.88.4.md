# GTBox 1.88.4 更新说明（Round146；本地构建，未 push/未 Release）

## G1：OwnedJob句柄升级为SafeHandle
- `OwnedJob`内部改为`SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid`（ReleaseHandle=CloseHandle；Dispose/终结器只关闭一次；P/Invoke自动AddRef/Release）；KILL_ON_JOB_CLOSE清自有树语义不变；既有10条G1 Job断言保持通过。
- 仅内部安全加固，不改任何产品路径/UI；仍无挂起创建/入口闸门/真实DLL注入/原生桥；Debug selftest **1700/1700**；H release selftest见最终补记。报告`docs/evidence/round148-ownedjob-safehandle-2026-12-27.md`；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 11d6a5a8重建publish+setup成功；H安装`1.88.4+11d6a5a8f48870ab0e14958904e56dd0948e6801`；H release selftest **1699/1699 PASS**；Debug selftest **1700/1700**；H/镜像dist同步为1.88.4；未push/Release/签名。
