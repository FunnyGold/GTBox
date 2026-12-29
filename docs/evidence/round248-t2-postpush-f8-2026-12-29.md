# Round105 证据（注入主线，T2）：宿主嵌入 F8 流程阻断确认 + sayoko 嵌入黑屏“鼠标点击唤醒”对照

日期：2026-12-29（Asia/Shanghai）
轮次：Round 105（goal round 106；Round105 推送后的下一轮，非推送节点）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r248-t2-postpush-f8`
版本：1.88.71（本轮无产品源码/版本改动；H 仍 1.88.71；E dist 1.88.67–71）
本轮性质：**注入主线**（T2 真机诊断），非脚本安装/非字体分支。

## 1. 目的

Round104 已在 sayoko 直注验证 F8 面板/加钱/无敌/MapProbe；本轮解决两个 T2 遗留：
1. 在 GTBox 宿主嵌入路径让 rux F8 面板实际打开（推进对话/进入地图）；
2. 定位 sayoko 嵌入子窗黑屏（Round101 已证非 RGSS 注入）——测试鼠标点击/键盘输入是否能唤醒渲染。

## 2. 实验 A：rux 嵌入路径多 ENTER 推进对话后按 F8（H1.88.71 + `GTBOX_RGSS_INJECT=1`）

- 动作（tag `r105-rux-f8`）：UP@21s → ENTER@23s 进新游戏 → ENTER ×8（27–34s）推进对话 → F8（key 0x77）@50s；采样 10/36/52/58。
- 落盘 RGSS 日志（`rux-h18725-r105-rux-f8\gtbox-before-close.log`）：
  ```
  [15:35:57] 注入桥开始（PID 6040）
  [15:35:57] 画面稳定检测 luma=126.1 streak=2 waitMs=590
  [15:35:58] 探针已附加（gameHwnd=0x17104C，RGSS300/301 双库探针）
  [15:36:28] 30s 稳定等待完成 luma=47.3，开始执行 Ruby
  [15:36:28] 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
  ```
- 采样：t36 宿主短暂 `-32000` 屏外过渡（看门狗未误报）；t52/t58 宿主恢复，子窗 luma **48.33/48.31**，OCR 读到 **角色命名输入界面**：
  「泰尔 bb … A B C 漢 字 元 记 戾 才 扫 加 決 定 能 弓 与 9 巴 毛 旭 … 半 空 全 空」（泰尔名字输入/漢字选择/決定 等）。
- **F8 未打开 GTBox 面板**：F8 触发条件在 `Scene_Map#update` 且 `!$game_message.busy?`；此时 rux 处于角色命名输入界面（非 `Scene_Map` 可操作地图），F8 被忽略；无 Encoding 错误。
- 关闭：359/361/361ms、无残留；未改游戏文件（§4）。
- 结论：宿主嵌入 F8 仍未实际打开；需在真正进入 `Scene_Map` 可操作地图（跳过命名/对话）后验证。直注路径 F8 面板/加钱/无敌已在 Round104 验证。

## 3. 实验 B：sayoko 嵌入黑屏的鼠标/键盘唤醒对照（H1.88.71，`GTBOX_RGSS_INJECT=0` 不注入）

| 测试（tag） | 动作 | t36/t52 子窗 luma | OCR / 画面 | 结论 |
|---|---|---|---|---|
| r105-sayoko-click（点击+ENTER） | t22 点击游戏窗口中心 `(fx=0.5,fy=0.5 → screen 960,551)`；t25 ENTER | **82.06 / 82.19**；colors 409/417 | OCR `Select a file to load from. File 1 File 2 File 3 File 4 …`（游戏自己的存档读取界面） | **鼠标点击后画面恢复渲染**（非黑屏） |
| r105-sayoko-key（仅键盘） | t22 ENTER（不点击） | **0 / 0**；colors 1 | 子窗 OCR 空；宿主 luma 41.69/darkRatio 0.8047 | 仅键盘输入**不唤醒**，仍全黑 |
| Round101 r101-sayoko-noinject（无动作） | 无 | **0 / 0** | 子窗 OCR 空 | 基线黑屏 |

- 运行细节：click 测试宿主窗口在 t36 已回到 `320,110,1280,860`，子窗 `RGSS Player` 正常 `422,140,1075,822`；关闭 366/367/367ms、无残留。key 测试关闭 360/361/361ms、无残留。
- **结论**：`sayoko` 嵌入子窗黑屏（`GTBOX_RGSS_INJECT=0` 已排除 RGSS 注入）可被**鼠标点击游戏区域**唤醒并正常渲染/响应（点击+ENTER 打开存档界面）；仅键盘输入不能唤醒。根因指向**嵌入子窗未获得鼠标激活/未被要求重绘**（非探针/非脚本）。后续可在宿主嵌入流程加入受控激活/重绘（如对游戏子窗发送非交互式激活/重绘消息或安全区域提示点击）并复测；需避免误触发游戏内菜单/按钮。
- 与 RGSS 注入关系：在 sayoko 修复前，宿主嵌入路径会因该黑屏触发 fail-closed（不注入探针），属正确保护；直注 sayoko 不受此影响（Round103/104 已验 F8/加钱/无敌/MapProbe）。

## 4. 目录清单与零改动

- 本轮运行后完整清单核对（`r248-t2-postpush-f8\sayoko-manifest-compare-after-round105.json`、`rux-manifest-compare-after-round105.json`）：**sayoko 4086 文件/450,027,368 字节 same=true**；**rux 1965 文件/518,701,725 字节 same=true**；`HeNTeRia` 沿用 Round103 基线 292/274,799,599B（本轮未运行）。运行未写 Scripts/Game.ini/Game.rgss3a/存档；无残留 `Game`/`GTBox`。
- 说明：本轮两次 sayoko 嵌入（click/key）均 `GTBOX_RGSS_INJECT=0`，不加载探针、不执行 Ruby；rux F8 运行加载了探针/Ruby 但未写文件。

## 5. 门禁/状态

- 本轮无产品源码/版本改动，版本保持 **1.88.71**；Debug 1777 / H 1776 沿用 Round103 门禁；H 安装 `1.88.71+d0085297605a4b5475d387887b1e184a635c47a4`。
- 最近推送：Round105（远端 main `a6400f84c568523216a32fc67860ab730f0dab64`，范围 `dd6ae963..a6400f84`）；本轮非推送节点，下次 **Round115**。
- E dist 保持 1.88.67–71 五版；G/E 同步本轮文档提交（见最终状态）。

## 6. 边界与下一步（Round106）
- 宿主嵌入 F8 面板仍未实际打开（rux 命名输入界面非 Scene_Map；需要跳过命名/对话到可操作地图的自动化，或测试其它样本）；
- sayoko 嵌入黑屏根因锁定为“点击/鼠标激活可唤醒、键盘不唤醒”；尚未做产品修复/复测（若实现受控激活/重绘，需同时验证不误触游戏输入，并复测 `GTBOX_RGSS_INJECT=1` F8）。
- 看门狗“探针导致黑屏”路径未真实触发；RGSS 探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 无卸载；T2 完成度评估与 T3（MZ CDP+G4.1）规划待做。
- 下一步 Round106：①尝试在宿主嵌入 sayoko 后做安全激活/重绘（或鼠标点击安全角落/空白）验证能否消除黑屏并保持输入不误触，随后在 sayoko 嵌入路径验证 F8；②rux 命名输入自动化跳过或改用其它可操作场景验证宿主嵌入 F8；③评估 T2 收尾/接统一桥方案；④持续记录/镜像。

## 7. 证据文件清单
- `r248-t2-postpush-f8\r105-rux-f8.out.txt`、`rux-f8-actions.json`；`G:\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\rux-h18725-r105-rux-f8\`（timeline/log/PNG/OCR/result）
- `r248-t2-postpush-f8\r105-sayoko-click.out.txt`、`sayoko-click-actions.json`；evidence `sayoko-h18725-r105-sayoko-click\`
- `r248-t2-postpush-f8\r105-sayoko-key.out.txt`、`sayoko-key-actions.json`；evidence `sayoko-h18725-r105-sayoko-key\`
