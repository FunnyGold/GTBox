# R123 新导入游戏实测证据（godot-renpy）

证据目录配套报告：`docs/evidence/new-games-r123-godot-renpy-2026-12-26.md`。

- 测试日期：2026-12-26（Asia/Shanghai），GTBox CLI FileVersion 1.87.87.0，ProductVersion 1.87.87+66d185ee7a7e5246e8444303f4badab83460fb8c。
- 测试对象：`E:\Other\Game\F95Zon` 新导入的 SRankBreeder-6.5-win（Ren'Py）、[SLG.官中] 借金天国（Godot）、HakoniwaHaremColony 1.0.1（Godot）。
- 所有命令只对完整隔离副本运行，环境变量 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/TMP` 指到审计隔离目录；未改源码、未提交、未 push、未写真实 H 数据、未测魔女的侵袭、未启动任何游戏 exe。原目录只读并在测试前后核对元数据。
- 审计工作区（副本/环境/未压缩工程保留）：`H:\File\DeepSeek\gtbox-audit-20261224\r123-newgames\godot-renpy`。

## 内容

| 路径 | 说明 |
|---|---|
| `logs/info-*.log` | 三款隔离副本 `info` 原始输出，exit 0；SRankBreeder=Ren'Py，两款=Godot |
| `logs/extract-srankbreeder.log` | Ren'Py 提取原始输出：exit 0、2.5s、42 脚本、10,828 条、合并 67 条重复 UI 字符串 |
| `logs/extract-jiejin.log` / `logs/extract-hakoniwa.log` | Godot `extract` exit 2：PCK 文件表加密，0 条、未写项目 |
| `logs/renpyoverlay-check-srankbreeder.log` / `logs/renpyoverlay-check-after-extract.log` | extract 前后 `renpyoverlay --check` 均显示“项目：还没提取”；语言块 korean、schinese；覆盖层未安装 |
| `logs/renpyoverlay-build-srankbreeder.log` | 隔离副本 `renpyoverlay --build --lang auto` 尝试：exit 1“还没有项目：先跑一次 extract。”，未生成覆盖层 |
| `logs/godotoverlay-check-jiejin.log` / `logs/godotoverlay-check-hakoniwa.log` | 两款 Godot `godotoverlay --check`：支持 `--main-pack` 覆盖=否（导出禁用路径覆盖）；无覆盖包/安全运行副本 |
| `logs/copy-*.log` | robocopy 退出码 1（复制成功）；副本文件数/字节与原目录一致 |
| `renpy-project-stats.json` | 保存的 Ren'Py 项目实测统计（来源标记、Kind、语言字符、重复、样例、启发式）；数值以它为准 |
| `artifacts/srankbreeder.zh-CN.gtbproj.gz` | 原始外置工程 gzip（未压缩原件 3,978,418B，SHA-256 926141ed6f110053b06a26b0cc307a0686fe010f5a009e05418e20346757d2b1；解压应同值） |
| `pck-headers.txt` | 两款 Godot 独立 PCK 前 40 字节：GDPC、Godot 4.6.3/pack v3 与 4.7.1/pack v4，flags=3（目录加密位） |
| `jiejin-preexisting-gtbox-cache.txt` | 借金天国原已存在 `.gtbox/cache/translation-cache.json` 的元数据/计数（非本轮生成、非工程，原/副本 hash 不变；未复制内容） |
| `snapshots/originals-pre.json` / `originals-post.json` | 三个原目录测试前后文件数/字节/顶层 mtime/缓存 SHA-256；元数据一致 |

## 复现要点（只在审计副本；不要对原游戏执行 extract）

PowerShell 进程环境示意（每次运行把 `<run>` 换成新的隔离目录；`GTBOX_DATA_DIR` 等只在本进程生效）：

```powershell
$audit = 'H:\File\DeepSeek\gtbox-audit-20261224\r123-newgames\godot-renpy'
$cli = 'H:\Game\Other\GTBox\gtbox-cli.exe'
$run = "$audit\env\extract-srankbreeder"
$env:GTBOX_DATA_DIR = "$run\data"; $env:APPDATA = "$run\appdata"; $env:LOCALAPPDATA = "$run\appdata\Local"; $env:TEMP = "$run\temp"; $env:TMP = "$run\temp"
& $cli info --game "$audit\copies\srankbreeder"
& $cli extract --game "$audit\copies\srankbreeder"      # exit 0，副本根生成 srankbreeder.zh-CN.gtbproj
& $cli renpyoverlay --game "$audit\copies\srankbreeder" --check   # 1.87.87 实测仍显示“还没提取”
& $cli renpyoverlay --game "$audit\copies\srankbreeder" --build --lang auto  # exit 1，无覆盖层文件
& $cli extract --game "$audit\copies\jiejin"            # exit 2，PCK 文件表加密
& $cli extract --game "$audit\copies\hakoniwa"          # exit 2，PCK 文件表加密
& $cli godotoverlay --game "$audit\copies\jiejin" --check
& $cli godotoverlay --game "$audit\copies\hakoniwa" --check
```

## 明确未做/未证

- 未启动任何游戏，未嵌入/注入，无截图或 OCR；三款都没有当前版本的实际中文画面证据，也没有翻译任何 SRankBreeder 文本。
- 未尝试解密/绕过 Godot 加密 PCK，未尝试 `godotoverlay --run-copy`。
- SRankBreeder 自带 `game/tl/schinese` 与 `korean`；本次只成功抽取英文源，未验证内置中文覆盖度，也未验证 GTBox 覆盖层与内置语言包的配合。
- `renpyoverlay` 的 CLI 失败是独立实测现象；源码原因（未注册游戏根导致 `ProjectStore.PathFor` 回退旧路径）是只读定位，未修改/未 commit。GUI 行为未测，不能据此断言 GUI 失败。

## 未改原件核对

`originals-pre.json` 与 `originals-post.json` 对比：SRankBreeder 4,548 文件/3,236,127,306 字节；借金天国 17 文件/2,511,141,545 字节；Hakoniwa 46 文件/3,263,172,828 字节；三款顶层名称/大小/mtime 一致；借金天国缓存 SHA-256 前后均为 `bb86f618677415e78d91c9f826ed3a23376496c6131eeed8f13d0b2f299e2c7b`。副本 `copies\*` 仍保留在审计区供复核/清理。
