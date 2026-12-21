# wifes_bedroom GenericAdapter JSON 尾逗号容错修复与隔离验收（2026-12-22，task-111）

## 1. 结论

- `GenericAdapter` 的 JSON 读取统一为一个小 helper `ParseJson`：`JsonNode.Parse(text, documentOptions: ReadJsonOptions)`，选项为 `AllowTrailingCommas = true`、`CommentHandling = JsonCommentHandling.Skip`。`Extract` 与 `Apply` 共用同一 helper；JSON 写出仍走原来的 `ToJsonString`，回写时自动规范化为严格 JSON。
- 用新构建的 Debug CLI、独立 `GTBOX_DATA_DIR` 对 wifes_bedroom 隔离样本重跑真实 `--cli extract`：**修复前 447 条/9 文件，修复后 537 条/11 文件**；`dialogue/dialogue_priestess.json` 新增 23 条、`dialogue/livestream.json` 新增 67 条，恰好 +90，无原有条目丢失；两条尾逗号解析告警消失。
- 内容质量：priestess 23 条对白全部进入项目；livestream 70 个字符串中 67 条进入项目，`<3`、`:3`、`8======D` 仍为 0 条（既有 `GenericTextFilter` 过滤），未被误收。
- 可选隔离 Apply 已实测：把只读样本复制到隔离副本，给新增的 2 个 JSON 各填 2 条中文译文（共 4 处），真实 `--cli apply --no-backup` 成功更新 2 个文件；回写文件是严格 JSON（Python 标准 `json.loads` 通过）、与原样本容错解析后仅替换 4 处译文的完整文档语义相等；3 个被过滤噪声原样保留在副本中；其余 533 条与未涉及文件哈希不变；只读原样本两个 JSON 的 SHA-256 前后一致。
- 自测：Debug 构建 0 error；本次新增 3 条断言全部 PASS。首轮完整 `--selftest` 为 1449/1450（唯一失败来自并行代理在制的 `RuntimeInjection.cs` 注入断言）；并行代理更新后，用最新 `App.exe`（02:50 构建）在全新隔离环境复跑 **通过 1450 / 1450，全部通过**，详见第 7 节。
- 全程未改原件/H 真实数据、未联网、未改版本、未 commit/push、未 Release/签名；仅写入任务允许作用域。

## 2. 范围与改动文件

基线：`E:\Downloads\DeepSeek\GTBox`，`main` HEAD `383388d`（H1.87.26）。工作区存在其他并行代理改动（`ElectronAdapter.cs`/`RuntimeInjection.cs`/`SelfTest.Electron.cs`/`SelfTest.Injection.cs`/`experimental/godot_bridge` 等），本任务未触碰、未回退它们。

本次新增/修改：

| 文件 | 变更 |
|---|---|
| `src\GTBox.Core\Engines\GenericAdapter.cs` | 新增私有 `ReadJsonOptions` 与 `ParseJson(string)`；`Extract` 与 `Apply` 的两处 `JsonNode.Parse(text)` 改为 `ParseJson(text)`（共 +11/-2 行） |
| `src\GTBox.App\SelfTest.cs` | `Run` 中在 `TestGenericTextFilter(root)` 后新增一行 `TestGenericJsonTolerance(root);` |
| `src\GTBox.App\SelfTest.GenericJson.cs`（新增） | 独立 `GenericJsonTolerance` 夹具与 3 条断言：尾逗号/注释提取与坏 JSON 跳过、字符串内 `,}`/`//` 与注释不误收、Extract/Apply 一致回写规范化与语义保持 |
| `tools\compat-generic-json\` | `run.ps1` 隔离复现脚本、`apply_probe.py` 回写探针、`README.md`、`evidence\` 原始输出摘要 |
| `docs\evidence\wifes-json-tolerance-2026-12-22.md` | 本报告 |

## 3. 解析点排查与最小修复

对 `GenericAdapter.cs` grep `JsonDocument|JsonNode|JsonSerializer|JsonValue|JsonElement|JsonObject|JsonArray|Parse(|Deserialize|Serialize|TryParse`，JSON 解析/写出点只有：

- 原第 43 行 `Extract`：`.json` 文件 `JsonNode.Parse(text)` — 严格解析，遇尾逗号抛异常进入 `catch`，整文件被跳过并告警；这是 priestess/livestream 丢失的根因。
- 原第 199 行 `Apply`：`.json` 回写前 `JsonNode.Parse(text)` — 同样严格；若不统一，修复后提取到的尾逗号文件在回写时会失败（“回写失败：…trailing comma…”）。
- 原第 217 行 `Apply` 写出：`root!.ToJsonString(new JsonSerializerOptions { WriteIndented = text.Contains('\n'), Encoder = UnsafeRelaxedJsonEscaping })` — 未改；`JsonNode.ToJsonString` 输出严格 JSON，自动去尾逗号，注释在解析时已被跳过。
- `WalkJson`、`GenericTextFilter`、`JsonPath`、`EngineDetector` 等不进行 JSON 严格解析；非 `.json` 的 `.txt/.csv/.ks/.md` 仍按原逐行/过滤逻辑处理，不经过 `ParseJson`。

当前 `GenericAdapter.cs` 第 20–25 行：

```csharp
// Extract/Apply 共用：容忍游戏外置 JSON 的尾逗号/注释；回写时 ToJsonString 会规范化为严格 JSON。
// shortcut: 仅放宽 System.Text.Json 原生支持的两项；单引号、无引号键、NaN 等仍解析失败并告警跳过，遇真实样本再评估。
private static readonly JsonDocumentOptions ReadJsonOptions = new()
{
    AllowTrailingCommas = true,
    CommentHandling = JsonCommentHandling.Skip
};
private static JsonNode? ParseJson(string text) => JsonNode.Parse(text, documentOptions: ReadJsonOptions);
```

调用点：`Extract` 现第 52 行、`Apply` 现第 208 行均为 `var root = ParseJson(text);`。没有新增选项/配置/抽象；其他过滤、路径、备份、译文校验逻辑未动。

**安全性说明**：

- `AllowTrailingCommas` 只允许 `,` 后紧跟 `}`/`]`；截断 JSON、单引号、无引号键、普通代码文本仍抛 `JsonException`，由原 `catch` 告警并跳过，不会把非 JSON/代码当正文收进来（见自测 `broken.json`、`code.json`）。
- `CommentHandling.Skip` 使注释内容不进入 `JsonNode`，`WalkJson` 不会提取注释文字；字符串字面量中的 `,}` 与 `//` 仍是字符串 token，不受影响。
- 严格 JSON 原本即可解析，结果与之前一致；写出仍用严格序列化，适用于 `Apply` 的原文匹配与路径定位。
- 已知限制写在代码 `shortcut:` 注释：仅放宽尾逗号/注释，其他非标准 JSON 不支持；遇到真实样本再评估。

## 4. 修复前基线（Debug CLI，隔离数据）

执行 `dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug -v m -nologo`（exit 0，21 个既有警告/0 error），以全新隔离目录 `E:\Downloads\DeepSeek\gtbox-compat-20261221\generic-json-tolerance-20261222\data-baseline` 作为 `GTBOX_DATA_DIR`，运行：

```powershell
gtbox-cli.exe --cli extract --game E:\Downloads\DeepSeek\gtbox-compat-20261221\new-engines2\games\wifes
```

结果（`tools\compat-generic-json\evidence\baseline-extract.txt`）：

- 输出 `扫描 9 个文本文件，提取 447 条`，项目 JSON 447 segments/9 文件。
- 两条告警原文：
  - `dialogue/dialogue_priestess.json：The JSON array contains a trailing comma at the end which is not supported in this mode. Change the reader options. LineNumber: 5 | BytePositionInLine: 2.`
  - `dialogue/livestream.json：The JSON object contains a trailing comma at the end which is not supported in this mode. Change the reader options. LineNumber: 8 | BytePositionInLine: 0.`
- 另有既有的“通用文本仅有限/非完整支持”提示；退出码 0。与 triage 记录（447/9）一致。

## 5. 修复后真实 extract（Debug CLI，隔离数据）

同一样本、新隔离 `GTBOX_DATA_DIR=...\data-final` 重跑 `--cli extract`（`tools\compat-generic-json\evidence\final-extract.txt`）：

```text
  dialogue/dialogue_alien.json：30 条
  dialogue/dialogue_android.json：18 条
  dialogue/dialogue_bratty.json：42 条
  dialogue/dialogue_bunny.json：29 条
  dialogue/dialogue_clown.json：26 条
  dialogue/dialogue_priestess.json：23 条
  dialogue/dialogue_slime.json：15 条
  dialogue/dialogue_submissive.json：43 条
  dialogue/dialogue_tomboy.json：47 条
  dialogue/livestream.json：67 条
  language/lang_english.txt：197 条
扫描 11 个文本文件，提取 537 条（已跳过 3 个日志/说明/模板/第三方库/配置等非正文文件）
  ! 通用文本仅有限/非完整支持：...当前 537 条可能不是完整正文，改写后不一定被游戏读取。
```

- 项目 JSON 复核：**537 segments / 11 文件**，`Dialogue` 相关 10 个 JSON 合计 340 条 + `language/lang_english.txt` 197 条；`dialogue/names.json` 仍按文件过滤跳过（属于既有 names 噪声名单），`templates\` 仍跳过。
- 与基线逐 ID 对比（`evidence\project-summary.txt`）：新增 90 条、移除 0 条；新增全部来自 `dialogue/dialogue_priestess.json`（23）与 `dialogue/livestream.json`（67）。537 = 447 + 23 + 67。
- 内容噪声检查：最终项目 `Segments[].Original` 中精确等于 `<3`、`:3`、`8======D` 的条目数均为 **0**；livestream 其余 67 个可译字符串（用户名前后缀、正常/性/高潮/等待弹幕词池）均进入项目；priestess 为祭司对白（`"We must be fruitful and multiply."`、`"Embrace the holy seed!"` 等 23 条）。两条 trailing comma 告警均不再出现，只剩既有的有限/非完整支持说明。

## 6. 可选隔离 Apply：去尾逗号规范化验证

目的：验证新提取到的尾逗号文件能被同一容错解析器回写，且只改译文、不破坏其余内容与原件。全部在隔离根进行：

1. 复制只读隔离样本到 `...\generic-json-tolerance-20261222\game-apply-copy`；新 `GTBOX_DATA_DIR=...\data-apply` 上 extract（537/11，`evidence\apply-01-extract.txt`）。
2. 用 `apply_probe.py fill` 仅在该隔离项目填 4 条带中文译文：
   - priestess `intro[0]`：`We must be fruitful and multiply.` → `我们要生养众多。`
   - priestess `sex_orgasm[0]`：`Embrace the holy seed!` → `拥抱神圣的种子！`
   - livestream `message_normal[0]`：`hello` → `你好`
   - livestream `message_waiting[4]`：`i wanna suck it so bad` → `我太想吸它了`
3. 运行真实 CLI：`gtbox-cli.exe --cli apply --game <game-apply-copy> --no-backup`，退出码 0，输出 `dialogue/dialogue_priestess.json：2 条`、`dialogue/livestream.json：2 条`、`已更新 2 个文件、4 处文本`（`evidence\apply-02-apply.txt`）。
4. `python tools\compat-generic-json\apply_probe.py verify <隔离项目> <隔离副本> <只读原样本>` 全部 PASS（`evidence\apply-03-verify.txt`）：
   - 严格 JSON：只读原样本 priestess/livestream 用 Python 严格 `json.loads` 均失败（确为尾逗号 JSON）；回写副本两文件严格 `json.loads` 成功（尾逗号已被去除；文本中无 `,\n}`/`,\n]` 模式）。
   - 语义等值：副本解析结果 == “只读原样本容错解析（仅去字符串外尾逗号）后把上述 4 路径替换为译文”的完整 JSON 树；priestess 23 项、livestream 70 项键/数组顺序/值全部保持，未出现字段丢失或字符串内 `,}`/`//` 误删（自测另有专门夹具）。
   - 537 条往返：4 条在副本中为译文，其余 533 条（含 `.txt` 与全部 JSON 未改项）与提取原文一致。
   - 过滤噪声保留：`<3`、`:3`、`8======D` 仍在副本 livestream 的 `message_normal[4]`、`message_normal[7]`、`message_waiting[5]`，但不在提取项目中（未翻译、原样保留）。
   - 未改文件哈希与只读原样本一致：`language/lang_english.txt`、`dialogue/dialogue_alien.json`、`dialogue/names.json`、`templates/dialogue.json`。
   - 只读原样本两文件 SHA-256 前后一致、也未出现在 Apply 写入目标：`dialogue_priestess.json` `7db6af42…f72c9a`、`livestream.json` `53282117…d2a133`（全值见证据文件）；副本回写后哈希分别为 `3536ba0e…0ed729`、`62fdd1f1…a8f6a28`。实际译文值（UTF-8 严格解析，`evidence\apply-translated-values.txt`）与 `fill` 设置完全一致；控制台 `Get-Content` 若显示乱码只是 PowerShell 5.1 代码页显示问题，Python 严格 UTF-8 断言已通过。

**结论**：Extract 与 Apply 现在对尾逗号/注释容错一致；回写会规范化为严格合法 JSON（去尾逗号；若有注释也会被移除，真实两文件无注释），语义等价。

## 7. 自测与构建

- Debug CLI 构建：`dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug -v m -nologo` → 0 error（21 个既有警告）；Debug App 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -v m -nologo` → 0 error（27 个既有警告）。未改版本（仍 1.87.26）、未 Release/签名。
- 自测环境：Debug `GTBox.exe --selftest`，隔离 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP` 位于 `...\generic-json-tolerance-20261222\selftest-env*`；App bin 下 `tests` junction 指向仓库只读 `tests`。原始 stdout 为 GBK 代码页，UTF-8 摘录见 `evidence\selftest-excerpt.txt`。
- **首轮**（02:32，隔离 `selftest-env`，App.exe 02:22 构建）：约 47s，**1449 / 1450 PASS，FAIL 1**；唯一 FAIL 为 `注入脚本：单内联锚点拆译只改文本节点、保留原标签与原文映射`。该项由并行的 `SelfTest.Injection.cs`/`RuntimeInjection.cs` 在制改动相关，本任务 diff 未触及；首轮摘录保留为 `evidence\selftest-first-run-excerpt.txt`。
- **并行代理收尾后的复跑**（约 02:55，全新隔离 `selftest-env-rerun`，最新 App.exe 02:50 构建，已含并行代理 02:37 更新的 `SelfTest.Injection.cs`）：47.7s，**结果：通过 1450 / 1450 全部通过**；本次新增 3 条断言与原有 Generic 测试全部 PASS。总数 1450 = 基线 1443 + 本次新增 3 + 并行代理新增的 Electron/Injection 相关断言 4。复跑摘录见 `evidence\selftest-excerpt.txt`。
- 本次新增 `TestGenericJsonTolerance` 的 3 条断言全部 PASS：
  1. `通用 JSON 容错：尾逗号/注释的数组与对象可提取，严格 JSON 不变，坏 JSON/代码仍告警跳过` — 夹具 5 个文件：array 尾逗号+注释、nested object 尾逗号、strict 严格 JSON 共 6 条；截断 `broken.json` 与代码 `code.json` 仍报解析告警且 0 条；扫描 3 个成功文件。
  2. `通用 JSON 容错：字符串里的 ,} 与 // 原样提取，注释文字不被当成正文` — `quoted.literal = "Keep ,} and // exactly."` 原样存在，注释里的 `"Commented line..."` 未出现。
  3. `通用 JSON 回写：Extract/Apply 同一容错，尾逗号/注释规范化为严格 JSON，译文写入且其余内容不变` — 3 个夹具 JSON 各改 1 条译文，`已更新 3 个文件、3 处文本`；回写后三文件严格 `JsonNode.Parse` 成功（默认严格）、译文写入、未改字符串不变、array 文件注释已清除且无 `//`，`patch.Warnings` 为空。
- 首轮 FAIL 说明与消解：该项由 `src\GTBox.App\SelfTest.Injection.cs`（+14 行，并行代理修改）检查 `src\GTBox.Core\Runtime\RuntimeInjection.cs`（并行代理 +93/-8 行）中注入脚本文本；本任务 diff 完全未触及这两个文件及注入逻辑。并行代理完成更新后已用最新构建复跑全绿（1450/1450），因此最终结论为全套自测通过，首轮失败仅作为并行开发时序记录。

## 8. 复现工具与证据索引

- 工具：`tools\compat-generic-json\run.ps1`（仅 extract 断言；加 `-Apply` 做隔离副本回写全流程，纯 ASCII 兼容 Windows PowerShell 5.1 + Python 3 标准库）、`apply_probe.py`、`README.md`。
- 本地实跑工具（独立隔离根 `...\generic-json-tolerance-20261222\tool-repro`）：两条 extract PASS、`fill ok: 4 translations in project with 537 segments`、5 条 verify PASS、两条 source unchanged PASS，退出码 0。工具不写仓库、不改只读样本、不联网；会重建自身 `-Root` 下的隔离 data/game-apply-copy。
- 原始输出证据位于 `tools\compat-generic-json\evidence\`：`baseline-extract.txt`、`final-extract.txt`、`project-summary.txt`、`apply-01-extract.txt`、`apply-02-apply.txt`、`apply-03-verify.txt`、`apply-translated-values.txt`、`selftest-excerpt.txt`（复跑 1450/1450）、`selftest-first-run-excerpt.txt`（首轮并行在制时序记录）。
- 外部隔离根（未进仓库、非 H 数据）：`E:\Downloads\DeepSeek\gtbox-compat-20261221\generic-json-tolerance-20261222\`（`data-baseline`、`data-final`、`data-apply`、`game-apply-copy`、`selftest-env`、`tool-repro`、`evidence`）。

## 9. 未验证与限制

- 未做真实游戏运行/裸启动，未验证 GameMaker 运行时是否读取被改写的 `dialogue\*.json`；`data.win` 内 UI/主体文本仍不支持，GenericAdapter 仍为有限/非完整支持。
- `shortcut:` 已知限制：仅支持 `System.Text.Json` 原生可放宽的尾逗号与注释；其他非标准 JSON（单引号、无引号键、`NaN`、截断等）仍跳过并告警。`CommentHandling.Skip` 使注释不参与提取，回写 `ToJsonString` 会移除注释并重排格式（真实两文件无注释，仅尾逗号被规范化；若有注释，语义内容不受影响但原注释文本不保留）。
- 未修改其他引擎/版本/发布/签名；未 commit/push；未写 H 安装或真实数据；未联网。
