# GTBox 1.88.67 发布说明（Round100，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（T2 GTBox 嵌入路径 RGSS 注入稳定化：画面稳定等待 + 像素看门狗 + 中止回滚 + 落盘日志；真实 rux 嵌入验收）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105。

## 变更

### 1. 嵌入路径 RGSS 注入稳定化（`NativeHostWindow.InitRgssInjectionAsync`）
- 注入前：4s 后采样嵌入游戏窗口实际屏幕亮度（`CopyFromScreen`），连续 2 次 luma≥20（最多等 12s）才加载探针，避免在加载暗帧阶段注入。
- 注入后：30s 等待改为每秒采样 luma 的看门狗（替代固定 `Task.Delay(30000)`）；连续 3 次近黑（0≤luma<15）则中止后续 Ruby 执行并回滚释放客户端（探针已加载无法安全卸载；不写游戏文件、重启可恢复）。
- 落盘日志：新增 `LogRgss` 同时写 UI 与 `GTBox.Core.Log`（`logs\gtbox-*.log`），记录：注入开始、画面稳定检测值、探针附加成功/失败、30s 等待 luma、Ruby 结果、注入桥已加载。
- 探针临时文件 `ExtractProbeDll` 复用前校验长度+SHA-256，旧版/截断/篡改会覆盖。
- 测试工具 `tools/compat-new-engines2/run-host-test.ps1` 兼容新版「运行」→「运行方式弹窗（默认嵌入模式）」→「以所选方式运行」。

## 真实 rux 嵌入路径验收（H 1.88.67 + `GTBOX_RGSS_INJECT=1`，隔离 data/APPDATA，junction 指向真实游戏目录不复制文件）

- 宿主 GTBox PID 23028；游戏 `Game.exe` PID 46564；嵌入后宿主 1280×860，游戏子窗 `RGSS Player`「鲁克斯利亚遗迹1.4  —CT汉化」1096×822。
- 落盘 RGSS 日志：
  - `13:20:28` 注入桥开始；`13:20:29` 画面稳定检测 `luma=126.1 streak=2 waitMs=598`；`13:20:29` 探针已附加（RGSS300/301 双库探针）；`13:21:00` 30s 稳定等待完成 `luma=126.2`，开始执行 Ruby；`13:21:00` 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）。
- t10/22/36/52 采样：宿主 luma 141.83/141.79/141.77/141.77；游戏子窗 luma 126.49/126.64/126.60/126.52；OCR 读到「新的游戏 / 退出游戏」；**全程未黑屏**。
- 关闭：gameGoneMs=366 / hostGoneMs=368 / mainForegroundMs=368，无残留。
- 运行后 rux 完整清单与基线逐文件一致（1965 文件/518,701,725 字节，same=true）；未写 Scripts/Game.ini。
- 对比 H 1.88.66 + 探针 v3（固定 4s 注入）：同样亮屏（宿主 luma≈141.8，OCR 菜单），但无落盘 RGSS 行；1.88.67 补齐可观测性并加看门狗/回滚。

## 验证摘要

- Debug selftest：**1777/1777 PASS**。
- H 安装 `1.88.67+d7cd18bb0b375e7b2a4a7de1a95389c1e097d0f3`（GTBox/CLI 一致）；H release selftest **1776/1776 PASS**（`r243-t2-embed-rgss\h-selftest\logs\selftest-20261229-132449.log`）；H CLI bridge 烟测 PID 38548/`echo:h-r100`/exit0/297ms。
- E 镜像 dist 移除 1.88.62、保留 1.88.63–1.88.67 五版；G/E 已同步；未 push（Round100 非节点轮）。

## 边界

- 嵌入路径本轮只验证了 rux；sayoko/HeNTeRia 嵌入路径未复测；F8/实时地图真实交互与近黑看门狗触发路径未在真实黑屏上验证。
- 历史“偶发黑屏”不能由 1–2 次通过证明彻底消除；继续多轮/多样本验证。
- 探针仍未接入统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 仍为私有远程线程注入、无卸载；无 x64 RGSS。
- 未 Release、未签名、未推送（Round100 非节点轮；main 仍 `dd6ae963`）。
