@echo off
chcp 65001 >nul
setlocal

rem Сборка решения DirectumODataConstructor в конфигурации Release.

cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ОШИБКА] Не найден dotnet. Установите .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0
    exit /b 1
)

echo === Восстановление пакетов ===
dotnet restore DirectumODataConstructor.sln
if errorlevel 1 goto :fail

echo.
echo === Сборка (Release) ===
dotnet build DirectumODataConstructor.sln -c Release --no-restore
if errorlevel 1 goto :fail

echo.
echo === Тесты ===
dotnet test DirectumODataConstructor.sln -c Release --no-build
if errorlevel 1 (
    echo.
    echo [ВНИМАНИЕ] Тесты не прошли. Сборка при этом выполнена.
    exit /b 2
)

echo.
echo Готово. Запуск: run.cmd
echo Или: src\DirectumODataConstructor.Wpf\bin\Release\net8.0-windows\DirectumODataConstructor.exe
exit /b 0

:fail
echo.
echo [ОШИБКА] Сборка не удалась. Смотрите сообщения выше.
exit /b 1
