using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using DirectumODataConstructor.Core.Deployment;

namespace DirectumODataConstructor.Wpf.Installation;

/// <summary>
/// Запись ярлыков .lnk через COM-объект WScript.Shell (тот же механизм, что и в PowerShell-скриптах
/// установки). Формат .lnk бинарный, и собирать его вручную смысла нет: WScript.Shell есть на любой
/// Windows начиная с XP.
/// </summary>
internal sealed class WScriptShortcutWriter : IShortcutWriter
{
    public void Create(string shortcutPath, string targetPath, string? workingDirectory = null,
        string? description = null, string? iconPath = null)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Ярлыки .lnk создаются только в Windows.");

        if (string.IsNullOrWhiteSpace(shortcutPath))
            throw new ArgumentException("Не задан путь ярлыка.", nameof(shortcutPath));

        var folder = Path.GetDirectoryName(shortcutPath);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("В системе не зарегистрирован WScript.Shell — ярлык создать нельзя.");

        object? shell = null;
        object? link = null;

        try
        {
            shell = Activator.CreateInstance(shellType)
                ?? throw new InvalidOperationException("Не удалось создать объект WScript.Shell.");

            link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath })
                ?? throw new InvalidOperationException("WScript.Shell не вернул объект ярлыка.");

            var linkType = link.GetType();
            Set(linkType, link, "TargetPath", targetPath);

            if (!string.IsNullOrWhiteSpace(workingDirectory))
                Set(linkType, link, "WorkingDirectory", workingDirectory);

            if (!string.IsNullOrWhiteSpace(description))
                Set(linkType, link, "Description", description);

            if (!string.IsNullOrWhiteSpace(iconPath))
                Set(linkType, link, "IconLocation", iconPath + ",0");

            linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
        finally
        {
            Release(link);
            Release(shell);
        }

        if (!File.Exists(shortcutPath))
            throw new IOException("Ярлык не сохранился: " + shortcutPath);
    }

    private static void Set(Type linkType, object link, string property, object value) =>
        linkType.InvokeMember(property, BindingFlags.SetProperty, null, link, new[] { value });

    private static void Release(object? comObject)
    {
        if (comObject is null) return;

        try
        {
            if (Marshal.IsComObject(comObject)) Marshal.ReleaseComObject(comObject);
        }
        catch
        {
            // Освобождение COM не должно ломать установку.
        }
    }
}
