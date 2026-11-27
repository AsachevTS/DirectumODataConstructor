# Установка и удаление «Директум RX — конструктор OData-запросов».
#
#   install.ps1                  копирует exe в %LOCALAPPDATA%\Programs и создаёт ярлык на рабочем столе
#   install.ps1 -Uninstall       удаляет ярлык и папку с программой
#   install.ps1 -InstallDir D:\Tools\ODataConstructor   другая папка установки
#
# Запускается через install.cmd (он снимает ограничение ExecutionPolicy только для этого запуска).

[CmdletBinding()]
param(
    [switch]$Uninstall,
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\DirectumODataConstructor')
)

$ErrorActionPreference = 'Stop'

$AppName      = 'Директум RX — конструктор OData-запросов'
$ExeName      = 'DirectumODataConstructor.exe'
$ShortcutName = 'Конструктор OData Directum RX.lnk'
$SourceDir    = Split-Path -Parent $MyInvocation.MyCommand.Path
$SourceExe    = Join-Path $SourceDir $ExeName
$TargetExe    = Join-Path $InstallDir $ExeName
$Desktop      = [Environment]::GetFolderPath('Desktop')   # учитывает перенаправление OneDrive
$ShortcutPath = Join-Path $Desktop $ShortcutName

function Write-Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "    $text" -ForegroundColor Green }

function New-DesktopShortcut {
    param([string]$Target, [string]$Link)

    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($Link)
        $shortcut.TargetPath       = $Target
        $shortcut.WorkingDirectory = Split-Path -Parent $Target
        $shortcut.IconLocation     = "$Target,0"
        $shortcut.Description      = $AppName
        $shortcut.Save()
    }
    finally {
        [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
}

function Install-App {
    Write-Step "Установка: $AppName"

    if (-not (Test-Path -LiteralPath $SourceExe)) {
        throw "Не найден файл $ExeName рядом с установщиком ($SourceDir). Скопируйте установщик вместе с exe."
    }

    if (Test-Path -LiteralPath $ShortcutPath) { Write-Ok "Ярлык уже существует, будет обновлён." }

    Write-Step "Копирование в $InstallDir"
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
    Copy-Item -LiteralPath $SourceExe -Destination $TargetExe -Force
    # Снимаем метку «скачано из интернета», иначе SmartScreen может блокировать запуск.
    Unblock-File -LiteralPath $TargetExe
    Write-Ok "Файл: $TargetExe"

    Write-Step "Создание ярлыка на рабочем столе"
    New-DesktopShortcut -Target $TargetExe -Link $ShortcutPath
    Write-Ok "Ярлык: $ShortcutPath"

    Write-Host ""
    Write-Host "Готово. Запускайте программу с рабочего стола." -ForegroundColor Green
    Write-Host "Удаление: install.cmd -Uninstall"
}

function Uninstall-App {
    Write-Step "Удаление: $AppName"

    if (Test-Path -LiteralPath $ShortcutPath) {
        Remove-Item -LiteralPath $ShortcutPath -Force
        Write-Ok "Ярлык удалён."
    }
    else {
        Write-Ok "Ярлык на рабочем столе не найден."
    }

    # Удаляем только свой exe. Папку — лишь если она после этого пуста,
    # чтобы не снести чужие файлы, если путь установки задан вручную.
    if (Test-Path -LiteralPath $TargetExe) {
        Remove-Item -LiteralPath $TargetExe -Force
        Write-Ok "Программа удалена: $TargetExe"
    }
    if ((Test-Path -LiteralPath $InstallDir) -and -not (Get-ChildItem -LiteralPath $InstallDir -Force | Select-Object -First 1)) {
        Remove-Item -LiteralPath $InstallDir -Force
        Write-Ok "Пустая папка удалена: $InstallDir"
    }
    else {
        Write-Ok "Папка программы не найдена."
    }

    Write-Host ""
    Write-Host "Программа удалена. Настройки и учётные данные в памяти не сохраняются, чистить нечего." -ForegroundColor Green
}

try {
    if ($Uninstall) { Uninstall-App } else { Install-App }
    exit 0
}
catch {
    Write-Host ""
    Write-Host "[ОШИБКА] $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
