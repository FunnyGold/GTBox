# GTBox 1.88.71 发布说明（Round103，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（T2：真实注入 F8 面板/实时地图 JSON 验收；Core 编码首行 + live-map 目录修复）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105（下一轮）。

## 变更（提交 `d0085297`）

### 1. `RgssCheats.BuildRubyScript` 最终输出统一首行 `# encoding: UTF-8`
- 修正 Round102 前缀位置：FontFix/MapProbe 全部拼接完成后统一前置 `# encoding: UTF-8`，Core API 输出首行即 magic comment（15,684 字符/16,349 字节）；不再依赖宿主 snippet 二次补丁。

### 2. 纯注入路径创建 `live-map` 输出目录
- `NativeHostWindow.InitRgssInjectionAsync` 执行 Ruby 前 `Directory.CreateDirectory(RgssMapProbe.OutputDir(_game))`；修复未安装脚本/未点传送时 `MapProbe` 的 `File.open` 因目录缺失被 rescue 静默吞掉、`live-map/<gameId>.json` 永不生成的问题。

## 真实验收

### A. sayoko 直注 F8 面板 + MapProbe（真实探针 v3 + 真实 BuildRubyScript + F8/ENTER 按键）
- 未做 `::` 根命名空间变换时 `evalReturnCode=6`，F8 不生效（ENTER 打开游戏存档界面）；按宿主规则变换后 `evalReturnCode=0`：
  - **F8 打开 GTBox 面板**：OCR 读到「无敌：关 穿墙：关 不遇敌：关 移速：1x 物品/武器/防具 技能 开关 传送（地图） 关闭」「地图：96 … GTBox 1.3.9」；ENTER 后面板重绘（具体加钱数值未用 OCR 数值对比确认）。
  - 预建 `live-map` 目录后 `MapProbe` 写出 `sayoko-r103.json`：`id=96 name="D 标题" width=17 height=13 player={x:1,y:0,d:2}`、8 个事件、cells 正常。
- 说明：直注验证真实注入脚本/面板/MapProbe；宿主嵌入路径 F8 见下。

### B. H1.88.71 嵌入 rux 新游戏（UP+ENTER 进新游戏，隔离 data/APPDATA，junction 不复制）
- 落盘日志：`15:13:46 注入开始 → 画面稳定 luma=126.2 wait593 → 探针已附加 → 15:14:17 30s luma=116.2 → 注入桥已加载`；切全屏短暂屏外期间看门狗不误报；t50/58 子窗 luma=115.02/115.03、对话 OCR「行会职员第一次来这里吗？」；F8 因 message busy 被忽略，无 Encoding 错误；关闭 355/357/357ms 无残留。
- **live-map JSON 真实生成**：`data\rux-h18725-r103-rux-map\live-map\4c197c2c1c14b89039969f0cbd764876.json`（2841B）：`id=3 name="冒険者ギルド" width=25 height=20 player={x:20,y:9,d:8}`、events 含「出口」「行会职员」等。
- 运行后三游戏完整清单逐文件一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、HeNTeRia 292/274,799,599B（same=true）；未写 Scripts/Game.ini/Game.rgss3a/存档。

## 门禁与镜像
- Debug selftest **1777/1777 PASS**；H release selftest **1776/1776 PASS**（`r246-t2-f8-maptest\h-selftest\logs\selftest-20261229-151744.log`）。
- H 安装 `1.88.71+d0085297605a4b5475d387887b1e184a635c47a4`（GTBox/CLI 一致）；H CLI bridge 烟测 PID 5376/`echo:h-r103`/exit0/298ms。
- E 镜像 dist 保留 **1.88.67–1.88.71 五版**（移除 1.88.66）；G/E 已同步；未 push（Round103 非节点轮；main 仍 `dd6ae963`）。

## 边界

- GTBox **宿主嵌入路径**的 F8 面板实际打开仍未确认（rux 长对话 message busy；需无 busy 场景或 sayoko 嵌入黑屏修复）；sayoko 嵌入黑屏根因未定位（已证非 RGSS 注入）；看门狗“探针导致黑屏”未真实触发；探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 无卸载。
- 未 Release、未签名、未推送（下次推送 Round105）。
