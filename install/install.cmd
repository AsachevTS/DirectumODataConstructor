@echo off
chcp 65001 >nul
rem Установка ярлыка и программы. Двойной клик — установить.
rem install.cmd -Uninstall — удалить.

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set "RESULT=%ERRORLEVEL%"

echo.
if not "%RESULT%"=="0" (
    echo Установка завершилась с ошибкой.
) 
pause
exit /b %RESULT%
