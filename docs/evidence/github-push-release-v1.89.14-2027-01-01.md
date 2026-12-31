# 证据：2027-01-01 用户授权 GitHub 推送与 Release v1.89.14（含推送节奏确认每 10 轮）

日期：2027-01-01；性质：用户指令发布（非轮次目标）；产品/H **1.89.14**（构建提交 `ff21057889877b36eaf832db5615668f9bb4fb8c`，本操作无产品改动）；审计 `r435-github-push-release-v1.89.14`。

## 1. GitHub main 推送
- 推送前：G/E HEAD `0cd36131`（pre-release docs：1.89.14 更新说明定稿 + 目标/计划明确“每 10 轮推送，不是每 5 轮” + 本次 Release 授权），均 clean；E ahead=12；远端 main `027a4a2b9e9c2bf62f86b1bcf8aebb6fb0aaa787`。
- 从 E 镜像推送：`git -C E push origin main` exit0：**`027a4a2b..0cd36131  main -> main`**（12 提交）；远端 main=`0cd36131390dc4894781e94c4707e186bccf708c`；ahead_after=0；未使用 force。
- 推送范围见 `r435/will-push.txt`（Round326–333 及 1.89.14 定稿文档）。

## 2. GitHub Release v1.89.14
- 使用仓库正式发布工具 `tools/release_github.py 1.89.14`；因现有 1.89.14 产物构建来源提交为 `ff210578…`（当前 main 已有后续文档/实验测试提交），在临时 detached worktree（HEAD=`ff210578…`）运行；从 G dist 复制现有 `GTBox-1.89.14-Setup.exe`、`GTBox-1.89.14-win-x64.zip`，并以当前最新 `docs/release-notes-1.89.14.md` 覆盖 worktree 内 notes（仅此文件 dirty，显式 `--allow-dirty`；脚本对内嵌版本/来源提交/资产大小与 SHA-256 校验均通过）。
- 结果：**Release 已公开** https://github.com/FunnyGold/GTBox/releases/tag/v1.89.14 （tag `v1.89.14`，name `GTBox 1.89.14`，target_commitish `ff21057889877b36eaf832db5615668f9bb4fb8c`，draft=false，prerelease=false）；API 回读 3 assets 全部 `state=uploaded` 且 digest 一致：
  - `GTBox-1.89.14-Setup.exe` 100,682,515B sha256 `96ecb948a2d2f035328fb5f45e682fe0f3ff8b58c622ff471576a74631175f08`
  - `GTBox-1.89.14-win-x64.zip` 113,023,061B sha256 `ccee0e5e8814f9fceddf31e42af3e74078e02ac3eb6ce0b69c478117b6e50fac`
  - `gtbox-update.json` 2,952B sha256 `de57513e3892b93f6846d37c511b37a6efb64016a52c9d6bd15130daeacaaf8c`
- `gtbox-update.json` 已复制到 `G:\AI\DeepSeek\GTBox\dist` 与 `E:\LinShi\AI\DSH\软件\GTBox\dist`（G/E及r435三处哈希一致）；body 含 GitHub Release 行（1665 字节）。
- 临时 worktree 已移除（`git worktree remove --force` + prune）；G/E worktree 仅剩主仓与历史 `gtbox-ntragent-wt`；无残留发布工作区。

## 3. 推送节奏修正/确认
- 用户 2027-01-01 指示“目标里的每 5 轮推送一次改成每 10 轮推送一次”。核查当前目标/全部当前文档：原已均写“每 10 轮推送一次”，未发现“每 5 轮/5轮推送/每五轮”残留文本；已在该 pre-release docs commit 的目标 §5.1 与计划 §1.3 明确写为“**每 10 轮，不是每 5 轮**”，并记录本次 Release 为用户 2027-01-01 明确授权；运行记忆已写入“GTBox 推送节奏为每 10 轮一次 GitHub（不是每 5 轮）”。
- 目标 objective 原文已为“每 10 轮推送 GitHub”，无需变更。

## 4. 状态/保护
- 产品/H 仍 1.89.14（H 未重装）；E dist 仍 1.89.10–1.89.14 + 新增 gtbox-update.json；未签名（用户仅授权 Release，未要求代码签名）。
- G/E 在 push 后 clean、ahead=0；本证据/记录提交后 G/E 将领先 1（下一目标轮仍按每 10 轮节奏：Round335 为节点；本次用户指令发布不改变轮次节点）。
- 真实 APPDATA 未碰（最新写入仍 2026-12-30 17:55）；无残留进程。
