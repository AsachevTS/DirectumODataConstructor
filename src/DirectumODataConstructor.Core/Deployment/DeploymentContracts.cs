using System.Collections.Generic;

namespace DirectumODataConstructor.Core.Deployment;

/// <summary>
/// Создание ярлыка. Интерфейс отдельный, потому что на Windows это COM (WScript.Shell),
/// а проверить логику развёртывания хочется без COM — в тестах подставляется заглушка.
/// </summary>
public interface IShortcutWriter
{
    void Create(string shortcutPath, string targetPath, string? workingDirectory = null,
        string? description = null, string? iconPath = null);
}

/// <summary>Итог установки или удаления. Ошибка передаётся строкой, а не исключением.</summary>
public sealed record DeploymentOutcome(
    bool Success,
    string? Error,
    string InstallDirectory,
    int FilesCopied,
    IReadOnlyList<string> Shortcuts,
    IReadOnlyList<string> Warnings,
    bool DirectoryRemovalPending)
{
    public bool IsNoOp => Success && FilesCopied == 0 && Shortcuts.Count == 0 && !DirectoryRemovalPending;
}
