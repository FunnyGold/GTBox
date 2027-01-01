# Round387 证据：1.89.15 打包/安装前置条件核查（阻断，未打包/未安装 H）

- 日期：2027-01-02；轮次：Round387（goal round 386 自动轮）
- 已完成（承接 Round386）：版本 bump 1.89.15（3 csproj + GTBox.iss）、release-notes-1.89.15.md、Release 构建 App/CLI 0 错误（ProductVersion 1.89.15+f68d0e78…）。
- 本轮核查的阻断点：
  1. 3 个 csproj 未内置 `PublishSingleFile/SelfContained/RuntimeIdentifier` 发布属性（需以明确的 publish 参数/既有发布流程生成单文件 exe）。
  2. `ISCC` 不在 PATH；`C:\Program Files (x86)\Inno Setup*`、`C:\Program Files\Inno Setup*` 未找到 Inno Setup 7 安装目录；GTBox.iss 需要 Inno Setup 7 编译 Setup.exe。
  3. `dist\GTBox-1.89.14-win-x64` 目录内容包括 GTBox.exe(74,707,298B)、gtbox-cli.exe(76,562,345B)、docs/、g1/、own-locale/、tests/、build-info.json、checksums.txt、README.md；1.89.15 需按同样布局 publish/复制并重新生成 build-info/checksums；E dist 保留最近 5 版。
  4. `tools/release_github.py` 仅生成更新清单并上传 GitHub Release（真实上传需授权），不负责 bump/publish/Setup/zip/安装。
- 未完成：`dist\GTBox-1.89.15-win-x64` 目录/Setup.exe/zip/gtbox-update.json 未生成；E dist 仍 1.89.10–1.89.14；**H 仍 1.89.14+ff210578…，未安装 H 1.89.15、未做 H selftest/H 真机 UI 验收**；未 Release/签名。
- 下一步（Round388+）：定位 Inno Setup 7（ISCC.exe）与既有 publish 参数→发布 1.89.15 win-x64 目录→生成 build-info/checksums/update→编译 Setup/zip→E dist 保留 5 版→安装 H 1.89.15→H 隔离 selftest→H 真机 UI 验收（sayoko 成功保持、rux/HeNTeRia 失败提示、8 按钮抽检）。在 H 安装前不得宣称修复已在 H 生效。
