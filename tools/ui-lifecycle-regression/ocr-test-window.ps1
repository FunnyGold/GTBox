#requires -Version 5.1
<#
GTBox 真实 UI 生命周期回归：OCR 白底测试文字窗（独立进程，保持消息循环）。
只用于被截屏/OCR 的隔离夹具，不读写 GTBox 数据。
必须用 Windows PowerShell 5.1 -STA 运行。
#>
[CmdletBinding()]
param(
    [int]$X = 1040,
    [int]$Y = 140,
    [int]$W = 860,
    [int]$H = 560,
    [string]$Text = '2468',
    [string]$ReadyFile = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (-not ('LifecycleWindowNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class LifecycleWindowNative {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
'@
}
[void][LifecycleWindowNative]::SetProcessDPIAware()
[System.Windows.Forms.Application]::EnableVisualStyles()

$form = New-Object System.Windows.Forms.Form
$form.Text = 'GTBox lifecycle OCR test window'
$form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::None
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
$form.Bounds = New-Object System.Drawing.Rectangle($X, $Y, $W, $H)
$form.BackColor = [System.Drawing.Color]::White
$form.TopMost = $false
$form.ShowInTaskbar = $true

$label = New-Object System.Windows.Forms.Label
$label.Text = $Text
$label.Font = New-Object System.Drawing.Font('Arial', 104, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$label.ForeColor = [System.Drawing.Color]::Black
$label.BackColor = [System.Drawing.Color]::White
$label.AutoSize = $false
$label.TextAlign = [System.Drawing.ContentAlignment]::MiddleCenter
$label.Bounds = New-Object System.Drawing.Rectangle(40, 40, 780, 250)
$form.Controls.Add($label)

$form.Show()
$form.Activate()
[System.Windows.Forms.Application]::DoEvents()

if ($ReadyFile) {
    $rect = New-Object LifecycleWindowNative+RECT
    [void][LifecycleWindowNative]::GetWindowRect($form.Handle, [ref]$rect)
    $info = [ordered]@{
        pid = $PID
        hwnd = ('0x' + $form.Handle.ToInt64().ToString('X'))
        bounds = [ordered]@{ x = $rect.Left; y = $rect.Top; w = ($rect.Right - $rect.Left); h = ($rect.Bottom - $rect.Top) }
        textRegion = [ordered]@{ x = $rect.Left + 20; y = $rect.Top + 25; w = 820; h = 280 }
        blankRegion = [ordered]@{ x = $rect.Left + 70; y = $rect.Top + 350; w = 720; h = 150 }
        text = $Text
    }
    [IO.File]::WriteAllText($ReadyFile, (($info | ConvertTo-Json -Depth 6) + "`n"), (New-Object System.Text.UTF8Encoding($false)))
}

$deadline = [DateTime]::UtcNow.AddMinutes(12)
while ([DateTime]::UtcNow -lt $deadline -and -not $form.IsDisposed) {
    [System.Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 25
}
if (-not $form.IsDisposed) { $form.Close() }
