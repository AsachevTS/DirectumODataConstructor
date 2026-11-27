using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DirectumODataConstructor.Wpf.Converters;

/// <summary>Инверсия логического значения — например, чтобы гасить кнопки во время загрузки.</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b ? !b : false;
}

/// <summary>
/// Сравнение значения с параметром — для переключателей (And/Or), где RadioButton.IsChecked
/// привязывается к enum через ConverterParameter, и обратно в режиме TwoWay.
/// </summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null) return false;
        return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true || parameter is null) return Binding.DoNothing;

        var target = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (target.IsEnum)
        {
            try { return Enum.Parse(target, parameter.ToString()!, ignoreCase: true); }
            catch (ArgumentException) { return Binding.DoNothing; }
        }

        return parameter;
    }
}

/// <summary>Элемент виден, когда значение не null — для блока сведений о выбранном наборе.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value is not null;
        if (Invert) visible = !visible;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Элемент виден, когда строка непустая — плашки предупреждений и подсказок.</summary>
public sealed class EmptyStringToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value is string s ? !string.IsNullOrWhiteSpace(s) : value is not null;
        if (Invert) visible = !visible;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
