# 路线图重排核验记录（2026-12-21）

> 任务：`task-67`（子智能体 `roadmap-rebaseline-dev`）。范围：只写文档（新建 `docs\当前优先级-2026-12-21.md`；修改 `docs\功能路线图-2026-12-19.md`、`docs\交接-2026-12-17-停止工作快照.md`；新建本文件）。未改代码、工具、版本号、P0 验收文档；未 commit / push / Release / 签名；未触碰 H 真实用户数据。

## 一、只读核验（2026-12-21 01:35–01:50 Asia/Shanghai）

| 核对项 | 方式 | 实测结果 |
|---|---|---|
| 本地工作副本 HEAD | `git -C E:\Downloads\DeepSeek\GTBox rev-parse HEAD` / `log -3 --oneline` / `status --short` | `2e69b98d3437fe3be3dd4f409a6b16fec689d703`（1.87.18 热修复，说明中 `selftest1399`）；重排开始时工作树干净；前两提交 `4b37006`（1.87.17）、`ebb4d99`（1.87.16） |
| GitHub main 引用 | `git show-ref` / `git log -1 refs/remotes/github/main` | `d277c747f5d9c3ebbadbf2fea667466ae40cb4ee`，2026-12-21 01:04:02 +0800，说明与本地 2e69b98 同为 1.87.18 热修复；本机 `merge-base HEAD github/main` 为空（两份历史），H 产物绑定 d277c747 |
| H 安装版版本 | `Get-Item H:\Game\Other\GTBox\GTBox.exe).VersionInfo`；读取 `H:\Game\Other\GTBox\build-info.json` | FileVersion `1.87.18.0`；ProductVersion `1.87.18+d277c747f5d9c3ebbadbf2fea667466ae40cb4ee`；build-info：`version=1.87.18`、`sourceCommit=d277c747…`、`sourceTreeClean=true`、`configuration=Release`、`runtime=win-x64`、`builtAtUtc=2026-12-20T17:08:00Z` |
| H 安装版自测 | 读取 `H:\Game\Other\GTBox\selftest.log` 头部/尾部并统计 `[FAIL]` | 2026-12-21 01:14:58 起；末行“通过 1398 / 1398 全部通过”；`[FAIL]` 0 条。与文档中 Debug selftest 1399/1399 差 1 项，原因本子任务未查，只如实记录 |
| 发布产物 | 列出 `dist` 中名称含 1.87.1x | `GTBox-1.87.18-win-x64\`、`GTBox-1.87.18-win-x64.zip`（233,851,574 B）、`GTBox-1.87.18-Setup.exe`（211,674,113 B）存在 |
| Release v1.87.18 已公开 | lead 2026-12-21 01:25 交接；本机 git `refs/remotes/github/main` 与 H build-info 佐证 | 记录为“已公开”；**本子任务未联网访问 GitHub Release 页面/API 复核资产列表** |
| 目标重新激活 | lead 01:25 交接 + 任务 `task-67` | 记录为“已重新激活”；本子任务未直接读用户消息 |

## 二、文档证据核对

已逐份读取并交叉核对（相对仓库根）：

- `docs\release-notes-1.87.16.md`、`release-notes-1.87.17.md`、`release-notes-1.87.18.md`（尾部“待 Release/未推送”为 2026-12-20 时点；1.87.18 说明发布覆盖与验证数字）。
- `docs\evidence\hotfix-1.87.18-settings-restore.md`（根因/修复/UIA 85 元素、五节 21/48/12/13/9、Page5 107 元素、教训）。
- `docs\evidence\app-controls-1.87.17.md`（1.87.17 全软件 36px 审计、例外层级、统计口径与限制）。
- `docs\evidence\p0-h2-real-host-edge2-1.87.15.md`（已验证 authFailed 停发/8000 字符预算；未验证 rate_limited 429/并发/冷却/真实 Provider/MZ/旧宿主 stale 状态与 authFailed 提示）。
- `docs\evidence\p0-h2-real-host-edge-1.87.13.md`、`p0-h2-real-host-e2e-1.87.12.md`、`p0-h2-backend-1.87.6.md`、`p0-h2-host-1.87.7.md`（H2 核心证据与默认阈值）。
- `docs\evidence\quality-review-1.86-1.87-2026-12-20.md`（F-01..F-36 审查与后续修复对应；只将最新编码口径写入当前优先级）。
- `docs\evidence\feature-gap-internal-2026-12-19.md`、`feature-gap-product-2026-12-19.md`（仅为 1.85.36 时点缺口/诊断包/QA 证据；不当作现状）。
- `docs\evidence\p2-real-samples-godot-unity.md`、`p2-real-samples-mvmz-electron.md`（Unity XUnity 真机请求未观察到、Godot 画面 OCR 未验证、MV 关闭瞬间当前消息限制、MZ/Electron 覆盖层未验证）。
- `docs\evidence\ui-realclick-regression-r2-2026-12-20.md`（1.87.2 真实 UI 55/55：资产包/补丁包导入导出、暂停继续唯一计费）。
- `docs\功能路线图-2026-12-19.md`、`docs\优先级-2026-12-19-自研区域启动.md`、`docs\交接-2026-12-17-停止工作快照.md`（历史与 1.87.12–1.87.18 追加条目）。
- 共享任务板：`task-66`（release-ui-gate-dev）、`task-67`（本任务）、`task-68`（h2-edge3-dev）、`task-69`（lib-batch-dev）均 `in_progress`，其交付物截至本文写作时未回传；当前优先级文档据此写“进行中/待交付”，不预判结果。

## 三、本次改动文件

1. 新建 `docs\当前优先级-2026-12-21.md`：当前基线、1.87.16–1.87.18 发布状态与热修复教训、已完成不再列 P0 清单、P0-1/P0-2/P0-3/P1、不做项、已派 4 个子任务、维护约定。
2. 更新 `docs\功能路线图-2026-12-19.md`：在标题下/引用块前加显眼的 2026-12-21 当前优先级链接与历史快照声明；在“三、现在排定的优先级”加历史标注；更新 1.87.16/1.87.17 尾部发布状态；新增 1.87.18 紧急热修复条目。旧 85–88 等历史条目未删除。
3. 追加 `docs\交接-2026-12-17-停止工作快照.md`：文末新增“2026-12-21 01:25 接力交接（重排后当前口径）”，含公开基线/GitHub main/H 重装/本地 main、目标重新激活、新优先级、已派 4 个子任务、纪律提醒与文档入口；旧正文 1–166 行保留未改。
4. 新建 `docs\evidence\roadmap-rebaseline-2026-12-21.md`（本文件）。

## 四、未核验 / 局限

- 未联网查 GitHub Release 页面/API 的公开状态与资产，仅以 lead 交接 + 本机 git 引用 + H build-info 交叉佐证。
- 未重跑构建、selftest、真实 UIA 门禁或任何产品测试；不修改 `docs\P0真机验收-2026-12-16.md`（由主代理追加 12-21 记录）。
- 未目视/OCR 任何截图；UIA 数字均引自既有证据文档与 H 日志。
- H `selftest.log` 1398/1398 与 Debug 1399/1399 差 1 的原因未核实。
- 写入完成后仅做本地文本/结构/git diff 校验。

## 五、仍存漂移项 / 后续待办

- `docs\release-notes-1.87.16.md`、`release-notes-1.87.17.md` 尾部“待 Release/未发 Release”正文按任务范围未改（属历史发布说明），已在新当前优先级/路线图尾部/交接尾部声明以新口径为准。
- `docs\优先级-2026-12-19-自研区域启动.md` 原有 P0/P1/P2 与“尚未实现”等为历史快照，未改正文；依赖 README/使用说明/旧审计/旧状态索引等仍可能保留过期口径，属 P1 文档漂移低风险项，待后续清理。
- `docs\P0真机验收-2026-12-16.md` 的 2026-12-21 重排记录由主代理追加，本子任务未改。
- `task-66`（真实 UIA 冒烟）、`task-68`（H2 边缘 harness）、`task-69`（游戏库批量后端）结果未回传；P0-1/P0-2/P0-3 完成状态以各自报告为准。重复检测、路径重定位、批量入队实现/UI 尚未派发；H2 真实付费 Provider 中文、真实 MZ H2 真机、旧宿主 stale/authFailed UI 提示仍待验证/决断。
