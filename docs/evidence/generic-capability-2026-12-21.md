# generic 能力真实化 + WOLF 识别修复（2026-12-21，task-94）

> 原分派代理 generic-capability-dev 完成代码修改后因 TRANSPORT 中断，无报告/工具落盘；主代理核验工作树编译、Debug selftest 与真实样本 CLI。HEAD 基线 21a6055（1.87.23）；改动尚未版本化（拟 1.87.24）。

## 1. 改动（未提交工作树文件）
- `src\GTBox.Core\Engines\GenericAdapter.cs`：generic 兜底文本过滤（排除日志/说明/许可/教程/mod 模板/第三方库/DataTL/MTool dump/颜色/路径/纯数字/代码标识符等，仅保留疑似正文/UI 散装文本）；新增探测/能力信息。
- `src\GTBox.Core\Engines\IEngineAdapter.cs`：扩展能力/说明接口（编译通过）。
- `src\GTBox.Core\Engines\EngineDetector.cs`：补 WOLF `Data\BasicData\*.dat` 等特征识别（Ruins of Mist），保守组合不误判。
- `src\GTBox.Core\CommandLine\Cli.cs`、`LibraryCommand.cs`：info/库能力展示接线。
- `src\GTBox.App\SelfTest.cs`：新增 generic 过滤/能力/WOLF 相关断言（selftest 1421→**1430**）。

## 2. 真实验证（新 Debug CLI；隔离 GTBOX_DATA_DIR；只读原样本）
| 样本 | 修复前（1.87.23 triage） | 修复后 info/extract |
|---|---|---|
| Bakin 黄泉归来 | generic 可提取/回写=True，23857 条（已有中文 MTool 映射+运行日志+说明） | `通用文本（generic）可提取=False 可回写=False`；“不支持——未发现可确认正文/UI”；extract rc2，扫描0文本、已跳过5个日志/说明/模板/第三方库/配置等；0条 |
| HoleDweller44 (GameMaker) | 242 条全是 mod 说明/模板 | `可提取=False 可回写=False`；extract rc2，扫描0、跳过12非正文；0条 |
| wifes_bedroom (GameMaker+外部明文) | 1483 条含 names.json 1000 噪声，2 JSON 尾逗号失败 | `可提取=True（仅限散装文本兜底） 可回写=True（仅限这些散装文本文件）`；能力“有限/非完整支持…只读探测到447条疑似正文/UI（9个文件）…可能不是游戏正文，改写后不一定被游戏读取”；extract rc0 扫描9/跳过3，仍如实警告 priestess/livestream 两 JSON 尾逗号失败（后续可容忍） |
| Club Bifrost | generic 可提取/回写=True 但 extract0 rc2 | `可提取=False 可回写=False`；extract rc2，扫描0/跳过1；0条 |
| Millhaven (Nuitka/pygame) | 747 条主题色/第三方库翻译 | `可提取=False 可回写=False`；extract rc2，扫描0/跳过26非正文；0条 |
| Ruins of Mist | 误报 generic；只从DataTL dump提58600条 | **识别为 `WOLF RPG Editor（wolf） 可提取=True 可回写=False`，能力“只读提取（不支持回写）/Data.wolf/.dat 文本只读提取”**；extract rc0 扫9个数据文件、提取 **43516 条唯一文本**（来自真实 `Data/BasicData/*.dat` 等只读解析，不再从DataTL dump）；存档目录 Save |

## 3. 回归
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug` 0 error（round28-build-generic.log）；CLI Debug 0 error（round28-cli-build.log）。
- 全量 selftest **1430/1430 PASS**（round28-selftest-generic/logs/selftest-20261221-204150.log，全新隔离数据，exit0）。
- 不误伤 generic 合理文本样本（wifes_bedroom 447条保留为“有限支持”）；library 对 generic 可见逻辑来自1.87.23未改；WOLF现有测试/新增断言通过。
- 证据：`E:\Downloads\DeepSeek\gtbox-audit-20261218\round28-generic-check\`（各样本隔离数据/log），`round28-selftest-generic\`。

## 4. 限制/未验
- wifes_bedroom 两个带尾逗号 JSON 仍解析失败（未实现 JSON5 容错）；其 data.win 内UI/正文仍不支持。
- Bakin/HoleDweller/Club/Millhaven 核心文本在专用/加密/二进制格式，generic 明确不支持；没有新增专用适配器（WOLF除外识别+只读提取）。
- Ruins WOLF 只读提取43516条，回写仍不支持；未真机启动该游戏验证画面。
- 未人工逐条审阅43516文本质量/翻译可用性；WOLF只读官方适配范围未扩大。
- 原分派代理中断无独立报告，以上主代理核验记录为准。
