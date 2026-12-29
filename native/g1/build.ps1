# GTBox G1 native bootstrap + self-test target build script (ASCII only for Windows PowerShell 5.1).
# Requirements: rustup targets x86_64-pc-windows-gnullvm and i686-pc-windows-gnullvm,
# and the external LLVM-MinGW toolchain (only static libunwind.a is consumed, so built binaries
# have no libunwind.dll runtime dependency).
# Usage:
#   powershell -ExecutionPolicy Bypass -File native\g1\build.ps1 [-ToolchainDir <bin dir>]
param(
    [string]$ToolchainDir = $env:GTBOX_LOCALE_TOOLCHAIN
)
$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $ToolchainDir) {
    $c = Get-ChildItem 'G:\AI\DeepSeek\locale-own-toolchain' -Directory -Filter 'llvm-mingw-*' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($c) { $ToolchainDir = Join-Path $c.FullName 'bin' }
}
if (-not $ToolchainDir -or -not (Test-Path (Join-Path $ToolchainDir 'x86_64-w64-mingw32-clang.exe'))) {
    throw 'llvm-mingw not found. Set GTBOX_LOCALE_TOOLCHAIN or -ToolchainDir to the bin directory containing x86_64-w64-mingw32-clang.exe.'
}
$tcRoot = Split-Path -Parent $ToolchainDir
$env:PATH = "$ToolchainDir;$env:PATH"
Set-Item -Path 'Env:CARGO_TARGET_X86_64_PC_WINDOWS_GNULLVM_LINKER' -Value (Join-Path $ToolchainDir 'x86_64-w64-mingw32-clang.exe')
Set-Item -Path 'Env:CARGO_TARGET_I686_PC_WINDOWS_GNULLVM_LINKER' -Value (Join-Path $ToolchainDir 'i686-w64-mingw32-clang.exe')

Push-Location $here
try {
    $map = @(
        @{ rust = 'x86_64-pc-windows-gnullvm'; triple = 'x86_64-w64-mingw32'; out = 'x64' },
        @{ rust = 'i686-pc-windows-gnullvm'; triple = 'i686-w64-mingw32'; out = 'x86' }
    )
    foreach ($m in $map) {
        $t = $m.rust
        $shim = Join-Path $here ("target\shim\" + $m.triple)
        New-Item -ItemType Directory -Force -Path $shim | Out-Null
        Copy-Item (Join-Path $tcRoot ($m.triple + '\lib\libunwind.a')) (Join-Path $shim 'libunwind.a') -Force
        $shimFwd = $shim -replace '\\', '/'
        $env:RUSTFLAGS = "-C link-arg=-L$shimFwd"

        Write-Host "== cargo build gtbox_g1_bootstrap $t"
        & cargo build --release -p gtbox_g1_bootstrap --target $t *> (Join-Path $here 'cargo.log'); Get-Content (Join-Path $here 'cargo.log') -Tail 12 | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "cargo build bootstrap $t failed ($LASTEXITCODE)" }

        Write-Host "== cargo build gtbox_g1_target $t"
        & cargo build --release -p gtbox_g1_target --target $t *> (Join-Path $here 'cargo.log'); Get-Content (Join-Path $here 'cargo.log') -Tail 8 | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "cargo build target $t failed ($LASTEXITCODE)" }
        $env:RUSTFLAGS = ''
    }
    $out = Join-Path $here 'bin'
    New-Item -ItemType Directory -Force -Path (Join-Path $out 'x64'), (Join-Path $out 'x86') | Out-Null
    Remove-Item (Join-Path $out 'x64\libunwind.dll'), (Join-Path $out 'x86\libunwind.dll') -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $here 'target\x86_64-pc-windows-gnullvm\release\gtbox_g1_bootstrap.dll') (Join-Path $out 'x64\gtbox_g1_bootstrap.dll') -Force
    Copy-Item (Join-Path $here 'target\i686-pc-windows-gnullvm\release\gtbox_g1_bootstrap.dll') (Join-Path $out 'x86\gtbox_g1_bootstrap.dll') -Force
    Copy-Item (Join-Path $here 'target\x86_64-pc-windows-gnullvm\release\gtbox_g1_target.exe') (Join-Path $out 'x64\gtbox_g1_target.exe') -Force
    Copy-Item (Join-Path $here 'target\i686-pc-windows-gnullvm\release\gtbox_g1_target.exe') (Join-Path $out 'x86\gtbox_g1_target.exe') -Force
    Get-ChildItem $out -Recurse -File | ForEach-Object {
        "{0}  {1} bytes  sha256={2}" -f $_.FullName, $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower()
    }
    $readobj = Join-Path $ToolchainDir 'llvm-readobj.exe'
    if (Test-Path $readobj) {
        foreach ($o in 'x64', 'x86') {
            $imp = & $readobj --coff-imports (Join-Path $out ($o + '\gtbox_g1_bootstrap.dll')) 2>$null | Select-String 'libunwind'
            if ($imp) { Write-Host "WARNING: $o bootstrap still imports libunwind.dll" } else { Write-Host "$o bootstrap: no libunwind.dll import (static libunwind OK)" }
        }
    }
} finally {
    $env:RUSTFLAGS = ''
    Pop-Location
}
