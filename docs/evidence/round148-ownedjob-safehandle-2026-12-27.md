# G1 OwnedJob SafeHandle 封装（2026-12-27，Round146）

- 起点H1.88.3/d97c85a1；本地版本1.88.4（未push/Release/签名；未改原件/真实H数据；未测魔女）。针对前几轮报告列出的“OwnedJob仍IntPtr非SafeHandle”风险做最小加固。
- `src/GTBox.Core/Injection/OwnedJob.cs`：内部新增`SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid`（保存CreateJobObjectW返回句柄；ReleaseHandle调用CloseHandle；Dispose/终结器安全且仅一次关闭；KILL_ON_JOB_CLOSE由OS在本Job最后一个句柄关闭时清理自有进程树）；`OwnedJob`改为持有readonly SafeJobHandle；P/Invoke SetInformationJobObject/AssignProcessToJobObject/TerminateJobObject/IsProcessInJob均改传SafeJobHandle（marshaler自动AddRef/Release，防P/Invoke期间被GC关闭）；`IsDisposed`检查 disposed标志或handle IsClosed/IsInvalid；Dispose只调用SafeHandle.Dispose；无IntPtr.CloseHandle双关。
- Lead修正创建后SetInformationJobObject误传原始h编译错误为传job._handle；Debug selftest **1700/1700 PASS**（既有10条G1 Job断言全部通过：OwnedChildProcess/Job内/身份/Terminate/Dispose/KILL_ON_JOB_CLOSE/释放后Assign拒绝/无效exe等）；H release selftest/构建见release notes。
- 未做：仍Process.Start→Assign存在微竞态，无挂起创建/入口闸门/真实注入/原生桥；SafeHandle不改变这些边界；未新增断言数量（沿用既有10条）；未实际压力GC终结测试（仅SafeHandle结构与行为 verifies）。
