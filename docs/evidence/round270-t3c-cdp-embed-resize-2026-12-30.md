# Round126 证据（注入主线，T3-C 原型补测）：CdpEmbedHostWindow 嵌入后宿主缩放/重排 + 修改器/翻译/重连/清理回归（1.88.81，无产品改动）

日期：2026-12-30 08:3x–08:4x（Asia/Shanghai）
轮次：Round 126（goal round 129；承接 Round125 推送节点；非推送节点，下次推送 Round135）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r270-t3c-cdp-embed-resize`
版本：产品保持 **1.88.81**（无代码改动；H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`）
性质：**注入主线（T3-C 原型补测）**：补测此前未验证的“嵌入后宿主窗口缩放/重排”——缩小宿主窗口后游戏是否仍正常渲染、悬浮层修改器/翻译开关是否仍可用、恢复尺寸与关闭宿主清理/清单。

## 1. 方法
- 审计脚本 `r270-t3c-cdp-embed-resize\mz_cdp_embed_resize_audit.py`：基于 r264 脚本，在初始宿主 OCR 后插入缩放步骤：`SetWindowPos(host, 0, 0, 0, 0, 980, 720, SWP_NOZORDER|NOACTIVATE)` → 等 2.2s → 宿主截图 OCR；`SetWindowPos` 恢复原尺寸（1280×860）→ 等 2.0s → 再 OCR；随后沿用悬浮层“修改”页 `2×`/`1×`、翻译关/开 OCR、自动重连、关宿主清理与清单对比。
- 环境：H 1.88.81，`--cdpembedhosttest=6a38d4746262b5f7548dc70a771fae14`（产品 `CdpEmbedHostWindow`），隔离 data/APPDATA/TEMP/USERPROFILE，`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；译文项目 3 条菜单术语复制到隔离 `data/projects`；不写 plugins.js。
- 排查：run1 脚本把 `host`（int hwnd）误写成 `host['hwnd']` → `TypeError`，审计 finally 清理（无残留）；改正后 run2 通过。

## 2. run2 结果（H `1.88.81+998f0d01…`；hostPid 31972；宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 6362332）
- 嵌入：`embedded=True`；日志 `[08:36:46] 启动原 exe 并等待本机回环调试端口…` → `[08:36:48] 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 52091，PID 8032）` → `译文注入完成（词典 3 条）` → 作弊面板 17168 字符 → 找到主窗口 → `已嵌入游戏窗口`。
- **初始宿主 OCR**（原尺寸 [320,110,1600,970]）：`… K•ngdom of Collars … 新 游 戏` → 中文命中 **新游戏**。
- **缩小到 980×720**（实际窗口 rect [320,110,1300,830]）等 2.2s：宿主 OCR `… K•ngdom of Collars Kingdom of Collars 新 游 戏 继 续` → 中文命中 **新游戏、继续**（游戏仍正常渲染，未黑屏/崩溃）。
- **恢复原尺寸**（rect [320,110,1600,970]）等 2.0s：宿主 OCR `… 新 游 戏` → 中文命中 **新游戏**。
- **悬浮层“修改”页**（操作入口=悬浮层按钮真点；真实状态=UIA 文本，宿主经 CDP 回读）：初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；`2×` → `… 游戏变速 ×2 · 非战斗 · 已修改 1 项`（`[08:37:06]` 日志 `MZ CDP 嵌入宿主：修改器：speed:2 → 游戏变速 ×2` + `MZ CDP 悬浮层修改器：… CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate…`）；`1×` → `… ×1 · 已修改 0 项`（`[08:37:11]`）。
- **翻译关/开**：`运行时翻译：开（点击关闭）` → 宿主 OCR `New Game Continue Options`（英文命中 new/continue/options、中文无）；`[08:37:18]` 远端断开 → `[08:37:18] CDP 已自动重连（第 1 次）`（端口 52091）；`运行时翻译：关（点击开启）` → `[08:37:28] 运行时翻译：开` → 宿主 OCR `… 新 游 戏`（中文命中 新游戏）。
- **收尾**：关宿主 WM_CLOSE → `hostExit=0`；+2s `Game.exe`=0、`GTBox.exe`=0；Kingdom 清单 **1753/1,144,631,692B same=true**；elapsed 69.5s；无残留。

## 3. 结论与边界
- **结论**：`CdpEmbedHostWindow` 嵌入后在宿主窗口尺寸变化（980×720 ↔ 1280×860）时游戏仍能重排并正常渲染（OCR 中文标题菜单），悬浮层“修改”页/翻译开关/自动重连/关闭宿主 `killGame:true`（0 残留）均正常；清单一致。
- 边界：仅一次缩小/恢复（非最小化/最大化/最大化还原/拖动跨 DPI 屏/多轮压力）；仅 Kingdom、标题画面（Yuuki Lv.1）、`2×`/`1×`/翻译关开；未测进入游戏/战斗/地图、其余修改器按钮、输入键鼠、Alt+Enter/全屏、多轮冷启；未修改产品代码（本轮为验证）。
- 状态：产品保持 1.88.81（H `1.88.81+998f0d01…`）；Debug1783/H1782 复用 Round123 门禁；E dist 1.88.77–81；G/E 同步 clean；未 push（非节点，下次 **Round135**）；共享任务无 in_progress。

## 4. 下一步 Round127
- 继续 T3-C/T3-B 余项（真实嵌入失败回退到 ElectronHostController 工具栏/仅打开、加载条/取消、输入键鼠、Alt+Enter/全屏、多轮冷启、进入游戏/地图后补测其余按钮）或开始 T4 Unity Mono 规划；Round135 推送准备。
