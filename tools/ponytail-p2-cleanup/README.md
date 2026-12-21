# ponytail-p2-cleanup 验证工具

task-128（1.87.29 工作树）的最小自检工具；不参与产品构建、不联网、不写真实项目。

## 文件

- `harness/PonytailP2Cleanup.csproj` + `harness/Program.cs`：独立控制台验证器，引用仓库 `GTBox.Core`。
- `check_samples.py`：只读核对 Mobhent/Sachiko/BDCC 的隔离历史项目/元数据与修复后预览日志。

## 复现

以下 `WORK` 为仓库外的隔离目录；实际执行时使用了
`E:\Downloads\DeepSeek\gtbox-compat-20261221\ponytail-p2-cleanup\`。

```powershell
dotnet build tools\ponytail-p2-cleanup\harness\PonytailP2Cleanup.csproj -c Debug --nologo -v:minimal
$exe = 'tools\ponytail-p2-cleanup\harness\bin\Debug\net10.0\PonytailP2Cleanup.exe'

# ① XUnity：初始5请求、+200未命中、总1000未命中、1000命中、CLI drain 500+500、并发1024未命中
& $exe xunity

# CLI 实际 --once：400 请求（200命中+200未命中）逐条日志 200+200 行
& $exe cli-once "$WORK\work-cli"

# ③ 与 ② 合成回归：带 Excluded 已填译文的实际 run-copy，工作目录/数据目录均在隔离 WORK 下
$env:GTBOX_DATA_DIR = "$WORK\work-synthetic\data"
& $exe godot-runcopy-synthetic "$WORK\work-synthetic"

# ② 真实样本只读预览（PreviewOnly，不写盘；exe/项目路径按本机隔离样本调整）
$env:GTBOX_DATA_DIR = "$WORK\preview-data"
& $exe godot-preview Mobhent <只读样本 exe> <隔离项目 project.json> > "$WORK\logs\preview-mobhent.log"
& $exe godot-preview Sachiko <只读样本 exe> <隔离项目 project.json> > "$WORK\logs\preview-sachiko.log"
& $exe godot-preview BDCC <只读样本 exe> <隔离项目 project.json> > "$WORK\logs\preview-bdcc.log"

python tools\ponytail-p2-cleanup\check_samples.py `
  --baseline-root 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-runcopy' `
  --logs-dir "$WORK\logs"
```

真实样本的 `project.json` / `gtbox-run-copy.json` 来自历史隔离目录
`E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-runcopy\data-{mobhent,sachiko,bdcc}\`（只读）。
`godot-preview` 只反序列化项目并在内存中跑 `ApplyCore(PreviewOnly=true, safeTextOnly=true)`，前后对 exe/同目录 pck 做 SHA-256 校验；不提交、不生成元数据/备份，因此 `stats.Committed=false` 属预期。

## 已知边界

- 历史队列每类上限 512，超出丢最旧；CLI 若在单个 500ms 轮询窗口内收到超过 512 条同类事件，旧事件的逐条日志会被截掉（累计计数与 `LastHit` 仍准确）。这是代码内 `shortcut:` 注明的限制。
- `PreviewOnly` 在待写入非空时提交前返回，不生成 `AddCoverageWarnings` 文案；覆盖数字/原因经 `stats` 与历史基线核对，实际落盘告警文案由 `SelfTest.GodotStats` 与 `godot-runcopy-synthetic` 验证。
- 源码的 `bin/`/`obj/` 与所有日志属构建/运行产物，不入库。
