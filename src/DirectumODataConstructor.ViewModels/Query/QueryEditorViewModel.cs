using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Query;
using DirectumODataConstructor.Core.Serialization;
using DirectumODataConstructor.Core.Url;
using DirectumODataConstructor.Core.Validation;
using DirectumODataConstructor.ViewModels.Infrastructure;

namespace DirectumODataConstructor.ViewModels.Query;

/// <summary>Режим запроса для выпадающего списка.</summary>
public sealed record ModeOption(QueryMode Value, string Display, string Hint)
{
    public override string ToString() => Display;
}

/// <summary>Строка ключа: имя свойства, тип и введённое значение.</summary>
public sealed class KeyFieldViewModel : ObservableObject
{
    private string _value = string.Empty;
    private readonly Action? _onChanged;

    public KeyFieldViewModel(EdmProperty key, Action? onChanged = null)
    {
        Name = key.Name;
        EdmType = key.Type.FullName;
        _onChanged = onChanged;
    }

    public string Name { get; }
    public string EdmType { get; }

    public string Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, value)) _onChanged?.Invoke();
        }
    }
}

/// <summary>Сообщение диагностики в панели предупреждений.</summary>
public sealed class IssueViewModel
{
    public IssueViewModel(Severity severity, string code, string message)
    {
        Severity = severity;
        Code = code;
        Message = message;
    }

    public Severity Severity { get; }
    public string Code { get; }
    public string Message { get; }

    public bool IsError => Severity == Severity.Error;
    public string Icon => IsError ? "⛔" : "⚠";
    public string SeverityText => IsError ? "Ошибка" : "Внимание";

    public override string ToString() => $"{Icon} {Message}";
}

/// <summary>
/// Редактор одного запроса к выбранной коллекции: $select, $expand, $filter,
/// $orderby, $skip/$top/$count и разбор ключей. Пересобирает URL и диагностику
/// при любом изменении, поэтому превью в окне всегда соответствует форме.
/// </summary>
public sealed class QueryEditorViewModel : ObservableObject
{
    private readonly MetadataModel _model;
    private readonly ServiceAddress _address;
    private readonly EdmEntityType? _type;
    private readonly ValidatorOptions _options;
    private readonly List<EdmProperty> _allProperties = new();

    private QueryMode _mode = QueryMode.Collection;
    private FilterJoin _filterJoin = FilterJoin.And;
    private string? _childCollectionName;
    private string? _binaryPropertyName;
    private string _skipText = string.Empty;
    private string _topText = string.Empty;
    private bool _count;
    private string _url = string.Empty;
    private string _wireUrl = string.Empty;
    private string _queryString = string.Empty;
    private bool _hasErrors;
    private string? _buildError;

    public QueryEditorViewModel(
        MetadataModel model,
        ServiceAddress address,
        string entitySetName,
        ValidatorOptions? options = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _address = address ?? throw new ArgumentNullException(nameof(address));
        _options = options ?? new ValidatorOptions();

        EntitySetName = entitySetName;
        EntityTypeName = model.TryGetEntitySet(entitySetName)?.EntityTypeFullName ?? string.Empty;
        _type = model.GetSetEntityType(model.TryGetEntitySet(entitySetName)!);

        if (_type is not null)
        {
            _allProperties.AddRange(model.GetProperties(_type));

            foreach (var property in _allProperties)
                Properties.Add(new PropertyItemViewModel(property, Rebuild));

            foreach (var navigation in model.GetNavigation(_type))
            {
                if (!navigation.IsExpandable) continue;
                var node = new NavigationItemViewModel(navigation, model, depth: 1, onChanged: Rebuild);
                node.BuildChildren();
                Navigations.Add(node);
            }

            foreach (var key in model.GetKeys(_type))
                KeyFields.Add(new KeyFieldViewModel(key, Rebuild));

            ChildCollections = model.GetNavigation(_type)
                .Where(n => n.IsCollection && !n.Type.IsPrimitive)
                .Select(n => n.Name)
                .ToList();

            BinaryProperties = _allProperties
                .Where(p => p.IsBinary)
                .Select(p => p.Name)
                .ToList();
        }
        else
        {
            ChildCollections = new List<string>();
            BinaryProperties = new List<string>();
        }

        Modes = new List<ModeOption>
        {
            new(QueryMode.Collection, "Коллекция", "GET /ISimpleDocuments — список записей"),
            new(QueryMode.ById, "Запись по идентификатору", "GET /ISimpleDocuments(79)"),
            new(QueryMode.ChildRecord, "Запись дочерней коллекции", "GET /ISupAgreements(83)/Versions(51)"),
            new(QueryMode.BinaryValue, "Бинарное свойство ($value)", "GET /IEmployees(105)/PersonalPhoto/$value"),
        };

        Rebuild();
    }

    public string EntitySetName { get; }
    public string EntityTypeName { get; }

    public string EntityTypeShortName
    {
        get
        {
            var i = EntityTypeName.LastIndexOf('.');
            return i < 0 ? EntityTypeName : EntityTypeName[(i + 1)..];
        }
    }

    public IReadOnlyList<ModeOption> Modes { get; }
    public IReadOnlyList<string> ChildCollections { get; }
    public IReadOnlyList<string> BinaryProperties { get; }

    public ObservableCollection<PropertyItemViewModel> Properties { get; } = new();
    public ObservableCollection<NavigationItemViewModel> Navigations { get; } = new();
    public ObservableCollection<KeyFieldViewModel> KeyFields { get; } = new();
    public ObservableCollection<OrderByRowViewModel> OrderByRows { get; } = new();
    public ObservableCollection<FilterRuleViewModel> FilterRules { get; } = new();
    public ObservableCollection<IssueViewModel> Issues { get; } = new();

    /// <summary>Свойства, пригодные для $orderby (всё, кроме бинарных).</summary>
    public IReadOnlyList<string> SortableProperties =>
        _allProperties.Where(p => !p.IsBinary).Select(p => p.Name).ToList();

    /// <summary>Свойства, пригодные для $filter (бинарные сервер не сравнивает).</summary>
    public IReadOnlyList<string> FilterableProperties =>
        _allProperties.Where(p => !p.IsBinary).Select(p => p.Name).ToList();

    public IReadOnlyList<FilterOperator> FilterOperators => FilterRuleViewModel.Operators;

    public event EventHandler? Changed;

    public QueryMode Mode
    {
        get => _mode;
        set
        {
            if (!SetProperty(ref _mode, value)) return;
            Raise(nameof(IsListMode), nameof(IsKeyMode), nameof(IsChildMode), nameof(IsBinaryMode), nameof(ModeHint));
            Rebuild();
        }
    }

    public string ModeHint => Modes.FirstOrDefault(m => m.Value == Mode)?.Hint ?? string.Empty;

    public bool IsListMode => Mode is QueryMode.Collection or QueryMode.ById;
    public bool IsKeyMode => Mode is QueryMode.ById or QueryMode.ChildRecord or QueryMode.BinaryValue;
    public bool IsChildMode => Mode == QueryMode.ChildRecord;
    public bool IsBinaryMode => Mode == QueryMode.BinaryValue;

    public FilterJoin FilterJoin
    {
        get => _filterJoin;
        set
        {
            if (SetProperty(ref _filterJoin, value)) Rebuild();
        }
    }

    public string? ChildCollectionName
    {
        get => _childCollectionName;
        set
        {
            if (SetProperty(ref _childCollectionName, value)) Rebuild();
        }
    }

    public string? BinaryPropertyName
    {
        get => _binaryPropertyName;
        set
        {
            if (SetProperty(ref _binaryPropertyName, value)) Rebuild();
        }
    }

    /// <summary>Текстовое поле, а не int: пользователь может стереть значение, не ломая привязку.</summary>
    public string SkipText
    {
        get => _skipText;
        set
        {
            if (SetProperty(ref _skipText, value)) Rebuild();
        }
    }

    public string TopText
    {
        get => _topText;
        set
        {
            if (SetProperty(ref _topText, value)) Rebuild();
        }
    }

    public bool Count
    {
        get => _count;
        set
        {
            if (SetProperty(ref _count, value)) Rebuild();
        }
    }

    /// <summary>Читаемый адрес для человека: кириллица и пробелы не превращены в %XX.</summary>
    public string Url
    {
        get => _url;
        private set => SetProperty(ref _url, value);
    }

    /// <summary>Тот же адрес в том виде, в каком он уходит на сервер.</summary>
    public string WireUrl
    {
        get => _wireUrl;
        private set => SetProperty(ref _wireUrl, value);
    }

    public string QueryString
    {
        get => _queryString;
        private set => SetProperty(ref _queryString, value);
    }

    public bool HasErrors
    {
        get => _hasErrors;
        private set => SetProperty(ref _hasErrors, value);
    }

    public bool HasIssues => Issues.Count > 0;
    public string IssueSummary => Issues.Count == 0
        ? "Проверка пройдена"
        : $"{Issues.Count} сообщени{(Issues.Count == 1 ? "е" : "й")}";

    public string? BuildError
    {
        get => _buildError;
        private set => SetProperty(ref _buildError, value);
    }

    public QuerySpec CurrentSpec { get; private set; } = new();

    public void AddFilterRule()
    {
        var rule = new FilterRuleViewModel(Rebuild) { Property = FilterableProperties.FirstOrDefault() ?? string.Empty };
        FilterRules.Add(rule);
        Rebuild();
    }

    public void RemoveFilterRule(FilterRuleViewModel? rule)
    {
        if (rule is null) return;
        FilterRules.Remove(rule);
        Rebuild();
    }

    public void AddOrderBy(string? property)
    {
        if (string.IsNullOrWhiteSpace(property)) return;
        if (OrderByRows.Any(r => r.Property == property)) return;
        OrderByRows.Add(new OrderByRowViewModel(property!, onChanged: Rebuild));
        Rebuild();
    }

    public void RemoveOrderBy(OrderByRowViewModel? row)
    {
        if (row is null) return;
        OrderByRows.Remove(row);
        Rebuild();
    }

    public void SelectNone()
    {
        foreach (var property in Properties) property.IsSelected = false;
        foreach (var navigation in Navigations)
            foreach (var node in navigation.SelfAndDescendants())
                node.IsSelected = false;
        Rebuild();
    }

    /// <summary>Полный пересчёт запроса: сначала спецификация, затем URL и диагностика.</summary>
    public void Rebuild()
    {
        var spec = new QuerySpec
        {
            EntitySetName = EntitySetName,
            Mode = Mode,
            ChildCollectionName = IsChildMode ? ChildCollectionName : null,
            BinaryPropertyName = IsBinaryMode ? BinaryPropertyName : null,
            Count = Count,
        };

        foreach (var key in KeyFields)
            spec.KeyValues[key.Name] = key.Value;

        if (IsListMode)
        {
            foreach (var property in Properties.Where(p => p.IsSelected))
                spec.Select.Add(property.Name);

            var expandPaths = Navigations
                .SelectMany(n => n.SelfAndDescendants())
                .Where(n => n.IsSelected)
                .Select(n => n.Path)
                .ToList();
            spec.Expand.AddRange(ExpandNode.FromPaths(expandPaths));

            foreach (var row in OrderByRows.Where(r => !string.IsNullOrWhiteSpace(r.Property)))
                spec.OrderBy.Add(new OrderByTerm(row.Property, row.Descending));

            spec.Skip = ParseNumber(SkipText);
            spec.Top = ParseNumber(TopText);

            spec.Filter = BuildFilter(spec);
        }

        CurrentSpec = spec;

        var built = UrlBuilder.Build(_address, spec, _model);
        BuildError = built.Error;
        Url = built.Error is null ? built.DisplayUrl : string.Empty;
        WireUrl = built.Error is null ? built.Url : string.Empty;
        QueryString = built.Error is null ? built.QueryString : string.Empty;

        var issues = new List<IssueViewModel>();

        if (built.Error is not null)
            issues.Add(new IssueViewModel(Severity.Error, "BUILDER_ERROR", built.Error));

        foreach (var issue in Validator.Validate(spec, _model, _options))
            issues.Add(new IssueViewModel(issue.Severity, issue.Code, issue.Message));

        if (!string.IsNullOrWhiteSpace(SkipText) && ParseNumber(SkipText) is null)
            issues.Add(new IssueViewModel(Severity.Error, "SKIP_NOT_A_NUMBER",
                $"$skip: «{SkipText}» — не целое число."));

        if (!string.IsNullOrWhiteSpace(TopText) && ParseNumber(TopText) is null)
            issues.Add(new IssueViewModel(Severity.Error, "TOP_NOT_A_NUMBER",
                $"$top: «{TopText}» — не целое число."));

        Issues.Clear();
        foreach (var issue in issues) Issues.Add(issue);

        HasErrors = Issues.Any(i => i.IsError);
        Raise(nameof(HasIssues), nameof(IssueSummary));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static int? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private FilterNode? BuildFilter(QuerySpec spec)
    {
        var nodes = new List<FilterNode>();

        foreach (var rule in FilterRules)
        {
            rule.SetError(null);
            if (string.IsNullOrWhiteSpace(rule.Property) || string.IsNullOrWhiteSpace(rule.Value))
            {
                if (!string.IsNullOrWhiteSpace(rule.Property)) rule.SetError("Не задано значение");
                continue;
            }

            var property = _model.FindProperty(_type!, rule.Property);
            if (property is null)
            {
                rule.SetError($"Свойство «{rule.Property}» не найдено");
                continue;
            }

            if (rule.IsFunction)
            {
                if (!ODataLiteral.TryParseInput(rule.Value, "Edm.String", out var textLiteral, out var textError))
                {
                    rule.SetError(textError ?? "Не удалось разобрать значение");
                    continue;
                }

                nodes.Add(new FunctionNode(rule.Operator, "Edm.Boolean", new FilterNode[]
                {
                    new PropertyNode(property.Name, property.Type.FullName),
                    new LiteralNode(textLiteral, "Edm.String"),
                }));
                continue;
            }

            if (!ODataLiteral.TryParseInput(rule.Value, property.Type.FullName, out var literal, out var error))
            {
                rule.SetError(error ?? "Не удалось разобрать значение");
                continue;
            }

            nodes.Add(new BinaryOperatorNode(
                rule.Operator,
                new PropertyNode(property.Name, property.Type.FullName),
                new LiteralNode(literal, property.Type.FullName),
                "Edm.Boolean"));
        }

        if (nodes.Count == 0) return null;

        var result = nodes[0];
        var join = FilterJoin == FilterJoin.And ? "and" : "or";
        for (var i = 1; i < nodes.Count; i++)
            result = new BinaryOperatorNode(join, result, nodes[i], "Edm.Boolean");

        return result;
    }
}
