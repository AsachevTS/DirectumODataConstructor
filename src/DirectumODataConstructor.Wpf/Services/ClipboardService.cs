using System;
using System.Threading;
using System.Windows;
using DirectumODataConstructor.ViewModels.Services;

namespace DirectumODataConstructor.Wpf.Services;

/// <summary>
/// Буфер обмена Windows. Реализация отдельно от модели представления, чтобы там не было
/// ни одного обращения к WPF, а тесты могли подставить свою.
/// </summary>
internal sealed class ClipboardService : IClipboardService
{
    private const int Attempts = 3;
    private const int DelayMs = 60;

    public bool TrySetText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;

        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, copy: true);
                return true;
            }
            catch (Exception)
            {
                // Буфер на короткое время захватывают другие приложения (RDP, буферы Office).
                // Пара повторов решает почти все такие случаи; если нет — сообщим пользователю.
                if (attempt == Attempts - 1) return false;
                Thread.Sleep(DelayMs);
            }
        }

        return false;
    }
}
