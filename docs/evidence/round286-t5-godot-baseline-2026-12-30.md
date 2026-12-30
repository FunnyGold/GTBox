# Round142 证据（注入主线，T5-A）：Godot 原生桥基线复核与 T5 规划启动（1.88.92，无产品改动）

日期：2026-12-30 15:0x–15:1x（Asia/Shanghai）
轮次：Round 142（goal round 145；承接 Round141；非推送节点，下一节点 **Round145**，剩 143/144/145 三轮）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r286-t5-godot-baseline`
产品：保持 **1.88.92**（`e532c7bf05916510c1233499331c8dd2523b24f5`，无代码改动）；H 安装 `1.88.92+e532c7bf05916510c1233499331c8dd2523b24f5`
性质：**注入主线（T5-A 起步）**：Godot 原生桥（G2.3，自研版本桶注入）基线复核 + 产品化规划；只读校验/测试，不启动游戏、不改游戏/产品。

## 1. 四桶基线复核（`tools/compat-godot-native/verify_bucket.py`，只读；原始样本未改）
| 样本（实际路径） | 大小/映像 | SHA-256 | 桶 | 结果 |
|---|---|---|---|---|
| `E:\Other\Game\F95Zon\完结\ponedec-pinkie\pone.exe` | 104,437,248 / 0x64f9000 | `5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8` | `godot_4_6_0_x64` | known_bucket=True header_matches=True；RichTextLabel add/append/set + Label set_text 4 钩子全部 `matches_bucket=True` |
| `E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe` | 477,538,104 / 0x69b8000 | `6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5` | `godot_4_7_2_mobhent_x64` | header/入口匹配；Label::set_text（RVA 0x18911d0，搬迁14B）`matches_bucket=True` |
| `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe` | 682,295,936 / 0x5e5a000 | `6E1B3B97655176F1E3FF6852F82CE4ED868DE1A7E1715813DBE575DEA190A23A` | `godot_4_4_1_goingflat_x64` | 4 钩子（RichTextLabel 3 + Label set_text）全部 `matches_bucket=True` |
| `E:\Other\Game\F95Zon\未玩\JustanNPC0.2\JustanNPC_0.2.exe` | 109,387,776 / 0x69d3000 | `5AD34BCFC729B27FCC24302E759C040C1823D347925D154379B0C63E8670D723` | `godot_4_7_0_justan_x64` | Label::set_text（RVA 0x188d1c0，搬迁14B）`matches_bucket=True` |

- 结论：四个精确（exe 名+映像大小+入口字节）桶在当前磁盘原件上仍全部通过；未知哈希 fail-closed 策略可继续沿用。

## 2. 实验编排自检与产物哈希
- `cd experimental/godot_bridge; python -m unittest -v test_controller test_project_to_map test_run_project` → **Ran 25 tests in 0.603s, OK**（exit0；`unittest.out.txt`）。
- `out/gtbox_godot_bridge.dll` 27,648B SHA-256 `567D88B6FC5F02F3007C28A43BAAC38649E65FA6130F42443FE3DD3F551CCC3F`（与 README M13 最终二进制一致）；`out/gtbox_inject64.exe` 421,888B SHA-256 `6E58CCD49C90066D11C73D78E7386C7AA6E25A1C9858F610F8563474AFB0C1D2`（一致）；`out/host_stub.exe` 9,216B SHA-256 `42D0B684C70BD045D05CEBAA11E30A1F3577B26EE53544F64E1FC2BE47F5F83C`。文件时间 2026-12-22。
- 实验资产盘点：`experimental/godot_bridge/{src/injector.cpp,src/bridge.cpp,src/shm_ring.h,controller.py,project_to_map.py,run_project.py,test_*.py,README.md,out/*}`；历史真机报告 `docs/evidence/godot-native-bridge-m3…m14`（M13 长跑 Mobhent 248.61s：784 捕获/765 applied/694 次热更新 errors0；Justan 45s 64 条全命中 47/47；retired 饱和泄漏修复；共享内存 version3/64 槽）。
- 产品已有（非原生注入）：`godotscript`（4.4.1 `--script`、4.6.3 `override.cfg [autoload]`；`--text-map/--dump-labels/--overlay-text/--eval-gd/--cheat-panel/--cheat-rules`；不改 PCK/EXE；默认版本门）；`godotoverlay`/`pck`/`fontprobe`/`GodotFontData`/`GodotRunCopy`；`g7-godot-font-feasibility`（A1 override.cfg→A2 autoload fallback→原生桥 B；GodotOverlay 无字体 fallback；原生桥仅文本无字体 hook）。

## 3. 产出
- 新增 `docs/计划-T5-Godot原生桥-2026-12-30.md`：目标/现有资产/策略决定（双轨并存、显式 opt-in、clean-room、不改 exe/pck、C# 控制面优先、不先扩容量）/里程碑 T5-A…T5-F（15–25 轮）/样本矩阵/验收口径/风险边界。
- 关键判断：按 M14 结论 **64 槽不是瓶颈**（observed 匹配 Mobhent 1/22、Justan 14/35、GoingFlat 7/9 离线、pone 0/44；瓶颈是 raw 精确匹配/观察覆盖/内容来源），T5-B 先做安全评审 + C# 控制面接线最小原型（bucket 校验/会话编排/opt-in CLI/默认关闭/未知 fail-closed），不先扩共享表/不动 `godotscript` 默认路径。

## 4. 边界
- 本轮只读校验/跑 Python 单测（不启动任何游戏、不改游戏/PCK/EXE/存档、不改产品代码/二进制）；原样本哈希/入口字节与历史一致；无残留进程。
- T5 原生桥实验仍未进产品/默认构建/发布；仅四精确桶；仅文本 hook（无字体 hook）；RichTextLabel 覆盖不全（4.7.2/Justan 仅 Label）；raw 精确/Label/64 槽/长度限制；停止世界卸载未产品化；未做安全评审与用户 UI 作弊验收（本桥纯文本层，不宣称）。

## 5. 门禁与状态
- 产品保持 **1.88.92**（`e532c7bf…`，无代码改动）；H `1.88.92+e532c7bf…`；Debug **1790/1790**、H **1789/1789** 复用 Round141 门禁。
- 三游戏清单未涉及/未变（上轮 same）；E dist **1.88.88–1.88.92**；G/E 提交同步后 clean；**未 push**（远端 main `57380a42…`；提交后领先 **15** 提交；下一节点 **Round145**）；无残留进程；共享任务无 in_progress。
- 文档：`docs/计划-T5-Godot原生桥-2026-12-30.md`、本证据、`docs/计划-T4-UnityMono-2026-12-30.md` §19；README/交接/目标 §5.63/路线图/P0/主计划 §57。

## 6. 下一步（Round143）
- **T5-B**：安全评审 + C# 控制面最小原型（C# bucket 校验与 verify_bucket 对齐、调用自研 injector/DLL 的 start/health/stop/receipt、`godotnative --check` 等显式 opt-in、默认关闭、未知哈希 fail-closed）；或先做 T5 安全清单与接口设计细化（不改默认 `godotscript`）。
- 推送节点 **Round145**（剩 143/144 两轮）：核对 G/E clean、ff 同步、ls-remote，仅从 E push origin main，记录远端 SHA/范围。
