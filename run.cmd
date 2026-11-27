@echo off
chcp 65001 >nul
setlocal

rem Запуск собранного приложения. Если exe ещё нет — собирает Release.

cd /d "%~dp0"

set "EXE=src\DirectumODataConstructor.Wpf\bin\Release\net8.0-windows\DirectumODataConstructor.exe"

if not exist "%EXE%" (
    echo Приложение не собрано. Выполняю сборку Release...
    dotnet build DirectumODataConstructor.sln -c Release
    if errorlevel 1 (
        echo [ОШИБКА] Сборка не удалась.
        exit /b 1
    )
)

start "" "%EXE%"
exit /b 0
