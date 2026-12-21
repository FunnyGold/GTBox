# compat-new-engines2：SRPG / VX Ace / Kirikiri / GameMaker 尾逗号 triage 工具

详见报告 `docs\evidence\new-engines2-triage-2026-12-21.md`。本目录只做只读 triage 与真机隔离验收，不改共享产品源码。

- `run-host-test.ps1`：启动 H 安装版 `H:\Game\Other\GTBox\GTBox.exe`（1.87.25），构造独立 `GTBOX_DATA_DIR`/APPDATA/TEMP 与仅含隔离副本的 library，UIA 点击「注入运行」，多时点截图/OCR/几何，真实输入，关闭并测返回/残留。
  - 例：`& tools\compat-new-engines2\run-host-test.ps1 -Key netoria -SampleOffsets '10,22,36,52' -WaitSec 60`
  - 动作：`-ActionsJson '[{"atSec":19,"type":"click","target":"game","x":0.5,"y":0.5},{"atSec":25,"type":"key","key":"ENTER"},{"atSec":51,"type":"wheel","target":"game","delta":-120,"repeat":3}]'`
  - 诊断 A/B：同 shell 先 `$env:GTBOX_RGSS_INJECT='0'` 可禁 RGSS 运行时注入；`-Tag noinject` 分目录留档（否则会清理同名 `evidence\<key>-h18725`）。
  - 需 UTF-8 BOM（Windows PowerShell 5.1）；已保留。
- `bare-launch.ps1`：隔离副本裸启动对照，输出窗口/截图/OCR/退出码；例 `-Key rux -ExeRel Game.exe -WaitSec 38 -ShotTimes '6,15,25,35'`。
- `json-probe\`：独立 .NET 10 探针，引用 Release `GTBox.Core.dll` 副本，验证 `AllowTrailingCommas` 对 wifes_bedroom 两 JSON 的通过条数及规范化后严格 JSON 往返文本等值。`cd tools\compat-new-engines2\json-probe; dotnet run -c Release --project .`；本轮输出存放于 `new-engines2\evidence\json-probe.txt`。

运行期数据全部在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-engines2\`（games/data/home/evidence），不在仓库、不写 H 真实数据。脚本启动前若检测到已有 `GTBox.exe` 会中止以避免串扰。
