@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "BACKUP=%GTBOX_RESTORE_BACKUP%"
set "APP=%GTBOX_RESTORE_APP%"
set "LOG=%GTBOX_RESTORE_LOG%"
set "RESULT=%GTBOX_RESTORE_RESULT%"
if not defined BACKUP set "BACKUP="
if not defined APP set "APP="
if not defined LOG set "LOG="
if not defined RESULT set "RESULT="
echo [%date% %time%] restore requested: v1.85.20 >> "%LOG%"
if not exist "%APP%\GTBox.exe" goto app_missing
if not exist "%BACKUP%\bin\GTBox.exe" goto backup_missing
if not exist "%BACKUP%\bin\GTBox.exe" goto backup_missing
certutil -hashfile "%BACKUP%\bin\GTBox.exe" SHA256 | findstr /I /C:"b325bbd4acf20d33203a4fb886d521cf04d4e4c6cdafa601db381db670ef1df8" >nul
if errorlevel 1 goto source_bad
if not exist "%BACKUP%\bin\gtbox-cli.exe" goto backup_missing
certutil -hashfile "%BACKUP%\bin\gtbox-cli.exe" SHA256 | findstr /I /C:"f00b2f0b5499f58f5a6a5a0fc2ffd6b3aecd6d1aff0b553e0cf56f4050c74711" >nul
if errorlevel 1 goto source_bad
set "WAIT_PID=%GTBOX_RESTORE_PID%"
if not defined WAIT_PID set "WAIT_PID=18724"
set "WAIT_SECONDS=120"
set "GTBOX_WAIT_TARGET=%APP%\GTBox.exe"
set "GTBOX_WAIT_PID=%WAIT_PID%"
set "GTBOX_WAIT_SECONDS=%WAIT_SECONDS%"
echo [%date% %time%] waiting for GTBox to exit (install dir only: "%APP%\GTBox.exe"; pid=%WAIT_PID%) >> "%LOG%"
powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $target=[System.IO.Path]::GetFullPath($env:GTBOX_WAIT_TARGET); $pid0=0; [void][int]::TryParse($env:GTBOX_WAIT_PID,[ref]$pid0); $secs=0; [void][int]::TryParse($env:GTBOX_WAIT_SECONDS,[ref]$secs); if($secs -le 0){$secs=120}; $deadline=(Get-Date).AddSeconds($secs); while($true){ $alive=$false; if($pid0 -gt 0){ $p=Get-Process -Id $pid0 -ErrorAction SilentlyContinue; if($p -and ($p.ProcessName -ieq 'GTBox')){ $alive=$true } }; if(-not $alive){ $hits=@(Get-CimInstance Win32_Process -Filter 'Name=''GTBox.exe''' -ErrorAction Stop | Where-Object { $_.ExecutablePath -and ($_.ExecutablePath -ieq $target) }); if($hits.Count -gt 0){ $alive=$true } }; if(-not $alive){ exit 0 }; if((Get-Date) -ge $deadline){ exit 10 }; Start-Sleep -Milliseconds 500 }" 2>>"%LOG%"
set "WAIT_RC=%ERRORLEVEL%"
if "%WAIT_RC%"=="0" goto app_exited
if "%WAIT_RC%"=="10" goto timeout
echo [%date% %time%] WARN: path-aware wait unavailable (rc=%WAIT_RC%), falling back to current PID only >> "%LOG%"
if not defined WAIT_PID goto app_exited
set TRIES=0
:waitpid
tasklist /FI "PID eq %WAIT_PID%" /FO CSV /NH 2>nul | find /I "GTBox.exe" >nul
if errorlevel 1 goto app_exited
set /a TRIES+=1
if %TRIES% GEQ %WAIT_SECONDS% goto timeout
timeout /t 1 /nobreak >nul
goto waitpid
:app_exited
if exist "%APP%\GTBox.exe.gtbox-restore" del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
copy /Y /B "%BACKUP%\bin\GTBox.exe" "%APP%\GTBox.exe.gtbox-restore" >nul
if errorlevel 1 goto stage_fail
if exist "%APP%\gtbox-cli.exe.gtbox-restore" del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
copy /Y /B "%BACKUP%\bin\gtbox-cli.exe" "%APP%\gtbox-cli.exe.gtbox-restore" >nul
if errorlevel 1 goto stage_fail
move /Y "%APP%\GTBox.exe.gtbox-restore" "%APP%\GTBox.exe" >nul
if errorlevel 1 goto move_fail
move /Y "%APP%\gtbox-cli.exe.gtbox-restore" "%APP%\gtbox-cli.exe" >nul
if errorlevel 1 goto move_fail
certutil -hashfile "%APP%\GTBox.exe" SHA256 | findstr /I /C:"b325bbd4acf20d33203a4fb886d521cf04d4e4c6cdafa601db381db670ef1df8" >nul
if errorlevel 1 goto verify_fail
certutil -hashfile "%APP%\gtbox-cli.exe" SHA256 | findstr /I /C:"f00b2f0b5499f58f5a6a5a0fc2ffd6b3aecd6d1aff0b553e0cf56f4050c74711" >nul
if errorlevel 1 goto verify_fail
echo [%date% %time%] restored to v1.85.20, relaunching GTBox >> "%LOG%"
echo OK v1.85.20>"%RESULT%"
start "" "%APP%\GTBox.exe"
exit /b 0
:backup_missing
echo [%date% %time%] FAIL_MISSING: backup binary missing, nothing changed >> "%LOG%"
echo FAIL_MISSING>"%RESULT%"
goto relaunch_current
:source_bad
echo [%date% %time%] FAIL_SOURCE_HASH: backup binary checksum mismatch, nothing changed >> "%LOG%"
echo FAIL_SOURCE_HASH>"%RESULT%"
goto relaunch_current
:app_missing
echo [%date% %time%] FAIL_APP_MISSING: current GTBox.exe not found >> "%LOG%"
echo FAIL_APP_MISSING>"%RESULT%"
exit /b 1
:timeout
echo [%date% %time%] FAIL_TIMEOUT: GTBox in install dir still running after %WAIT_SECONDS%s, nothing changed >> "%LOG%"
echo FAIL_TIMEOUT>"%RESULT%"
exit /b 1
:stage_fail
echo [%date% %time%] FAIL_STAGE: staging backup copy failed, nothing replaced >> "%LOG%"
del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
echo FAIL_STAGE>"%RESULT%"
goto relaunch_current
:move_fail
echo [%date% %time%] FAIL_MOVE: replacing installed binary failed, see restore.log >> "%LOG%"
if exist "%APP%\GTBox.exe.gtbox-restore" del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
if exist "%APP%\gtbox-cli.exe.gtbox-restore" del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
echo FAIL_MOVE>"%RESULT%"
goto relaunch_current
:verify_fail
echo [%date% %time%] FAIL_VERIFY: restored binary checksum mismatch >> "%LOG%"
echo FAIL_VERIFY>"%RESULT%"
goto relaunch_current
:relaunch_current
if exist "%APP%\GTBox.exe" start "" "%APP%\GTBox.exe"
exit /b 1
endlocal
