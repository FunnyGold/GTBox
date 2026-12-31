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
- 发布：`publish.ps1 -Version 1.89.5` exit0，commit `8b5586bbe36c8b5ead38ad54ee91b96d8cd00d1d`（sourceTreeClean=True）；zip `dist\GTBox-1.89.5-win-x64.zip` **112,904,244B** SHA-256 `DA98AB1042590F4F448DCD87E6EA518AAF2B2F2DAC670F5B0BC8865B182B08C0`；`build_setup.ps1` exit0，`dist\GTBox-1.89.5-Setup.exe` **100,629,424B** SHA-256 `2FAD002B55BD77243DA5BADB52C8D71EB536222695ED4B44955587E84D3D7FFC`。
- H：静默安装 exit0，`1.89.5+8b5586bb…`；H 自测 **1801/1801**（含 `TestRgssAuditRobustness` 两条新断言 PASS）；H GTBox.exe 74,700,377B SHA-256 `E811EAB0…043B`，build-info sourceTreeClean=true。
- 真机 `r401` H1.89.5 sayoko WaitSec70 正常关闭冒烟（非作弊 UI）：runner_exit0；PID27988；日志 INFO 探针附加 HMAC 会话 `f0829996a645608f` → 等待期宿主关闭/游戏退出 → `RGSS 探针软禁用跳过` 无 WARN；`bridge-audit.jsonl` 480B 2 行：`attach`(auto:attach,pid27988,probeVersion0550fe354f4b)→`disable_skip`(auto:dispose,target_exited)；无 action（WaitSec70 未进入 Ruby 执行）；APPDATA 未触碰/无残留。
- **边界**：4MB 轮转通过预置 4MB 文件 + `WriteTo` 隔离目录等价触达（非长期真实写满）；写失败仅覆盖 logs 路径为已存在文件的 I/O 失败，未覆盖磁盘满/权限拒绝全部 OS 错误；本轮无作弊 UI 按钮 action 验收（1.89.4 r397 已做）。完整证据见 `docs/evidence/round400-t2-rgss-audit-robustness-1.89.5-2026-12-31.md`。

## 推送状态（Round305）
- 已随 Round305 从 E 镜像推送 GitHub main（`c4e1b2f6..04ce09e3`，12 提交；远端 main `04ce09e373076196eb1ef1eb4b272618de6ba10f`）；1.89.4/1.89.5 首次上 GitHub；未 Release/tag/签名。
