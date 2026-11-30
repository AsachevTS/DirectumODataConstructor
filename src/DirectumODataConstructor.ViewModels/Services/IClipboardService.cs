namespace DirectumODataConstructor.ViewModels.Services;

/// <summary>
/// Буфер обмена. Вынесен в интерфейс, чтобы модель представления не зависела от WPF:
/// команды копирования проверяются тестами с подставной реализацией.
/// </summary>
public interface IClipboardService
{
    /// <summary>
    /// Кладёт текст в буфер. Возвращает false, если буфер занят другим процессом
    /// или операция недоступна — молча падать из-за этого нельзя.
    /// </summary>
    bool TrySetText(string text);
}
