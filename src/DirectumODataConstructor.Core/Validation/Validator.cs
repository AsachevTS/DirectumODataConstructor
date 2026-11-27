using System;
using System.Collections.Generic;
using System.Linq;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Query;

namespace DirectumODataConstructor.Core.Validation;

public enum Severity
{
    Warning = 0,
    Error = 1,
}

public sealed record ValidationIssue(Severity Severity, string Code, string Message)
{
    public override string ToString() => (Severity == Severity.Error ? "Ошибка: " : "Внимание: ") + Message;
}

/// <summary>Пороги, которые на сервере настраиваются и потому вынесены в конфигурацию.</summary>
public sealed class ValidatorOptions
{
    /// <summary>Предупреждать при вложенности $expand больше этого значения. Жёсткого запрета нет.</summary>
    public int ExpandDepthWarningThreshold { get; set; } = 5;

    /// <summary>Порог предупреждения о глубине функций и cast (на сервере — MAX_FUNCTION_CALL_DEPTH).</summary>
    public int FunctionDepthWarningThreshold { get; set; } = 15;
}

public static class Validator
{
    public static IReadOnlyList<ValidationIssue> Validate(
        QuerySpec spec,
        MetadataModel model,
        ValidatorOptions? options = null)
    {
        options ??= new ValidatorOptions();
        var issues = new List<ValidationIssue>();

        var set = model.TryGetEntitySet(spec.EntitySetName);
        if (set is null)
        {
            issues.Add(new ValidationIssue(Severity.Error, "SET_NOT_FOUND",
                $"Коллекция «{spec.EntitySetName}» не найдена в метаданных."));
            return issues;
        }

        var type = model.GetSetEntityType(set);
        if (type is null)
        {
            issues.Add(new ValidationIssue(Severity.Error, "TYPE_NOT_FOUND",
                $"Тип «{set.EntityTypeFullName}» не найден в метаданных."));
            return issues;
        }

        ValidateMode(spec, model, type, issues);
        ValidateExpand(spec, model, type, options, issues);
        ValidateSelect(spec, model, type, issues);
        ValidateOrderBy(spec, model, type, issues);
        ValidatePaging(spec, options, issues);
        ValidateFilter(spec, model, type, options, issues);

        return issues;
    }

    private static void ValidateMode(
        QuerySpec spec,
        MetadataModel model,
        EdmEntityType type,
        List<ValidationIssue> issues)
    {
        if (spec.Mode is QueryMode.ById or QueryMode.ChildRecord or QueryMode.BinaryValue)
        {
            var keys = model.GetKeys(type);
            if (keys.Count == 0)
            {
                issues.Add(new ValidationIssue(Severity.Error, "KEY_MISSING",
                    $"У типа «{type.Name}» не объявлен ключ — запрос по идентификатору недоступен."));
            }
            else
            {
                foreach (var key in keys.Where(k => !spec.KeyValues.ContainsKey(k.Name) ||
                                                    string.IsNullOrWhiteSpace(spec.KeyValues[k.Name])))
                {
                    issues.Add(new ValidationIssue(Severity.Error, "KEY_VALUE_MISSING",
                        $"Не задано значение ключа «{key.Name}» ({key.Type.ShortName})."));
                }
            }
        }

        if (spec.Mode == QueryMode.ChildRecord)
        {
            if (string.IsNullOrWhiteSpace(spec.ChildCollectionName))
            {
                issues.Add(new ValidationIssue(Severity.Error, "CHILD_COLLECTION_MISSING",
                    "Выберите дочернюю коллекцию."));
            }
            else
            {
                var nav = model.FindNavigation(type, spec.ChildCollectionName!);
                if (nav is null)
                {
                    issues.Add(new ValidationIssue(Severity.Error, "CHILD_COLLECTION_UNKNOWN",
                        $"У типа «{type.Name}» нет связи «{spec.ChildCollectionName}»."));
                }
                else if (!nav.IsCollection)
                {
                    issues.Add(new ValidationIssue(Severity.Error, "CHILD_COLLECTION_NOT_COLLECTION",
                        $"Связь «{nav.Name}» — одиночная, а не коллекция."));
                }
                else
                {
                    var childType = nav.Type.IsPrimitive ? null : model.TryGetEntityType(nav.Type.FullName);
                    if (childType is not null)
                    {
                        foreach (var key in model.GetKeys(childType)
                                     .Where(k => !spec.ChildKeyValues.ContainsKey(k.Name) ||
                                                 string.IsNullOrWhiteSpace(spec.ChildKeyValues[k.Name])))
                        {
                            issues.Add(new ValidationIssue(Severity.Error, "CHILD_KEY_VALUE_MISSING",
                                $"Не задано значение ключа дочерней записи «{key.Name}» ({key.Type.ShortName})."));
                        }
                    }
                }
            }
        }

        if (spec.Mode == QueryMode.BinaryValue)
        {
            if (string.IsNullOrWhiteSpace(spec.BinaryPropertyName))
            {
                issues.Add(new ValidationIssue(Severity.Error, "BINARY_PROPERTY_MISSING",
                    "Выберите бинарное свойство."));
            }
            else
            {
                var property = model.FindProperty(type, spec.BinaryPropertyName!);
                if (property is null)
                {
                    issues.Add(new ValidationIssue(Severity.Error, "BINARY_PROPERTY_UNKNOWN",
                        $"У типа «{type.Name}» нет свойства «{spec.BinaryPropertyName}»."));
                }
                else if (!property.IsBinary)
                {
                    issues.Add(new ValidationIssue(Severity.Error, "BINARY_PROPERTY_NOT_BINARY",
                        $"Свойство «{property.Name}» имеет тип {property.Type.ShortName}, а не Edm.Binary/Edm.Stream."));
                }
                else
                {
                    // Поддержка /$value для конкретного поля метаданными не подтверждается.
                    issues.Add(new ValidationIssue(Severity.Warning, "BINARY_NOT_CONFIRMED",
                        "Поддержку пути /$value для этого свойства нужно подтвердить тестом на сервере: " +
                        "признак Edm.Binary сам по себе этого не гарантирует."));
                }
            }

            if (spec.HasListParameters)
            {
                issues.Add(new ValidationIssue(Severity.Warning, "VALUE_MODE_IGNORES_LIST_PARAMETERS",
                    "В режиме $value параметры $filter, $select, $expand, $orderby, $skip, $top и $count не применяются."));
            }
        }
    }

    private static void ValidateExpand(
        QuerySpec spec,
        MetadataModel model,
        EdmEntityType type,
        ValidatorOptions options,
        List<ValidationIssue> issues)
    {
        void Walk(IEnumerable<ExpandNode> nodes, EdmEntityType currentType, string prefix)
        {
            foreach (var node in nodes)
            {
                var path = prefix.Length == 0 ? node.Name : prefix + "/" + node.Name;
                var nav = model.FindNavigation(currentType, node.Name);
                if (nav is null)
                {
                    issues.Add(new ValidationIssue(Severity.Error, "EXPAND_UNKNOWN",
                        $"Связь «{path}» не найдена у типа «{currentType.Name}»."));
                    continue;
                }

                if (nav.RequiresTypeCast)
                {
                    issues.Add(new ValidationIssue(Severity.Error, "EXPAND_REQUIRES_CAST",
                        $"Связь «{path}» требует приведения типа, синтаксис которого не согласован с заказчиком. " +
                        "Раскрытие заблокировано."));
                    continue;
                }

                var targetType = nav.Type.IsPrimitive ? null : model.TryGetEntityType(nav.Type.FullName);
                node.TargetTypeFullName = nav.Type.FullName;
                node.IsCollection = nav.IsCollection;

                if (targetType is not null && node.Children.Count > 0)
                    Walk(node.Children, targetType, path);
            }
        }

        Walk(spec.Expand, type, string.Empty);

        var maxDepth = ExpandNode.MaxDepth(spec.Expand);
        if (maxDepth > options.ExpandDepthWarningThreshold)
        {
            issues.Add(new ValidationIssue(Severity.Warning, "EXPAND_DEPTH",
                $"Глубина $expand — {maxDepth} при пороге {options.ExpandDepthWarningThreshold}. " +
                "Запрос будет сформирован, но сервер может ответить ошибкой: точные ограничения подтверждаются интеграционным тестом."));
        }

        // Однотипные коллекции: рекомендуем одну, но не запрещаем обе.
        var collections = spec.Expand.Where(n => n.IsCollection).Select(n => n.Name).ToList();
        var duplicateTargets = spec.Expand
            .Where(n => n.IsCollection && n.TargetTypeFullName is not null)
            .GroupBy(n => n.TargetTypeFullName!)
            .Where(g => g.Count() > 1)
            .Select(g => string.Join(" и ", g.Select(n => n.Name)))
            .ToList();

        foreach (var pair in duplicateTargets)
        {
            issues.Add(new ValidationIssue(Severity.Warning, "EXPAND_DUPLICATE_TARGET",
                $"Связи {pair} ведут к одному типу. Рекомендуется выбрать одну — вторая обычно дублирует данные."));
        }
    }

    private static void ValidateSelect(
        QuerySpec spec,
        MetadataModel model,
        EdmEntityType type,
        List<ValidationIssue> issues)
    {
        foreach (var name in spec.Select)
        {
            if (model.FindProperty(type, name) is null)
            {
                issues.Add(new ValidationIssue(Severity.Error, "SELECT_UNKNOWN_PROPERTY",
                    $"В $select указано несуществующее свойство «{name}»."));
            }
        }
    }

    private static void ValidateOrderBy(
        QuerySpec spec,
        MetadataModel model,
        EdmEntityType type,
        List<ValidationIssue> issues)
    {
        foreach (var term in spec.OrderBy)
        {
            var property = model.FindProperty(type, term.Property);
            if (property is null)
            {
                // Связь существует, но сортировать по ней нельзя — это не «неизвестное свойство».
                var nav = model.FindNavigation(type, term.Property);
                if (nav is not null)
                {
                    issues.Add(nav.IsCollection
                        ? new ValidationIssue(Severity.Error, "ORDERBY_COLLECTION_PROPERTY",
                            $"Связь «{term.Property}» — коллекция; сортировка по коллекциям не поддерживается сервером.")
                        : new ValidationIssue(Severity.Error, "ORDERBY_NAVIGATION_PROPERTY",
                            $"«{term.Property}» — связь, а не свойство: сортировка возможна только по свойствам."));
                    continue;
                }

                issues.Add(new ValidationIssue(Severity.Error, "ORDERBY_UNKNOWN_PROPERTY",
                    $"В $orderby указано несуществующее свойство «{term.Property}»."));
                continue;
            }

            if (property.Type.IsCollection)
            {
                issues.Add(new ValidationIssue(Severity.Warning, "ORDERBY_COLLECTION_PROPERTY",
                    $"Свойство «{term.Property}» — коллекция; сортировка по коллекциям сервером может не поддерживаться."));
            }
        }
    }

    private static void ValidatePaging(
        QuerySpec spec,
        ValidatorOptions options,
        List<ValidationIssue> issues)
    {
        if (spec.Skip is < 0)
            issues.Add(new ValidationIssue(Severity.Error, "SKIP_NEGATIVE", "$skip не может быть отрицательным."));

        if (spec.Top is < 0)
            issues.Add(new ValidationIssue(Severity.Error, "TOP_NEGATIVE", "$top не может быть отрицательным."));

        if (spec.Skip is > 0 && spec.OrderBy.Count == 0)
        {
            issues.Add(new ValidationIssue(Severity.Warning, "SKIP_WITHOUT_ORDERBY",
                "Задан $skip без $orderby: страницы могут быть нестабильными, записи способны повторяться и теряться."));
        }

        if (!spec.Top.HasValue && spec.Filter is null && spec.Select.Count == 0 &&
            spec.Mode is QueryMode.Collection)
        {
            issues.Add(new ValidationIssue(Severity.Warning, "TOP_ABSENT_LARGE_RESPONSE",
                "Запрос без $top, фильтра и $select может вернуть очень большой ответ и увеличить потребление памяти сервисом."));
        }
    }

    private static void ValidateFilter(
        QuerySpec spec,
        MetadataModel model,
        EdmEntityType type,
        ValidatorOptions options,
        List<ValidationIssue> issues)
    {
        if (spec.Filter is null) return;

        Walk(spec.Filter);

        var depth = spec.Filter.FunctionDepth;
        if (depth > options.FunctionDepthWarningThreshold)
        {
            issues.Add(new ValidationIssue(Severity.Warning, "FILTER_DEPTH",
                $"Вложенность вызовов функций и cast — {depth} при пороге {options.FunctionDepthWarningThreshold}. " +
                "Сервер может отклонить запрос (MAX_FUNCTION_CALL_DEPTH настраивается)."));
        }

        void Walk(FilterNode node)
        {
            switch (node)
            {
                case PropertyNode property:
                {
                    if (model.FindProperty(type, property.Name) is null)
                    {
                        issues.Add(new ValidationIssue(Severity.Error, "FILTER_UNKNOWN_PROPERTY",
                            $"В $filter указано несуществующее свойство «{property.Name}»."));
                    }
                    break;
                }

                case BinaryOperatorNode binary:
                    if (binary.Op == "div" && binary.Right is LiteralNode { } literal && literal.Rendered.Trim('0', '.', '-') == string.Empty)
                    {
                        issues.Add(new ValidationIssue(Severity.Error, "FILTER_DIVISION_BY_ZERO",
                            "Деление на явно введённый ноль недопустимо."));
                    }
                    Walk(binary.Left);
                    Walk(binary.Right);
                    break;

                case NotNode not:
                    Walk(not.Operand);
                    break;

                case CastNode cast:
                    Walk(cast.Operand);
                    break;

                case FunctionNode function:
                {
                    var signature = FilterFunctions.Find(function.Name);
                    if (signature is null)
                    {
                        issues.Add(new ValidationIssue(Severity.Error, "FILTER_UNKNOWN_FUNCTION",
                            $"Функция «{function.Name}» не поддерживается в $filter."));
                    }
                    else if (function.Args.Count < signature.MinArgs || function.Args.Count > signature.MaxArgs)
                    {
                        issues.Add(new ValidationIssue(Severity.Error, "FILTER_ARITY",
                            $"Функция «{function.Name}» принимает от {signature.MinArgs} до {signature.MaxArgs} аргументов."));
                    }

                    foreach (var arg in function.Args) Walk(arg);
                    break;
                }
            }
        }
    }
}
