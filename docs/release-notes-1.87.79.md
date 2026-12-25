# GTBox 1.87.79 更新说明（Round111；ponytail；Unity 开源组件声明补全 + 问题建档 + README 重写草稿）

用户指出：更新与关于里没有声明 Unity 相关开源组件；并要求记录问题、重写 GitHub README 供审阅。**本地构建安装验证；未 push / 未 Release。**

## 1. “更新与关于”补全 Unity 开源组件声明（并纠正许可证误写）
- 在「更新与关于 → OPEN SOURCE · 开源组件」卡片新增：
  - **BepInEx** — **Mono 5.4.23.2：MIT**（Copyright (c) 2018 Bepis）；**IL2CPP 6.0.0-be.793：LGPL-2.1-or-later**（Copyright (C) 2020 BepInEx Team）。用途：Unity Mono/IL2CPP 游戏预加载/插件加载框架；GTBox 仅在用户主动安装时从官方渠道下载到用户自己的游戏目录，或复制 `--from` 本地已有包；不随 GTBox 安装包/绿色版再分发；IL2CPP 自动安装默认关闭。附项目与官方构建页按钮。
  - **XUnity.AutoTranslator 5.6.1**（BepInEx / BepInEx-IL2CPP）：**MIT**；用途 Unity 运行时文本替换/翻译插件，可配置 CustomTranslate 指向本机 `xunity-serve`；同样为可选安装、不随 GTBox 发布包再分发；附项目按钮。
  - 说明 BepInEx/XUnity 官方包随附 Doorstop、HarmonyX、MonoMod、Mono.Cecil、ExIni、Newtonsoft.Json 等上游依赖，版权/许可各自以上游为准；完整声明见仓库 `THIRD-PARTY-NOTICES.md` / `docs/legal/third-party-notices.md`。
- **纠正旧注释**：`XUnityInstallCommand.cs` 原先笼统写“BepInEx LGPL-2.1”不准确——v5.4.23.2 为 MIT，v6 IL2CPP BE793 才是 LGPL-2.1-or-later；XUnity 5.6.1 为 MIT。更新注释与新声明一致。
- 新增 `THIRD-PARTY-NOTICES.md`（根）与 `docs/legal/third-party-notices.md`（详细声明）、`docs/legal/third-party-audit-2026-12-25.md`（证据/哈希/限制）。审计实证：发布目录/绿色版zip/git跟踪**不含 BepInEx/XUnity 二进制**；四份上游官方 ZIP 的版本/大小/SHA-256 与许可证原文核对见审计记录；包内未随附独立 LICENSE 文件，许可取自官方 tag/commit LICENSE；随包依赖中 HarmonyX 官方 LICENSE 为 MIT，其余未逐项核实者明确标注“以各自上游为准/待核实”。
- 其它既有开源组件卡片（.NET/WPF、System.Drawing.Common、ZstdSharp.Port、LLVM libunwind、WebView2专有）保留。

## 2. 问题记录建档
- 新增 `docs/问题记录-2026-12-25.md`，逐条记录：动态 JS `${...}` 模板未全量覆盖（约606散文样/589唯一，PARTIAL）、Canvas/WebGL边界（OPEN）、Electron DOM边缘（PARTIAL）、其它引擎未全面回归（OPEN）、Unity开源声明缺失（RESOLVED）、README过时（IN_REVIEW）、未用私有方法/CLI help数量等低优先清理项（OPEN）。
- 同步创建 Managed Document：`GTBox 问题记录与整改台账（2026-12-25，Round111）`（id `09e7441a-a6f2-4991-8afc-b1e3fee05dc3`）。

## 3. GitHub README 重写草稿（供用户审阅；根 README 未改）
- 草稿：`docs/README-rewrite-draft-2026-12-25.md`（约290行，UTF-8）。
- 结构：定位/徽章/导航→为什么用GTBox→真实界面截图（仓库内已有真机截图）→快速开始→四种运行方式（嵌入/启动后附加/仅打开/附加已打开）→翻译流程/引擎/术语/缓存/队列→功能一览→引擎支持矩阵（准确区分常规/有限/实验性/仅窗口嵌入）→CLI（按实际switch 35个）→数据隐私/备份/反作弊提醒→已知限制（含606动态模板、Canvas、Godot/Unity/Electron边界、未签名）→开源与第三方声明（已改用准确BepInEx许可并指向 `THIRD-PARTY-NOTICES.md`）→构建/测试/参与→许可。
- 根 `README.md` 保持原样，等用户审阅确认后再替换并随授权发布。草稿内16处仓库相对链接/图片已核实存在；发布前应按根目录再次点检、删除文末审阅备注。

## 门禁/构建
- 本地1.87.79：About新条目/许可文案、问题记录、README草稿；H selftest/UIA门禁以最终归档为准；未签名；**未 push/未 Release**。


## 最终安装版验收补记（H1.87.79+badd68d369851edb10411e1b3cc1e00d0e2d5ee5；本地构建安装，未push/Release）
- H selftest **1594/1594 PASS**（`r111-build-1.87.79\selftest\logs\selftest-20261225-192044.log`）；全页UIA **97/97、6/6 PASS**（`r111-uia-smoke-H18779`）；聚焦UIA **46/46 PASS**（`r111-focused-H18779`）；测试后无残留GTBox/Sunmeadow进程。
- About页UIA实际读到：`BepInEx — Mono 5.4.23.2：MIT；IL2CPP 6.0.0-be.793：LGPL-2.1-or-later`、`https://github.com/BepInEx/BepInEx`、`打开 BepInEx 项目`、`打开 BepInEx 6 构建页`、`XUnity.AutoTranslator 5.6.1（BepInEx / BepInEx-IL2CPP）— MIT`、`https://github.com/bbepis/XUnity.AutoTranslator`、`打开 XUnity.AutoTranslator 项目`、`不随 GTBox`、`THIRD-PARTY-NOTICES.md`说明等。
- 根 `README.md` 仍保持原样未替换；重写草稿`docs/README-rewrite-draft-2026-12-25.md`待用户审阅。问题记录`docs/问题记录-2026-12-25.md` + Managed Document已建。Setup **96,202,954B** / zip **105,668,291B**；H dist仅1.87.79；镜像75–79五版；未签名未推送。
