# compat-generic-json：wifes_bedroom GenericAdapter JSON 尾逗号容错验收工具

对应报告：`docs\evidence\wifes-json-tolerance-2026-12-22.md`。
本目录只做隔离复现与证据留档，不改游戏原件、不写 H 真实数据、不联网。

## 文件

- `run.ps1`：Windows PowerShell 5.1 可运行的复现脚本（源码纯 ASCII，避免控制台代码页问题）。
  - 默认只读样本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-engines2\games\wifes`，使用 Debug CLI `src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe`。
  - 在外部隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\generic-json-tolerance-20261222` 下新建 `data-extract` 与独立 `APPDATA/LOCALAPPDATA/TEMP`，执行真实 `--cli extract`，断言 **537 条 / 11 文件**、`dialogue_priestess.json=23`、`livestream.json=67`、`<3`/`:3`/`8======D` 不在项目内、日志无 `trailing comma` 告警。
  - 加 `-Apply` 时额外复制样本到隔离根 `game-apply-copy`，在 `data-apply` 重跑 extract，填入 4 条中文译文后执行真实 `--cli apply --game <隔离副本> --no-backup`，再用 `apply_probe.py verify` 做严格 JSON 与语义等值断言；全程比对只读原样本两个 JSON 的 SHA-256，确认未变。
  - 注意：脚本会删除并重建 `-Root` 下的 `data-extract`、`data-apply`、`game-apply-copy`；不要把 `-Root` 指向仓库或真实数据目录。
- `apply_probe.py`：隔离回写探针。`fill <隔离项目>` 填 4 条已知译文；`verify <隔离项目> <隔离副本> <只读原样本>` 用 Python 严格 `json.loads` 验证回写文件已无尾逗号，并与“原样本容错解析后仅替换 4 处译文”的完整文档语义相等；校验 537 条原文/译文往返、被过滤噪声原样保留、未改文件哈希一致。
- `evidence/`：本轮真实 Debug CLI/自测原始输出摘要（UTF-8）。

## 复现命令

先构建（只构建 Debug，不改版本、不发布）：

```powershell
dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug -v m -nologo
```

仅 extract 验收：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-generic-json\run.ps1
```

extract + 隔离 Apply 全流程（需要 Python 3，仅用标准库）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-generic-json\run.ps1 -Apply
```

2026-12-22 02:43 左右本地以 PowerShell 5.1 实跑 `-Apply`（独立 `-Root ...\tool-repro`）：两条 extract 断言、`fill ok: 4 translations`、5 条 verify PASS、两条 source unchanged PASS，退出码 0。

## 证据文件

| 文件 | 内容 |
|---|---|
| `evidence\baseline-extract.txt` | 修复前 Debug CLI 隔离 extract：447 条/9 文件 + 两条 trailing comma 告警 |
| `evidence\final-extract.txt` | 修复后 Debug CLI 隔离 extract：537 条/11 文件，仅剩余有限支持提示 |
| `evidence\project-summary.txt` | 基线与修复后项目逐文件计数、噪声计数、新增 90 条 ID/原文清单 |
| `evidence\apply-01-extract.txt` | 隔离副本 `game-apply-copy` 上 extract 输出 |
| `evidence\apply-02-apply.txt` | 隔离副本真实 `--cli apply --no-backup` 输出：2 文件、4 处文本 |
| `evidence\apply-03-verify.txt` | `apply_probe.py verify` 输出：严格 JSON、语义等值、537 条往返、噪声保留、未改文件哈希一致、源/副本 SHA-256 |
| `evidence\apply-translated-values.txt` | 回写副本按 UTF-8 严格解析得到的 4 处译文与保留的 3 个噪声值 |
| `evidence\selftest-excerpt.txt` | 并行代理收尾后复跑：自测本次新增 3 条 PASS 与 `1450/1450` 总计行（原始 stdout 为 GBK 代码页，已转 UTF-8） |
| `evidence\selftest-first-run-excerpt.txt` | 首轮自测 1449/1450 记录：3 条新增 PASS，唯一失败为并行在制的注入脚本断言（随后已由其更新消解） |

## 已知限制

- 只验证提取/回写文件与项目，不验证 GameMaker 运行时是否读取改写后的外置 JSON；`data.win` 内文本仍不在 GenericAdapter 支持范围。
- 容错仅开启 `System.Text.Json` 原生 `AllowTrailingCommas=true` 与 `CommentHandling=Skip`；单引号、无引号键、`NaN`、截断 JSON 等仍按原路径告警并跳过。
- 回写经 `ToJsonString` 规范化：去尾逗号、去注释、统一缩进/换行；语义（键、数组顺序、字符串值与转义后内容）保持不变，但原文本格式不会原样保留。
