# 一键发布到 GitHub Release（安装包 + 绿色版 + 更新清单）
# 用法： powershell -NoProfile -ExecutionPolicy Bypass -File .\publish_release.ps1
# 前置：先跑根目录的 publish.ps1 和本目录的 build_setup.ps1
param(
    [string]$Version = '',
    [string]$NotesFile = ''
)
$ErrorActionPreference = 'Stop'

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Split-Path -Parent $here
$root = Split-Path -Parent $dist
$owner = 'FunnyGold'
$repo  = 'GTBox'

# 版本号：不传就读 iss
if (-not $Version) {
    $issText = Get-Content (Join-Path $here 'GTBox.iss') -Raw -Encoding UTF8
    if ($issText -match '#define AppVersion "([^"]+)"') { $Version = $Matches[1] } else { throw '读不到版本号' }
}
$tag = "v$Version"
$setup = Join-Path $dist "GTBox-$Version-Setup.exe"
$zip   = Join-Path $dist "GTBox-$Version-win-x64.zip"
$json  = Join-Path $dist 'gtbox-update.json'
if (-not (Test-Path $setup)) { throw "缺安装包：$setup" }
if (-not (Test-Path $zip))   { throw "缺绿色版：$zip" }

# 1. 生成清单
$sha = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLower()
$zipSha = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
$notes = if ($NotesFile -and (Test-Path $NotesFile)) { Get-Content $NotesFile -Raw -Encoding UTF8 } else { "GTBox $Version" }
$manifest = [ordered]@{
    version        = $Version
    url            = "https://github.com/$owner/$repo/releases/download/$tag/GTBox-$Version-Setup.exe"
    sha256         = $sha
    size           = (Get-Item $setup).Length
    notes          = $notes
    page           = "https://github.com/$owner/$repo/releases/tag/$tag"
    portableUrl    = "https://github.com/$owner/$repo/releases/download/$tag/GTBox-$Version-win-x64.zip"
    portableSha256 = $zipSha
    portableSize   = (Get-Item $zip).Length
}
($manifest | ConvertTo-Json -Depth 4) | Set-Content $json -Encoding UTF8
Write-Host ("清单已生成：{0}  sha256={1}" -f $Version, $sha.Substring(0, 16))

# 2. 令牌 + 头
$cred = ("protocol=https`nhost=github.com`n`n" | git credential fill 2>$null)
$token = ($cred | Where-Object { $_ -like 'password=*' }) -replace '^password=', ''
if (-not $token) { throw '取不到 GitHub 令牌' }
$H = @{ 'Authorization' = "Bearer $token"; 'User-Agent' = 'GTBox-Release'; 'Accept' = 'application/vnd.github+json' }
$repoUrl = "https://api.github.com/repos/$owner/$repo"

function Post-Json($uri, $obj) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($obj | ConvertTo-Json -Depth 6 -Compress))
    Invoke-RestMethod -Uri $uri -Method Post -Headers $H -Body $bytes `
        -ContentType 'application/json; charset=utf-8' -TimeoutSec 180
}

# 3. Release（已存在就复用）
$rel = $null
try {
    $rel = Invoke-RestMethod -Uri "$repoUrl/releases/tags/$tag" -Headers $H -TimeoutSec 60
    Write-Host "Release 已存在：$tag"
} catch {
    $rel = Post-Json "$repoUrl/releases" @{
        tag_name = $tag; name = "GTBox $Version"; body = $notes
        draft = $false; prerelease = $false; target_commitish = 'main'
    }
    Write-Host ("Release 已创建：" + $rel.html_url)
    Start-Sleep -Seconds 2
}

# 4. 资产（同名先删）
function Upload-Asset($path, $name, $label) {
    $existing = $rel.assets | Where-Object { $_.name -eq $name }
    if ($existing) {
        Invoke-RestMethod -Uri $existing.url -Method Delete -Headers $H -TimeoutSec 60 | Out-Null
        Write-Host "  删掉同名旧资产：$name"
    }
    $url = "https://uploads.github.com/repos/$owner/$repo/releases/$($rel.id)/assets?name=$name"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $res = Invoke-RestMethod -Uri $url -Method Post -Headers ($H + @{ 'Content-Type' = 'application/octet-stream' }) `
        -InFile $path -TimeoutSec 3600
    $sw.Stop()
    Write-Host ("  上传 $label：{0:N1} MB，{1:N0} 秒" -f ($res.size / 1MB), $sw.Elapsed.TotalSeconds)
}

Write-Host '上传资产…'
Upload-Asset $setup "GTBox-$Version-Setup.exe"    '安装包'
Upload-Asset $zip   "GTBox-$Version-win-x64.zip"  '绿色版'
Upload-Asset $json  'gtbox-update.json'           '更新清单'

Write-Host ''
Write-Host ("Release： https://github.com/$owner/$repo/releases/tag/$tag")
Write-Host ("清单：    https://github.com/$owner/$repo/releases/latest/download/gtbox-update.json")
Write-Host '验证：    gtbox-cli update --check'
