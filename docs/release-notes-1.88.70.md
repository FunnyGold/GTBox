# GTBox 1.88.70 发布说明（Round102，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（T2 修复注入 Ruby 首行编码 magic comment；rux F8 实战验证；含 1.88.69 看门狗误报修复）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105。

## 变更

### 1. 注入 Ruby 首行强制 `# encoding: UTF-8`（修复 rux F8 `Encoding::CompatibilityError`）
- 根因：`RgssCheats.BuildRubyScript` 首行是 `RgssFontFix` 注释，模板里的 `# encoding: UTF-8` 不在首行，Ruby 不识别为 magic comment；RGSSEval 按 ASCII-8BIT 解释中文面板文字，与游戏 UTF-8 字符串拼接时报 `incompatible character encodings: UTF-8 and ASCII-8BIT`。
- 修复：`RgssCheats.BuildRubyScript` 返回前置 `"# encoding: UTF-8\n"`；`NativeHostWindow` 注入 Eval snippet 时若首行不是 `# encoding:` 再补一行。
- 实测：H1.88.69 rux 按 F8 弹 Encoding 错误；H1.88.70 相同操作不再报错。

### 2. 看门狗切全屏误报修复（1.88.69，提交 `0b609dfa`）
- 亮度采集对屏外/不可见窗口（如 `-32000`）返回不可用(-1)；近黑阈值 3 次→5 次。修复进入新游戏切全屏时被误判黑屏中止 Ruby 的问题。

## rux 嵌入 F8 真机实验（H + `GTBOX_RGSS_INJECT=1`）

| tag / H 版本 | 动作 | 结果 |
|---|---|---|
| r102-rux-f8d / 1.88.68 | UP 21s→ENTER 23s | 切全屏时 3s luma=0 误报中止 Ruby（注入未加载）；恢复后子窗 luma=115、对话可读 → 修复看门狗 |
| r102-rux-f8e / 1.88.69 | UP→ENTER→F8 49s | 看门狗不再误报；注入桥已加载（luma=116.2）；F8 后游戏弹 `Encoding::CompatibilityError: UTF-8 and ASCII-8BIT` → 修复编码 |
| r102-rux-f8f / 1.88.70 | UP→ENTER→F8 49s | 注入桥已加载；F8 后**无编码错误**；但仍在对话「行会职员第一次来这里吗？」（message busy），F8 被忽略，面板未打开 |
| r102-rux-f8g / 1.88.70 | UP→ENTER→ENTER 44s→F8 50s | 对话继续（「行会职员那么，可以在这里写上您的名字吗？…」），F8 仍被消息窗口忽略；无错误；无残留 |

- 结论：看门狗误报与编码错误两个真实缺陷已修复；**F8 面板尚未在 rux 嵌入路径实际打开**（长对话消息 busy 时 F8 被游戏忽略，与 HeNTeRia 历史一致），不把“无错误”当作“面板已验证”。
- 所有 F8 运行关闭 341–371ms、无残留；运行后三游戏完整目录清单逐文件一致（sayoko 4086/450,027,368B、rux 1965/518,701,725B、HeNTeRia 292/274,799,599B，same=true），未写 Scripts/Game.ini/Game.rgss3a/存档。
- Debug selftest **1777/1777**；H release selftest **1776/1776**（`r245-t2-watchdog-f8\h-selftest\logs\selftest-20261229-144501.log`）；H 安装 `1.88.70+3ed30b036ab2b1276faa0452b6831499d7288250`；H CLI bridge 烟测 PID 20412/`echo:h-r102`/296ms。
- E 镜像 dist 保留 **1.88.66–1.88.70 五版**（移除 1.88.64/65）；G/E 已同步；未 push（Round102 非节点轮）。

## 边界

- F8 面板/开关/加钱与实时地图真实交互未完成（rux 对话 busy；下一步在无 busy 场景验证）；sayoko 嵌入黑屏（非 RGSS 注入）根因未定位。
- 探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 私有远程线程、无卸载；无 x64 RGSS。
- 未 Release、未签名、未推送（main 仍 `dd6ae963`）。
