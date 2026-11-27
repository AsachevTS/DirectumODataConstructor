@echo off
chcp 65001 >nul
setlocal

rem Публикация приложения в папку publish\.
rem   publish.cmd            -> self-contained, один exe (не требует .NET), ~66 МБ
rem                             + publish\DirectumODataConstructor-Setup.exe (установщик с ярлыком)
rem   publish.cmd fw        -> framework-dependent (требует .NET 8 Desktop Runtime), ~5 МБ
rem   publish.cmd sc x86    -> self-contained для 32-битной Windows

cd /d "%~dp0"

set "PROJ=src\DirectumODataConstructor.Wpf\DirectumODataConstructor.Wpf.csproj"
set "MODE=%~1"
set "ARCH=%~2"
if "%MODE%"=="" set "MODE=sc"
if "%ARCH%"=="" set "ARCH=x64"

if /i "%ARCH%"=="x86" (
    set "RID=win-x86"
) else (
    set "RID=win-x64"
)

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ОШИБКА] Не найден dotnet. Установите .NET 8 SDK.
    exit /b 1
)

if /i "%MODE%"=="fw" goto :framework
if /i "%MODE%"=="sc" goto :selfcontained

echo Использование: publish.cmd [sc^|fw] [x64^|x86]
echo   sc - self-contained, один файл (по умолчанию)
echo   fw - framework-dependent, требует .NET 8 Desktop Runtime
exit /b 1

:selfcontained
echo === Публикация: self-contained, %RID%, один файл ===
dotnet publish "%PROJ%" -c Release -r %RID% --self-contained true ^
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
    -o "publish\%RID%"
if errorlevel 1 goto :fail
copy /y "publish\%RID%\DirectumODataConstructor.exe" "publish\DirectumODataConstructor-Setup.exe" >nul
echo.
echo Готово: publish\%RID%\DirectumODataConstructor.exe
echo Установщик: publish\DirectumODataConstructor-Setup.exe
echo   Двойной щелчок — развёртывание в %%LOCALAPPDATA%%\DirectumODataConstructor и ярлык на рабочем столе.
echo   Тихая установка: DirectumODataConstructor.exe --install
echo   Удаление: DirectumODataConstructor.exe --uninstall
exit /b 0

:framework
echo === Публикация: framework-dependent, %RID% ===
dotnet publish "%PROJ%" -c Release -r %RID% --self-contained false -o "publish\%RID%-fx"
if errorlevel 1 goto :fail
echo.
echo Готово: publish\%RID%-fx\DirectumODataConstructor.exe
echo На целевой машине нужен .NET 8 Desktop Runtime.
exit /b 0

:fail
echo.
echo [ОШИБКА] Публикация не удалась. Смотрите сообщения выше.
exit /b 1
