# 一键发布到 GitHub Release（安装包 + 绿色版 + 更新清单）
# 安全版：先准备 draft=true、校验内嵌版本/来源提交/哈希/远端资产后再公开；已公开同 tag 拒绝覆盖。
# 用法：
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\publish_release.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\publish_release.ps1 -Version 1.85.35 -CommitSha <40位SHA> -DryRun
# 说明：
#   * 发布说明唯一来源是仓库 docs\release-notes-<version>.md；-NotesFile 可省略，显式给出也只能指向它。
#   * 先提交 → 从干净 HEAD 运行 publish.ps1 → build_setup.ps1；再从同一 HEAD 发布。
#     绿色版 ZIP 内 GTBox.exe / gtbox-cli.exe 的 ProductVersion 必须带 +<目标 commit>，
#     根目录 build-info.json 的 sourceCommit 必须等于目标 commit 且 sourceTreeClean=true。
#   * 本脚本不再自行拼清单 JSON，而是调用 tools\release_github.py --emit-manifest-out，
#     与 Python 发布入口共用同一 notes 规范化与同一序列化器（逐字节一致）。
#   * 正式发布必须工作区干净；仅本地测试可显式 -AllowDirty（不会放松产物提交一致性）。
#   * 脚本不会执行 git push。
param(
    [string]$Version = '',
    [string]$NotesFile = '',
    [Alias('Commit')]
    [string]$CommitSha = '',
    [switch]$DryRun,
    [switch]$AllowDirty,
    [string]$ManifestOut = ''
)
$ErrorActionPreference = 'Stop'

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Split-Path -Parent $here
$root = Split-Path -Parent $dist
$owner = 'FunnyGold'
$repo  = 'GTBox'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$distManifest = Join-Path $dist 'gtbox-update.json'
$uploadBase = 'https://uploads.github.com'
$repoUrl = "https://api.github.com/repos/$owner/$repo"
$script:LastApiStatus = 0
$script:ApiHeaders = @{}

function Invoke-GitCapture {
    param([string[]]$GitArgs)
    $output = & git -C $root @GitArgs 2>$null
    $code = $LASTEXITCODE
    if ($code -ne 0) {
        throw ("git {0} 失败（返回码 {1}）" -f ($GitArgs -join ' '), $code)
    }
    return @($output)
}

function Assert-CleanWorktree {
    $lines = @(Invoke-GitCapture @('status', '--porcelain', '--untracked-files=normal') | Where-Object { $_ -and ([string]$_).Trim() })
    if ($lines.Count -eq 0) { return }
    $preview = ($lines | Select-Object -First 8) -join "`n"
    if (-not $AllowDirty) {
        throw ("工作区不干净（git status --porcelain 非空），请先提交或清理后再发布；仅本地测试可显式加 -AllowDirty。`n" + $preview)
    }
    Write-Warning '工作区不干净，已显式 -AllowDirty 继续（仅限测试，不能据此声称产物可追溯）。'
}

function Resolve-ReleaseCommit {
    $headLines = @(Invoke-GitCapture @('rev-parse', '--verify', 'HEAD^{commit}'))
    if ($headLines.Count -eq 0) { throw '无法取得当前 HEAD 提交' }
    $head = ([string]$headLines[0]).Trim().ToLowerInvariant()
    if ($head -notmatch '^[0-9a-f]{40}$') { throw "无法取得合法 HEAD 提交 SHA：$head" }
    $requested = $CommitSha
    if ([string]::IsNullOrWhiteSpace($requested) -and $env:GTBOX_RELEASE_COMMIT) {
        $requested = $env:GTBOX_RELEASE_COMMIT
    }
    if ([string]::IsNullOrWhiteSpace($requested)) { return $head }
    $candidate = ([string]$requested).Trim().ToLowerInvariant()
    if ($candidate -notmatch '^[0-9a-f]{40}$') {
        throw '提交 SHA 必须是完整的 40 位十六进制值（不接受短 SHA、分支名或空值）'
    }
    try {
        $null = @(Invoke-GitCapture @('cat-file', '-e', "${candidate}^{commit}"))
    } catch {
        throw "指定的提交不在本地仓库中：$candidate"
    }
    if ($candidate -ne $head) {
        throw "指定提交 $candidate 与当前 HEAD $head 不一致；发布产物必须对应当前 HEAD。"
    }
    return $candidate
}

function Assert-ReleaseVersion {
    param([string]$Value)
    if ($Value -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:\.(0|[1-9][0-9]*))?$') {
        throw "非法版本号：$Value（只允许 2–3 段十进制数字点分版本，且每段不得有前导零；与客户端 UpdateChecker.ParseVersion 一致，不接受 4 段或 v 前缀）"
    }
    foreach ($part in $Value.Split('.')) {
        $n = 0L
        if (-not [long]::TryParse($part, [ref]$n) -or $n -gt 2147483647L) {
            throw "版本号超出客户端 int 范围：$Value"
        }
    }
}

function Get-TargetVersionKey {
    param([string]$Value)
    $parts = @($Value.Split('.') | ForEach-Object { [int]$_ })
    while ($parts.Count -lt 4) { $parts += 0 }
    return ($parts[0..3] -join '.')
}

function Convert-EmbeddedVersionToKey {
    param([string]$Raw, [string]$Label)
    if ([string]::IsNullOrWhiteSpace($Raw)) { throw "$Label 为空" }
    $m = [regex]::Match($Raw.Trim(), '^([0-9]+(?:\.[0-9]+){1,3})(?:\+[0-9A-Za-z._-]+)?$')
    if (-not $m.Success) { throw "无法解析 $Label：'$Raw'" }
    $parts = @($m.Groups[1].Value.Split('.') | ForEach-Object { [int]$_ })
    while ($parts.Count -lt 4) { $parts += 0 }
    return ($parts[0..3] -join '.')
}

function Assert-EmbeddedVersion {
    param([string]$Raw, [string]$Label, [string]$TargetKey, [string]$TargetVersion)
    if ([string]::IsNullOrWhiteSpace($Raw)) {
        throw "$Label 为空，无法校验内嵌版本（目标 $TargetVersion）"
    }
    $key = Convert-EmbeddedVersionToKey $Raw $Label
    if ($key -ne $TargetKey) {
        throw "$Label 与目标版本不一致：实际 '$Raw'，目标 $TargetVersion"
    }
}

function Get-EmbeddedCommit {
    param([string]$Raw, [string]$Label)
    $text = ([string]$Raw).Trim()
    $idx = $text.IndexOf('+')
    if ($idx -le 0 -or $idx -eq ($text.Length - 1)) {
        throw "$Label 缺少构建提交元数据（实际 '$text'）；期望 <version>+<40位 commit>，请先提交再从干净 HEAD 运行 publish.ps1 重新构建"
    }
    $suffix = $text.Substring($idx + 1).ToLowerInvariant()
    if ($suffix -notmatch '^[0-9a-f]{40}$') {
        throw "$Label 的构建提交元数据非法：'$text'（+ 后必须是完整 40 位 commit SHA）"
    }
    return $suffix
}

function Assert-EmbeddedCommit {
    param([string]$Raw, [string]$Label, [string]$Commit)
    $actual = Get-EmbeddedCommit $Raw $Label
    if ($actual -ne $Commit.ToLowerInvariant()) {
        throw "$Label 对应构建提交 $actual，与发布目标提交 $Commit 不一致；该产物不是从当前 HEAD 构建的，请先提交再从干净 HEAD 重新构建"
    }
    return $actual
}

function Assert-ZipBuildInfo {
    param($BuildInfo, [string]$Version, [string]$Commit)
    if ($null -eq $BuildInfo) { throw '绿色版 ZIP 根目录缺少 build-info.json；旧构建产物不能发布，请从干净 HEAD 重新运行 publish.ps1' }
    if (-not ($BuildInfo.schemaVersion -is [int]) -or $BuildInfo.schemaVersion -ne 1) { throw "build-info.json schemaVersion 必须为整数 1，实际 '$($BuildInfo.schemaVersion)'" }
    if ([string]$BuildInfo.product -ne 'GTBox') { throw "build-info.json product 必须为 GTBox，实际 '$($BuildInfo.product)'" }
    if ([string]$BuildInfo.version -ne $Version) { throw "build-info.json version=$($BuildInfo.version) 与目标版本 $Version 不一致" }
    if (-not ($BuildInfo.sourceCommit -is [string])) { throw 'build-info.json sourceCommit 必须是字符串' }
    $actual = ([string]$BuildInfo.sourceCommit).ToLowerInvariant()
    if ($actual -ne $Commit.ToLowerInvariant()) {
        throw "build-info.json sourceCommit=$actual 与发布目标提交 $Commit 不一致；请重新构建"
    }
    if (-not ($BuildInfo.sourceTreeClean -is [bool]) -or $BuildInfo.sourceTreeClean -ne $true) {
        throw 'build-info.json sourceTreeClean 不是 true：该产物来自未提交/脏工作树构建，不能发布；请先提交再从干净 HEAD 重新构建'
    }
    if ([string]::IsNullOrWhiteSpace([string]$BuildInfo.builtAtUtc)) { throw 'build-info.json 缺少 builtAtUtc' }
}

function Get-EmbeddedVersionInfo {
    param([string]$Path)
    $vi = [Diagnostics.FileVersionInfo]::GetVersionInfo($Path)
    $fv = ''
    $pv = ''
    if ($null -ne $vi.FileVersion) { $fv = ([string]$vi.FileVersion).Trim() }
    if ($null -ne $vi.ProductVersion) { $pv = ([string]$vi.ProductVersion).Trim() }
    return [pscustomobject]@{ FileVersion = $fv; ProductVersion = $pv }
}

function Get-EmbeddedZipReleaseInfo {
    param([string]$ZipPath)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-release-verify-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($tmp) | Out-Null
    try {
        $archive = [IO.Compression.ZipFile]::OpenRead($ZipPath)
        try {
            $entries = @($archive.Entries)
            $resolved = @{}
            foreach ($name in @('GTBox.exe', 'gtbox-cli.exe')) {
                $candidates = @($entries | Where-Object { -not $_.PSIsContainer -and $_.Name -ieq $name })
                if ($candidates.Count -eq 0) { throw "绿色版 ZIP 内缺少 $name：$ZipPath" }
                $top = @($candidates | Where-Object { ($_.FullName -replace '\\', '/').TrimStart('/') -ieq $name })
                if ($top.Count -eq 1) {
                    $entry = $top[0]
                } elseif ($top.Count -eq 0 -and $candidates.Count -eq 1) {
                    $entry = $candidates[0]
                } else {
                    throw "绿色版 ZIP 内 $name 不唯一，无法确定主程序：$ZipPath"
                }
                $dest = Join-Path $tmp $name
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $true)
                $resolved[$name] = Get-EmbeddedVersionInfo $dest
            }
            $buildEntries = @($entries | Where-Object { -not $_.PSIsContainer -and ($_.FullName -replace '\\', '/').TrimStart('/') -ieq 'build-info.json' })
            if ($buildEntries.Count -ne 1) {
                throw "绿色版 ZIP 根目录必须恰有一个 build-info.json（实际 $($buildEntries.Count) 个）：$ZipPath"
            }
            $stream = $buildEntries[0].Open()
            $reader = $null
            try {
                $reader = New-Object IO.StreamReader($stream, [Text.Encoding]::UTF8, $true)
                $buildInfoText = $reader.ReadToEnd()
            } finally {
                if ($null -ne $reader) { $reader.Dispose() } else { $stream.Dispose() }
            }
            $buildInfo = $buildInfoText | ConvertFrom-Json
        } finally {
            $archive.Dispose()
        }
        return [pscustomobject]@{ GTBoxExe = $resolved['GTBox.exe']; CliExe = $resolved['gtbox-cli.exe']; BuildInfo = $buildInfo }
    } finally {
        if (Test-Path -LiteralPath $tmp) {
            Remove-Item -LiteralPath $tmp -Recurse -Force
        }
    }
}

function Get-BytesSha256 {
    param([byte[]]$Bytes)
    $alg = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($alg.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant()
    } finally {
        $alg.Dispose()
    }
}

function Get-FileSha256Lower {
    param([string]$Path)
    return ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash).ToLowerInvariant()
}

function Write-BytesAtomically {
    param([string]$Path, [byte[]]$Bytes)
    $full = [IO.Path]::GetFullPath($Path)
    $dir = [IO.Path]::GetDirectoryName($full)
    if (-not [IO.Directory]::Exists($dir)) {
        [IO.Directory]::CreateDirectory($dir) | Out-Null
    }
    $tmp = Join-Path $dir ('.gtbox-manifest-' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::WriteAllBytes($tmp, $Bytes)
        if ([IO.File]::Exists($full)) {
            [IO.File]::Replace($tmp, $full, $null)
        } else {
            [IO.File]::Move($tmp, $full)
        }
        return $full
    } finally {
        if ([IO.File]::Exists($tmp)) {
            [IO.File]::Delete($tmp)
        }
    }
}

function Show-ManifestSummary {
    param(
        [string]$ManifestPath,
        [string]$ManifestSha,
        [long]$ManifestSize,
        [string]$SetupSha,
        [long]$SetupSize,
        [string]$ZipSha,
        [long]$ZipSize,
        [string]$Commit
    )
    Write-Host ("清单路径：{0}" -f $ManifestPath)
    Write-Host ("清单 SHA-256：{0}（{1} 字节）" -f $ManifestSha, $ManifestSize)
    Write-Host ("Setup：{0} 字节，SHA-256 {1}" -f $SetupSize, $SetupSha)
    Write-Host ("zip：{0} 字节，SHA-256 {1}" -f $ZipSize, $ZipSha)
    Write-Host ("target_commitish：{0}（脚本不会执行 git push）" -f $Commit)
}

function Get-GitHubToken {
    $oldPrompt = $env:GIT_TERMINAL_PROMPT
    try {
        $env:GIT_TERMINAL_PROMPT = '0'
        $lines = @("protocol=https`nhost=github.com`n`n" | & git -C $root credential fill 2>$null)
        $code = $LASTEXITCODE
    } finally {
        if ($null -eq $oldPrompt) {
            Remove-Item Env:GIT_TERMINAL_PROMPT -ErrorAction SilentlyContinue
        } else {
            $env:GIT_TERMINAL_PROMPT = $oldPrompt
        }
    }
    if ($code -ne 0) {
        throw "取不到 GitHub 令牌（git credential fill 返回码 $code）"
    }
    $passwordLines = @($lines | Where-Object { ([string]$_).StartsWith('password=') } | Select-Object -First 1)
    if ($passwordLines.Count -eq 0) {
        throw '取不到 GitHub 令牌（git credential fill 未返回 password）'
    }
    $passwordLine = [string]$passwordLines[0]
    $token = $passwordLine.Substring('password='.Length)
    if ([string]::IsNullOrWhiteSpace($token)) {
        throw '取不到 GitHub 令牌（git credential fill 未返回非空 password）'
    }
    return $token
}

function Get-HttpErrorDetail {
    param($ErrorRecord)
    $status = 0
    $body = ''
    $exception = $ErrorRecord.Exception
    $response = $null
    if ($null -ne $exception) {
        $responseProp = $exception.PSObject.Properties['Response']
        if ($null -ne $responseProp) { $response = $responseProp.Value }
    }
    if ($null -ne $response) {
        try { $status = [int]$response.StatusCode } catch { $status = 0 }
        try {
            $stream = $response.GetResponseStream()
            if ($null -ne $stream) {
                $reader = New-Object System.IO.StreamReader($stream)
                try { $body = $reader.ReadToEnd() } finally { $reader.Dispose() }
            }
        } catch { }
    }
    if ([string]::IsNullOrWhiteSpace($body) -and $ErrorRecord.ErrorDetails -and $ErrorRecord.ErrorDetails.Message) {
        $body = [string]$ErrorRecord.ErrorDetails.Message
    }
    if ($body.Length -gt 2000) { $body = $body.Substring(0, 2000) + '…' }
    if ([string]::IsNullOrWhiteSpace($body) -and $null -ne $exception) {
        $body = [string]$exception.Message
    }
    return [pscustomobject]@{ Status = $status; Body = $body }
}

function Invoke-Api {
    param(
        [string]$Method,
        [string]$Uri,
        $Payload = $null,
        $BodyBytes = $null,
        [string]$InFile = '',
        [string]$ContentType = 'application/json; charset=utf-8',
        [int]$TimeoutSec = 120
    )
    $requestParams = @{
        Uri = $Uri
        Method = $Method
        Headers = $script:ApiHeaders
        TimeoutSec = $TimeoutSec
        ErrorAction = 'Stop'
    }
    if ($InFile) {
        $requestParams['InFile'] = $InFile
        $requestParams['ContentType'] = $ContentType
    } elseif ($null -ne $BodyBytes) {
        $requestParams['Body'] = $BodyBytes
        $requestParams['ContentType'] = $ContentType
    } elseif ($null -ne $Payload) {
        $json = $Payload | ConvertTo-Json -Depth 6 -Compress
        # PS 5.1 传 byte[] 时会按本地 ANSI 误读 UTF-8；传字符串并显式声明 charset=utf-8。
        $requestParams['Body'] = $json
        $requestParams['ContentType'] = 'application/json; charset=utf-8'
    }
    $script:LastApiStatus = 0
    try {
        return Invoke-RestMethod @requestParams
    } catch {
        $info = Get-HttpErrorDetail $_
        $script:LastApiStatus = [int]$info.Status
        $detail = ([string]$info.Body).Trim()
        if ([string]::IsNullOrWhiteSpace($detail)) { $detail = [string]$_.Exception.Message }
        if ($detail.Length -gt 1600) { $detail = $detail.Substring(0, 1600) + '…' }
        if ($script:LastApiStatus -gt 0) {
            throw ("GitHub API {0} {1} 失败：HTTP {2}；响应：{3}" -f $Method, $Uri, $script:LastApiStatus, $detail)
        }
        throw ("GitHub API {0} {1} 请求失败（无 HTTP 状态码）：{2}" -f $Method, $Uri, $detail)
    }
}

function Get-ReleaseByTagOrNull {
    param([string]$TagUrl)
    try {
        return Invoke-Api -Method Get -Uri $TagUrl
    } catch {
        if ($script:LastApiStatus -eq 404) { return $null }
        throw
    }
}

function Find-ExistingRelease {
    param([string]$Tag)
    $rel = Get-ReleaseByTagOrNull "$repoUrl/releases/tags/$Tag"
    if ($null -ne $rel) { return $rel }
    # /releases/tags/{tag} 可能不返回草稿；404 后再分页列全部 Release 找同 tag 的 draft。
    $drafts = @()
    $page = 1
    while ($true) {
        $releases = @(Invoke-Api -Method Get -Uri "$repoUrl/releases?per_page=100&page=$page")
        foreach ($candidate in $releases) {
            if ($null -eq $candidate -or [string]$candidate.tag_name -ne $Tag) { continue }
            if ($candidate.draft -eq $true) {
                $drafts += $candidate
            } else {
                $kind = '正式版本'
                if ($candidate.prerelease -eq $true) { $kind = '预发布（prerelease=true）' }
                throw ("v{0} 已存在且已公开（{1}，draft=false），拒绝覆盖或复用；请升级版本号，或先在 GitHub 手动处理该 Release。" -f $Tag.Substring(1), $kind)
            }
        }
        if ($releases.Count -lt 100) { break }
        $page++
        if ($page -gt 100) { throw 'Release 列表分页超过安全上限（100 页），已中止' }
    }
    if ($drafts.Count -gt 1) {
        throw ("发现 {0} 个 tag={1} 的 draft Release，无法安全确定复用哪一个；请先手动处理" -f $drafts.Count, $Tag)
    }
    if ($drafts.Count -eq 1) { return $drafts[0] }
    return $null
}

function Assert-ReleaseDraftTarget {
    param($Release, [string]$Tag, [string]$Commit)
    if ($null -eq $Release -or $null -eq $Release.id) {
        throw 'GitHub API 返回的 Release 缺少合法 id'
    }
    if ([string]$Release.tag_name -ne $Tag) {
        throw ("Release tag 不一致：期望 {0}，实际 {1}" -f $Tag, $Release.tag_name)
    }
    if ($Release.draft -ne $true) {
        throw ("Release #{0} 不是 draft=true，已中止，未上传任何资产" -f $Release.id)
    }
    if (([string]$Release.target_commitish).ToLowerInvariant() -ne $Commit) {
        throw ("Release #{0} 的 target_commitish 为 '{1}'，与目标提交 {2} 不一致，已中止" -f $Release.id, $Release.target_commitish, $Commit)
    }
}

function Prepare-DraftRelease {
    param([string]$Tag, [string]$Version, [string]$Notes, [string]$Commit)
    $rel = Find-ExistingRelease $Tag
    if ($null -eq $rel) {
        $payload = [ordered]@{
            tag_name = $Tag
            target_commitish = $Commit
            name = "GTBox $Version"
            body = $Notes
            draft = $true
            prerelease = $false
        }
        $rel = Invoke-Api -Method Post -Uri "$repoUrl/releases" -Payload $payload
        Assert-ReleaseDraftTarget $rel $Tag $Commit
        Write-Host ("已创建 draft Release：{0}（target_commitish={1}）" -f $rel.html_url, $Commit)
        return $rel
    }
    if ($rel.draft -ne $true) {
        throw ("v{0} 已存在且已公开（draft=false），拒绝覆盖或复用；请升级版本号，或先在 GitHub 手动处理该 Release。" -f $Version)
    }
    if ($null -eq $rel.id) { throw '已存在的 draft Release 缺少合法 id' }
    # 复用 draft 时同步目标提交、标题和正文；显式保留 draft=true，绝不在此步公开。
    $payload = [ordered]@{
        target_commitish = $Commit
        name = "GTBox $Version"
        body = $Notes
        draft = $true
        prerelease = $false
    }
    $rel = Invoke-Api -Method Patch -Uri "$repoUrl/releases/$($rel.id)" -Payload $payload
    Assert-ReleaseDraftTarget $rel $Tag $Commit
    Write-Host ("已复用并更新 draft Release：{0}（target_commitish={1}）" -f $rel.html_url, $Commit)
    return $rel
}

function Assert-AssetDigest {
    param($Asset, [string]$ExpectedSha, [string]$Name)
    if ($null -eq $Asset.PSObject.Properties['digest']) { return $false }
    $rawDigest = [string]$Asset.digest
    if ([string]::IsNullOrWhiteSpace($rawDigest)) { return $false }
    $digest = $rawDigest.Trim().ToLowerInvariant()
    if ($digest -ne ('sha256:' + $ExpectedSha)) {
        throw ("资产 {0} 的远端 digest 与本地 SHA-256 不一致：{1}" -f $Name, $digest)
    }
    return $true
}

function Upload-ReleaseAsset {
    param($Release, $Asset)
    # 只有已经确认 draft=true 才会走到这里；同名旧资产只允许在 draft 中删除后重传。
    $existing = @($Release.assets | Where-Object { $null -ne $_ -and $_.name -eq $Asset.Name })
    foreach ($old in $existing) {
        if ([string]::IsNullOrWhiteSpace([string]$old.url)) {
            throw ("draft 中的同名旧资产缺少 API url：{0}" -f $Asset.Name)
        }
        Invoke-Api -Method Delete -Uri ([string]$old.url) | Out-Null
        Write-Host ("  已删除 draft 中同名旧资产：{0}" -f $Asset.Name)
    }
    $item = Get-Item -LiteralPath $Asset.Path
    if ([long]$item.Length -ne [long]$Asset.Size -or (Get-FileSha256Lower $Asset.Path) -ne $Asset.Sha) {
        throw ("上传前校验失败：{0} 的大小/SHA-256 已变化，与已生成清单不一致" -f $Asset.Name)
    }
    $escapedName = [uri]::EscapeDataString($Asset.Name)
    $url = "$uploadBase/repos/$owner/$repo/releases/$($Release.id)/assets?name=$escapedName"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    try {
        $res = Invoke-Api -Method Post -Uri $url -InFile $Asset.Path -ContentType 'application/octet-stream' -TimeoutSec 3600
    } finally {
        $sw.Stop()
    }
    if ($null -eq $res -or [string]$res.name -ne [string]$Asset.Name) {
        throw ("上传响应资产名不一致：期望 {0}，实际 {1}" -f $Asset.Name, $res.name)
    }
    if ([long]$res.size -ne [long]$Asset.Size) {
        throw ("上传响应 size 不一致：{0} 期望 {1}，实际 {2}" -f $Asset.Name, $Asset.Size, $res.size)
    }
    $hasDigest = Assert-AssetDigest $res $Asset.Sha $Asset.Name
    $after = Get-Item -LiteralPath $Asset.Path
    if ([long]$after.Length -ne [long]$Asset.Size -or (Get-FileSha256Lower $Asset.Path) -ne $Asset.Sha) {
        throw ("上传后本地产物发生变化：{0}；请检查构建任务，Release 尚未公开" -f $Asset.Name)
    }
    $extra = '，响应未提供 digest'
    if ($hasDigest) { $extra = '，digest 一致' }
    Write-Host ("  已上传 {0}：{1} 字节（{2:N2} MB），{3:N0} 秒{4}" -f $Asset.Name, $Asset.Size, ($Asset.Size / 1MB), $sw.Elapsed.TotalSeconds, $extra)
}

function Verify-RemoteAssets {
    param([long]$ReleaseId, $ExpectedAssets)
    $fresh = Invoke-Api -Method Get -Uri "$repoUrl/releases/$ReleaseId"
    if ($null -eq $fresh -or $fresh.draft -ne $true) {
        throw ("上传后回查发现 Release #{0} 不是 draft=true，无法继续原子公开" -f $ReleaseId)
    }
    if ($null -eq $fresh.assets) {
        throw ("上传后回查 Release #{0} 返回的 assets 为空/非法" -f $ReleaseId)
    }
    $remoteAssets = @($fresh.assets)
    $digestOk = 0
    $missing = @()
    foreach ($exp in $ExpectedAssets) {
        $same = @($remoteAssets | Where-Object { $null -ne $_ -and $_.name -eq $exp.Name })
        if ($same.Count -ne 1) {
            throw ("资产回查失败：{0} 匹配到 {1} 个（期望 1 个）" -f $exp.Name, $same.Count)
        }
        $remote = $same[0]
        if ([long]$remote.size -ne [long]$exp.Size) {
            throw ("资产回查 size 不一致：{0} 期望 {1}，实际 {2}" -f $exp.Name, $exp.Size, $remote.size)
        }
        if (Assert-AssetDigest $remote $exp.Sha $exp.Name) {
            $digestOk++
        } else {
            $missing += $exp.Name
        }
    }
    $expectedNames = @($ExpectedAssets | ForEach-Object { $_.Name })
    $extras = @($remoteAssets | Where-Object { $null -ne $_ -and ($expectedNames -notcontains [string]$_.name) } | ForEach-Object { [string]$_.name })
    $line = "资产回查通过：$($ExpectedAssets.Count)/$($ExpectedAssets.Count) 名称与 size 一致；$digestOk 个远端 SHA-256 digest 一致"
    if ($missing.Count -gt 0) {
        $line += "；$($missing.Count) 个未返回 digest（仅核对名称/size）：$($missing -join ', ')"
    }
    Write-Host $line
    if ($extras.Count -gt 0) {
        Write-Host ("提示：draft 中还有非本次预期的旧资产（未删除）：" + ($extras -join ', '))
    }
}

# 版本号：不传就读 iss
if (-not $Version) {
    $issText = Get-Content (Join-Path $here 'GTBox.iss') -Raw -Encoding UTF8
    if ($issText -match '#define AppVersion "([^"]+)"') { $Version = $Matches[1] } else { throw '读不到版本号' }
}
Assert-ReleaseVersion $Version
$tag = "v$Version"
$targetKey = Get-TargetVersionKey $Version
$setup = Join-Path $dist "GTBox-$Version-Setup.exe"
$zip   = Join-Path $dist "GTBox-$Version-win-x64.zip"
if ($ManifestOut -and -not $DryRun) {
    throw '-ManifestOut 只允许与 -DryRun 一起使用；正式清单固定写入 dist\gtbox-update.json'
}

Assert-CleanWorktree
$commit = Resolve-ReleaseCommit

if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) { throw "缺少安装包：$setup" }
if (-not (Test-Path -LiteralPath $zip -PathType Leaf)) { throw "缺少绿色版 ZIP：$zip" }
$setupSize = [long](Get-Item -LiteralPath $setup).Length
$zipSize = [long](Get-Item -LiteralPath $zip).Length
if ($setupSize -le 0) { throw "安装包为空：$setup" }
if ($zipSize -le 0) { throw "绿色版 ZIP 为空：$zip" }

# 发布说明只允许版本受控的唯一来源 docs\release-notes-<version>.md；显式 -NotesFile 也只能指向它。
# 文本读取/换行规范化/清单序列化全部由 tools\release_github.py 完成，避免两套脚本产生不同字节。
$notesPath = [IO.Path]::GetFullPath((Join-Path $root "docs\release-notes-$Version.md"))
if (-not [string]::IsNullOrWhiteSpace($NotesFile)) {
    $requestedNotes = [IO.Path]::GetFullPath($NotesFile)
    if ($requestedNotes -ine $notesPath) {
        throw "发布说明只允许来自 docs\release-notes-$Version.md；拒绝使用其他 notes 文件：$requestedNotes"
    }
}
if (-not (Test-Path -LiteralPath $notesPath -PathType Leaf)) {
    throw "发布说明唯一来源文件不存在：$notesPath（请随目标提交提交该文件）"
}

# 顺序很重要：先校验内嵌版本与来源提交，再计算任何发布哈希并生成清单。
$setupInfo = Get-EmbeddedVersionInfo $setup
$zipRelease = Get-EmbeddedZipReleaseInfo $zip
$zipInfo = $zipRelease.GTBoxExe
$cliInfo = $zipRelease.CliExe
if ([string]::IsNullOrWhiteSpace($setupInfo.ProductVersion)) {
    throw "Setup.ProductVersion 为空，无法校验内嵌版本（目标 $Version）"
}
Assert-EmbeddedVersion $setupInfo.ProductVersion 'Setup.ProductVersion' $targetKey $Version
$setupFileNote = '（未写入 FileVersion，按安装器格式跳过）'
if (-not [string]::IsNullOrWhiteSpace($setupInfo.FileVersion)) {
    Assert-EmbeddedVersion $setupInfo.FileVersion 'Setup.FileVersion' $targetKey $Version
    $setupFileNote = "，FileVersion=$($setupInfo.FileVersion)"
}
Write-Host ("内嵌版本校验通过：Setup ProductVersion={0}{1}" -f $setupInfo.ProductVersion, $setupFileNote)
if ([string]::IsNullOrWhiteSpace($zipInfo.FileVersion)) {
    throw "zip 内 GTBox.exe FileVersion 为空，无法校验内嵌版本（目标 $Version）"
}
if ([string]::IsNullOrWhiteSpace($zipInfo.ProductVersion)) {
    throw "zip 内 GTBox.exe ProductVersion 为空，无法校验内嵌版本（目标 $Version）"
}
Assert-EmbeddedVersion $zipInfo.FileVersion 'zip 内 GTBox.exe FileVersion' $targetKey $Version
Assert-EmbeddedVersion $zipInfo.ProductVersion 'zip 内 GTBox.exe ProductVersion' $targetKey $Version
Write-Host ("内嵌版本校验通过：zip/GTBox.exe FileVersion={0}，ProductVersion={1}" -f $zipInfo.FileVersion, $zipInfo.ProductVersion)
if ([string]::IsNullOrWhiteSpace($cliInfo.FileVersion) -or [string]::IsNullOrWhiteSpace($cliInfo.ProductVersion)) {
    throw "zip 内 gtbox-cli.exe 的 FileVersion/ProductVersion 为空，无法校验内嵌版本（目标 $Version）"
}
Assert-EmbeddedVersion $cliInfo.FileVersion 'zip 内 gtbox-cli.exe FileVersion' $targetKey $Version
Assert-EmbeddedVersion $cliInfo.ProductVersion 'zip 内 gtbox-cli.exe ProductVersion' $targetKey $Version
Write-Host ("内嵌版本校验通过：zip/gtbox-cli.exe FileVersion={0}，ProductVersion={1}" -f $cliInfo.FileVersion, $cliInfo.ProductVersion)
$null = Assert-EmbeddedCommit $zipInfo.ProductVersion 'zip 内 GTBox.exe ProductVersion' $commit
$null = Assert-EmbeddedCommit $cliInfo.ProductVersion 'zip 内 gtbox-cli.exe ProductVersion' $commit
Assert-ZipBuildInfo $zipRelease.BuildInfo $Version $commit
Write-Host ("来源可追溯性校验通过：zip 内 GTBox.exe / gtbox-cli.exe ProductVersion 与 build-info.json 均指向 {0}" -f $commit)

$sha = Get-FileSha256Lower $setup
$zipSha = Get-FileSha256Lower $zip
if ([long](Get-Item -LiteralPath $setup).Length -ne $setupSize -or [long](Get-Item -LiteralPath $zip).Length -ne $zipSize) {
    throw '计算哈希期间发布产物大小发生变化，已中止'
}

$pythonCmd = Get-Command python.exe -ErrorAction SilentlyContinue
if ($null -eq $pythonCmd) { $pythonCmd = Get-Command python -ErrorAction SilentlyContinue }
if ($null -eq $pythonCmd) {
    throw '找不到 Python 3；清单必须由 tools\release_github.py 统一生成（禁止 PowerShell 自行拼 JSON）'
}
$emitPath = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-manifest-emit-' + [guid]::NewGuid().ToString('N') + '.json')
try {
    & $pythonCmd.Source (Join-Path $root 'tools\release_github.py') $Version $notesPath `
        --emit-manifest-out $emitPath --setup-sha256 $sha --setup-size $setupSize `
        --zip-sha256 $zipSha --zip-size $zipSize --source-commit $commit | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "tools\release_github.py 清单生成失败，退出码 $LASTEXITCODE" }
    if (-not (Test-Path -LiteralPath $emitPath -PathType Leaf)) {
        throw "tools\release_github.py 未生成预期清单：$emitPath"
    }
    $manifestBytes = [IO.File]::ReadAllBytes($emitPath)
} finally {
    if (Test-Path -LiteralPath $emitPath) { Remove-Item -LiteralPath $emitPath -Force }
}
$manifestJson = $utf8NoBom.GetString($manifestBytes)
$manifestSha = Get-BytesSha256 $manifestBytes
$manifestSize = [long]$manifestBytes.Length
$roundTrip = $manifestJson | ConvertFrom-Json
if ([string]$roundTrip.version -ne $Version -or [string]$roundTrip.sha256 -ne $sha -or
    [long]$roundTrip.size -ne $setupSize -or [string]$roundTrip.portableSha256 -ne $zipSha -or
    [long]$roundTrip.portableSize -ne $zipSize -or [string]$roundTrip.sourceCommit -ne $commit -or
    [string]::IsNullOrWhiteSpace([string]$roundTrip.notes)) {
    throw '更新清单 JSON 序列化回读校验失败'
}
$notes = [string]$roundTrip.notes

if ($DryRun) {
    if (-not [string]::IsNullOrWhiteSpace($ManifestOut)) {
        $fullManifest = [IO.Path]::GetFullPath($ManifestOut)
        if ($fullManifest -ieq [IO.Path]::GetFullPath($distManifest)) {
            throw 'dry-run 不得覆盖 dist\gtbox-update.json；请改用其他 -ManifestOut 路径或留空'
        }
    } else {
        $tmpDir = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-release-dryrun-' + [guid]::NewGuid().ToString('N'))
        $fullManifest = Join-Path $tmpDir 'gtbox-update.json'
    }
    $written = Write-BytesAtomically $fullManifest $manifestBytes
    if ([long](Get-Item -LiteralPath $written).Length -ne $manifestSize -or (Get-FileSha256Lower $written) -ne $manifestSha) {
        throw 'dry-run 清单写入后回读校验失败'
    }
    Show-ManifestSummary $written $manifestSha $manifestSize $sha $setupSize $zipSha $zipSize $commit
    Write-Host ("发布计划：确保 Release {0} 为 draft=true → 上传 3 个资产 → 回查名称/size/digest（若提供）→ 全部成功后 PATCH draft=false、prerelease=false。" -f $tag)
    Write-Host 'dry-run：未读取 GitHub 令牌、未访问网络、未上传或公开 Release。'
    return
}

# 以下是真实发布路径：前置检查和本地清单均通过后才取令牌、访问 GitHub API。
$token = Get-GitHubToken
$script:ApiHeaders = @{
    'Authorization' = "Bearer $token"
    'User-Agent' = 'GTBox-Release'
    'Accept' = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2022-11-28'
}
$rel = Prepare-DraftRelease $tag $Version $notes $commit
$relId = [long]$rel.id
$manifestPath = $distManifest
$assets = @()
try {
    $manifestPath = Write-BytesAtomically $distManifest $manifestBytes
    if ([long](Get-Item -LiteralPath $manifestPath).Length -ne $manifestSize -or (Get-FileSha256Lower $manifestPath) -ne $manifestSha) {
        throw '写入后的 dist\gtbox-update.json 与内存清单不一致'
    }
    $assets = @(
        [pscustomobject]@{ Path = $setup; Name = "GTBox-$Version-Setup.exe"; Sha = $sha; Size = $setupSize; Label = '安装包' },
        [pscustomobject]@{ Path = $zip; Name = "GTBox-$Version-win-x64.zip"; Sha = $zipSha; Size = $zipSize; Label = '绿色版' },
        [pscustomobject]@{ Path = $manifestPath; Name = 'gtbox-update.json'; Sha = $manifestSha; Size = $manifestSize; Label = '更新清单' }
    )
    Write-Host '上传资产到 draft…'
    foreach ($asset in $assets) {
        Upload-ReleaseAsset $rel $asset
    }
    Verify-RemoteAssets $relId $assets
} catch {
    Write-Host ("发布中止：{0}" -f $_.Exception.Message) -ForegroundColor Red
    Write-Host ("Release #{0} 仍为 draft=true，未发送公开请求；请检查该草稿。" -f $relId) -ForegroundColor Yellow
    throw
}

try {
    $published = Invoke-Api -Method Patch -Uri "$repoUrl/releases/$relId" -Payload ([ordered]@{
        draft = $false
        prerelease = $false
        target_commitish = $commit
    })
} catch {
    Write-Host ("公开失败：{0}" -f $_.Exception.Message) -ForegroundColor Red
    Write-Host ("公开 PATCH 的响应不确定；请立即在 GitHub 检查 Release #{0} 的当前状态。" -f $relId) -ForegroundColor Yellow
    throw
}
if ($null -eq $published -or $published.draft -ne $false -or $published.prerelease -ne $false) {
    throw "发布后状态异常：Release #$relId 响应未表明 draft=false 且 prerelease=false；请立即在 GitHub 核查。"
}

$publicUrl = "https://github.com/$owner/$repo/releases/tag/$tag"
if ($published.html_url) { $publicUrl = [string]$published.html_url }
Write-Host ("Release 已公开：{0}" -f $publicUrl)
Show-ManifestSummary $manifestPath $manifestSha $manifestSize $sha $setupSize $zipSha $zipSize $commit
Write-Host ("版本：{0}；page：{1}" -f $roundTrip.version, $roundTrip.page)
Write-Host '未执行 git push。'
