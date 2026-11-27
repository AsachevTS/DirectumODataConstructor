using System.Collections.Generic;
using System.Linq;

namespace DirectumODataConstructor.Core.Metadata;

public sealed class EdmEntityType
{
    public EdmEntityType(string fullName, string? baseTypeFullName)
    {
        FullName = fullName;
        BaseTypeFullName = baseTypeFullName;
    }

    public string FullName { get; }
    public string? BaseTypeFullName { get; }

    public string Name
    {
        get
        {
            var i = FullName.LastIndexOf('.');
            return i < 0 ? FullName : FullName[(i + 1)..];
        }
    }

    public bool IsAbstract { get; init; }
    public bool HasStream { get; init; }

    public List<EdmProperty> DeclaredProperties { get; } = new();
    public List<EdmNavigationProperty> DeclaredNavigation { get; } = new();

    /// <summary>Ключи, объявленные непосредственно в этом типе (не наследуемые).</summary>
    public List<string> DeclaredKeyNames { get; } = new();
}

public sealed class EdmComplexType
{
    public EdmComplexType(string fullName, string? baseTypeFullName)
    {
        FullName = fullName;
        BaseTypeFullName = baseTypeFullName;
    }

    public string FullName { get; }
    public string? BaseTypeFullName { get; }
    public List<EdmProperty> DeclaredProperties { get; } = new();
}

public sealed class EdmEntitySet
{
    public EdmEntitySet(string name, string entityTypeFullName)
    {
        Name = name;
        EntityTypeFullName = entityTypeFullName;
    }

    /// <summary>Имя коллекции ровно как в атрибуте Name. Никогда не «облагороживается».</summary>
    public string Name { get; }

    public string EntityTypeFullName { get; }

    /// <summary>Привязки NavigationPropertyBinding: путь свойства → целевой EntitySet.</summary>
    public Dictionary<string, string> NavigationBindings { get; } = new(System.StringComparer.Ordinal);
}

/// <summary>Результат разбора CSDL: типы, наборы и разрешение имён с учётом BaseType.</summary>
public sealed class MetadataModel
{
    private readonly Dictionary<string, EdmEntityType> _entityTypes = new(System.StringComparer.Ordinal);
    private readonly Dictionary<string, EdmComplexType> _complexTypes = new(System.StringComparer.Ordinal);
    private readonly Dictionary<string, EdmEntitySet> _entitySets = new(System.StringComparer.Ordinal);

    /// <summary>Алиас схемы → пространство имён. Нужен, чтобы <c>DRX.IEmployee</c> и <c>DirectumRX.IEmployee</c> были одним типом.</summary>
    private readonly Dictionary<string, string> _aliases = new(System.StringComparer.Ordinal);

    public IReadOnlyDictionary<string, EdmEntityType> EntityTypes => _entityTypes;
    public IReadOnlyDictionary<string, EdmComplexType> ComplexTypes => _complexTypes;
    public IReadOnlyDictionary<string, EdmEntitySet> EntitySets => _entitySets;
    public IReadOnlyDictionary<string, string> Aliases => _aliases;

    public void AddEntityType(EdmEntityType type) => _entityTypes[type.FullName] = type;
    public void AddComplexType(EdmComplexType type) => _complexTypes[type.FullName] = type;
    public void AddEntitySet(EdmEntitySet set) => _entitySets[set.Name] = set;

    /// <summary>Зарегистрировать алиас схемы (атрибут <c>Alias</c> в CSDL). Повторный алиас не перезаписывается.</summary>
    public void AddAlias(string? alias, string? ns)
    {
        if (string.IsNullOrWhiteSpace(alias) || string.IsNullOrWhiteSpace(ns)) return;
        _aliases.TryAdd(alias!.Trim(), ns!.Trim());
    }

    /// <summary>
    /// Привести имя типа к полному виду. <c>DRX.IEmployee</c> → <c>DirectumRX.IEmployee</c>,
    /// <c>Collection(DRX.IEmployee)</c> сохраняет обёртку. Неизвестный префикс возвращается как есть.
    /// </summary>
    public string ResolveTypeName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return string.Empty;

        var name = rawName!.Trim();
        if (name.StartsWith("Collection(", System.StringComparison.Ordinal) && name.EndsWith(")", System.StringComparison.Ordinal))
            return "Collection(" + ResolveTypeName(name["Collection(".Length..^1]) + ")";

        // Алиас уже разрешён ранее (модель дополняется повторно) — не трогаем.
        if (_entityTypes.ContainsKey(name) || _complexTypes.ContainsKey(name)) return name;

        var dot = name.IndexOf('.');
        if (dot <= 0) return name;

        var head = name[..dot];
        return _aliases.TryGetValue(head, out var ns) ? ns + name[dot..] : name;
    }

    public EdmEntityType? TryGetEntityType(string? fullName)
    {
        if (string.IsNullOrEmpty(fullName)) return null;
        if (_entityTypes.TryGetValue(fullName, out var exact)) return exact;
        return _entityTypes.TryGetValue(ResolveTypeName(fullName), out var t) ? t : null;
    }

    public EdmComplexType? TryGetComplexType(string? fullName)
    {
        if (string.IsNullOrEmpty(fullName)) return null;
        if (_complexTypes.TryGetValue(fullName, out var exact)) return exact;
        return _complexTypes.TryGetValue(ResolveTypeName(fullName), out var t) ? t : null;
    }

    public EdmEntitySet? TryGetEntitySet(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        return _entitySets.TryGetValue(name, out var s) ? s : null;
    }

    /// <summary>Цепочка типов от самого типа вверх по BaseType. Защита от циклов.</summary>
    public IReadOnlyList<EdmEntityType> GetTypeChain(EdmEntityType type)
    {
        var chain = new List<EdmEntityType>();
        var seen = new HashSet<string>(System.StringComparer.Ordinal);
        var current = type;
        while (current is not null && seen.Add(current.FullName))
        {
            chain.Add(current);
            current = current.BaseTypeFullName is null ? null : TryGetEntityType(current.BaseTypeFullName);
        }
        return chain;
    }

    /// <summary>
    /// Обычные свойства с учётом всей цепочки BaseType.
    /// Порядок — «сначала унаследованные, потом собственные»: так список читается так же,
    /// как объявление класса-наследника. Производное объявление перекрывает одноимённое из предка.
    /// </summary>
    public IReadOnlyList<EdmProperty> GetProperties(EdmEntityType type)
    {
        var chain = GetTypeChain(type);

        // Победитель по имени — самое близкое к запрашиваемому типу объявление.
        var winners = new Dictionary<string, EdmProperty>(System.StringComparer.Ordinal);
        foreach (var t in chain)
            foreach (var p in t.DeclaredProperties)
                winners.TryAdd(p.Name, p);

        var result = new List<EdmProperty>();
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            foreach (var p in chain[i].DeclaredProperties)
            {
                if (!ReferenceEquals(winners[p.Name], p)) continue;
                result.Add(p.DeclaredOn.DeclaringTypeFullName == type.FullName
                    ? p
                    : new EdmProperty(p.Name, p.Type, p.IsNullable,
                        new DeclarationSource(p.DeclaredOn.DeclaringTypeFullName, IsInherited: true), p.IsKey));
            }
        }
        return result;
    }

    public IReadOnlyList<EdmNavigationProperty> GetNavigation(EdmEntityType type)
    {
        var chain = GetTypeChain(type);

        var winners = new Dictionary<string, EdmNavigationProperty>(System.StringComparer.Ordinal);
        foreach (var t in chain)
            foreach (var n in t.DeclaredNavigation)
                winners.TryAdd(n.Name, n);

        var result = new List<EdmNavigationProperty>();
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            foreach (var n in chain[i].DeclaredNavigation)
            {
                if (!ReferenceEquals(winners[n.Name], n)) continue;
                result.Add(n.DeclaredOn.DeclaringTypeFullName == type.FullName
                    ? n
                    : n.WithInheritedDeclaration());
            }
        }
        return result;
    }

    /// <summary>Наследуемые ключи: берётся первый уровень цепочки, где ключи объявлены.</summary>
    public IReadOnlyList<EdmProperty> GetKeys(EdmEntityType type)
    {
        foreach (var t in GetTypeChain(type))
        {
            if (t.DeclaredKeyNames.Count > 0)
            {
                return t.DeclaredKeyNames
                    .Select(k => GetProperties(type).FirstOrDefault(p => p.Name == k))
                    .Where(p => p is not null)
                    .Select(p => p!)
                    .ToList();
            }
        }
        return System.Array.Empty<EdmProperty>();
    }

    public EdmProperty? FindProperty(EdmEntityType type, string name) =>
        GetProperties(type).FirstOrDefault(p => p.Name == name);

    public EdmNavigationProperty? FindNavigation(EdmEntityType type, string name) =>
        GetNavigation(type).FirstOrDefault(n => n.Name == name);

    /// <summary>Тип сущности для EntitySet. null, если EntityType не разрешился.</summary>
    public EdmEntityType? GetSetEntityType(EdmEntitySet set) => TryGetEntityType(set.EntityTypeFullName);
}
