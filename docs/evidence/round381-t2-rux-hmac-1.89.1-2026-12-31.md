# Round286 证据：H 1.89.1 rux（RGSS300，Scene_Map）悬浮层“修改”页 HMAC 作弊 UI 真机回归

日期：2026-12-31 10:1x–10:2x；轮次：Round286；产品/H **1.89.1**（源码 `337ba06ec891c8a97697bdef4541fc39cdc73a53`）；注入主线 T2 真机（作弊 UI 验收：GTBox 悬浮层“修改”页按钮→RgssInjectionClient.Eval→真实状态读回）；审计 `r381-t2-rux-1891`。

## 1. 条件
- H 1.89.1 runner（`run-host-test.ps1`，仅测试副本；隔离 data/home 于 `gtbox-compat-20261221\new-engines2`）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；样本 rux（鲁克斯利亚遗迹，RGSS300；宿主窗口标题显示“鲁克斯利亚遗迹”）。
- 使用真实按键导航到 Scene_Map（非夹具、非游戏内 F8、未安装脚本）；悬浮层按钮真实鼠标点击 + UIA 状态读取。
- 运行脚本：`rux_embed_overlay_hmac_audit.py`（复制到审计目录，仅改 RUNNER 为本地测试副本；runner 副本修正 PS5.1 环境/绝对工具路径，不改产品）。

## 2. 结果（`rux-hmac-overlay-result.json`、`host-run.out.txt`、`host-data-log.txt`）
- 首帧等待完成 15074ms luma=126.1；10:20:57 探针已附加（gameHwnd=0x40B60，HMAC-SHA256 会话 **`4a9b1bd94963a7a3`**）；10:21:28 30s 稳定等待完成 luma=126.3、注入桥已加载；`injectionLoaded=true`、`loadedAtSec=78.9`、`hostRestored=true`、`mapReady=true`。
- 负向认证：`legacyRun rc=-2013`（旧未认证入口已禁用）。
- **操作入口/真实读回**（GTBox 悬浮层“修改”页按钮，全部 `ok=true`）：
  - 初始：`金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项`
  - 点击 **金钱 +10000** → `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项`（gold=10000）
  - 点击 **无敌** → `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 1 项`（god=true）
  - 点击 **穿墙** → `金币 10,000 · 无敌 开 · 穿墙 开 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 2 项`（wall=true）
  - 点击 **全部恢复默认** → `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项`（god=false/wall=false/modified=0/gold保留10000）
- 4 条日志：`悬浮层修改器：金钱 +10000 / 无敌开关 / 穿墙开关 / 全部恢复默认（无敌/穿墙/不遇敌/移速） 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`。
- `hostTestExit=0`、`wmClose=true`、`elapsedSec=176.7`；无残留进程。
- 正常关闭日志再次出现 `WARN RGSS 探针软禁用线程创建失败`——游戏进程先/同时退出导致（探针随进程消失；存活目标软禁用已由 Round284 FORCE_DARK 外部探针调用 -2019/-2019/-2013 验证），不作为失败或成功证据。

## 3. 边界
- 本轮覆盖 rux RGSS300 场景内 4 个按钮（金钱/无敌/穿墙/恢复）；未在本轮点击“不遇敌/移速×N”（历史 sayoko 已覆盖，rux 1.88.76 也覆盖过 4 步）；未做长稳/多轮/强杀。
- 属注入主线 T2 作弊 UI 验收；无游戏内 F8、无脚本安装；不写游戏文件（日志“未写脚本”）；隔离 data/home，真实 `%APPDATA%\Godot` 最新写入仍 2026/12/30 17:55；本次测试 data/home `r381-*` 已清理；原样本未改。
- 未 push（记录提交后本地领先2，下一节点 Round295）。
