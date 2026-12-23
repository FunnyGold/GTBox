#requires -Version 5.1
<#
R38-A 真实 H1.87.53 统一导出六格式 E2E（独立 data 副本；真实 UIA/SendKeys/Win32 文件对话框落盘）。
用法: powershell -NoProfile -STA -ExecutionPolicy Bypass -File run-export-e2e.ps1 -DataDir <dir> -OutDir <exports dir> -Evidence <evidence dir> [-AutomationId ExportFormatCsv] ...
默认无参数跑全部六格式：Csv/Jsonl/Json/AssetPack/GamePatch/Split(最后)。
只读真实 H 安装版；只关闭自有 PID；不改产品/模板/真实H data。
#>
param(
 [string]$HExe='H:\Game\Other\GTBox\GTBox.exe',
 [string]$DataDir='H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e\data-A-full',
 [string]$OutDir='H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e\exports\full',
 [string]$Evidence='H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\e2e-r38\evidence',
 [string[]]$Formats=@('ExportFormatCsv','ExportFormatJsonl','ExportFormatJson','ExportFormatAssetPack','ExportFormatGamePatch','ExportFormatSplit'),
 [int]$StartupWaitMs=4000
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'E2eUiHelpers.ps1')
foreach($d in @($OutDir,$Evidence)){ if(-not(Test-Path -LiteralPath $d)){ [void](New-Item -ItemType Directory -Path $d -Force) } }
$stamp=Get-Date -Format 'yyyyMMdd-HHmmss'
$log=Join-Path $Evidence ("export-e2e-$stamp.log")
$results=New-Object System.Collections.ArrayList
$p=$null
function Get-ExistingGTBox { return @(Get-Process -Name GTBox -ErrorAction SilentlyContinue) }
if((Get-ExistingGTBox).Count -gt 0){ throw '已有GTBox在运行（含chona真实UTW），拒绝并发启动' }
try {
 $fi=Get-Item -LiteralPath $HExe; $sha=(Get-FileHash -LiteralPath $HExe -Algorithm SHA256).Hash
 Write-R38Log "EXPORT E2E start H=$HExe ver=$($fi.VersionInfo.FileVersion) prod=$($fi.VersionInfo.ProductVersion) sha=$sha data=$DataDir out=$OutDir" $log
 $psi=New-Object Diagnostics.ProcessStartInfo; $psi.FileName=$HExe; $psi.WorkingDirectory=Split-Path -Parent $HExe; $psi.UseShellExecute=$false; $psi.EnvironmentVariables['GTBOX_DATA_DIR']=$DataDir; $psi.EnvironmentVariables['GTBOX_NEWFRONT_PAGE']='1'; $psi.EnvironmentVariables['GTBOX_NEWFRONT_SETTINGS_SECTION']='0'
 $p=[Diagnostics.Process]::Start($psi); Write-R38Log "started own H PID=$($p.Id)" $log
 $hwnd=Wait-R38MainWindow -Process $p -TimeoutSec 45
 Set-R38WindowSize -Hwnd $hwnd -W 1280 -H 860
 $main=[System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
 $cnt=Wait-R38UiaReady -Window $main -MinWaitMs $StartupWaitMs -TimeoutMs 15000
 Write-R38Log "main hwnd=0x$($hwnd.ToInt64().ToString('X')) title='$([R38E2eNative]::TitleOf($hwnd))' elements=$cnt" $log
 $fmtMap=[ordered]@{
  'ExportFormatCsv'=@{key='csv'; label='CSV 表格'; name='Ashfall_full.csv'; titleLike='导出 CSV'}
  'ExportFormatJsonl'=@{key='jsonl'; label='JSONL 行式'; name='Ashfall_full.jsonl'; titleLike='导出 JSONL'}
  'ExportFormatJson'=@{key='json'; label='JSON 交换'; name='Ashfall_full.json'; titleLike='导出 JSON（'}
  'ExportFormatAssetPack'=@{key='assetpack'; label='资产包 .gtbpack'; name='Ashfall_full.gtbpack'; titleLike='导出翻译记忆'}
  'ExportFormatGamePatch'=@{key='gamepatch'; label='汉化补丁 .gtboxpatch'; name='Ashfall_full.gtboxpatch'; titleLike='导出可分享汉化补丁包'}
  'ExportFormatSplit'=@{key='split'; label='分片 CSV 索引'; name=''; titleLike='选择导出目录'}
 }
 foreach($aid in $Formats){
  $def=$fmtMap[$aid]; if(-not $def){ throw "未知格式 $aid" }
  $start=Get-Date; $item=[ordered]@{ aid=$aid; key=$def.key; label=$def.label; startedAt=$start.ToString('o'); verdict='FAIL'; exportPath=''; nativeTitle=''; nativeHwnd=''; dialogTitle=''; dialogButtons=@(); dialogTexts=@(); infoTitle=''; infoTexts=@(); infoButtons=@(); notes=@(); outputExists=$false; outputBytes=0; elapsedMs=0 }
  Write-R38Log ("--- [$($def.key)] click ExportTranslationButton") $log
  try {
   $btn=Get-R38UiaById -Root $main -Id 'ExportTranslationButton'
   if($null -eq $btn){ throw '主窗口找不到ExportTranslationButton' }
   Invoke-R38Uia -Element $btn -What '导出译文' | Out-Null
   $tw=Wait-R38Window -ProcessId $p.Id -MainHwnd $hwnd -TimeoutMs 6000 -Match { param($h) [R38E2eNative]::TitleOf($h) -eq 'GTBox 译文交换' }
   if($tw -eq [IntPtr]::Zero){ throw '未出现导出译文格式弹窗' }
   $win=[System.Windows.Automation.AutomationElement]::FromHandle($tw)
   $s=Get-R38UiaSummary -Root $win; $item.dialogTitle=$s.title; $item.dialogButtons=$s.buttons; $item.dialogTexts=$s.texts
   $opt=Get-R38UiaById -Root $win -Id $aid
   if($null -eq $opt){ throw "导出译文弹窗找不到选项 $aid" }
   Invoke-R38Uia -Element $opt -What $def.label | Out-Null
   # wait native dialog (#32770) belonging to own PID
   $nd=[IntPtr]::Zero; $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt 10000){ $nd=Get-R38NativeDialog -ProcessId $p.Id -MainHwnd $hwnd; if($nd -ne [IntPtr]::Zero){break}; Start-Sleep -Milliseconds 150 }
   if($nd -eq [IntPtr]::Zero){ throw '点击导出选项后未出现系统文件/文件夹对话框' }
   $nw=Get-R38WindowInfo -Hwnd $nd; $item.nativeTitle=$nw.title; $item.nativeHwnd=$nw.hwnd
   Write-R38Log ("  native dialog: $($nw.title) $($nw.cls) $($nw.width)x$($nw.height)") $log
   if($def.key -eq 'split'){
    $parent=Join-Path $OutDir 'split-parent'; if(-not(Test-Path -LiteralPath $parent)){ [void](New-Item -ItemType Directory -Path $parent -Force) }
    $beforeDirs=@(Get-ChildItem -LiteralPath $parent -Directory -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })
    [void][R38E2eNative]::SetForegroundWindow($nd); Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait('^l'); Start-Sleep -Milliseconds 250
    [System.Windows.Forms.SendKeys]::SendWait($parent); Start-Sleep -Milliseconds 250
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep -Milliseconds 900
    # click 文件夹选择按钮 (UIA Pane class Button aid=1 name=选择文件夹)
    $fw=[System.Windows.Automation.AutomationElement]::FromHandle($nd)
    $sel=$null; $all=$fw.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
    foreach($e in $all){ try{ $cur=$e.Current; if(([string]$cur.Name -like '*选择文件夹*') -or ([string]$cur.AutomationId -eq '1' -and [string]$cur.ClassName -eq 'Button' -and ([string]$cur.Name -notlike '取消*'))){ if(([string]$cur.ClassName -eq 'Button') -or ([string]$cur.ControlType -eq 'Button')){ $sel=$e; break } } }catch{} }
    if($null -eq $sel){ throw '文件夹选择对话框找不到“选择文件夹”按钮' }
    $sr=$sel.Current.BoundingRectangle; [void][R38E2eNative]::SetForegroundWindow($nd); Start-Sleep -Milliseconds 200; [R38E2eNative]::Click([int]($sr.X+$sr.Width/2),[int]($sr.Y+$sr.Height/2))
    Start-Sleep -Milliseconds 250
    if([R38E2eNative]::IsWindowVisible($nd)){ [System.Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep -Milliseconds 500 }
    $gone=Wait-R38WindowGone -Hwnd $nd -TimeoutMs 8000; $item.notes+="folderDialogClosed=$gone"
    if(-not $gone){ throw '选择文件夹对话框未关闭' }
    $sw2=[Diagnostics.Stopwatch]::StartNew(); $newDir=$null; while($sw2.ElapsedMilliseconds -lt 12000){ $ds=@(Get-ChildItem -LiteralPath $parent -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -notin $beforeDirs -and $_.Name -like '*_分片_*' } | Sort-Object LastWriteTime -Descending); if($ds.Count -gt 0){ $newDir=$ds[0].FullName; break }; Start-Sleep -Milliseconds 250 }
    if(-not $newDir){ throw '选择文件夹后未找到新生成的分片导出目录' }
    $item.exportPath=$newDir
   } else {
    $fullPath=Join-Path $OutDir $def.name
    $nameNow=Set-R38NativeFilePath -DialogHwnd $nd -FullPath $fullPath -ProcessId $p.Id
    $item.notes+="filenameEditAfterTyping=$nameNow"
    Write-R38Log ("  typed path; edit shows '$nameNow'") $log
    Send-R38Enter
    $gone=Wait-R38WindowGone -Hwnd $nd -TimeoutMs 8000
    if(-not $gone){ throw "保存对话框未关闭(title=$($nw.title))" }
    $item.exportPath=$fullPath
   }
   # wait ThemedDialog info (non-main HwndWrapper title GTBox/GTBox — 出错了)
   $idlg=[IntPtr]::Zero; $sw3=[Diagnostics.Stopwatch]::StartNew(); while($sw3.ElapsedMilliseconds -lt 90000){ $idlg=Get-R38NonMainWindow -ProcessId $p.Id -MainHwnd $hwnd -ClassLike 'HwndWrapper*'; if($idlg -ne [IntPtr]::Zero){ $ti=[R38E2eNative]::TitleOf($idlg); if($ti -notlike 'GTBox 译文交换*'){ break } }; $idlg=[IntPtr]::Zero; Start-Sleep -Milliseconds 250 }
   if($idlg -eq [IntPtr]::Zero){ throw '导出后未出现结果提示弹窗（超时90s）' }
   $info=Read-R38ThemedDialog -Hwnd $idlg -ProcessId $p.Id; $item.infoTitle=([string]$info.texts -join ' | '); $item.infoTexts=$info.texts; $item.infoButtons=$info.buttons
   Write-R38Log ("  info dialog: buttons=[{0}] texts=[{1}]" -f ($info.buttons -join ','), (($info.texts | Where-Object { $_.Length -gt 0 }) -join ' / ')) $log
   $okClosed=Invoke-R38ThemedOk -Hwnd $idlg -ProcessId $p.Id -Preferred '知道了'
   $item.notes+="infoDialogClosed=$okClosed"
   if(-not $okClosed){ throw '导出结果提示弹窗未关闭' }
   if($def.key -eq 'split'){
    Start-Sleep -Milliseconds 1200
    $item.outputExists=(Test-Path -LiteralPath $item.exportPath -PathType Container)
   } else {
    Start-Sleep -Milliseconds 200
    $item.outputExists=(Test-Path -LiteralPath $item.exportPath -PathType Leaf)
    if($item.outputExists){ $item.outputBytes=(Get-Item -LiteralPath $item.exportPath).Length }
   }
   $item.elapsedMs=[int]((Get-Date)-$start).TotalMilliseconds
   $saidOk = ($item.infoTexts -join "`n")
   if($item.outputExists -and ($item.outputBytes -gt 0 -or $def.key -eq 'split') -and ($saidOk -notmatch '失败|出错了')){ $item.verdict='PASS' } else { $item.notes+='output missing/empty or info reported error' }
  } catch {
   $item.notes+="ERROR=$($_.Exception.Message)"; $item.elapsedMs=[int]((Get-Date)-$start).TotalMilliseconds; Write-R38Log ("  [FAIL] $($def.key): $($_.Exception.Message)") $log
   # try to cancel any lingering transfer/native dialog to continue; do not retry automatically
   try { $n0=Get-R38NativeDialog -ProcessId $p.Id -MainHwnd $hwnd; if($n0 -ne [IntPtr]::Zero){ [void][R38E2eNative]::SetForegroundWindow($n0); Start-Sleep -Milliseconds 200; [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 400 } } catch {}
   try { $tw0=Get-R38NonMainWindow -ProcessId $p.Id -MainHwnd $hwnd -ClassLike 'HwndWrapper*'; if($tw0 -ne [IntPtr]::Zero -and [R38E2eNative]::TitleOf($tw0) -eq 'GTBox 译文交换'){ $w0=[System.Windows.Automation.AutomationElement]::FromHandle($tw0); $cb=Get-R38UiaButton -Root $w0 -Name '取消'; if($cb){Invoke-R38Uia -Element $cb -What '取消' | Out-Null} } } catch {}
   try { $id0=Get-R38NonMainWindow -ProcessId $p.Id -MainHwnd $hwnd -ClassLike 'HwndWrapper*'; if($id0 -ne [IntPtr]::Zero -and [R38E2eNative]::TitleOf($id0) -ne 'GTBox 译文交换'){ $ib=Read-R38ThemedDialog -Hwnd $id0 -ProcessId $p.Id; $item.infoTexts=$ib.texts; $item.infoButtons=$ib.buttons; [void](Invoke-R38ThemedOk -Hwnd $id0 -ProcessId $p.Id -Preferred '知道了') } } catch {}
  }
  [void]$results.Add($item); Write-R38Log ("  [$($def.key)] verdict=$($item.verdict) path=$($item.exportPath) exists=$($item.outputExists) bytes=$($item.outputBytes) elapsedMs=$($item.elapsedMs) notes=$($item.notes -join '; ')") $log
 }
} catch {
 Write-R38Log "FATAL: $($_.Exception.Message)" $log
 $scriptFatal=$_.Exception.Message
} finally {
 try { if($p -and -not $p.HasExited){ $p.Kill(); $p.WaitForExit(5000); Write-R38Log "stopped own H PID=$($p.Id)" $log } } catch {}
 $summary=[ordered]@{ tool='tools/compat-ui-transfer/e2e-r38/run-export-e2e.ps1'; phase='A-export'; startedStamp=$stamp; finishedAt=(Get-Date).ToString('o'); hexe=$HExe; hVersion=$((Get-Item -LiteralPath $HExe).VersionInfo.FileVersion); dataDir=$DataDir; outDir=$OutDir; results=@($results.ToArray()); fatal=$(if($scriptFatal){$scriptFatal}else{$null}); existingOtherGtbox=@() }
 $outFile=Join-Path $Evidence 'export-summary.json'
 [IO.File]::WriteAllText($outFile,(($summary|ConvertTo-Json -Depth 12)+"`n"),$script:R38Utf8)
 Write-R38Log ("EXPORT E2E done verdict={0} results={1}" -f $(if(@($results|Where-Object {$_.verdict -eq 'PASS'}).Count -eq $results.Count -and $results.Count -gt 0){'PASS'}else{'FAIL'}), @($results|ForEach-Object {"$($_.key)=$($_.verdict)"}) -join ',') $log
 if(@($results|Where-Object {$_.verdict -ne 'PASS'}).Count -gt 0 -or $scriptFatal -or $results.Count -ne $Formats.Count){ exit 1 } else { exit 0 }
}
