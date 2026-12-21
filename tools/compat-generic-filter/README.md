# generic 能力过滤 / WOLF 识别回归（task-94）

原分派子代理在完成代码后被 TRANSPORT 中断（无报告）；主代理核验其工作树改动并补齐回归：

- 新 Debug CLI：`dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug` → `src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe`
- 隔离数据目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\round28-generic-check\<key>`（GTBOX_DATA_DIR），仅只读原游戏目录
- 复现命令：`gtbox-cli.exe --cli info --game <样本目录>` / `--cli extract --game <样本目录>`
- 自测：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe --selftest`（隔离 GTBOX_DATA_DIR）→ **1430/1430 PASS**（round28-selftest-generic，selftest-20261221-204150.log）
- 具体样本前后数据见 `docs\evidence\generic-capability-2026-12-21.md`。
