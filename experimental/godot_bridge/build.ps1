param(
    [string]$Toolchain = 'G:\AI\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64\bin',
    [string]$OutDir = ''
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $OutDir) { $OutDir = Join-Path $here 'out' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$cxx = Join-Path $Toolchain 'x86_64-w64-mingw32-clang++.exe'
if (-not (Test-Path -LiteralPath $cxx)) { throw "找不到编译器: $cxx" }
$common = @('-std=c++17','-O2','-Wall','-Wextra','-DUNICODE','-D_UNICODE','-D_WIN32_WINNT=0x0601','-static','-Wl,-s','-Wl,--no-insert-timestamp')
& $cxx @common -shared -o (Join-Path $OutDir 'gtbox_godot_bridge.dll') (Join-Path $here 'src\bridge.cpp')
if ($LASTEXITCODE -ne 0) { throw "DLL 编译失败: $LASTEXITCODE" }
& $cxx @common -municode -o (Join-Path $OutDir 'gtbox_inject64.exe') (Join-Path $here 'src\injector.cpp')
if ($LASTEXITCODE -ne 0) { throw "注入器编译失败: $LASTEXITCODE" }
& $cxx @common -municode -o (Join-Path $OutDir 'host_stub.exe') (Join-Path $here 'src\host_stub.cpp')
if ($LASTEXITCODE -ne 0) { throw "占位宿主编译失败: $LASTEXITCODE" }
Get-ChildItem -LiteralPath $OutDir | ForEach-Object { '{0}  {1}' -f $_.Length, $_.FullName }
