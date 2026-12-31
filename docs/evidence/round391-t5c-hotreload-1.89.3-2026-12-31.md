# Round296 证据：H 1.89.3 T5-C 多轮热更新/长稳回归（Justan 4.7.0，合法/坏 map 交替两轮）

日期：2026-12-31 12:0x；轮次：Round296；产品/H **1.89.3**（源码 `c520d11feae61e69244e9f3d3d53247dd2e43d12`）；**注入主线 T5-C 回归**（非作弊 UI 验收）；审计 `r391-t5c-hotreload-1.89.3`。

## 1. 条件
- Justan 隔离副本（exe 109,387,776B SHA `5AD34BCF…D723` + pck 89,233,092B SHA `37247EB0…9C1C3`）；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向审计目录；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；原样本哈希未变。
- 实验二进制（Round253 固定时间戳正式 out，显式路径）：injector 421,888B `E98D542A…99AD`；DLL 27,648B `8BBDF214…954D`。
- map 变体（Round269 历史文件）：initial 14 条 LF（1,441B）；valid_crlf15（1,494B，新增 Start）；bad_dup（`A=>1\nA=>2\n` 10B）；valid_lf16（1,514B，+Quit）；bad_empty（0B）；valid_crlf17（1,571B，+Options）。
- 命令：`H gtbox-cli.exe godotnative --run --game work\game\JustanNPC_0.2.exe --injector <G out injector> --dll <G out dll> --map-file live.map --state-dir work\state --observe-ms <32000/36000> --ready-timeout-ms 30000 --stop-timeout-ms 30000 --game-args "--windowed --resolution 1024x576"`；Python 脚本按时间原子替换 `live.map`（injector 100ms 轮询监视 `--map-file`）。

## 2. 结果
### run1（5/10/15/20/25s 替换，observe 32000ms）
- exit0、stderr 0；injector pid31988（early-inject）、target pid **12248**、`module_base=0x7FFBAC220000`；injector rc0，三卸载字段 true；无残留。
- `map_reload_attempts=4`、`map_reload_success=2`、`map_reload_errors=2`、`map_generation=4`；`translation_maps_configured=17`。
- 抓取 ring `captured 100/100`、`applied 15/15`、`dropped 0`、`alive_after_observe=true`；capture events `text_captured=100`、`text_applied=15`。
- 说明：首次 5s 替换发生在 injector 建立 watch 基线前（未计为 reload），故 attempts4（相对 Round269 的5）；坏 dup/空表均被拒绝，后续 LF16/CRLF17 生效。

### run2（8/13/18/23/28s 替换，observe 36000ms；重置 state 后重跑）
- exit0、stderr 0；injector pid31920（early-inject）、target pid **28044**、`module_base=0x7FFBAC220000`；injector rc0，三卸载字段 true；无残留。
- **`map_reload_attempts=5`、`map_reload_success=3`、`map_reload_errors=2`、`map_generation=6`**；`translation_maps_configured=17`（最终 CRLF17）。
- `captured 100/100`、**`applied 14/14`**、`dropped 0`、`alive_after_observe=true`；capture events `text_captured=100`、`text_applied=14`。
- 结论：两轮均验证——合法表逐次生效、坏重复 key/空表被拒绝并保留旧表、目标存活、无环溢出、最终安全卸载；run2 次数与 Round269 一致（5 attempts/3 success/2 errors/generation6/maps17）。applied 14/14（run2）与 15/15（run1/Round269）差异来自捕获文本随热更新时序变化，两者 dropped 均 0、最终 map17。
- 数据保护：work/appdata/gtbox-data 已清理，保留 `state1-artifacts/`、`state-artifacts/`、`run1/run2` 输出、变体 map 与 `manifest-sha256.txt`（30 文件）；无残留。

## 3. 边界
- 仅 Justan 4.7.0 两轮 32–36s；未测其他三桶热更新、分钟/小时级长稳、内存/FPS 曲线、强杀/超时；坏表仅重复 key/空表；测试译文非正式；非作弊 UI 验收；未 push（记录提交后本地领先2，下一节点 Round305）。
