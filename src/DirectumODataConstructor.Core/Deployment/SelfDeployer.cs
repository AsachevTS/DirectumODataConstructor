using System;
using System.Collections.Generic;
using System.IO;

namespace DirectumODataConstructor.Core.Deployment;

/// <summary>
/// Развёртывание приложения «самим собой»: копирует собственный exe (в single-file сборке он
/// содержит всё необходимое) в постоянную папку и ставит ярлыки.
///
/// Класс не знает ни про WPF, ни про COM: пути и запись ярлыков приходят снаружи.
/// </summary>
public sealed class SelfDeployer
{
    private readonly DeploymentPaths _paths;
    private readonly IShortcutWriter _shortcuts;
    private readonly string _sourceExe;
    private readonly string _sourceDirectory;
    private readonly string? _version;

    /// <param name="paths">Куда устанавливать.</param>
    /// <param name="shortcuts">Чем создавать ярлыки.</param>
    /// <param name="sourceExe">Полный путь к запущенному exe (Environment.ProcessPath).</param>
    /// <param name="sourceDirectory">Папка запуска (AppContext.BaseDirectory) — из неё копируются файлы поддержки.</param>
    /// <param name="version">Версия для файла install.json; необязательна.</param>
    public SelfDeployer(
        DeploymentPaths paths,
        IShortcutWriter shortcuts,
        string sourceExe,
        string sourceDirectory,
        string? version = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _shortcuts = shortcuts ?? throw new ArgumentNullException(nameof(shortcuts));
        _sourceExe = sourceExe ?? throw new ArgumentNullException(nameof(sourceExe));
        _sourceDirectory = sourceDirectory ?? throw new ArgumentNullException(nameof(sourceDirectory));
        _version = version;
    }

    /// <summary>Уже запущено из папки установки — копировать нечего, можно только обновить ярлыки.</summary>
    public bool IsRunningFromInstallDirectory => _paths.IsInstalledFrom(_sourceDirectory);

    /// <summary>
    /// Копирует exe и файлы рядом с ним в папку установки и создаёт ярлыки.
    /// Повторный запуск безопасен: файлы перезаписываются, ярлыки обновляются.
    /// </summary>
    public DeploymentOutcome Install(bool desktopShortcut = true, bool startMenuShortcut = true)
    {
        if (string.IsNullOrWhiteSpace(_sourceExe) || !File.Exists(_sourceExe))
            return Failure($"Не найден файл приложения: {_sourceExe}");

        var warnings = new List<string>();
        var copied = 0;

        try
        {
            Directory.CreateDirectory(_paths.InstallDirectory);

            // Файлы рядом с exe (framework-dependent сборка: dll, deps.json, runtimes\...).
            // Для single-file это фактически один exe, и лишнего копирования не происходит.
            if (!DeploymentPaths.AreSameDirectory(_sourceDirectory, _paths.InstallDirectory))
                copied += CopyTree(_sourceDirectory, _paths.InstallDirectory, warnings);

            // Сам exe кладём под каноническим именем: установщик может называться ...-Setup.exe.
            if (!SamePath(_sourceExe, _paths.InstalledExePath))
            {
                File.Copy(_sourceExe, _paths.InstalledExePath, overwrite: true);
                copied++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Failure("Не удалось скопировать файлы приложения: " + ex.Message);
        }
        catch (Exception ex)
        {
            return Failure("Ошибка развёртывания: " + ex.Message);
        }

        TryWriteVersionFile(warnings);

        var created = new List<string>();
        if (desktopShortcut)
            TryCreateShortcut(_paths.DesktopShortcutPath, "Ярлык на рабочем столе", created, warnings);

        if (startMenuShortcut)
            TryCreateShortcut(_paths.StartMenuShortcutPath, "Ярлык в меню «Пуск»", created, warnings);

        return new DeploymentOutcome(true, null, _paths.InstallDirectory, copied, created, warnings, false);
    }

    /// <summary>
    /// Удаляет ярлыки и, если приложение запущено не из папки установки, саму папку.
    /// Если запущено оттуда — файлы заняты, и удаление придётся отложить (DirectoryRemovalPending).
    /// </summary>
    public DeploymentOutcome Uninstall()
    {
        var warnings = new List<string>();
        var removed = new List<string>();

        foreach (var shortcut in new[] { _paths.DesktopShortcutPath, _paths.StartMenuShortcutPath })
        {
            if (string.IsNullOrWhiteSpace(shortcut)) continue;

            try
            {
                if (File.Exists(shortcut))
                {
                    File.Delete(shortcut);
                    removed.Add(shortcut);
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"{Path.GetFileName(shortcut)}: {ex.Message}");
            }
        }

        RemoveEmptyStartMenuFolder();

        var pending = IsRunningFromInstallDirectory;
        if (!pending)
        {
            try
            {
                if (Directory.Exists(_paths.InstallDirectory))
                    Directory.Delete(_paths.InstallDirectory, recursive: true);
            }
            catch (Exception ex)
            {
                warnings.Add("Папка установки не удалена: " + ex.Message);
                pending = true;
            }
        }

        return new DeploymentOutcome(true, null, _paths.InstallDirectory, 0, removed, warnings, pending);
    }

    private void TryCreateShortcut(string? shortcutPath, string what, List<string> created, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(shortcutPath)) return;

        try
        {
            var folder = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

            _shortcuts.Create(
                shortcutPath,
                _paths.InstalledExePath,
                workingDirectory: _paths.InstallDirectory,
                description: DeploymentPaths.ProductName,
                iconPath: _paths.InstalledExePath);

            created.Add(shortcutPath);
        }
        catch (Exception ex)
        {
            // Ярлык — удобство, а не условие работоспособности: установку не отменяем.
            warnings.Add($"{what} не создан: {ex.Message}");
        }
    }

    private void TryWriteVersionFile(List<string> warnings)
    {
        try
        {
            var lines = new List<string>
            {
                "{",
                $"  \"product\": \"{DeploymentPaths.ProductName}\",",
                $"  \"version\": \"{_version ?? "unknown"}\",",
                $"  \"installedExe\": \"{_paths.InstalledExePath.Replace("\\", "\\\\")}\",",
                $"  \"installedAt\": \"{DateTimeOffset.Now:yyyy-MM-ddTHH:mm:sszzz}\"",
                "}",
            };

            File.WriteAllLines(Path.Combine(_paths.InstallDirectory, "install.json"), lines);
        }
        catch (Exception ex)
        {
            warnings.Add("Файл install.json не записан: " + ex.Message);
        }
    }

    private void RemoveEmptyStartMenuFolder()
    {
        var folder = _paths.StartMenuShortcutPath is null ? null : Path.GetDirectoryName(_paths.StartMenuShortcutPath);
        if (folder is null || !Directory.Exists(folder)) return;

        try
        {
            if (Directory.GetFileSystemEntries(folder).Length == 0)
                Directory.Delete(folder);
        }
        catch
        {
            // Пустая папка в «Пуске» — косметика, молча оставляем.
        }
    }

    private static int CopyTree(string source, string target, List<string> warnings)
    {
        var count = 0;

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var destination = Path.Combine(target, relative);

            try
            {
                var folder = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

                File.Copy(file, destination, overwrite: true);
                count++;
            }
            catch (Exception ex)
            {
                warnings.Add($"{Path.GetFileName(file)} не скопирован: {ex.Message}");
            }
        }

        return count;
    }

    private DeploymentOutcome Failure(string error) =>
        new(false, error, _paths.InstallDirectory, 0, Array.Empty<string>(), Array.Empty<string>(), false);

    private static bool SamePath(string left, string right) =>
        string.Equals(DeploymentPaths.Normalize(left), DeploymentPaths.Normalize(right), StringComparison.OrdinalIgnoreCase);
}
