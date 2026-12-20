# H1-low（task-46）源码契约走查：F-11/F-12/F-13/F-22/F-30/F-33 与 1.87.5 生命周期修复保留情况。
# 仅只读扫描仓库源码文本；不启动 UI、不读写真实剪贴板/真实数据、不联网。
# 用法：pwsh -NoProfile -File tools\quality-fixes-test\h1-low\check-contracts.ps1
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$script:pass = 0; $script:fail = 0
function Read-Src([string]$rel) { [System.IO.File]::ReadAllText((Join-Path $repo $rel)) }
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    $tag = '[FAIL] '
    if ($ok) { $script:pass++; $tag = '[PASS] ' } else { $script:fail++ }
    $line = $tag + $name
    if ($detail) { $line += ' | ' + $detail }
    Write-Output $line
}
function Count-Of([string]$text, [string]$needle) { ([regex]::Matches($text, [regex]::Escape($needle))).Count }

$clip = Read-Src 'src\GTBox.App\Views\ConstructivistShellWindow.Clipboard.cs'
$win = Read-Src 'src\GTBox.App\Views\ClipboardTranslateWindow.xaml.cs'
$ocrsvc = Read-Src 'src\GTBox.App\Ocr\OcrService.cs'
$scr = Read-Src 'src\GTBox.App\Ocr\ScreenOcrService.cs'
$norm = Read-Src 'src\GTBox.App\Ocr\OcrTextNormalizer.cs'

Write-Output '== 1.87.5 生命周期修复保留检查 =='
$showIfHidden = [regex]::Match($clip, 'private static void ShowIfHidden\(ClipboardTranslateWindow win\)\s*\{(?<body>.*?)\r?\n\s*\}', 'Singleline').Groups['body'].Value
Check 'ShowIfHidden 保留“仅 !IsVisible 时 Show”（首次显示前 IsLoaded=false 也能显示）' ($showIfHidden -match 'if\s*\(!win\.IsVisible\)\s*win\.Show\(\);') ($showIfHidden -replace '\s+', ' ').Trim()
Check 'ShowIfHidden 不使用 IsLoaded 作为门槛（仅注释说明）' (($showIfHidden -replace '//[^\r\n]*', '') -notmatch 'IsLoaded')
Check 'Seq 代际取消：Interlocked.Increment(ref _clipboardRequestSeq)，Closed 取消在途操作' (($clip -match 'Interlocked\.Increment\(ref _clipboardRequestSeq\)') -and ($clip -match 'CancelClipboardOperation\(\)') -and ($clip -match 'IsCurrentRequest\(long seq\)')) ''
Check 'IsBusy 取消恢复逻辑保留：Esc/右键取消后恢复旧窗，加载态改为可重试提示' (($clip -match 'if \(win\.IsBusy\)') -and ($clip -match '已取消正在进行的 OCR 翻译') -and ($clip -match '已取消正在进行的剪贴板翻译')) ''
Check 'F-11 结构化结果：OcrService 新增 RecognizePngDetailedAsync + OcrEngineResult（保留旧 RecognizePngAsync/LastError 兼容包装）' (($ocrsvc -match 'RecognizePngDetailedAsync') -and ($ocrsvc -match 'class OcrEngineResult') -and ($ocrsvc -match 'public static async Task<List<OcrLineText>> RecognizePngAsync') -and ($ocrsvc -match 'LastError = outcome\.Ok')) ''
$scrCode = [regex]::Replace($scr, '//[^\r\n]*', '')
Check 'F-11 ScreenOcrService 不再读取共享静态 OcrService.LastError，改用 RecognizePngDetailedAsync 结果' ((Count-Of $scrCode 'OcrService.LastError') -eq 0 -and ($scrCode -match 'OcrService\.RecognizePngDetailedAsync') -and ($scrCode -match 'if \(!outcome\.Ok\)')) ''
$observeCalls = Count-Of $scr 'ObserveBackgroundFault(recognizeTask);'
Check 'F-11 超时/取消/异常路径调用 ObserveBackgroundFault(recognizeTask) 观察迟到异常（≥3 处调用 + 方法定义）' ($observeCalls -ge 3 -and ($scr -match 'private static void ObserveBackgroundFault\(Task\? task\)') -and ($scr -match 'TaskContinuationOptions\.OnlyOnFaulted')) "calls=$observeCalls"
Check 'F-12 TranslateRecognizedAsync（字符串委托）拆分两个空值校验，不再有相同结果三元' (($scr -notmatch '\?\s*OcrErrorCode\.InvalidArgument\s*:\s*OcrErrorCode\.InvalidArgument') -and ($scr -match 'FromRecognition\(null, OcrErrorCode\.InvalidArgument, "识别结果为空。", sw\)') -and ($scr -match 'FromRecognition\(recognition, OcrErrorCode\.InvalidArgument, "翻译委托为空。", sw\)')) ''
Check 'F-13 NormalizeLine 改用有方向的 ShouldDropSpace（ASCII 标点不主动合并右侧），IsCjkJoinChar 仍保留为并集判定' (($norm -match 'ShouldDropSpace\(prev, next\)') -and ($norm -notmatch 'IsCjkJoinChar\(prev\) && IsCjkJoinChar\(next\)') -and ($norm -match 'IsAsciiPunctuation\(char c\) => "\?!\.,:;"\.IndexOf\(c\) >= 0') -and ($norm -match 'if \(IsCjkCore\(prev\)\)')) ''

Write-Output ''
Write-Output '== F-22 OCR 语言同步重译 =='
Check 'F-22 InitClipboardHotkey 挂接 OcrLanguageCombo.SelectionChanged（不改 XAML）' ($clip -match 'OcrLanguageCombo\.SelectionChanged \+= OnOcrLanguageSelectionChanged') ''
$handler = [regex]::Match($clip, 'private void OnOcrLanguageSelectionChanged\([^)]*\)\s*\{(?<body>.*?)\r?\n\s*\}', 'Singleline').Groups['body'].Value
Check 'F-22 SelectionChanged 只在当前有已加载且 OCR 模式的浮窗时同步（剪贴板模式不覆盖用户手动选择）' (($handler -match 'win is not \{ IsLoaded: true, IsOcrMode: true \}') -and ($handler -match 'SyncOcrSourceLanguage\(lang\)') -and ($handler -match '_lastOcrLang = lang')) ''
Check 'F-22 OCR 成功后记录 _lastOcrLang=当前 OCR 下拉语言并同步源语言' ($clip -match '_lastOcrLang = currentOcrLang;\s*\r?\n\s*SyncOcrSourceLanguage\(currentOcrLang\);') ''
$retrans = $clip.Substring($clip.IndexOf('private async Task RetranslateEditedOcrAsync'))
Check 'F-22 RetranslateEditedOcrAsync 入口按 SelectedOcrLanguage() 同步源语言（_lastOcrLang + SyncOcrSourceLanguage）' (($retrans -match 'var ocrLang = SelectedOcrLanguage\(\);') -and ($retrans -match '_lastOcrLang = ocrLang;') -and ($retrans -match 'SyncOcrSourceLanguage\(ocrLang\);')) ''
Check 'F-22 重译保留“源=目标不误调翻译”提示分支（在 BeginClipboardOperation/调用翻译之前 return）' (($retrans -match 'if \(string\.Equals\(_vm\.Settings\.SourceLang, _vm\.Settings\.TargetLang, StringComparison\.OrdinalIgnoreCase\)\)') -and ($retrans -match 'win\.ShowOcrResult\(edited, "", \$"OCR 识别完成') -and ($retrans.IndexOf('未调用翻译') -gt 0) -and ($retrans.IndexOf('未调用翻译') -lt $retrans.IndexOf('BeginClipboardOperation(out var seq)'))) ''

Write-Output ''
Write-Output '== F-30 关闭后错误分支 =='
Check 'F-30 EnsureClipboardWindow 使用关闭标志 _clipboardTranslateWindowClosed，Closed 时置 true 并清空字段' (($clip -match '_clipboardTranslateWindowClosed = true;') -and ($clip -match '_clipboardTranslateWindowClosed = false;') -and ($clip -match 'if \(!_clipboardTranslateWindowClosed && _clipboardTranslateWindow is \{ IsLoaded: true \} existing\) return existing;')) ''
Check 'F-30 三个 catch 分支不再复用旧 win（无 win ??= EnsureClipboardWindow 作为顶层异常路径且均有 Ensure + Log.Warn）' (($clip -notmatch 'win \?\?= EnsureClipboardWindow\(\);\s*\r?\n\s*if \(!IsAlive\(win\)\) return;\s*\r?\n\s*win\.Show(Result|OcrResult)\("", "", "(剪贴板翻译异常|截图取词异常|重译异常)') -and ($clip -match 'win = EnsureClipboardWindow\(\);\s*\r?\n\s*win\.ShowResult\("", "", "剪贴板翻译异常："') -and ($clip -match 'var target = EnsureClipboardWindow\(\);\s*\r?\n\s*target\.ShowOcrResult\(target\.SourceText, "", "截图取词异常："') -and ($clip -match 'var target = EnsureClipboardWindow\(\);\s*\r?\n\s*target\.ShowOcrResult\(edited, "", "重译异常："')) ''
$logWarnCount = Count-Of $clip 'GTBox.Core.Log.Warn('
Check 'F-30 catch 内 UI 异常记录日志（剪贴板/截图取词/重译/剪贴板读取均有 Log.Warn）' ($logWarnCount -ge 5 -and ($clip -match '显示剪贴板翻译异常提示失败' ) -and ($clip -match '显示截图取词异常提示失败') -and ($clip -match '显示 OCR 重译异常提示失败') -and ($clip -match '显示剪贴板读取失败提示失败')) "LogWarnCount=$logWarnCount"

Write-Output ''
Write-Output '== F-33 剪贴板读取/复制重试 =='
Check 'F-33 剪贴板读取不再 ContainsText+GetText 两次调用，改用 ReadClipboardTextWithRetryAsync(cts.Token)' ((Count-Of $clip 'Clipboard.ContainsText') -eq 0 -and ($clip -match 'raw = await ReadClipboardTextWithRetryAsync\(cts\.Token\);') -and ($clip -match 'ClipboardRetryPolicy\.RunAsync\(\(\) => Clipboard\.GetText\(\) \?\? "", ct\)')) ''
Check 'F-33 重试策略：默认 3 次/50ms，仅对 ExternalException（COMException 占用）重试，耗尽抛最后一次原始异常，异步版不 ConfigureAwait(false) 保留 STA 上下文' (($clip -match 'DefaultAttempts = 3;') -and ($clip -match 'DefaultDelayMs = 50;') -and ($clip -match 'catch \(ExternalException ex\)') -and ($clip -match 'throw last!;') -and ($clip -match 'await Task\.Delay\(Math\.Max\(0, delayMs\), ct\);' ) -and ($clip -notmatch 'Task\.Delay\([^\r\n]*\)\.ConfigureAwait\(false\)')) ''
Check 'F-33 读取失败仍显示原错误：读取剪贴板失败：+ ex.Message（且先确保窗口、Topmost、显示）' ($clip -match 'win\.ShowResult\("", "", "读取剪贴板失败：" \+ ex\.Message\);') ''
Check 'F-33 Copy SetText 使用 ClipboardRetryPolicy.Run(() => Clipboard.SetText(text))，失败保留原“复制失败：+ ex.Message”提示且不修改译文' (($win -match 'ClipboardRetryPolicy\.Run\(\(\) => Clipboard\.SetText\(text\)\);') -and ($win -match 'StatusText\.Text = "复制失败：" \+ ex\.Message;') -and ($win -notmatch 'TargetBox\.Text\s*=\s*""[^\r\n]*复制失败')) ''

Write-Output ''
Write-Output "汇总：通过 $($script:pass) / $($script:pass + $script:fail)，失败 $($script:fail)"
if ($script:fail -ne 0) { exit 1 }
