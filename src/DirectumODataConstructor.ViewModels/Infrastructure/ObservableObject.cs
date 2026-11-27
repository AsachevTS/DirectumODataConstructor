using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DirectumODataConstructor.ViewModels.Infrastructure;

/// <summary>
/// База для всех моделей представления. Слой не зависит от WPF: те же классы
/// проверяются обычными unit-тестами, а XAML только связывается с ними.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>Уведомить об изменении вычисляемого свойства и связанных с ним.</summary>
    protected void Raise(params string[] propertyNames)
    {
        foreach (var name in propertyNames) OnPropertyChanged(name);
    }
}
