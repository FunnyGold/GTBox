# Round102 证据（注入主线，T2）：看门狗切全屏误报修复 + 注入 Ruby 编码修复（rux F8 实战发现）

日期：2026-12-29（Asia/Shanghai）
轮次：Round 102（goal round 103 承接；T2 RGSS 注入稳定化）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r245-t2-watchdog-f8`（F8/看门狗/编码），`r244-t2-embed-multisample`（Round101 多轮）
版本：1.88.70（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（T2 嵌入路径 F8 真实交互发现并修复看门狗误报与注入 Ruby 编码错误），非脚本安装/非字体分支。

## 1. 目的

Round101 建立了 rux/HeNTeRia 嵌入注入验收。Round102 用真实按键（UP+ENTER 进新游戏、F8）验证 **注入 Ruby 的引擎效果**，并检查看门狗/编码在真实游戏行为下的健壮性。

## 2. 本轮发现与修复（两个真实缺陷）

### 2.1 看门狗把“新游戏切全屏/窗口移到屏外”误判为黑屏（1.88.69，提交 `0b609dfa`）

- 现象：rux 嵌入后在 t21 按 UP、t23 按 ENTER 进入新游戏，游戏短暂切全屏/宿主窗口移到 `(-32000,-32000)`，`TryRgssLumaAsync` 用 `CopyFromScreen` 采到 luma=0；看门狗连续 3 次判定近黑，日志：
  `[14:09:20] WARN RGSS: 注入桥：注入后画面连续近黑（luma=0.0，streak=3），中止 Ruby 执行并回滚注入客户端`
  当时注入尚未到 30s 等待完成，Ruby 未执行；随后 t50 宿主恢复、子窗 luma=115.03、OCR「行会职员第一次来这里吗？」可读——画面实际正常，误报。
- 修复：
  - `TryRgssLumaAsync`：窗口矩形在屏外/不可见（`Left <= -30000 || Top <= -30000 || Right <= 0 || Bottom <= 0`）时返回 `-1`（采集不可用），不当作黑屏样本；
  - 近黑阈值由连续 3 次提高到 **连续 5 次（约 5 秒）**，容忍场景切换/全屏短暂黑帧。
- 验证（1.88.69/1.88.70）：相同 UP+ENTER 操作期间，日志不再中止；`30s 稳定等待完成 luma=116.2 → 注入桥已加载`（见 §3 r102-rux-f8e/f8f/f8g）。

### 2.2 注入 Ruby 首行无 encoding magic comment 导致 rux F8 面板 `Encoding::CompatibilityError`（1.88.70，提交 `3ed30b03`）

- 现象（H1.88.69，r102-rux-f8e）：注入加载后 t49 按 F8，rux 弹出 RGSS 脚本错误：
  `脚本 'GTBox' ... 行：发生 Encoding::CompatibilityError。incompatible character encodings: UTF-8 and ASCII-8BIT`（OCR 原文见 `rux-h18725-r102-rux-f8e\03-t50*.ocr.txt`；子窗 luma 19.57/colors 40，错误框占屏）。
- 根因：`RgssCheats.BuildRubyScript` 拼接顺序为 `RgssFontFix.BuildRubyScript(...) + "\n" + 作弊模板`，首行是字体 fallback 注释 `# GTBox RGSS font fallback (G7)`；作弊模板里的 `# encoding: UTF-8` 不在脚本首行，Ruby 不把它当 magic comment。RGSSEval 按 ASCII-8BIT 解释中文面板文字，与游戏 UTF-8 字符串（如 `$game_map`/对话/`$data` 名称）拼接时报 Encoding 错误。
- 修复：
  - `RgssCheats.BuildRubyScript` 返回前置 `"# encoding: UTF-8\n"`（注释说明 Ruby 只识别首行 magic comment）；
  - `NativeHostWindow` 注入 Eval snippet 时若首行不是 `# encoding:` 再补 `# encoding: UTF-8\n`（双保险）。
- 验证（H1.88.70，r102-rux-f8f/f8g）：注入加载后按 F8，**不再弹出 Encoding 错误**；但见 §3，rux 处于对话消息 busy 状态，F8 被游戏忽略，面板尚未实际打开（下一步）。

## 3. rux 嵌入路径 F8 真机实验记录（H + `GTBOX_RGSS_INJECT=1`，隔离 data/APPDATA，junction 不复制）

| tag / H 版本 | 动作（atSec 为脚本 swNow） | 注入/看门狗结果 | t50/58 画面/OCR | 结论 |
|---|---|---|---|---|
| r102-rux-f8 / 1.88.68 | ENTER 21s；F8 47s | 注入桥 14:02:26 已加载（save 菜单 luma 23.8 未触发看门狗） | 停在「要读取档案吗？档案7/8/10」；F8 未出现面板 | ENTER 命中继续游戏；F8 在存档菜单无效（非地图） |
| r102-rux-f8b / 1.88.68 | click game (0.5,0.76) 21s；F8 49s | 注入桥已加载 | 仍标题菜单「新的游戏/退出游戏」 | 点击坐标偏右未命中 |
| r102-rux-f8c / 1.88.68 | click game (0.40,0.73) 21s；F8 49s | 注入桥已加载 | 仍标题菜单 | 点击未进入新游戏 |
| r102-rux-f8d / **1.88.68（旧看门狗）** | UP 21s；ENTER 23s；F8 49s | **误报**：14:09:20 连续近黑 streak=3 中止 Ruby/回滚（窗口屏外）；未加载注入桥 | t36 宿主 -32000/子窗 luma0（切全屏过渡）；t50 子窗 luma=115.03，OCR「行会职员第一次来这里吗？」 | **发现看门狗误报** → 1.88.69 修复 |
| r102-rux-f8e / **1.88.69** | UP 21s；ENTER 23s；F8 49s | 看门狗未误报；14:21:26 注入桥已加载（luma=116.2） | t50 子窗 luma=19.57，OCR 显示 `Encoding::CompatibilityError: UTF-8 and ASCII-8BIT` 错误框 | **发现编码缺陷** → 1.88.70 修复 |
| r102-rux-f8f / **1.88.70** | UP 21s；ENTER 23s；F8 49s | 注入桥 14:38:40 已加载（luma=116.2） | t50 子窗 luma=115.03，OCR「行会职员第一次来这里吗？」；**无 Encoding 错误**，F8 面板未打开 | 编码修复生效；F8 在对话消息 busy 时被忽略 |
| r102-rux-f8g / **1.88.70** | UP 21s；ENTER 23s；ENTER 44s（推进对话）；F8 50s | 注入桥 14:40:55 已加载（luma=116.2） | t52 子窗 luma=115.56，OCR「行会职员那么，可以在这里写上您的名字吗？还有请出示执照」；无错误，F8 面板未打开 | 对话仍在继续（message busy），F8 未触发；面板打开需无 busy 场景 |

- 所有 F8 运行关闭均 341–371ms，residualGamePids=[]，无残留；游戏文件未改（§4）。
- 关键结论：
  1. 看门狗误报已修复：切全屏/屏外期间样本视为不可用，近黑需连续 5 秒；rux 进入新游戏后注入正常加载。
  2. 注入 Ruby 编码错误已修复：F8 后不再抛 `Encoding::CompatibilityError`。
  3. **F8 面板未在 rux 嵌入路径实际打开**：rux 开场为长对话（message busy 时游戏输入被消息窗口占用，F8 被忽略，与 HeNTeRia 历史观察一致）；需在无对话 busy 的场景（如 `Scene_Map` 可操作时或 sayoko 直接地图场景）继续验证。不把“无错误”当作“F8 面板已可用”。

## 4. 目录清单与零改动

- Round102 F8 实验后完整清单对比：
  - `sayoko`：4086 文件 / 450,027,368 字节 `same=true`；
  - `rux`：1965 文件 / 518,701,725 字节 `same=true`（进入新游戏未产生存档文件改动）；
  - `HeNTeRia`：292 文件 / 274,799,599 字节 `same=true`。
- `Game.ini`/`Scripts.rvdata2`/`Game.rgss3a`/`Game.exe` 哈希不变；未写 Scripts/Game.ini/存档；无残留。

## 5. 门禁与状态（待 H 收尾）
- Debug selftest **1777/1777 PASS**（1.88.70：`r245-t2-watchdog-f8\selftest-debug2\logs\selftest-20261229-143202.log`）。
- 版本 **1.88.69**（看门狗修复，提交 `0b609dfa`，中间版本）→ **1.88.70**（编码修复，提交 `3ed30b03`，最终版本）；H 安装/selftest/镜像见 §6。

## 6. 收尾记录（H 门禁 / dist / 镜像）
- 干净 HEAD `3ed30b03`（1.88.70）重建 publish+setup 成功；H 静默安装 `1.88.70+3ed30b036ab2b1276faa0452b6831499d7288250`（GTBox/CLI 一致）。
- H release selftest **1776/1776 PASS**（`r245-t2-watchdog-f8\h-selftest\logs\selftest-20261229-144501.log`）；Debug **1777/1777 PASS**（`selftest-debug2\logs\selftest-20261229-143202.log`）。
- H CLI bridge 烟测（`h-cli-bridge-x64.out.txt`）：PID **20412**，`success=true stage=ok`，`commandPayload=echo:h-r102`，`targetExitCode=0`，`elapsedMs=296`，exit0。
- E 镜像 dist 保留 **1.88.66 / 67 / 68 / 69 / 70 五版**（按最近 5 版策略移除 `1.88.64`/`1.88.65` 的 Setup/zip/win-x64；1.88.69 为中间构建，1.88.70 含其修复）；G/E 经 ff 同步；本轮非推送节点，**未 push**（GitHub `main` 仍 `dd6ae963`，下次 Round105）；未 Release/签名；无残留进程。

## 7. 边界与下一步（Round103）
- 尚未完成：F8 面板实际打开/按键交互（需避开 rux 长对话或使用 sayoko 地图场景）；实时地图（live-map JSON）真实输出验证；sayoko 嵌入黑屏根因（非 RGSS 注入，属宿主嵌入/游戏自身）；看门狗近黑由探针导致的黑屏未真实触发；探针接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 卸载/Dispose。
- 下一步 Round103：①在 sayoko/rux 无对话 busy 场景（如直接注入 sayoko map 或 rux 对话结束后）验证 F8 面板/开关/加钱与实时地图 JSON；②定位/缓解 sayoko 嵌入黑屏（宿主嵌入/窗口/DPI；独立直启正常）；③把 RGSS 探针/命令接入统一 G1 桥或至少共享会话 token/HMAC 审计；④Round105 前准备第 3 次 GitHub 推送（当前 Round102，剩余 Round103/104）。

## 8. 证据文件清单
- F8 运行日志：`r245-t2-watchdog-f8\r102-rux-f8*.out.txt`、`rux-f8*-actions.json`
- 宿主证据（`G:\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\`）：`rux-h18725-r102-rux-f8`、`-f8b`、`-f8c`、`-f8d`、`-f8e`、`-f8f`、`-f8g`（各含 result.json/timeline/gtbox-before-close.log/PNG/OCR/geometry/processes）
- 清单：`r245-t2-watchdog-f8\{sayoko,rux,hent}-manifest-compare-after-round102.json`
- 自测：`r245-t2-watchdog-f8\selftest-debug2\logs\selftest-20261229-143202.log`
