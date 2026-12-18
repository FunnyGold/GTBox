# GTBox 1.85.35 更新说明

本版是 1.85.34 之后的 P1 质量修复与 P2 真实样本/可靠性验证版本（未包含平台签名、旧文档治理、工程效率项）。

## 运行时宿主与跨进程修复
- **Unity/XUnity 随机端口修复**：GTBox 本地翻译后端优先绑定 `AutoTranslatorConfig.ini` 配置端口，被占用则用随机端口并把实际端口写回 `[Google] ServiceUrl` / `[Custom] Url`；启动时用真实 HTTP 查询验证当前后端能返回本项目译文，复用已有可用后端而不抢端口。
- **Godot 连续启动修复**：`FindPack` 排除 `gtbox_overlay.pck` 及生成的覆盖备份，覆盖包不再被当成源包；内置 PCK 连续第二次/第三次启动仍带 `--main-pack` 与译文。
- **Electron/宿主生命周期**：Electron 游戏自行退出时清状态并关闭覆盖层；关闭宿不主动杀 `AdoptedExisting` 的既存游戏；覆盖层操作结束归还焦点；修改器动作串行防连点；原生窗口句柄失效自动重找；慢启动仅接管本次新增且 exe 路径匹配的进程，超时清理迟到孤儿；Godot 运行时准备失败给出提示/可写回选择。

## 计费、缓存与术语一致性
- 新增统一 `UsageLedger`：试翻、外部文件翻译、本机翻译服务、测试连接等真实模型请求统一进入累计 token/预算；本机服务返回真实 usage；服务层在每批请求后检查预算，超限停止后续请求。
- `Extra` 不再覆盖 `model/messages/max_tokens/stream`；自动 `/no_think`、放大 `max_tokens` 重试保持生效。
- 术语表读取改为并发安全快照；本机服务按文件变化自动重载最新术语；队列诊断计数按每次任务清零。
- 翻译缓存新增代次标记：清空后旧实例不再把旧键写回；增加 20,000 条 / 8,000,000 字符上限与旧数据兼容。
- 术语表跨进程保存改为锁内三方合并：保留双方新增、同一条目不同字段（译法/备注/启用/分类/别名/History/Hits 等）双方修改；真实双 OS 进程回归 12 轮×2 进程并发新增最终 25/25 条。

## 标签与界面体验
- 标签库支持**重命名/改色**（`TryRename/TryUpdateColor/TryUpdate`），保留原 Id/引用，空名、超 20 字、重名、非法颜色明确拒绝；卡片与筛选即时刷新。
- 游戏库新增“标签管理”入口（空库也可管理），标签行支持行内编辑名称/颜色、删除；编辑/删除按钮有可区分的可访问名称。
- 三个搜索框加水印占位符与 UIA Name；游戏库/翻译中心无结果时显示明确空态和“清除搜索与筛选”按钮；命令面板修复搜索占位符/可访问名称、列表行高与避免 Tooltip 遮挡首项；术语表未选中时删除/启用/停用/锁定/解锁按钮禁用。

## 更新发布可追溯性
- `publish.ps1` 默认要求干净工作树，将 HEAD 提交写入 `SourceRevisionId` 与 `build-info.json`，并核对两个 EXE 的 ProductVersion 为 `<Version>+<commit>`；`build_setup.ps1` 封装前再次核对；`release_github.py` 与 `publish_release.ps1` 正式/dry-run 都校验 ZIP 内 EXE ProductVersion、build-info 与目标 commit。
- 发布说明唯一来源为 `docs/release-notes-<version>.md`；两套发布入口共用清单生成（`--emit-manifest-out`），清单新增 `sourceCommit`。
- 更新清单严格解析：拒绝缺失/非正/超 512MiB 的 size、非法 sha256、`1..2`/`1.+2`/四段版本等畸形值；URL 必需。

## 验证
- 完整 Debug selftest：**1344 / 1344 PASS**；Core 运行时宿主合成回归 29/29；计费/缓存/术语 harness 33/33 且真实双进程 25/25×6 轮；标签后端 11 项+全量通过；更新解析 Python 7/7、C# 6/6；P2 数据/更新独立验证 35 PASS（Glossary 唯一 FAIL 已在本版修复并双进程复测通过）。
- 真实样本：Godot 4.4.1 Going Flat 隔离副本连续三轮 Prepare/启动成功，`--main-pack` 指向覆盖包、无污染且每轮 6 条【GT测】译文回读一致；MV A Nursery Tale Story 真实画面/日志验证注入、三关→开、重载重注入；Unity A Small Village 实测 XUnity 配置写回与后端自检，但真实游戏请求命中未观察到、未验证；Electron Sunmeadow 真实启动成功，但覆盖层退出/焦点未捕获、未验证。
- 已知限制：MV 关闭翻译对已画完的当前消息不立即改回原文（新消息原文）；MV/MZ 宿主 CheckBox 真实 UI 路径、MZ、超时/重新注入真实样本未测；Unity 宿主真实命中、Electron 覆盖层真实 E2E 未验证；Godot 未取得可核验中文画面 OCR；预算为软上限（约一批粒度）；平台签名、disk_full、旧文档/记忆治理、工程效率等按用户范围未做。
