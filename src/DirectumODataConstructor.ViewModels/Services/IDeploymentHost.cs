using DirectumODataConstructor.Core.Deployment;

namespace DirectumODataConstructor.ViewModels.Services;

/// <summary>
/// Всё, что главному окну нужно знать о развёртывании: куда ставится приложение и как запустить
/// установку. Реализация — в WPF-проекте (там же COM для ярлыков), здесь только контракт,
/// поэтому модель представления остаётся платформонезависимой и тестируемой.
/// </summary>
public interface IDeploymentHost
{
    /// <summary>Развёртывание вообще возможно в этой сборке (false для не-Windows и заглушек).</summary>
    bool IsAvailable { get; }

    /// <summary>Приложение уже запущено из папки установки.</summary>
    bool IsInstalled { get; }

    /// <summary>Папка, куда разворачивается приложение.</summary>
    string InstallDirectory { get; }

    /// <summary>Копирует приложение и создаёт ярлыки. Исключения не выбрасывает — смотри Outcome.</summary>
    DeploymentOutcome Install();
}
