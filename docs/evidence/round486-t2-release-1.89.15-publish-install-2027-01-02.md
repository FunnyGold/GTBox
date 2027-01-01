# Round388 证据：1.89.15 正式发布构建（publish.ps1 + Setup）与安装 H（H selftest/UI 复核待下一轮）

- 日期：2027-01-02；轮次：Round388（goal round 387 自动轮）
- 发布流程：补齐 `publish.ps1` 默认版本 1.89.15（提交 1146ff12）；运行 `publish.ps1`（clean HEAD 1146ff12，372,336ms，exit0）→ 生成 `dist\GTBox-1.89.15-win-x64`（GTBox.exe 74,708,162B / gtbox-cli.exe 76,562,345B，ProductVersion `1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31`，build-info.json/checksums.txt/docs/g1/own-locale/tests/README）与 `GTBox-1.89.15-win-x64.zip` **111,786,014B**；运行 `dist/setup_pkg/build_setup.ps1`（59,517ms，exit0，来源核对 clean commit=1146ff12）→ `GTBox-1.89.15-Setup.exe` **100,802,067B**。
- 安装 H：`GTBox-1.89.15-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR=H:\Game\Other\GTBox` → exit0（35,535ms）；**H app 74,708,162B、CLI 76,562,345B，均 `1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31`**；无残留进程。
- E dist：已复制 1.89.15 Setup/zip 到 E dist，并移除 1.89.10 Setup/zip（E dist 保留最近 5 版 1.89.11–1.89.15）。
- 未完成：H 1.89.15 selftest 未运行；`gtbox-update.json` 未更新（release_github.py 生成/上传需单独授权）；H 真机 UI 复核未做（sayoko 成功保持、rux/HeNTeRia 新失败提示、8 按钮抽检）；未 Release/tag/签名；推送记录提交与后续 push 留待 Round395。
