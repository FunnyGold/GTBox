#requires -Version 5.1
<#
R38-B 真实 H1.87.53 统一导入 E2E：真实 OpenFileDialog(Win32/SendKeys)→检测确认弹窗→确认/二次确认/手工选择→验证项目/TM/术语变化。
用法: run-import-e2e.ps1 -Cases 'csv,jsonl,json,splitWhole,splitSingle,corruptZip,unknownZip,assetpack' -DataDir ... -PlanFile ... -Evidence <dir>
仅写审计目录隔离 data/inputs；不写产品/模板/真实H数据；只关闭自有H PID。
#>
param(
 [string]$HExe='H:\Game\Other\GTBox\GTBox.exe',
 [string]$DataDir='H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e\data-B-fixture',
 [string]$PlanFile='H:\File\DeepSeek\gtbox-audit-20261223\r38-transfer-e2e\inputs\import-plan.json',
 [string]$Evidence='H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\e2e-r38\evidence\import-b1',
 [string[]]$Cases=@('csv','jsonl','json','splitWhole','splitSingle','corruptZip','unknownZip','assetpack'),
 [string]$SummaryName='import-summary.json',
 [int]$StartupWaitMs=4000
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'E2eUiHelpers.ps1')
if(-not(Test-Path -LiteralPath $Evidence)){ [void](New-Item -ItemType Directory -Path $Evidence -Force) }
$stamp=Get-Date -Format 'yyyyMMdd-HHmmss'
$log=Join-Path $Evidence ("import-e2e-$stamp.log")
$plan=Get-Content -LiteralPath $PlanFile -Raw -Encoding UTF8 | ConvertFrom-Json
$projectPath=[string]$plan.paths.project; $glossaryPath=[string]$plan.paths.glossary; $tmPath=[string]$plan.paths.tm
$results=New-Object System.Collections.ArrayList
$p=$null; $fatal=$null
function Get-ExistingGTBox { return @(Get-Process -Name GTBox -ErrorAction SilentlyContinue) }
function Get-FileHashSafe { param([string]$Path) if(Test-Path -LiteralPath $Path -PathType Leaf){ return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() } else { return $null } }
function Read-ProjectNow { param([string]$Path) if(-not(Test-Path -LiteralPath $Path)){return $null}; try{ return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json) }catch{ return $null } }
function Wait-ProjectTranslation { param([string]$Id,[string]$Expected,[int]$TimeoutMs=10000) $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt $TimeoutMs){ $pj=Read-ProjectNow -Path $projectPath; if($pj){ $seg=@($pj.Segments | Where-Object { [string]$_.Id -eq $Id })[0]; if($seg -and [string]$seg.Translated -eq $Expected){ return $true } }; Start-Sleep -Milliseconds 250 }; return $false }
function Wait-NoThemed { param([int]$ProcId,[IntPtr]$MainHwnd,[int]$TimeoutMs=2000) $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt $TimeoutMs){ $t=Get-R38NonMainWindow -ProcessId $ProcId -MainHwnd $MainHwnd -ClassLike 'HwndWrapper*'; if($t -eq [IntPtr]::Zero -or [R38E2eNative]::TitleOf($t) -eq 'GTBox 译文交换'){ return $true }; Start-Sleep -Milliseconds 150 }; return $false }
function Wait-ThemedDialog { param([int]$ProcId,[IntPtr]$MainHwnd,[int]$TimeoutMs=20000) $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt $TimeoutMs){ foreach($h in @(Get-R38Windows -ProcessId $ProcId)){ if($h -eq $MainHwnd){continue}; $cls=[R38E2eNative]::ClassOf($h); if($cls -notlike 'HwndWrapper*'){continue}; $ti=[R38E2eNative]::TitleOf($h); if($ti -eq 'GTBox 译文交换'){continue}; return $h }; Start-Sleep -Milliseconds 200 }; return [IntPtr]::Zero }
try {
 if((Get-ExistingGTBox).Count -gt 0){ throw '已有GTBox在运行（含chona真实UTW），拒绝并发启动' }
 $fi=Get-Item -LiteralPath $HExe; Write-R38Log ("IMPORT E2E start H=$HExe ver=$($fi.VersionInfo.FileVersion) prod=$($fi.VersionInfo.ProductVersion) data=$DataDir cases=$($Cases -join ',') projectHashBefore=$(Get-FileHashSafe $projectPath)") $log
 $psi=New-Object Diagnostics.ProcessStartInfo; $psi.FileName=$HExe; $psi.WorkingDirectory=Split-Path -Parent $HExe; $psi.UseShellExecute=$false; $psi.EnvironmentVariables['GTBOX_DATA_DIR']=$DataDir; $psi.EnvironmentVariables['GTBOX_NEWFRONT_PAGE']='1'; $psi.EnvironmentVariables['GTBOX_NEWFRONT_SETTINGS_SECTION']='0'
 $p=[Diagnostics.Process]::Start($psi); Write-R38Log "started own H PID=$($p.Id)" $log
 $hwnd=Wait-R38MainWindow -Process $p -TimeoutSec 45
 Set-R38WindowSize -Hwnd $hwnd -W 1280 -H 860
 $main=[System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
 $cnt=Wait-R38UiaReady -Window $main -MinWaitMs $StartupWaitMs -TimeoutMs 15000
 Write-R38Log "main hwnd=0x$($hwnd.ToInt64().ToString('X')) title='$([R38E2eNative]::TitleOf($hwnd))' elements=$cnt" $log
 $importBtn=Get-R38UiaById -Root $main -Id 'ImportTranslationButton'
 if($null -eq $importBtn){ throw '主窗口找不到ImportTranslationButton' }
 foreach($case in $Cases){
  $start=Get-Date; $item=[ordered]@{ case=$case; startedAt=$start.ToString('o'); verdict='FAIL'; inputPath=''; transferHwnd=''; transferButtons=@(); transferTexts=@(); confirmButton=''; manualFormatIds=@(); dialog1Title=''; dialog1Buttons=@(); dialog1Texts=@(); dialog2Buttons=@(); dialog2Texts=@(); checks=@(); notes=@(); projectHashBefore=''; projectHashAfter=''; elapsedMs=0 }
  Write-R38Log ("--- case $case") $log
  try {
   $item.projectHashBefore=Get-FileHashSafe $projectPath
   $path=''
   switch($case){
    'csv' { $path=[string]$plan.paths.csv }
    'jsonl' { $path=[string]$plan.paths.jsonl }
    'json' { $path=[string]$plan.paths.json }
    'splitWhole' { $path=[string]$plan.paths.splitWholeIndex }
    'splitSingle' { $path=[string]$plan.paths.splitSingleFile }
    'corruptZip' { $path=[string]$plan.paths.corruptZip }
    'unknownZip' { $path=[string]$plan.paths.validUnknownZip }
    'assetpack' { $path=[string]$plan.paths.assetpack }
    'gamepatch' { $path=[string]$plan.paths.gamepatch }
    default { throw "未知case $case" }
   }
   $item.inputPath=$path
   if(-not(Test-Path -LiteralPath $path)){ throw "输入文件不存在 $path" }
   # click import translation button; wait native OpenFileDialog
   Invoke-R38Uia -Element $importBtn -What '导入译文' | Out-Null
   $nd=[IntPtr]::Zero; $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt 10000){ $nd=Get-R38NativeDialog -ProcessId $p.Id -MainHwnd $hwnd; if($nd -ne [IntPtr]::Zero){break}; Start-Sleep -Milliseconds 150 }
   if($nd -eq [IntPtr]::Zero){ throw '点击导入译文后未出现系统OpenFileDialog' }
   $nw=Get-R38WindowInfo -Hwnd $nd; $item.notes+="openDialogTitle=$($nw.title)"
   Write-R38Log ("  open dialog: '$($nw.title)' $($nw.width)x$($nw.height) path=$path") $log
   $nameNow=Set-R38NativeFilePath -DialogHwnd $nd -FullPath $path -ProcessId $p.Id
   $item.notes+="filenameAfterTyping=$nameNow"
   Send-R38Enter
   $gone=Wait-R38WindowGone -Hwnd $nd -TimeoutMs 8000
   if(-not $gone){ throw 'OpenFileDialog未关闭（文件路径可能未接受）' }
   # wait transfer dialog (detected or manual)
   $tw=Wait-R38Window -ProcessId $p.Id -MainHwnd $hwnd -TimeoutMs 8000 -Match { param($h) [R38E2eNative]::TitleOf($h) -eq 'GTBox 译文交换' }
   if($tw -eq [IntPtr]::Zero){ throw '选择文件后未出现TranslationTransferDialog' }
   $item.transferHwnd=('0x'+$tw.ToInt64().ToString('X'))
   $win=[System.Windows.Automation.AutomationElement]::FromHandle($tw)
   Start-Sleep -Milliseconds 350
   $ts=Get-R38UiaSummary -Root $win -MaxTexts 40; $item.transferButtons=$ts.buttons; $item.transferTexts=$ts.texts
   Write-R38Log ("  transfer dialog buttons=[{0}] texts=[{1}]" -f ($ts.buttons -join ','), ($ts.texts -join ' / ')) $log
   $confirmEl=Get-R38UiaById -Root $win -Id 'ImportConfirmSuggested'
   $manualAids=@('ImportFormatCsv','ImportFormatJsonl','ImportFormatSplit','ImportFormatJson','ImportFormatAssetPack','ImportFormatGamePatch')
   $manualFound=@(); foreach($ma in $manualAids){ if($null -ne (Get-R38UiaById -Root $win -Id $ma)){ $manualFound+=$ma } }
   $item.manualFormatIds=$manualFound
   if($case -in @('corruptZip','unknownZip')){
    # must be manual six-format dialog, no auto suggestion, no auto import
    $item.checks += [ordered]@{ id='manual-six-options-no-auto-confirm'; ok=(($null -eq $confirmEl) -and ($manualFound.Count -eq 6)); detail="confirmSuggested=$($null -ne $confirmEl); manualIds=$($manualFound -join ',')" }
    $cancelEl=Get-R38UiaById -Root $win -Id 'TransferCancel'
    if($null -eq $cancelEl){ throw '手动选择弹窗找不到TransferCancel' }
    Invoke-R38Uia -Element $cancelEl -What 'TransferCancel' | Out-Null
    $closed=Wait-R38WindowGone -Hwnd $tw -TimeoutMs 5000
    $noDialog=Wait-NoThemed -ProcId $p.Id -MainHwnd $hwnd -TimeoutMs 800
    Start-Sleep -Milliseconds 500
    $item.projectHashAfter=Get-FileHashSafe $projectPath
    $item.checks += [ordered]@{ id='cancel-closes-no-data-change'; ok=($closed -and $noDialog -and ($item.projectHashBefore -eq $item.projectHashAfter)); detail="closed=$closed noInfoDialog=$noDialog projectHashUnchanged=$($item.projectHashBefore -eq $item.projectHashAfter)" }
    if(($item.checks | Where-Object { -not $_.ok }).Count -eq 0){ $item.verdict='PASS' }
   } else {
    if($null -eq $confirmEl){ throw "已识别格式弹窗没有ImportConfirmSuggested（buttons=$($ts.buttons -join ',')）" }
    $item.confirmButton="[string]$($confirmEl.Current.Name)|$($confirmEl.Current.AutomationId)"
    Invoke-R38Uia -Element $confirmEl -What 'ImportConfirmSuggested' | Out-Null
    $closedTw=Wait-R38WindowGone -Hwnd $tw -TimeoutMs 5000
    if(-not $closedTw){ throw '确认导入后格式弹窗未关闭' }
    $d1=Wait-ThemedDialog -ProcId $p.Id -MainHwnd $hwnd -TimeoutMs 30000
    if($d1 -eq [IntPtr]::Zero){ throw '确认后未出现预检/结果对话框' }
    $r1=Read-R38ThemedDialog -Hwnd $d1 -ProcessId $p.Id; $item.dialog1Title=([string]$r1.texts[0..([math]::Min(4,$r1.texts.Count-1))] -join ' '); $item.dialog1Buttons=$r1.buttons; $item.dialog1Texts=$r1.texts
    Write-R38Log ("  themed#1 buttons=[{0}] texts=[{1}]" -f ($r1.buttons -join ','), (($r1.texts | Where-Object { $_.Length -gt 0 }) -join ' / ')) $log
    $txt1=($r1.texts -join "`n")
    if($case -in @('assetpack','gamepatch')){
     $isConfirm=($txt1 -match '确认导入吗') -and (@($r1.buttons | Where-Object { $_ -like '确定|*' }).Count -ge 1)
     $item.checks += [ordered]@{ id='second-confirm-dialog'; ok=$isConfirm; detail="hasConfirmText=$($txt1 -match '确认导入吗'); buttons=$($r1.buttons -join ',')" }
     if(-not $isConfirm){ throw '预期二次确认对话框，但未见确认文案/确定按钮' }
     $ok1=Invoke-R38ThemedOk -Hwnd $d1 -ProcessId $p.Id -Preferred '确定'
     if(-not $ok1){ throw '二次确认点击确定后对话框未关闭' }
     $d2=Wait-ThemedDialog -ProcId $p.Id -MainHwnd $hwnd -TimeoutMs 30000
     if($d2 -eq [IntPtr]::Zero){ throw '二次确认后未出现导入结果对话框' }
     $r2=Read-R38ThemedDialog -Hwnd $d2 -ProcessId $p.Id; $item.dialog2Buttons=$r2.buttons; $item.dialog2Texts=$r2.texts
     Write-R38Log ("  themed#2 buttons=[{0}] texts=[{1}]" -f ($r2.buttons -join ','), (($r2.texts | Where-Object { $_.Length -gt 0 }) -join ' / ')) $log
     $ok2=Invoke-R38ThemedOk -Hwnd $d2 -ProcessId $p.Id -Preferred '知道了'
     if(-not $ok2){ throw '导入结果通知未关闭' }
    } else {
     # text/split import: first themed dialog is Info or Error; only knows 知道了
     $isInfo=@($r1.buttons | Where-Object { $_ -like '知道了|*' }).Count -ge 1
     $item.checks += [ordered]@{ id='result-info-dialog'; ok=$isInfo; detail="buttons=$($r1.buttons -join ',')" }
     if(-not $isInfo){ throw '文本导入后未见知道了结果通知' }
     if($txt1 -match '导入失败|没有匹配到任何条目|没有可导入的分片'){ $item.checks += [ordered]@{ id='result-no-error'; ok=$false; detail='result dialog reported error' } }
     $ok1=Invoke-R38ThemedOk -Hwnd $d1 -ProcessId $p.Id -Preferred '知道了'
     if(-not $ok1){ throw '结果通知未关闭' }
    }
    # post-action persistence checks per case
    if($case -eq 'csv'){ $m=$plan.marks.csv; $ok=Wait-ProjectTranslation -Id $m.id -Expected $m.new -TimeoutMs 12000; $item.checks += [ordered]@{ id='project-translated-updated'; ok=$ok; detail="id=$($m.id) new='$($m.new)' saved=$ok" } }
    elseif($case -eq 'jsonl'){ $m=$plan.marks.jsonl; $ok=Wait-ProjectTranslation -Id $m.id -Expected $m.new -TimeoutMs 12000; $item.checks += [ordered]@{ id='project-translated-updated'; ok=$ok; detail="id=$($m.id) new='$($m.new)' saved=$ok" } }
    elseif($case -eq 'json'){ $m=$plan.marks.json; $ok=Wait-ProjectTranslation -Id $m.id -Expected $m.new -TimeoutMs 12000; $item.checks += [ordered]@{ id='project-translated-updated'; ok=$ok; detail="id=$($m.id) new='$($m.new)' saved=$ok" } }
    elseif($case -eq 'splitWhole'){
     $ma=$plan.marks.whole_a; $mb=$plan.marks.whole_b; $oa=Wait-ProjectTranslation -Id $ma.id -Expected $ma.new -TimeoutMs 12000; $ob=Wait-ProjectTranslation -Id $mb.id -Expected $mb.new -TimeoutMs 12000
     $item.checks += [ordered]@{ id='split-whole-updates-all-shards'; ok=($oa -and $ob); detail="chapter02 marker=$oa (id=$($ma.id)); chapter03 marker=$ob (id=$($mb.id))" }
    } elseif($case -eq 'splitSingle'){
     $mo=$plan.marks.single_ok; $mn=$plan.marks.single_no; $oo=Wait-ProjectTranslation -Id $mo.id -Expected $mo.new -TimeoutMs 12000
     $pj=Read-ProjectNow -Path $projectPath; $segNo=@($pj.Segments | Where-Object { [string]$_.Id -eq $mn.id })[0]; $noApplied=($segNo -and [string]$segNo.Translated -eq [string]$mn.old -and [string]$segNo.Translated -ne [string]$mn.new)
     $item.checks += [ordered]@{ id='split-single-only-selected-shard'; ok=($oo -and $noApplied); detail="chapter03 marker applied=$oo; chapter04 other-shard marker NOT imported=$noApplied (still '$([string]$segNo.Translated)')" }
    } elseif($case -eq 'assetpack'){
     Start-Sleep -Milliseconds 1200
     $glText=if(Test-Path -LiteralPath $glossaryPath){Get-Content -LiteralPath $glossaryPath -Raw -Encoding UTF8}else{''}
     $gHas=$glText -match [regex]::Escape([string]$plan.extraGlossary.source)
     $tmExists=Test-Path -LiteralPath $tmPath -PathType Leaf; $tmBytes=if($tmExists){(Get-Item -LiteralPath $tmPath).Length}else{0}
     $item.checks += [ordered]@{ id='glossary-and-tm-updated'; ok=($gHas -and $tmExists -and $tmBytes -gt 0); detail="glossary extra entry re-added=$gHas; translation-memory exists=$tmExists bytes=$tmBytes" }
     $item.checks += [ordered]@{ id='assetpack-does-not-change-project'; ok=($item.projectHashBefore -eq (Get-FileHashSafe $projectPath)); detail="project hash unchanged=$($item.projectHashBefore -eq (Get-FileHashSafe $projectPath))" }
    } elseif($case -eq 'gamepatch'){
     Start-Sleep -Milliseconds 1200
     $pt=@($plan.patchTargets); $allOk=$pt.Count -gt 0; $det=@(); foreach($x in $pt){ $pj=Read-ProjectNow -Path $projectPath; $sg=@($pj.Segments | Where-Object { [string]$_.Id -eq [string]$x.id })[0]; $got=if($sg){[string]$sg.Translated}else{''}; $ok=($got -eq [string]$x.translated); if(-not $ok){$allOk=$false}; $det+=("$($x.id):ok=$ok") }; $item.checks += [ordered]@{ id='patch-fills-cleared-segments'; ok=$allOk; detail=("restored=" + ($det -join '; ')) }
    }
    $item.projectHashAfter=Get-FileHashSafe $projectPath
    if(($item.checks | Where-Object { -not $_.ok }).Count -eq 0){ $item.verdict='PASS' }
   }
  } catch {
   $item.notes+="ERROR=$($_.Exception.Message)"; Write-R38Log ("  [FAIL] $case : $($_.Exception.Message)") $log
   # cleanup any modal dialogs belonging to H to allow next case
   try { for($k=0;$k -lt 3;$k++){ $hx=Get-R38NativeDialog -ProcessId $p.Id -MainHwnd $hwnd; if($hx -ne [IntPtr]::Zero){ [void][R38E2eNative]::SetForegroundWindow($hx); Start-Sleep -Milliseconds 150; [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 300; continue }; $wx=Wait-R38Window -ProcessId $p.Id -MainHwnd $hwnd -TimeoutMs 200 -Match { param($h) [R38E2eNative]::TitleOf($h) -eq 'GTBox 译文交换' }; if($wx -ne [IntPtr]::Zero){ $ww=[System.Windows.Automation.AutomationElement]::FromHandle($wx); $cb=Get-R38UiaById -Root $ww -Id 'TransferCancel'; if($cb){Invoke-R38Uia -Element $cb -What 'cancel' | Out-Null}; Start-Sleep -Milliseconds 300; continue }; $tx=Wait-ThemedDialog -ProcId $p.Id -MainHwnd $hwnd -TimeoutMs 500; if($tx -ne [IntPtr]::Zero){ $tr=Read-R38ThemedDialog -Hwnd $tx -ProcessId $p.Id; $pref=if(@($tr.buttons | Where-Object { $_ -like '确定|*' }).Count -gt 0){'确定'}else{'知道了'}; [void](Invoke-R38ThemedOk -Hwnd $tx -ProcessId $p.Id -Preferred $pref); Start-Sleep -Milliseconds 300; continue }; break } } catch {}
  }
  $item.elapsedMs=[int]((Get-Date)-$start).TotalMilliseconds
  [void]$results.Add($item); Write-R38Log ("  [$case] verdict=$($item.verdict) elapsedMs=$($item.elapsedMs) checks=" + ((@($item.checks) | ForEach-Object { "$($_.id)=$($_.ok)" }) -join ',') + " notes=$($item.notes -join '; ')") $log
 }
} catch { $fatal=$_.Exception.Message; Write-R38Log "FATAL: $fatal" $log } finally {
 try { if($p -and -not $p.HasExited){ $p.Kill(); $p.WaitForExit(5000); Write-R38Log "stopped own H PID=$($p.Id)" $log } } catch {}
 $summary=[ordered]@{ tool='tools/compat-ui-transfer/e2e-r38/run-import-e2e.ps1'; phase='B-import'; startedStamp=$stamp; finishedAt=(Get-Date).ToString('o'); hexe=$HExe; hVersion=[string](Get-Item -LiteralPath $HExe).VersionInfo.FileVersion; dataDir=$DataDir; evidenceDir=$Evidence; cases=@($Cases); results=@($results.ToArray()); fatal=$fatal }
 [IO.File]::WriteAllText((Join-Path $Evidence $SummaryName),(($summary|ConvertTo-Json -Depth 15)+"`n"),$script:R38Utf8)
 $failed=@($results | Where-Object { $_.verdict -ne 'PASS' })
 Write-R38Log ("IMPORT E2E done cases={0} passed={1} failed={2}" -f $results.Count, ($results.Count-$failed.Count), $failed.Count) $log
 if($failed.Count -gt 0 -or $fatal -or $results.Count -ne $Cases.Count){ exit 1 } else { exit 0 }
}
