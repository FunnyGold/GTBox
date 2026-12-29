# Round106 证据（注入主线，T2）：VX Ace 嵌入首帧等待修复 + 宿主嵌入路径 F8 面板首次打开

日期：2026-12-29（Asia/Shanghai）
轮次：Round 106（goal round 107；非推送节点，下次推送 Round115）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r249-t2-embed-wake`
版本：**1.88.72**（产品提交 `22b82faf`，H 安装 `1.88.72+22b82faff511490aaf3e3eef279599db879cfcaf`）
本轮性质：**注入主线**（T2 RGSS 真注入稳定化与宿主嵌入验收），非脚本安装/非字体分支。未安装任何 Scripts/Game.ini 补丁。

## 1. 目的

Round105 遗留：sayoko 嵌入黑屏（`GTBOX_RGSS_INJECT=1` 下注入桥因“画面未达到稳定亮帧”fail-closed 跳过）；宿主嵌入路径 F8 面板从未真实打开。本轮目标：定位 sayoko 嵌入黑屏根因、完成产品修复，并在 `GTBOX_RGSS_INJECT=1` 下验证 sayoko 嵌入首帧 → 注入桥加载 → F8 面板打开 + live-map JSON。

## 2. 关键发现：诊断过程与修正（踩坑记录）

Round105 曾以为“点击可唤醒黑屏”。本轮系统对照后发现此前结论被**采样/输入时序**混淆：

| 运行（tag） | 构建/开关 | 首帧前交互 | t32–t60 子窗 luma | 结论 |
|---|---|---|---|---|
| `r105-sayoko-key` | 1.88.71，inject=0 | ENTER@~22s | 0 / 0 | 黑 |
| `r106-sayoko-corner` | 1.88.71，inject=0 | 角落点击 | 0 / 0 | 黑 |
| `r106-sayoko-click2` | 1.88.71，inject=0 | 0.85,0.15 点击@~10s | **206.79 / 203.89** | 亮（当时归因点击） |
| `r106-sayoko-wake` | 1.88.72初版，inject=1 | 自动点击@reveal+~1.5s；Init 500ms 轮询 | 0 / 0 | 黑 |
| `r106-sayoko-wake2/wake3` | 1.88.72（激活/延后3.8s），inject=1 | 自动点击@reveal+~5.5s，Init 轮询 | 0 / 0 | 黑 |
| `r106-sayoko-click20` | 1.88.72，inject=1 | 外部点击@game+7s；自动点击 | 0 / 0 | 黑 |
| `r106-sayoko-click25` / `click25i0` | 1.88.72，inject=1/0 | 外部点击@game+12.7/13.1s；自动点击 | 0 / 0 | 黑 |
| `r106-sayoko-click23`、`nowake-click24`、`nowake-center` | 1.88.72，inject=0 | 外部点击/ENTER，wake=0 | 0 / 0 | 黑 |
| `r106-sayoko-lateclick` | 1.88.72，inject=0，**wake=0（旧构建即无采样）** | 无交互至 t32；点击在 t34+ | **204.73（t32 已亮，先于点击）** | **自行渲染** |
| `r106-sayoko-noaction` | 1.88.72+4bc62e54，inject=0，**wake=0（无采样无输入）** | 无 | **203.88（t32，reveal+13.8s）** | **自行渲染** |
| `r106-sayoko-firstframe` | 1.88.72+5427ab9a，inject=1，wake 默认 | 首帧等待循环 500ms 采样 20s → 兜底点击 | 0 / 0 | 黑；Init 随后 fail-closed |
| `r106-sayoko-firstframe-i0` | 同上，inject=0 | 异 500ms 采样 20s + 兜底点击 | 0 / 0 | 黑 |
| `r106-sayoko-waitonly` | 同上，inject=0，**wake=0（保留采样循环、不点击）** | 500ms 采样 20s | 0 / 0 | 黑 |
| `r106-sayoko-wait15` | 1.88.72+22b82faf，inject=1，**纯等待 15s 不采样** | 无手动输入；F8@78s | **204 / 205 / 205；F8 后 93.6** | **成功** |

结论：
1. **sayoko 嵌入子窗会自行渲染**：宿主显示（reveal）后约 13.8–15.1s，子窗 luma 从 0 变为约 204（标题画面，OCR `sayoko`）。
2. **首帧前任何输入（鼠标/键盘）或宿主每 500ms 的亮度采样循环都会打断该渲染**，之后持续黑屏（在 t32/t40/t52 均保持 0）。
3. 原 `InitRgssInjectionAsync` 在嵌入后 4s 启动并以 500ms 轮询 luma 12s，正好在首帧前持续采样 → 使 sayoko 永远等不到亮帧 → fail-closed 跳过注入。**这是此前 `GTBOX_RGSS_INJECT=1` 下 sayoko 嵌入路径一直无法注入的直接原因**（与 RGSS 探针 DLL 无关）。
4. Round105 的“点击唤醒”成功属于在游戏即将自行渲染的窗口期发生的输入（或外部采样/激活与时机重叠），并不可靠；随后在更早/更晚时机复测均失败。

## 3. 产品修复（1.88.72，最终提交 `22b82faf`）

`src/GTBox.App/NativeHostWindow.xaml.cs`：
- `WaitEmbeddedFirstFrameAsync`：VX Ace 嵌入且宿主可见后，**纯 `Task.Delay(15000)`（不采样/不输入）**；之后单次采样：luma≥20 → 日志 `嵌入首帧等待完成：…ms 后 luma=…（纯等待期未采样/未发送输入，游戏自行渲染）` 并返回；仍近黑则再等 2.5s 复测一次；仍黑且未设 `GTBOX_EMBED_WAKE=0` 时才激活宿主向 `(0.85,0.15)` 兜底点击一次并复测（记录 rect/坐标/前台窗口，失败停止，不再重试）。
- `InitRgssInjectionAsync` 启动点从“嵌入后立即”移到“首帧等待之后”（仅 `GTBOX_RGSS_INJECT=1` 且未安装作弊脚本）；其内部 4s 缓冲 + 稳定亮帧检测（500ms 轮询，2 次≥20）+ 探针附加 + 30s 稳定等待保持不变。
- 诊断开关：`GTBOX_EMBED_FIRSTFRAME_WAIT_MS`（默认 15000，1000..60000）、`GTBOX_EMBED_WAKE=0`。
- 版本 1.88.72（六文件）；调试提交链 `03a36c6e → 34928a7b → fe2f9acd → 4bc62e54 → 5427ab9a → 22b82faf`（最终 `22b82faf`）。

## 4. 真实验收

### A. sayoko 嵌入路径：自行首帧 + 注入桥加载 + F8 面板 + live-map（`r106-sayoko-wait15`）

条件：H1.88.72+22b82faf、`GTBOX_RGSS_INJECT=1`、隔离 data/APPDATA、junction 不复制游戏目录；**无任何手动点击/按键，仅 F8@78s**；采样 10/40/58/70/80/88。

落盘日志（`gtbox-compat-20261221\new-engines2\evidence\sayoko-h18725-r106-sayoko-wait15\gtbox-before-close.log`）：
```
[18:00:49] INFO  启动加载完成：宿主已显示（sayoko，窗口 1280×860 DIP，位置 320,110）。
[18:01:04] INFO  RGSS: 嵌入首帧等待完成：15085ms 后 luma=204.7（纯等待期未采样/未发送输入，游戏自行渲染）
[18:01:08] INFO  RGSS: 注入桥开始（sayoko，PID 25484）：等待游戏画面稳定后加载探针
[18:01:08] INFO  RGSS: 注入桥：画面稳定检测 luma=204.3 streak=2 waitMs=576
[18:01:09] INFO  RGSS: 注入桥：探针已附加（gameHwnd=0x3137E，RGSS300/301 双库探针）
[18:01:40] INFO  RGSS: 注入桥：30s 稳定等待完成 luma=207.3，开始执行 Ruby
[18:01:40] INFO  RGSS: 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
```
采样/Ocr：
- t40/t58/t70：子窗 luma **204.45 / 205.66 / 205.58**（colors 1625/1549/1589），OCR `sayoko` 标题；宿主 luma 205.91/205.69/204.63。
- F8@18:01:49（t+78.82s，fg=host）：t80/t88 子窗 luma **93.55 / 93.87**（colors 637/642），OCR 读到 GTBox 修改器面板：
  `金钱+1万 … 全员恢复 / 无敌：关 / 不遇敌：关 / 移速：1x / 物品/武器/防具 / 技能 / 开关 / 变量 / 传送（地图） / 关闭 / 金钱： / 地图：96 / GTBox 1.3.9`。
- **live-map JSON 真实生成**：`...\data\sayoko-h18725-r106-sayoko-wait15\live-map\44edec1f0038febd8756553da8f4a59e.json`（1380B）：`{"ok":true,"waiting":false,"id":96,"name":"D 标题","width":17,"height":13,"tileWidth":32,"tileHeight":32,"player":{"x":1,"y":0,"d":2},"events":[...8...]}`。
- 关闭：`gameGoneMs=409 hostGoneMs=410 mainForegroundMs=410`；无残留进程。

**意义**：这是 T2 首次在 **GTBox 宿主嵌入路径**上确认 F8 修改器面板真实打开（此前只有直注路径 Round103/104 验证），且同时验证 sayoko 嵌入路径的 live-map JSON 与首帧自行渲染。

### B. rux 回归（`r106-rux-regress`，H1.88.72，`GTBOX_RGSS_INJECT=1`，无动作；采样 10/45/65/76/84，WaitSec 90）
- 日志：`18:03:37 宿主已显示` → `18:03:52 首帧等待完成：15076ms 后 luma=126.1（纯等待期未采样/未发送输入，游戏自行渲染）` → `18:03:56 注入桥开始` → `18:03:57 luma=126.1 streak=2 waitMs=579` → `18:03:57 探针已附加（0xA12F6）` → `18:04:28 30s luma=126.2 → 注入桥已加载`。**无兜底点击日志**。
- 画面：t45/t65/t76 子窗 luma 126.59/126.59/126.62，OCR 标题「新的游戏 / 退出游戏 / 继续游戏」；关闭 390ms、无残留。

### C. HeNTeRia 回归（`r106-hent-regress`，H1.88.72，`GTBOX_RGSS_INJECT=1`，无动作；采样 10/45/66/78/86，WaitSec 92）
- 日志：`18:05:52 宿主已显示` → `18:06:07 首帧等待完成：15073ms 后 luma=177.4（纯等待期未采样/未发送输入，游戏自行渲染）` → `18:06:11 注入桥开始` → `18:06:11 luma=177.5 streak=2 waitMs=582` → `18:06:11 探针已附加（0x21488）` → `18:06:42 30s luma=177.3 → 注入桥已加载`。**无兜底点击日志**。
- 画面：t66/t78/t86 子窗 luma 177.86/177.5/177.57，OCR 标题 `HeNTeRia Chronicles Chapter 1 … Continue`；关闭 403ms、无残留。

### D. 清单、门禁、镜像
- 完整清单逐文件核对（`r249-t2-embed-wake\{sayoko,rux,hent}-manifest-compare-after-round106.json`）：
  - sayoko **4086 文件 / 450,027,368B same=true**
  - rux **1965 / 518,701,725B same=true**
  - HeNTeRia **292 / 274,799,599B same=true**
  - 未写 Scripts/Game.ini/Game.rgss3a/存档。
- Debug selftest **1777/1777 PASS**（`r249-t2-embed-wake\selftest-debug\logs\selftest-20261229-175507.log`）。
- H1.88.72 selftest **1776/1776 PASS**（`r249-t2-embed-wake\h-selftest\logs\selftest-20261229-181859.log`）。
- H CLI bridge 烟测：PID 6088、`echo:h-r106`、targetExitCode 0、309ms（`h-cli-bridge-x64.out.txt`）。
- 产品提交 `22b82faf`；H 安装 `1.88.72+22b82faff511490aaf3e3eef279599db879cfcaf`。
- E dist：复制 1.88.72（Setup/zip/win-x64），移除 1.88.67，保留 **1.88.68–1.88.72 五版**。
- 非推送节点：远端 main 仍 `a6400f84c568523216a32fc67860ab730f0dab64`；下次推送 **Round115**。

## 5. 边界与下一步

- 宿主嵌入 F8 面板已打开（sayoko）；**面板内交互（加钱/无敌）在宿主嵌入路径未复测**（Round104 仅在直注路径验证 gold 0→10000、god=true；如需宿主交互证据，下轮可在嵌入 F8 后按 ENTER/DOWN×2+ENTER 并 OCR/读值）。
- 首帧等待为固定 15s 纯等待（仅 VX Ace 嵌入路径）：VX Ace 嵌入到探针附加约延后 15s；rux/hent 回归仍在 WaitSec 90 内完成注入加载（Ruby 在约 50s 后执行）。后续可按引擎/版本调 `GTBOX_EMBED_FIRSTFRAME_WAIT_MS`。
- 兜底点击在测试中未成功唤醒（所有验证成功的运行均未进入兜底；`GTBOX_EMBED_WAKE=0` 可关闭）。其默认仅作用于 VX Ace 且 17.5s 后仍近黑（<20）的情形。
- 看门狗“探针导致黑屏”未真实触发；RGSS 探针仍未接统一 G1 桥/会话 token/HMAC 审计；`RgssInjectionClient` 无卸载；rux 宿主嵌入 F8 仍受命名/对话 busy 限制（本轮未重测）。
- 下一步：①在宿主嵌入 F8 面板上验证金钱/无敌真实改值（RGSSEval 或 OCR+内存/文件证据）；②rux 进入可操作 `Scene_Map` 后验证宿主嵌入 F8；③T2 收尾：探针接统一 G1 桥/HMAC 审计、卸载边界；④T3（MZ CDP + G4.1）规划；⑤下轮 Round107 继续文档/记忆，Round115 推送。

## 6. 证据文件清单

- 审计根：`G:\DeepSeek\gtbox-audit-20261224\r249-t2-embed-wake\`（Debug/H selftest 日志、CLI bridge 输出、三游戏清单对比、`r106-*.out.txt`、`sayoko-*.json`、`publish*.log`/`setup*.log`）。
- 宿主证据目录：`G:\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\`：
  - `sayoko-h18725-r106-sayoko-wait15\`（timeline/log/03-t*.png/ocr/result）
  - `rux-h18725-r106-rux-regress\`、`hent-h18725-r106-hent-regress\`
  - 诊断运行：`sayoko-h18725-r106-sayoko-{wake,wake2,wake3,click20,click25,click25i0,click23,nowake-click24,nowake-center,lateclick,noaction,firstframe,firstframe-i0,waitonly}\` 等
- 数据 live-map：`...\data\sayoko-h18725-r106-sayoko-wait15\live-map\44edec1f0038febd8756553da8f4a59e.json`
- 产品提交：`22b82faff511490aaf3e3eef279599db879cfcaf`（1.88.72 最终代码）；此前中间提交见 §3。
