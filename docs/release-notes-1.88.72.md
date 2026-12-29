# GTBox 1.88.72 发布说明（Round106，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（T2：VX Ace 嵌入首帧等待与注入时序修复；**宿主嵌入路径 F8 修改器面板首次真机打开**）
上次 GitHub 推送：Round105（`a6400f84`）；下次推送节点：Round115。

## 背景（Round106 真机对照修正）

Round105 曾观察到“sayoko 嵌入黑屏后鼠标点击可唤醒、仅键盘不行”，据此 1.88.72 初版加入自动点击唤醒。Round106 进一步做无动作/无采样对照后得到更准确的结论：

- **完全无动作、无宿主采样时，sayoko 嵌入后由游戏自行完成首帧渲染**：宿主显示后约 13.8–15.1s，子窗 luma 由 0 变为 **204.7**（OCR 标题 `sayoko`），并保持亮屏。
- **首帧前任何输入（鼠标/键盘）或宿主每 500ms 的 luma 采样循环都会打断该渲染**，之后持续黑屏（多组对照：无动作→亮；仅等待采样不点击→黑；采样+点击→黑；首帧前点击/ENTER→黑）。
- 原 `InitRgssInjectionAsync` 在嵌入后 4s 就启动，并以 500ms 间隔轮询 luma 等待“稳定亮帧”（12s）；对 sayoko 而言这段轮询恰好阻止了首帧渲染，导致亮帧检测超时 → fail-closed 跳过探针注入（未加载探针/未执行 Ruby）。

## 变更（提交 `22b82faf`，1.88.72）

`src/GTBox.App/NativeHostWindow.xaml.cs`：

1. **`WaitEmbeddedFirstFrameAsync`（替代自动点击唤醒）**：
   - 仅 VX Ace 且嵌入子窗、宿主可见时执行；
   - 宿主显示后先**纯等待 15s（`Task.Delay`，不采样、不发送输入）**，随后单次采样 luma：`≥20` 即判定首帧完成并写日志 `嵌入首帧等待完成：…ms 后 luma=…（纯等待期未采样/未发送输入，游戏自行渲染）`；
   - 仍近黑则再等 2.5s 复测一次；
   - 仍黑且未禁用时，才作为**兜底**激活宿主并向客户区安全区域 `(0.85,0.15)` 发送一次受控点击（保存/恢复光标）并复测（只一次，日志记录 rect/坐标/前台窗口）；失败停止自动操作。
   - 诊断开关：`GTBOX_EMBED_FIRSTFRAME_WAIT_MS` 调纯等待时长（默认 15000，1000..60000）；`GTBOX_EMBED_WAKE=0` 禁用超时兜底点击。
2. **注入启动移到首帧等待之后**：`GTBOX_RGSS_INJECT=1` 且未安装作弊脚本的 VX Ace 游戏，在首帧亮屏日志之后才启动 `InitRgssInjectionAsync`；其“4s 缓冲 + 稳定亮帧检测（2 次≥20）→ 探针附加 → 30s 稳定等待 → Ruby”在亮屏后快速通过（约 1s 完成亮帧检测）。
3. 版本号 bump 到 1.88.72（六文件）。

## 真实验收（H1.88.72+22b82faf，隔离 data/APPDATA，junction 不复制游戏目录）

### A. sayoko 嵌入路径：首帧自行渲染 + 注入桥加载 + **F8 面板打开**（`r106-sayoko-wait15`，`GTBOX_RGSS_INJECT=1`，无手动点击，仅 F8@78s）

落盘日志（`gtbox-before-close.log`）：
```
[18:00:49] 启动加载完成：宿主已显示（sayoko）
[18:01:04] RGSS: 嵌入首帧等待完成：15085ms 后 luma=204.7（纯等待期未采样/未发送输入，游戏自行渲染）
[18:01:08] RGSS: 注入桥开始（PID 25484）
[18:01:08] RGSS: 注入桥：画面稳定检测 luma=204.3 streak=2 waitMs=576
[18:01:09] RGSS: 注入桥：探针已附加（gameHwnd=0x3137E，RGSS300/301 双库探针）
[18:01:40] RGSS: 注入桥：30s 稳定等待完成 luma=207.3，开始执行 Ruby
[18:01:40] RGSS: 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
```
- 亮屏确认：t40/t58/t70 子窗 luma **204.45 / 205.66 / 205.58**、OCR `sayoko` 标题；
- **F8@18:01:49**：t80/t88 子窗 luma **93.55 / 93.87**、colors 637/642；OCR 读到 GTBox 面板：`金钱+1万 … 全员恢复 / 无敌：关 / 不遇敌：关 / 移速：1x / 物品/武器/防具 / 技能 / 开关 / 变量 / 传送（地图） / 关闭 / 金钱： / 地图：96 / GTBox 1.3.9`；
- **实时地图 JSON 真实生成**：`data\sayoko-h18725-r106-sayoko-wait15\live-map\44edec1f0038febd8756553da8f4a59e.json`（1380B）：`id=96 name="D 标题" 17×13 player(1,0,d2)`、8 个事件；
- 关闭：gameGone 409ms / hostGone 410ms；无残留。

### B. rux 回归（`r106-rux-regress`，`GTBOX_RGSS_INJECT=1`，无手动动作）
- 首帧等待 **15076ms** 后 luma=126.1（标题画面，OCR「新的游戏/退出游戏/继续游戏」）；**无兜底点击日志**；
- 18:03:57 探针已附加；18:04:28 `注入桥已加载`（luma=126.2）；关闭 390ms；无残留。

### C. HeNTeRia 回归（`r106-hent-regress`，`GTBOX_RGSS_INJECT=1`，无手动动作）
- 首帧等待 **15073ms** 后 luma=177.4（标题画面，OCR `HeNTeRia Chronicles … Continue`）；**无兜底点击日志**；
- 18:06:11 探针已附加；18:06:42 `注入桥已加载`（luma=177.3）；关闭 403ms；无残留。

### D. 清单与门禁
- 三游戏完整清单逐文件一致：sayoko **4086/450,027,368B**、rux **1965/518,701,725B**、HeNTeRia **292/274,799,599B**，均 `same=true`；
- Debug selftest **1777/1777 PASS**（`r249-t2-embed-wake\selftest-debug\logs\selftest-20261229-175507.log`）；
- H release selftest **1776/1776 PASS**（`...\h-selftest\logs\selftest-20261229-181859.log`）；
- H CLI bridge 烟测：PID 6088、`echo:h-r106`、targetExit 0、309ms；
- H 安装：`1.88.72+22b82faff511490aaf3e3eef279599db879cfcaf`；E dist 保留 **1.88.68–1.88.72 五版**（移除 1.88.67）；G/E 同步、clean；未 push（远端 main 仍 `a6400f84…`）。

## 边界

- 宿主嵌入路径 F8 面板本次已真实打开（sayoko）；**面板内按键交互（加钱/无敌）在宿主路径尚未复测**（仅 Round104 直注路径验证 gold 0→10000、god=true）。
- 首帧等待为固定 15s 纯等待：VX Ace 嵌入启动到探针附加约延后 15s（可接受，仅影响 opt-in 注入；非注入/默认路径不受影响，仅增加 15s 的兜底点击前等待）。
- 超时兜底点击在测试中未成功唤醒（测试均未超时/或点击太早无效），保留为最后兜底并记录日志；`GTBOX_EMBED_WAKE=0` 可禁用。
- rux/HeNTeRia 的宿主嵌入 F8 仍未确认（rux 开场命名/对话 busy；非本次变更范围）；看门狗“探针导致黑屏”路径未真实触发；探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 无卸载。
- 未 Release、未签名、未推送（下次推送 Round115）。
