# Round362 T2 Stage2 M3.5：StatePath 补充平面 emoji（代理对）与长文件名路径

- 日期：2027-01-01
- 轮次：文档 Round362（goal round 361 自动轮；审计 **r489**）
- 性质：**T2 Stage2 M3.5 Unicode 状态路径边界验证（实验宿主/实验探针协议预研）**；操作入口是真实 rux 实验宿主与 FPC 测试套件，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r489-t2-stage2-m3-unicode-long`（manifest **103** 文件全部一致；`src/` 24、`fixtures/` 10）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **71,763B** SHA-256 `e3fe86f66da903e2ef81325b22cbe78871bda9c7fe33c15358ed2a9c467fbbff`。
- 两个会话的状态文件名由 `g1-状态-1.json`/`g1-状态-2.json` 改为：
  - `g1-状态-😀-` + 30 个 `长` + `-` + 50 个 `x` + `-1.json`（第二会话 `-2.json`）；
  - 每轮完整路径长度（UTF-16 码元）**188 / 192 / 189**（real 模式 / running 模式 / fast 模式），低于 Windows MAX_PATH 与探针配置上限 255 WideChar。
- 新增断言：状态路径含 **😀**（U+1F600，UTF-16 代理对 / UTF-8 4 字节）；路径长度 **180–250**；保留原有“非 ASCII 段”“state_read 后宿主 File.Exists(statePath)”断言。
- 探针未改：源码仍 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；`Program.cs` 未改：28,639B SHA `2478de2e…3de7`；产品资产仍 40,960B SHA `0550fe35…0909`。
- 说明：探针既有 `WideCharToMultiByte(CP_UTF8)` 与 `GetFileAttributesW/DeleteFileW/CreateFileW+ReadFile` 已支持代理对；本轮用真实 rux 的 Ruby `File.open` 写入验证 4 字节 UTF-8 路径可用。

## 2. 验证结果（r489）

- **真实 rux 默认 3×74 PASS**（PID 22700 / 64312 / 65036；20,377 / 19,973 / 19,776 ms；`wm_quit(1)` exit0）：
  - 状态路径长度 **188 UTF-16 码元**；emoji 与长路径断言每轮通过；`state_read` 后宿主在 Unicode 路径看到状态文件；
  - bootstrap +77/+78 顺序共存、pending G1Stop/Disable、Unicode 状态读写全部保持。
- **真实 rux running-disable（sleep 6）3×77 PASS**（PID 60908 / 57504 / 54980；25,737 / 25,798 / 25,795 ms）：
  - 路径长度 **192**；-2106 1501/1502/1500ms；EOF 6003/6005/6006ms；第二次 Disable 4/3/4ms→0。
- **真实 rux running-disable-fast（sleep 3）3×77 PASS**（PID 63436 / 63668 / 54388；22,765 / 22,894 / 22,939 ms）：
  - 路径长度 **189**；-2106 1500/1501/1501ms；EOF 3006/3038/3037ms；第二次 Disable 3/3/5ms→0。
- 回归：lifecycle **3×13**（2,377/2,288/2,291ms）、nonce **3×14**（39,466/38,844/38,844ms）、initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r489-t2-stage2-m3-unicode-long`，manifest **103** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 长路径只测到 **188–192 UTF-16 码元**，未测接近 255 WideChar/Windows MAX_PATH 的边界、UNC 长路径、更长文件名；emoji 只测单个 U+1F600，未测其他 4 字节/罕见文字/多个 emoji。
- 其他未验/未修：G1 队列命令 pending/running 期间真正并发 bootstrap +77（当前仅顺序交错）、`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O、Disable 约 1.5s 临界竞争、真实效果/F8/实时地图。
- 仍为实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**）。

## 4. 下一步

1. 继续 T2 收尾：评估并发 +77/+78 交错、Unicode 接近上限/多代理对/UNC 边界、1.5s 临界竞争。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round365**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
