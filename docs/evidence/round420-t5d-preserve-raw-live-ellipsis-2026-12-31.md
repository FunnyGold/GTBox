# Round320 证据：T5-D 2.1 `--preserve-raw-keys` 真机 raw-exact 回填闭环（Justan 4.7.0，含 `…` 原始键）

日期：2026-12-31；轮次：Round320；产品/H **1.89.10**（源码 `188741d5f56bbd18d91f0acb5fc9c6f699b10c9a`，本轮无代码/版本改动）；T5-D 2.1 Stage1 真机验证（**接入注入桥的真实游戏运行；非作弊 UI 验收/未改游戏状态**）；审计 `r421-t5d-preserve-raw-ellipsis-real`。

## 1. 目的
Round319 已完成 `--preserve-raw-keys`（默认 OFF）离线验证，但真实项目原始翻译工程未收录 Justan 运行中由 RichTextLabel 产生的 `…` raw 文本，且历史 capture 只覆盖初始画面。本轮目标：用 r412 run5 的**真实 live capture**（含 `(Of course. The second I sit down…)`、`(…Okay. She has a point.)`、`It’s your address…` 等 11 个唯一 `…` 文本）驱动 map 生成，并在 Justan 4.7.0 隔离副本上验证 ON map 的 raw `…` 键被 native raw-exact 实际命中回填；同时做 OFF 对照。

## 2. 离线准备（H1.89.10 CLI `godotnative --map`，不启动游戏）
### 2.1 原 Justan 项目 + r412 capture
- 原项目（975 段，SHA `ea361510085f07de4670a99a0b3239d63b701e559ab393fc62c5d52dfc0750a7`）不含 r412 的 RT 文本：OFF map=17/eligible=636、ON map=17/eligible=668、`raw_preserved_eligible_keys=32`、`raw_preserved_selected_keys=0`；`…` 行 0。（证明仅增加 raw eligible 池不足以让工程外文本进 map。）
### 2.2 受控项目副本（仅审计目录；原项目只读未改）
- 复制原项目，在 `Segments` 追加 8 条来自 r412 真实 capture 的短 `…` 文本（≤127B，`Kind=message`、未排除、测试译文），共 983 段：`…`、`It’s your address…`、`(Of course. The second I sit down…)`、`[color=#382f83](Of course. The second I sit down…)`、`(Please, please… don’t make me…)`、`[color=#382f83](Please, please… don’t make me…)`、`(…Okay. She has a point.)`、`[color=#382f83](…Okay. She has a point.)`。
- 同一 r412 capture（SHA `8391d6712407e637c05b0b214fc197bd37e4ebb05edbf846840aa5b913c67baa`）下：
  - **OFF**：17 条 map、eligible 636、normalization_not_wire_exact 196、**省略号行 0**；
  - **ON**：25 条 map、eligible 676、`raw_preserved_eligible_keys=40`、**`raw_preserved_selected_keys=8`**、**省略号行 8**，8 个 raw 键逐字节原样进入 map（含 BBCode 变体及 plain add_text 键），`normalization_not_wire_exact` 清零。
- 8 条 ON map 键（按 map 行序，index 0-24 中 1-8）：`…`、`[color=#382f83](Of course. The second I sit down…)`、`[color=#382f83](Please, please… don’t make me…)`、`[color=#382f83](…Okay. She has a point.)`、`It’s your address…`、`(Of course. The second I sit down…)`、`(Please, please… don’t make me…)`、`(…Okay. She has a point.)`。

## 3. 真机 A/B（Justan 4.7.0；隔离副本；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向到 r421/live*；H 1.89.10 + 实验 Dll/Injector）
- 运行方式：`gtbox-cli godotnative --run --game <隔离副本> --injector ... --dll ... --map-file <fixture-on|off.map> --observe-ms 52000`；OCR 点击 Start + 28 步 Enter/Space 推进（复刻 r412 run5）；ON 与 OFF 各一次有效运行。
- **ON（25 条 map，8 条 raw `…` 键）**：目标 PID **34340**、`module_base=0x7FFBA46B0000`、bucket `godot_4_7_0_justan_x64`、early-inject。
  - capture 630/630：Label::set_text 354、RichTextLabel::set_text 153、append_text 69、add_text 54。
  - **applied 40/40**：Label 35 + **RichTextLabel::set_text 5**；RT 5 条全部命中 raw `…` 键：
    1. seq 420 map_index 2 → `【中】当然。我坐下…`
    2. seq 448 map_index 3 → `【中】求你了…别逼我…`
    3. seq 601 map_index 1 → `【中】省略号`
    4. seq 611 map_index 5 → `【中】这是你的地址…`
    5. seq 631 map_index 4 → `【中】…好吧。她说得有道理。`
  - OCR step24 实际显示中文 `〖 中 〗 “ ． 好 吧 。 她 说 得 有 道 理 。`（对应 `(…Okay. She has a point.)` 回填）。
  - report：ring_produced/consumed_captured 630/630、applied 40/40、dropped_full 0、map_reload_attempts 0；alive_after_observe=true、unload_worker_clean=true、module_unloaded=true、alive_after_unload=true。
- **OFF（17 条 map，无 raw `…` 键）**：目标 PID **40384**、`module_base=0x7FFBA46B0000`；capture 630（同钩子计数）；**applied 35（仅 Label::set_text 35，RT 0）**；OCR step24 显示英文 `Ok`（未出现中文）。report captured 630/630、applied 35/35、dropped_full 0、三卸载 true。
- 结论：Stage1 ON 的 raw `…` 键在真实 4.7.0 RichTextLabel::set_text 路径被 native raw-exact 命中并回填中文；OFF 默认不命中、行为隔离（仅 Label 既有条目）。A/B 两者均安全卸载、无残留。

## 4. 执行备注与边界
- 受控项目副本是为本轮验证在审计目录构造（原工程未改）；因此这是 **raw-exact 能力闭环验证**，不等同于原始 Justan 翻译工程已覆盖这些 RT 文本。真实产品使用需在工程中收录这些原文并提供译文。
- 本轮真机使用 `--map --preserve-raw-keys` 生成 ON map + `--run --map-file` 应用；`--run-project --preserve-raw-keys` 的 live 全流程仍未验证（仅参数透传自测）。
- OFF 对照前两次因窗口前台/zh OCR 标题漏识（Start 未识别）被 UI 安全门中止（仅 100 条 Label、未点击），未计为有效运行；最终有效 OFF 运行以 en-US 标题兜底完成点击与 28 步推进。
- 原始 Justan 项目（SHA `ea361510…`）、r412 capture（SHA `8391d671…`）、原游戏 exe（SHA `5ad34bcfc729b27fcc24302e759c040c1823d347925d154379b0c63e8670d723`）只读未改；无游戏存档写入；真实 APPDATA 最新写入仍 2026-12-30 17:55；隔离运行目录 work/appdata/localappdata/gtbox-data 已清理；无残留进程；r421 manifest 61 文件；未 push（领先7，Round325 节点）。
