using System;
using System.Collections.Generic;

namespace DirectumODataConstructor.Core.Deployment;

/// <summary>Что делать при запуске: обычная работа, установка или удаление.</summary>
public enum DeploymentCommand
{
    Run = 0,
    Install = 1,
    Uninstall = 2,
}

/// <summary>
/// Разбор параметров командной строки. Логика вынесена сюда (а не в App), чтобы её можно было
/// проверить тестами без Windows: никаких зависимостей от WPF и COM.
/// </summary>
public static class DeploymentArguments
{
    public const string InstallSwitch = "--install";
    public const string UninstallSwitch = "--uninstall";

    /// <summary>
    /// Понимает --install / -i / /install и --uninstall / -u / /uninstall в любом регистре.
    /// Неизвестные параметры игнорируются: приложение всё равно запустится.
    /// </summary>
    public static DeploymentCommand Parse(IReadOnlyList<string>? args)
    {
        if (args is null) return DeploymentCommand.Run;

        foreach (var raw in args)
        {
            var arg = (raw ?? string.Empty).Trim().Trim('"', '\'');
            if (arg.Length == 0) continue;

            if (Matches(arg, "install")) return DeploymentCommand.Install;
            if (Matches(arg, "uninstall")) return DeploymentCommand.Uninstall;
        }

        return DeploymentCommand.Run;
    }

    private static bool Matches(string arg, string name) =>
        arg.Equals("--" + name, StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("-" + name[0], StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("/" + name, StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("/" + name[0], StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Файл вида «...Setup.exe», запущенный без параметров, ведёт себя как установщик:
    /// так один и тот же exe работает и программой, и развёртывателем.
    /// </summary>
    public static bool LooksLikeSetup(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;

        // Работаем с именем без папки: путь может содержать точки и разделители любого вида.
        var name = fileName.Trim();
        var slash = name.LastIndexOfAny(new[] { '\\', '/' });
        if (slash >= 0) name = name[(slash + 1)..];

        var dot = name.LastIndexOf('.');
        if (dot > 0) name = name[..dot];

        return name.EndsWith("Setup", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("Setup", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Setup", StringComparison.OrdinalIgnoreCase);
    }
}
