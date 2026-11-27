using System;
using System.IO;

namespace DirectumODataConstructor.Core.Deployment;

/// <summary>
/// Куда что кладётся при установке. Пути передаются снаружи (LocalAppData, рабочий стол, меню
/// «Пуск»), поэтому класс проверяется тестами на любой ОС и не зависит от SpecialFolder.
/// </summary>
public sealed class DeploymentPaths
{
    public const string InstallFolderName = "DirectumODataConstructor";
    public const string ExecutableName = "DirectumODataConstructor.exe";
    public const string ShortcutFileName = "Конструктор OData-запросов Directum RX.lnk";
    public const string StartMenuFolderName = "Directum RX";
    public const string ProductName = "Directum RX — конструктор OData-запросов";

    public DeploymentPaths(string localAppData, string? desktopDirectory, string? programsDirectory)
    {
        if (string.IsNullOrWhiteSpace(localAppData))
            throw new ArgumentException("Не задан путь LocalAppData.", nameof(localAppData));

        LocalAppData = localAppData;
        DesktopDirectory = string.IsNullOrWhiteSpace(desktopDirectory) ? null : desktopDirectory;
        ProgramsDirectory = string.IsNullOrWhiteSpace(programsDirectory) ? null : programsDirectory;
    }

    public string LocalAppData { get; }
    public string? DesktopDirectory { get; }
    public string? ProgramsDirectory { get; }

    /// <summary>Папка установки: %LOCALAPPDATA%\DirectumODataConstructor.</summary>
    public string InstallDirectory => Path.Combine(LocalAppData, InstallFolderName);

    public string InstalledExePath => Path.Combine(InstallDirectory, ExecutableName);

    /// <summary>Ярлык на рабочем столе; null, если рабочий стол недоступен.</summary>
    public string? DesktopShortcutPath =>
        DesktopDirectory is null ? null : Path.Combine(DesktopDirectory, ShortcutFileName);

    /// <summary>Ярлык в меню «Пуск»; null, если папка программ недоступна.</summary>
    public string? StartMenuShortcutPath =>
        ProgramsDirectory is null
            ? null
            : Path.Combine(ProgramsDirectory, StartMenuFolderName, ShortcutFileName);

    /// <summary>Запущено ли приложение уже из папки установки.</summary>
    public bool IsInstalledFrom(string? directory) => AreSameDirectory(directory, InstallDirectory);

    /// <summary>
    /// Сравнение путей без учёта регистра и завершающего разделителя. Отдельный метод, потому что
    /// OrdinalIgnoreCase сам по себе не считает «C:\A» и «C:\A\» одним и тем же.
    /// </summary>
    public static bool AreSameDirectory(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;

        return string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
    }

    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        var trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed.Length == 0 ? full : trimmed;
    }
}
