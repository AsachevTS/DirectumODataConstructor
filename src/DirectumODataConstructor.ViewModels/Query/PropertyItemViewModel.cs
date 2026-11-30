using System;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.ViewModels.Infrastructure;

namespace DirectumODataConstructor.ViewModels.Query;

/// <summary>Свойство в списках $select / $filter / $orderby.</summary>
public sealed class PropertyItemViewModel : ObservableObject
{
    private bool _isSelected;
    private bool _isSortSelected;

    public PropertyItemViewModel(EdmProperty property, Action? onChanged = null)
    {
        Property = property ?? throw new ArgumentNullException(nameof(property));
        _onChanged = onChanged;
    }

    private readonly Action? _onChanged;

    public EdmProperty Property { get; }

    public string Name => Property.Name;
    public string EdmType => Property.Type.FullName;
    public bool IsKey => Property.IsKey;
    public bool IsNullable => Property.IsNullable;
    public bool IsBinary => Property.IsBinary;
    public bool IsInherited => Property.DeclaredOn.IsInherited;

    public string DisplayType => EdmType.StartsWith("Edm.", StringComparison.Ordinal) ? EdmType[4..] : EdmType;
    public string Badge => IsKey ? "ключ" : IsBinary ? "binary" : DisplayType;

    public string ToolTip =>
        $"{Name} · {EdmType}" +
        (IsKey ? "\nКлючевое свойство" : string.Empty) +
        (IsNullable ? string.Empty : "\nОбязательное (Nullable=\"false\")") +
        (IsInherited ? $"\nОбъявлено в {Property.DeclaredOn.DeclaringTypeFullName}" : string.Empty);

    /// <summary>Попадает в $select.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value)) _onChanged?.Invoke();
        }
    }

    /// <summary>Используется как терм $orderby.</summary>
    public bool IsSortSelected
    {
        get => _isSortSelected;
        set
        {
            if (SetProperty(ref _isSortSelected, value)) _onChanged?.Invoke();
        }
    }
}

/// <summary>Терм сортировки: свойство + направление.</summary>
public sealed class OrderByRowViewModel : ObservableObject
{
    private readonly Action? _onChanged;
    private string _property;
    private bool _descending;

    public OrderByRowViewModel(string property, bool descending = false, Action? onChanged = null)
    {
        _property = property;
        _descending = descending;
        _onChanged = onChanged;
    }

    public string Property
    {
        get => _property;
        set
        {
            if (SetProperty(ref _property, value)) _onChanged?.Invoke();
        }
    }

    public bool Descending
    {
        get => _descending;
        set
        {
            if (!SetProperty(ref _descending, value)) return;
            Raise(nameof(Direction));
            _onChanged?.Invoke();
        }
    }

    public string Direction => Descending ? "desc" : "asc";

    public override string ToString() => Property + " " + Direction;
}

public enum FilterJoin
{
    And = 0,
    Or = 1,
}

/// <summary>
/// Правило фильтра: свойство, оператор, значение. Значение хранится как ввёл
/// пользователь, а в литерал OData превращается по типу свойства из метаданных.
/// </summary>
public sealed class FilterRuleViewModel : ObservableObject
{
    private string _property = string.Empty;
    private string _operator = "eq";
    private string _value = string.Empty;
    private string? _error;

    public FilterRuleViewModel(Action? onChanged = null)
    {
        _onChanged = onChanged;
    }

    private readonly Action? _onChanged;

    /// <summary>
    /// Операторы $filter. Пользователь видит русское название, в выражение попадает код OData,
    /// поэтому в списке не приходится разбираться, чем «ge» отличается от «gt».
    /// </summary>
    public static IReadOnlyList<FilterOperator> Operators { get; } = new[]
    {
        new FilterOperator("eq", "Равно", "Точное совпадение: Сумма eq 100"),
        new FilterOperator("ne", "Не равно", "Не совпадает: Статус ne 'Черновик'"),
        new FilterOperator("gt", "Больше", "Строго больше: Дата gt 2024-01-01"),
        new FilterOperator("ge", "Больше или равно", "Строго больше либо равно: Сумма ge 100"),
        new FilterOperator("lt", "Меньше", "Строго меньше: Сумма lt 100"),
        new FilterOperator("le", "Меньше или равно", "Строго меньше либо равно: Сумма le 100"),
        new FilterOperator("startswith", "Начинается с", "Функция: startswith(Тема, 'Договор')"),
        new FilterOperator("contains", "Содержит", "Функция: contains(Тема, 'акт')"),
        new FilterOperator("endswith", "Заканчивается на", "Функция: endswith(Тема, '.pdf')"),
    };

    public string Property
    {
        get => _property;
        set
        {
            if (SetProperty(ref _property, value)) _onChanged?.Invoke();
        }
    }

    public string Operator
    {
        get => _operator;
        set
        {
            if (SetProperty(ref _operator, value)) _onChanged?.Invoke();
        }
    }

    public string Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, value)) _onChanged?.Invoke();
        }
    }

    /// <summary>Текст ошибки разбора значения — показывается прямо в строке правила.</summary>
    public string? Error
    {
        get => _error;
        internal set
        {
            if (SetProperty(ref _error, value)) Raise(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(Error);

    public bool IsFunction => Operator is "startswith" or "contains" or "endswith";

    public void SetError(string? error) => Error = error;
}
