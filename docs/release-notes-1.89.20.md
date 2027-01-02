# GTBox 1.89.20 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**M4-3 G1 灰度收尾——新增仅验收用的 G1 故障注入开关（`GTBOX_RGSS_G1_FAULT`，默认未设置，不改变正常路径），用于 H 真机验证 g1_fallback（preinit/-2100 → legacy）与不回退分支（-2110/-2111/-2112 → 诚实失败）以及 G1 会话中强杀；其余产品行为与 1.89.19 相同（G1 默认 OFF；探针资产未改 239,616B sha `2caca193…`）。**

## 变更（1.89.20）
- `src/GTBox.App/RgssG1Client.cs`：新增 `RgssG1Fault`（仅 `GTBOX_RGSS_G1_FAULT` 环境变量设置时生效；未知值不生效）：`preinit`（本地预检前失败=G1 未建立，允许回退）、`cfg`（模拟探针 `-2100` 拒绝配置，允许回退）、`2110`/`2111`/`2112`（模拟探针错误码，按 D14 均不回退）。`TryAttachAsync` 入口处读取；命中时记 `WARN RGSS G1 故障注入生效`，不加载/不调用探针，只返回失败/回退策略（不增加任何能力）。
- `SelfTest.RgssG1Product`：新增 1 项（8 个取值用例）：preinit/cfg 允许回退；2110/2111/2112 不回退；null/空/未知值不改变正常路径。Debug 1919→**1920**（H 1918→**1919**）。
- 版本 5 文件升 **1.89.20**（3 csproj + GTBox.iss + publish.ps1）。其余代码/资产（G1 客户端主体、探针 DLL、NativeHostWindow/Overlay）与 1.89.19 相同。
- 默认路径（GTBOX_RGSS_G1 未设置）与 1.89.19 完全一致；G1 ON 正常路径（未设置 GTBOX_RGSS_G1_FAULT）与 1.89.19 一致。

## 验证（构建后填写）
- PENDING

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14。真实 Release 上传需用户明确授权并重跑 DryRun。
- 故障注入只覆盖宿主机 G1 客户端决策/UI/审计路径（preinit/cfg 回退 legacy；2110/2111/2112 不回退）；探针端 `G1ModeUsed` 锁由实验 `RealGameHarness` 断言与 Round413 r552 观察覆盖；`unknown/busy/timeout` 真实探针注入仍由产品 selftest `TestRgssG1OutboundPipe`（71 项 Fake 管道）覆盖。
