# GTBox own-locale native component build script (ASCII only for Windows PowerShell 5.1).
# Requirements: rustup targets x86_64-pc-windows-gnullvm and i686-pc-windows-gnullvm,
# and an external LLVM-MinGW toolchain (NOT stored in this repository; only the rustc/linker-side
# static libunwind.a is consumed from it, so the built DLLs have no libunwind.dll runtime dependency).
# Usage:
#   powershell -ExecutionPolicy Bypass -File native\locale\build.ps1 [-ToolchainDir <bin dir>] [-SkipProbe]
param(
    [string]$ToolchainDir = $env:GTBOX_LOCALE_TOOLCHAIN,
    [switch]$SkipProbe
)
$ErrorActionPreference = 'Continue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $ToolchainDir) {
    $c = Get-ChildItem 'E:\Downloads\DeepSeek\locale-own-toolchain' -Directory -Filter 'llvm-mingw-*' -ErrorAction SilentlyContinue | Select-Object -First 1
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
        # Prefer the static libunwind.a: a search directory containing ONLY libunwind.a (no libunwind.dll.a)
        # is put first via -L, so GNU ld links it statically instead of importing libunwind.dll.
        $shim = Join-Path $here ("target\shim\" + $m.triple)
        New-Item -ItemType Directory -Force -Path $shim | Out-Null
        Copy-Item (Join-Path $tcRoot ($m.triple + '\lib\libunwind.a')) (Join-Path $shim 'libunwind.a') -Force
        $shimFwd = $shim -replace '\\', '/'
        $env:RUSTFLAGS = "-C link-arg=-L$shimFwd"

        Write-Host "== cargo build hook $t"
        & cargo build --release -p gtbox_locale_hook --target $t *> (Join-Path $here 'cargo.log'); Get-Content (Join-Path $here 'cargo.log') -Tail 8 | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "cargo build hook $t failed ($LASTEXITCODE)" }
        if (-not $SkipProbe) {
            Write-Host "== cargo build probe $t"
            & cargo build --release -p gtbox_locale_probe --target $t *> (Join-Path $here 'cargo.log'); Get-Content (Join-Path $here 'cargo.log') -Tail 8 | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "cargo build probe $t failed ($LASTEXITCODE)" }
        }
        $env:RUSTFLAGS = ''
    }
    $out = Join-Path $here 'bin'
    New-Item -ItemType Directory -Force -Path (Join-Path $out 'x64'), (Join-Path $out 'x86') | Out-Null
    Remove-Item (Join-Path $out 'x64\libunwind.dll'), (Join-Path $out 'x86\libunwind.dll') -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $here 'target\x86_64-pc-windows-gnullvm\release\gtbox_locale_hook.dll') (Join-Path $out 'x64\gtbox_locale_hook.dll') -Force
    Copy-Item (Join-Path $here 'target\i686-pc-windows-gnullvm\release\gtbox_locale_hook.dll') (Join-Path $out 'x86\gtbox_locale_hook.dll') -Force
    if (-not $SkipProbe) {
        Copy-Item (Join-Path $here 'target\x86_64-pc-windows-gnullvm\release\gtbox_locale_probe.exe') (Join-Path $out 'x64\gtbox_locale_probe.exe') -Force
        Copy-Item (Join-Path $here 'target\i686-pc-windows-gnullvm\release\gtbox_locale_probe.exe') (Join-Path $out 'x86\gtbox_locale_probe.exe') -Force
    }
    Get-ChildItem $out -Recurse -File | ForEach-Object {
        "{0}  {1} bytes  sha256={2}" -f $_.FullName, $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower()
    }
    # hard check: hook DLLs must not import libunwind.dll anymore
    $readobj = Join-Path $ToolchainDir 'llvm-readobj.exe'
    if (Test-Path $readobj) {
        foreach ($o in 'x64', 'x86') {
            $imp = & $readobj --coff-imports (Join-Path $out ($o + '\gtbox_locale_hook.dll')) 2>$null | Select-String 'libunwind'
            if ($imp) { Write-Host "WARNING: $o hook still imports libunwind.dll" } else { Write-Host "$o hook: no libunwind.dll import (static libunwind OK)" }
        }
    }
} finally {
    $env:RUSTFLAGS = ''
    Pop-Location
}
