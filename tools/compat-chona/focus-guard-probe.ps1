#requires -Version 5.1
# 诊断实验：在 H 嵌入 Chona 加载期间持续把前台交回 Chona 的 UnityWndClass 子窗口，验证"失焦即暂停加载"假设。
param([int]$DurationSec = 55, [string]$OutFile = '', [string]$ProcessName = 'Chona', [double]$RecoverAfterSec = -1)
$ErrorActionPreference = 'Continue'
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class FocusProbe {
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder sb, int cap);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    public static IntPtr FindByPidAndClass(uint pid, string cls) {
        IntPtr found = IntPtr.Zero;
        EnumProc cb = (h, p) => {
            uint wp; GetWindowThreadProcessId(h, out wp);
            if (wp == pid) {
                var sb = new StringBuilder(128); GetClassNameW(h, sb, sb.Capacity);
                if (sb.ToString() == cls) { found = h; return false; }
            }
            return true;
        };
        EnumWindows(cb, IntPtr.Zero);
        if (found == IntPtr.Zero) {
            EnumProc cb2 = (h, p) => {
                uint wp; GetWindowThreadProcessId(h, out wp);
                if (wp == pid) {
                    var sb = new StringBuilder(128); GetClassNameW(h, sb, sb.Capacity);
                    if (sb.ToString() == cls) { found = h; return false; }
                }
                return true;
            };
            EnumWindows((h, p) => {
                EnumChildWindows(h, cb2, IntPtr.Zero);
                return found == IntPtr.Zero;
            }, IntPtr.Zero);
        }
        return found;
    }
    public static string Describe(IntPtr h) {
        if (h == IntPtr.Zero) return "0";
        uint pid; GetWindowThreadProcessId(h, out pid);
        var sb = new StringBuilder(128); GetClassNameW(h, sb, sb.Capacity);
        string name = "";
        try { name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { }
        return string.Format("0x{0:X}/pid{1}/{2}/{3}", h.ToInt64(), pid, name, sb);
    }
}
'@
if (-not $OutFile) { $OutFile = Join-Path $PSScriptRoot 'focus-guard-probe.log' }
Set-Content -LiteralPath $OutFile -Value "# focus guard probe pid=$PID start=$(Get-Date -Format o)" -Encoding UTF8
$sw = [Diagnostics.Stopwatch]::StartNew()
$last = ''
$lastFg = [IntPtr]::Zero
$foundAt = -1.0
$recoverLog = ''
while ($sw.Elapsed.TotalSeconds -lt $DurationSec) {
    $p = @(Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Where-Object { try { $_.Path -match 'library5\\games\\' } catch { $false } } | Select-Object -First 1)
    if ($p.Count -gt 0) {
        $h = [FocusProbe]::FindByPidAndClass([uint32]$p[0].Id, 'UnityWndClass')
        $fg = [FocusProbe]::GetForegroundWindow()
        if ($h -ne [IntPtr]::Zero) {
            if ($foundAt -lt 0) { $foundAt = $sw.Elapsed.TotalSeconds }
            $ok = $false
            $wantRecover = ($RecoverAfterSec -ge 0)
            $inWindow = ($sw.Elapsed.TotalSeconds - $foundAt) -ge $RecoverAfterSec -and ($sw.Elapsed.TotalSeconds - $foundAt) -le ($RecoverAfterSec + 8)
            if ($wantRecover) {
                if ($inWindow -and $fg -ne $h) { $ok = [FocusProbe]::SetForegroundWindow($h) }
            } elseif ($fg -ne $h) { $ok = [FocusProbe]::SetForegroundWindow($h) }
            $fg2 = [FocusProbe]::GetForegroundWindow()
            $line = "{0:HH:mm:ss.fff} el={1:0.0}s sinceFound={2:0.0}s game={3} fgBefore={4} called={5} fgAfter={6}" -f (Get-Date), $sw.Elapsed.TotalSeconds, ($sw.Elapsed.TotalSeconds - $foundAt), [FocusProbe]::Describe($h), [FocusProbe]::Describe($fg), $ok, [FocusProbe]::Describe($fg2)
            if ($line.Substring(18) -ne $last) { Add-Content -LiteralPath $OutFile -Value $line -Encoding UTF8; $last = $line.Substring(18) }
        } else {
            $line = "{0:HH:mm:ss.fff} el={1:0.0}s pid={2} no UnityWndClass yet fg={3}" -f (Get-Date), $sw.Elapsed.TotalSeconds, $p[0].Id, [FocusProbe]::Describe($fg)
            if ($line.Substring(18) -ne $last) { Add-Content -LiteralPath $OutFile -Value $line -Encoding UTF8; $last = $line.Substring(18) }
        }
    }
    Start-Sleep -Milliseconds 350
}
Add-Content -LiteralPath $OutFile -Value "# done el=$([math]::Round($sw.Elapsed.TotalSeconds,1))s" -Encoding UTF8
