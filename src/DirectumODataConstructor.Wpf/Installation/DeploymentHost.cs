using System;
using System.Diagnostics;
using System.IO;
using DirectumODataConstructor.Core.Deployment;
using DirectumODataConstructor.ViewModels.Services;

namespace DirectumODataConstructor.Wpf.Installation;

/// <summary>
/// Мост между моделью развёртывания и конкретной Windows-машиной: подставляет реальные
/// %LOCALAPPDATA%, рабочий стол и меню «Пуск», умеет запустить установленную копию и удалить
/// папку после выхода (свой exe процесс удалить не может — файл занят).
/// </summary>
internal sealed class DeploymentHost : IDeploymentHost
{
    private readonly DeploymentPaths _paths;
    private readonly SelfDeployer _deployer;
    private readonly string _sourceExe;

    public DeploymentHost()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var desktop = FirstNonEmpty(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);

        _paths = new DeploymentPaths(localAppData, desktop, programs);

        _sourceExe = Environment.ProcessPath
                     ?? Process.GetCurrentProcess().MainModule?.FileName
                     ?? string.Empty;

        var version = typeof(DeploymentHost).Assembly.GetName().Version?.ToString(3);
        _deployer = new SelfDeployer(_paths, new WScriptShortcutWriter(), _sourceExe, AppContext.BaseDirectory, version);
    }

    public string InstallDirectory => _paths.InstallDirectory;

    public string InstalledExePath => _paths.InstalledExePath;

    public bool IsAvailable => OperatingSystem.IsWindows() && !string.IsNullOrEmpty(_sourceExe);

    public bool IsInstalled => _paths.IsInstalledFrom(AppContext.BaseDirectory);

    public string? DesktopShortcutPath => _paths.DesktopShortcutPath;

    public string? StartMenuShortcutPath => _paths.StartMenuShortcutPath;

    public DeploymentOutcome Install() => _deployer.Install();

    public DeploymentOutcome Uninstall() => _deployer.Uninstall();

    /// <summary>Запускает уже развёрнутую копию и возвращает false, если файла нет.</summary>
    public bool LaunchInstalled()
    {
        if (!File.Exists(_paths.InstalledExePath)) return false;

        try
        {
            Process.Start(new ProcessStartInfo(_paths.InstalledExePath)
            {
                UseShellExecute = true,
                WorkingDirectory = _paths.InstallDirectory,
            });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Папку с работающим exe нельзя удалить из него же. Откладываем на 3 секунды отдельным
    /// процессом cmd: за это время приложение успевает выйти.
    /// </summary>
    public void ScheduleDirectoryRemoval()
    {
        if (!Directory.Exists(_paths.InstallDirectory)) return;

        try
        {
            var info = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                Arguments = $"/c timeout /t 3 /nobreak >nul & rmdir /s /q \"{_paths.InstallDirectory}\"",
            };

            Process.Start(info);
        }
        catch (Exception)
        {
            // Не смогли — пользователь удалит папку вручную, путь ему показан.
        }
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
            if (!string.IsNullOrWhiteSpace(value))
                return value;

        return string.Empty;
    }
}
