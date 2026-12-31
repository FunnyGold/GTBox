# Round294 证据：Round295 推送前最终核对（只读；H 1.89.3；含撤回 1.89.2 提交说明）

日期：2026-12-31 11:5x；轮次：Round294（非推送节点；下一轮 Round295 为每 10 轮推送节点）；审计 `r389-precheck-round295`。

- 未启动游戏/未注入/未触碰 APPDATA/未 push。
- G/E HEAD `ad79162a77a9dba4d4e3491901c3f749d0d7e024` 均 clean；E main=dev/main=`ad79162a`；E origin/main = 远端 main `5413afb999ea98efbb84782438ae9724307b65fa`（Round285 推送，未变）。
- `origin/main..main` **11 提交**待 Round295 推送（本轮预检 docs 提交后 **12** 提交）：
  1. `41186da3` Round285 推送节点记录
  2. `586a61f6` Round286 H1.89.1 rux 4 步 UI
  3. `d1e05797` Round287 H1.89.1 GoingFlat native 注入 7/7
  4. `d2374e86` Round288 H1.89.1 Mobhent native 注入 1/1
  5. `e78b996e` Round289 H1.89.1 pone native 注入 3/3
  6. `4fcc6623` Round290 H1.89.1 Justan native 注入 14/14（四桶矩阵齐）
  7. `132d3b16` Round291 H1.89.1 rux 全按钮（不遇敌/移速2×/4×）10 动作
  8. `53741b39` **fix 1.89.2** RGSS Dispose 存活检查（**本地撤回中间版**；FORCE_DARK 发现提前跳过竞态；G 产物删除、E dist 未收录；提交仅历史）
  9. `c520d11f` **fix 1.89.3** 修正第 8 项竞态（始终先 Disable；失败且进程退出才 INFO 跳过；成功 INFO 已软禁用）
  10. `fbd39d21` Round292 1.89.3 发布/H 安装/FORCE_DARK+正常关闭双真机验证
  11. `ad79162a` Round293 H1.89.3 rux 全按钮 + 正常关闭 INFO 跳过真实 UI 路径确认
- H GTBox/CLI 均 `1.89.3+c520d11feae61e69244e9f3d3d53247dd2e43d12`；E dist **1.88.98、1.88.99、1.89.0、1.89.1、1.89.3**（1.89.2 已撤回不收录；1.88.97 已按 5 版策略移除）。
- 实验二进制 G/E 一致（Round253 固定时间戳）：injector 421,888B `E98D542A…99AD`；DLL 27,648B `8BBDF214…954D`；host_stub 9,216B `E8900DB4…535E`；`injector.cpp` 38,089B `A275BAB5…E907E5`；RGSS 探针 `GTBoxRgssProbe32.dll` 40,960B `0550FE354F4B341FF0499427E5AFD3382133FFE5FFF084A3255859CF8A0DA909`。
- E 根仅 `.gtbox-audit-tmp`/`DSH`/`tools`；无残留进程；共享任务无 in_progress。
- 结论：Round295 仅从 E 镜像 `git push origin main`；推送范围含 1.89.2 中间提交（已撤回、E dist 不含其产物，会在推送证据说明），最终产品为 1.89.3；不 Release/tag/签名；推送记录提交留待 Round305。
