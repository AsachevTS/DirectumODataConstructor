using System;
using System.Collections.Generic;
using System.Linq;

namespace DirectumODataConstructor.Core.Query;

public enum QueryMode
{
    /// <summary>Коллекция: /ISimpleDocuments</summary>
    Collection = 0,

    /// <summary>Сущность по идентификатору: /ISimpleDocuments(79)</summary>
    ById = 1,

    /// <summary>Запись дочерней коллекции: /ISupAgreements(83)/Versions(51)</summary>
    ChildRecord = 2,

    /// <summary>Бинарное свойство: /IEmployees(105)/PersonalPhoto/$value</summary>
    BinaryValue = 3,
}

/// <summary>Узел дерева $expand. Вложенность выражается скобками, а не отдельным параметром.</summary>
public sealed class ExpandNode
{
    public ExpandNode(string name) => Name = name;

    public string Name { get; }
    public List<ExpandNode> Children { get; } = new();

    /// <summary>Целевой тип связи, для отображения и подсчёта глубины.</summary>
    public string? TargetTypeFullName { get; set; }

    public bool IsCollection { get; set; }

    /// <summary>Глубина от корня: корневая связь = 1.</summary>
    public int Depth { get; set; }

    /// <summary>Путь вида "Versions/Body" — для сопоставления с флажками в интерфейсе.</summary>
    public string Path => Depth <= 1 ? Name : Name;

    /// <summary>Строит лес раскрытий из путей «A», «A/B», «A/B/C» без дублирования верхнего уровня.</summary>
    public static List<ExpandNode> FromPaths(IEnumerable<string> paths)
    {
        var roots = new List<ExpandNode>();

        foreach (var rawPath in paths.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            var segments = rawPath.Split('/', StringSplitOptions.RemoveEmptyEntries)
                                  .Select(s => s.Trim())
                                  .Where(s => s.Length > 0)
                                  .ToArray();
            if (segments.Length == 0) continue;

            var level = roots;
            for (var i = 0; i < segments.Length; i++)
            {
                var segment = segments[i];
                var node = level.FirstOrDefault(n => n.Name == segment);
                if (node is null)
                {
                    node = new ExpandNode(segment) { Depth = i + 1 };
                    level.Add(node);
                }
                level = node.Children;
            }
        }

        return roots;
    }

    /// <summary>Все пути дерева: «A», «A/B».</summary>
    public static IEnumerable<string> AllPaths(IEnumerable<ExpandNode> nodes, string prefix = "")
    {
        foreach (var node in nodes)
        {
            var path = prefix.Length == 0 ? node.Name : prefix + "/" + node.Name;
            yield return path;
            foreach (var child in AllPaths(node.Children, path)) yield return child;
        }
    }

    public static int MaxDepth(IEnumerable<ExpandNode> nodes)
    {
        var max = 0;
        foreach (var node in nodes)
        {
            var childMax = MaxDepth(node.Children);
            max = Math.Max(max, 1 + childMax);
        }
        return max;
    }
}

public sealed class OrderByTerm
{
    public OrderByTerm(string property, bool descending = false)
    {
        Property = property;
        Descending = descending;
    }

    public string Property { get; set; }
    public bool Descending { get; set; }
    public string Direction => Descending ? "desc" : "asc";
}

/// <summary>Полная модель запроса: путь + параметры списка.</summary>
public sealed class QuerySpec
{
    public string EntitySetName { get; set; } = string.Empty;

    public QueryMode Mode { get; set; } = QueryMode.Collection;

    /// <summary>Значение ключа (или значения при составном ключе).</summary>
    public Dictionary<string, string> KeyValues { get; } = new(StringComparer.Ordinal);

    public string? ChildCollectionName { get; set; }
    public Dictionary<string, string> ChildKeyValues { get; } = new(StringComparer.Ordinal);

    /// <summary>Имя бинарного свойства для режима $value.</summary>
    public string? BinaryPropertyName { get; set; }

    public FilterNode? Filter { get; set; }

    public List<string> Select { get; } = new();
    public List<ExpandNode> Expand { get; } = new();
    public List<OrderByTerm> OrderBy { get; } = new();
    public int? Skip { get; set; }
    public int? Top { get; set; }
    public bool Count { get; set; }

    /// <summary>В режиме $value параметры списка не применяются.</summary>
    public bool AllowsListParameters => Mode is QueryMode.Collection or QueryMode.ById;

    public bool HasListParameters =>
        Filter is not null || Select.Count > 0 || Expand.Count > 0 ||
        OrderBy.Count > 0 || Skip.HasValue || Top.HasValue || Count;

    public IEnumerable<string> AllExpandPaths() => ExpandNode.AllPaths(Expand);
}
