# GTBox 1.88.86 发布说明（Round136，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T4-B 余项）**：XUnity 安装器**下载源 SHA-256 校验**——从官方源下载 BepInEx / XUnity 的 zip 后先校验 SHA-256，再解压安装；哈希不匹配/格式非法/读取失败时**拒绝解压并返回失败**，由既有安装事务（备份 `_gtbox_backup\xunity-<时间戳>`）自动回滚到安装前。覆盖 4 个固定下载源：BepInEx 5.4.23.2 win x64、XUnity.AutoTranslator-BepInEx 5.6.1、XUnity BepInEx-IL2CPP 5.6.1、BepInEx 6 IL2CPP be.793（`--il2cpp-auto` 仍未验证，仅哈希常量与校验逻辑就位）；离线 `--from` 目录安装路径不变（本地目录不带 zip 哈希）。
产品提交：`dbbed72d0a8c13e2d3bb16c40076a5adefdb1f5c`（1.88.86）；H 安装 `1.88.86+dbbed72d0a8c13e2d3bb16c40076a5adefdb1f5c`。
上次 GitHub 推送：Round135（`57380a42`）；下次推送节点：工作轮 Round145。

## 变更（1.88.86）
- `src/GTBox.Core/CommandLine/XUnityInstallCommand.cs`：
  - 4 个下载 URL 常量改 `public const`；新增 `BepInEx5Sha256`=`f752ce4e838f4c305b9da1404b6745f2cff23b8bfd494f79f0c84d0a01f59b46`（BepInEx_win_x64_5.4.23.2.zip，637,157B）、`XUnityBepInExSha256`=`fbb7d1bbe2c7cc168da6dccbc500fb74786a85a548f52495c8a1592ac46407f5`（757,920B）、`XUnityIl2CppSha256`=`9d6b26e9d4957459bdb64b6d4852edb39cd5e8d31c28e0a157cefd6510ada811`（760,878B）、`BepInEx6Il2CppSha256`=`5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4`（34,339,235B）。XUnity 两项与 GitHub release API `assets[].digest` 的 `sha256:` 一致；BepInEx 项由 2026-12-30 实际下载复核。
  - `ExpectedSha256For(url)`（URL→期望哈希，未知源返回 null）；`VerifySha256(file, expectedHex, out actualHex, out error)`（64 位十六进制、大小写不敏感；不匹配/格式非法/文件不存在返回 false）。
  - `InstallZip`：下载完成、解压之前，对已知源校验；通过打印 `SHA-256 校验通过（<hash>；<KB>）`，失败打印 `SHA-256 校验失败：<原因>；已拒绝解压安装` 并 return false（临时 zip 由 finally 清理）；安装整体 `ok=false` 时走既有失败路径并自动回滚。帮助文本增加“从官方源下载的 zip 会校验 SHA-256…”。
- `src/GTBox.App/SelfTest.XUnity.cs`：新增断言 `[PASS] XUnity 下载包 SHA-256：已知源哈希常量齐全/匹配通过/不匹配拒绝/格式非法与缺失文件拒绝`（Debug 1787/1787，H 1786/1786）。
- 版本 1.88.86（六文件）。

## 验证与边界
- 真机（`r280-t4b-hash-verify`，Bastion 工作副本，H 1.88.86 CLI，隔离 data/home，不传 `--from`）：`xunity --prepare --game work\game --force --port 18791 --tmp-cjk-font none` → **exit 0（5.41s）**：BepInEx 5 与 XUnity 下载后均 `SHA-256 校验通过`（哈希见上）、安装完成（622KB/740KB）、导出16条、health exit0 `基础组件齐全`；`xunity --uninstall` → exit0 回滚（备份 `_gtbox_backup\xunity-20261230-123545-363`）。安装后 6 个关键文件（winhttp.dll/BepInEx.dll/XUnity Plugin.BepInEx+Core/doorstop_config.ini/.doorstop_version）哈希与 bastion-run 历史安装一致。
- 边界：不匹配/回滚路径本轮由自测（VerifySha256）+ 既有 Round129 失败自动回滚证据覆盖，未做真实“篡改网络包”攻击测试；IL2CPP 两个源仅下载/常量/自测，未执行 IL2CPP 安装；`--from` 离线目录仍无法校验源 zip 哈希。
- 证据：`docs/evidence/round280-t4b-hash-verify-2026-12-30.md`。
