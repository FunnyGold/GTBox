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
for %%I in ("%RESULT%") do set "MARKER=%%~dpIrestore-pending.flag"
if not defined MARKER set "MARKER=restore-pending.flag"
echo [%date% %time%] restore requested: v1.85.20 >> "%LOG%"
set "HAD_CURRENT_CLI=0"
if exist "%APP%\gtbox-cli.exe" set "HAD_CURRENT_CLI=1"
if not exist "%APP%\GTBox.exe" goto app_missing
if not exist "%BACKUP%\bin\GTBox.exe" goto backup_missing
if not exist "%BACKUP%\bin\gtbox-cli.exe" goto backup_missing
certutil -hashfile "%BACKUP%\bin\GTBox.exe" SHA256 | findstr /I /C:"b325bbd4acf20d33203a4fb886d521cf04d4e4c6cdafa601db381db670ef1df8" >nul
if errorlevel 1 goto source_bad
certutil -hashfile "%BACKUP%\bin\gtbox-cli.exe" SHA256 | findstr /I /C:"f00b2f0b5499f58f5a6a5a0fc2ffd6b3aecd6d1aff0b553e0cf56f4050c74711" >nul
if errorlevel 1 goto source_bad
set "WAIT_PID=%GTBOX_RESTORE_PID%"
if not defined WAIT_PID set "WAIT_PID=53016"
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
echo [%date% %time%] staging v1.85.20 binaries >> "%LOG%"
if exist "%APP%\GTBox.exe.gtbox-restore" del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
copy /Y /B "%BACKUP%\bin\GTBox.exe" "%APP%\GTBox.exe.gtbox-restore" >nul
if errorlevel 1 goto stage_fail
set "STAGED_SIZE="
for %%I in ("%APP%\GTBox.exe.gtbox-restore") do set "STAGED_SIZE=%%~zI"
if not "%STAGED_SIZE%"=="69468835" goto stage_verify_fail
certutil -hashfile "%APP%\GTBox.exe.gtbox-restore" SHA256 | findstr /I /C:"b325bbd4acf20d33203a4fb886d521cf04d4e4c6cdafa601db381db670ef1df8" >nul
if errorlevel 1 goto stage_verify_fail
if exist "%APP%\gtbox-cli.exe.gtbox-restore" del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
copy /Y /B "%BACKUP%\bin\gtbox-cli.exe" "%APP%\gtbox-cli.exe.gtbox-restore" >nul
if errorlevel 1 goto stage_fail
set "STAGED_SIZE="
for %%I in ("%APP%\gtbox-cli.exe.gtbox-restore") do set "STAGED_SIZE=%%~zI"
if not "%STAGED_SIZE%"=="75240361" goto stage_verify_fail
certutil -hashfile "%APP%\gtbox-cli.exe.gtbox-restore" SHA256 | findstr /I /C:"f00b2f0b5499f58f5a6a5a0fc2ffd6b3aecd6d1aff0b553e0cf56f4050c74711" >nul
if errorlevel 1 goto stage_verify_fail
echo [%date% %time%] backing up current binaries >> "%LOG%"
if exist "%APP%\GTBox.exe.gtbox-current" del /F /Q "%APP%\GTBox.exe.gtbox-current" >nul 2>nul
copy /Y /B "%APP%\GTBox.exe" "%APP%\GTBox.exe.gtbox-current" >nul
if errorlevel 1 goto current_backup_fail
fc /B "%APP%\GTBox.exe" "%APP%\GTBox.exe.gtbox-current" >nul
if errorlevel 1 goto current_backup_fail
if exist "%APP%\gtbox-cli.exe.gtbox-current" del /F /Q "%APP%\gtbox-cli.exe.gtbox-current" >nul 2>nul
if "%HAD_CURRENT_CLI%"=="0" goto current_backup_skip_2
copy /Y /B "%APP%\gtbox-cli.exe" "%APP%\gtbox-cli.exe.gtbox-current" >nul
if errorlevel 1 goto current_backup_fail
fc /B "%APP%\gtbox-cli.exe" "%APP%\gtbox-cli.exe.gtbox-current" >nul
if errorlevel 1 goto current_backup_fail
:current_backup_skip_2
set "REPLACED_GTBOX=0"
set "REPLACED_CLI=0"
echo [%date% %time%] replacing installed binaries with v1.85.20 >> "%LOG%"
move /Y "%APP%\GTBox.exe.gtbox-restore" "%APP%\GTBox.exe" >nul
if errorlevel 1 goto replace_fail
set "REPLACED_GTBOX=1"
move /Y "%APP%\gtbox-cli.exe.gtbox-restore" "%APP%\gtbox-cli.exe" >nul
if errorlevel 1 goto replace_fail
set "REPLACED_CLI=1"
set "TARGET_SIZE="
for %%I in ("%APP%\GTBox.exe") do set "TARGET_SIZE=%%~zI"
if not "%TARGET_SIZE%"=="69468835" goto verify_fail
certutil -hashfile "%APP%\GTBox.exe" SHA256 | findstr /I /C:"b325bbd4acf20d33203a4fb886d521cf04d4e4c6cdafa601db381db670ef1df8" >nul
if errorlevel 1 goto verify_fail
set "TARGET_SIZE="
for %%I in ("%APP%\gtbox-cli.exe") do set "TARGET_SIZE=%%~zI"
if not "%TARGET_SIZE%"=="75240361" goto verify_fail
certutil -hashfile "%APP%\gtbox-cli.exe" SHA256 | findstr /I /C:"f00b2f0b5499f58f5a6a5a0fc2ffd6b3aecd6d1aff0b553e0cf56f4050c74711" >nul
if errorlevel 1 goto verify_fail
echo [%date% %time%] restored to v1.85.20, relaunching GTBox >> "%LOG%"
echo OK v1.85.20>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\GTBox.exe.gtbox-current" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-current" >nul 2>nul
start "" "%APP%\GTBox.exe"
exit /b 0
:backup_missing
echo [%date% %time%] FAIL_MISSING: backup binary missing, nothing changed >> "%LOG%"
echo FAIL_MISSING>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
goto relaunch_current
:source_bad
echo [%date% %time%] FAIL_SOURCE_HASH: backup binary checksum mismatch, nothing changed >> "%LOG%"
echo FAIL_SOURCE_HASH>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
goto relaunch_current
:app_missing
echo [%date% %time%] FAIL_APP_MISSING: current GTBox.exe not found, nothing changed >> "%LOG%"
echo FAIL_APP_MISSING>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
goto relaunch_current
:timeout
echo [%date% %time%] FAIL_TIMEOUT: GTBox in install dir still running after %WAIT_SECONDS%s, nothing changed >> "%LOG%"
echo FAIL_TIMEOUT>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
exit /b 1
:stage_fail
echo [%date% %time%] FAIL_STAGE: staging backup copy failed, nothing replaced >> "%LOG%"
del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
echo FAIL_STAGE>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
goto relaunch_current
:stage_verify_fail
echo [%date% %time%] FAIL_STAGE_VERIFY: staged backup size or checksum mismatch, nothing replaced >> "%LOG%"
del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
echo FAIL_STAGE_VERIFY>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
goto relaunch_current
:current_backup_fail
echo [%date% %time%] FAIL_CURRENT_BACKUP: could not back up current binaries, nothing replaced >> "%LOG%"
del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\GTBox.exe.gtbox-current" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-current" >nul 2>nul
echo FAIL_CURRENT_BACKUP>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
goto relaunch_current
:replace_fail
set "FAIL_CODE=FAIL_REPLACE"
echo [%date% %time%] FAIL_REPLACE: replacing installed binary failed, rolling back replaced files >> "%LOG%"
goto rollback
:verify_fail
set "FAIL_CODE=FAIL_VERIFY"
echo [%date% %time%] FAIL_VERIFY: restored binary size or checksum mismatch, rolling back >> "%LOG%"
goto rollback
:rollback
set "ROLLBACK_FAILED=0"
if not "%REPLACED_GTBOX%"=="1" goto rollback_cli
set "ROLLBACK_TRY=0"
:rollback_gui_retry
set /a ROLLBACK_TRY+=1
copy /Y /B "%APP%\GTBox.exe.gtbox-current" "%APP%\GTBox.exe" >nul
if errorlevel 1 goto rollback_gui_retry_wait
fc /B "%APP%\GTBox.exe.gtbox-current" "%APP%\GTBox.exe" >nul
if not errorlevel 1 goto rollback_gui_ok
:rollback_gui_retry_wait
if %ROLLBACK_TRY% GEQ 3 goto rollback_gui_failed
timeout /t 1 /nobreak >nul
goto rollback_gui_retry
:rollback_gui_ok
echo [%date% %time%] rollback restored GTBox.exe from .gtbox-current >> "%LOG%"
goto rollback_cli
:rollback_gui_failed
set "ROLLBACK_FAILED=1"
echo [%date% %time%] FAIL_ROLLBACK: could not restore GTBox.exe from .gtbox-current >> "%LOG%"
:rollback_cli
if not "%REPLACED_CLI%"=="1" goto rollback_done
if "%HAD_CURRENT_CLI%"=="1" goto rollback_cli_restore
del /F /Q "%APP%\gtbox-cli.exe" >nul 2>nul
if exist "%APP%\gtbox-cli.exe" goto rollback_cli_remove_failed
echo [%date% %time%] rollback removed newly placed gtbox-cli.exe (none existed before) >> "%LOG%"
goto rollback_done
:rollback_cli_remove_failed
set "ROLLBACK_FAILED=1"
echo [%date% %time%] FAIL_ROLLBACK: could not remove newly placed gtbox-cli.exe >> "%LOG%"
goto rollback_done
:rollback_cli_restore
set "ROLLBACK_TRY=0"
:rollback_cli_retry
set /a ROLLBACK_TRY+=1
copy /Y /B "%APP%\gtbox-cli.exe.gtbox-current" "%APP%\gtbox-cli.exe" >nul
if errorlevel 1 goto rollback_cli_retry_wait
fc /B "%APP%\gtbox-cli.exe.gtbox-current" "%APP%\gtbox-cli.exe" >nul
if not errorlevel 1 goto rollback_cli_ok
:rollback_cli_retry_wait
if %ROLLBACK_TRY% GEQ 3 goto rollback_cli_failed
timeout /t 1 /nobreak >nul
goto rollback_cli_retry
:rollback_cli_ok
echo [%date% %time%] rollback restored gtbox-cli.exe from .gtbox-current >> "%LOG%"
goto rollback_done
:rollback_cli_failed
set "ROLLBACK_FAILED=1"
echo [%date% %time%] FAIL_ROLLBACK: could not restore gtbox-cli.exe from .gtbox-current >> "%LOG%"
:rollback_done
if not "%ROLLBACK_FAILED%"=="0" goto rollback_failed
echo [%date% %time%] rollback complete, current binaries restored >> "%LOG%"
echo %FAIL_CODE%>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\GTBox.exe.gtbox-current" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-current" >nul 2>nul
goto relaunch_current
:rollback_failed
echo [%date% %time%] FAIL_ROLLBACK: rollback incomplete for %FAIL_CODE%, keeping .gtbox-current files for recovery >> "%LOG%"
echo FAIL_ROLLBACK>"%RESULT%"
echo v1.85.20 %date% %time%>"%MARKER%"
del /F /Q "%APP%\GTBox.exe.gtbox-restore" >nul 2>nul
del /F /Q "%APP%\gtbox-cli.exe.gtbox-restore" >nul 2>nul
goto relaunch_current
:relaunch_current
echo [%date% %time%] relaunching current GTBox >> "%LOG%"
if exist "%APP%\GTBox.exe" start "" "%APP%\GTBox.exe"
exit /b 1
endlocal
