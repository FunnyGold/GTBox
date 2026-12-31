# GTBox 1.89.5 发布说明（Round303，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T2 Stage 1 宿主统一审计健壮性收口**——把 `RgssAudit` 写入抽为可指定日志目录的 `WriteTo`（生产仍固定 `AppPaths.LogsDir\bridge-audit.jsonl`），新增隔离自测覆盖 **4MB 轮转** 与 **写失败不抛出、不影响主流程**。不修改 RGSS 数据面/探针，不改 1.89.3–1.89.4 的软禁用/看门狗/审计语义。

## 变更（1.89.5）
- `src/GTBox.Core/Injection/RgssAudit.cs`：
  - 新增 `public static void WriteTo(string logsDir, ...)`；`Write(...)` 委托 `WriteTo(AppPaths.LogsDir, ...)`，生产路径与字段完全不变；
  - `WriteTo` 在指定目录创建/追加 `bridge-audit.jsonl`，`>=4MB` 轮转旧文件为 `.1`；任何 I/O/序列化异常仍吞掉。
- `src/GTBox.App/SelfTest.RgssProbe.cs` 新增 `TestRgssAuditRobustness`：
  - 预置 4MB 旧 `bridge-audit.jsonl` → `WriteTo` 后断言旧文件改名为 `.1` 且 4,194,304B、新文件仅 1 行且是本次 `rotate_probe`；
  - 把日志目录路径设为已存在文件 → `WriteTo` 不抛出、阻断文件保持不变；
  - 全部在 `AppPaths.DataDir/tmp/rgss-audit-selftest-<guid>` 隔离目录内进行并清理，不触碰真实 logs/审计。
- 版本六文件升 **1.89.5**；README 发布说明链接更新。

## 验证（源码提交前）
- Debug 构建 0 错误；Debug 自测 **1802/1802**（新增两条断言均 PASS）。
- 发布/H、真机验证结果待本轮后续填写。
