using System.Collections.Generic;

namespace DirectumODataConstructor.Core.Metadata;

/// <summary>Источник объявления члена типа: собственный тип или один из предков.</summary>
public sealed record DeclarationSource(string DeclaringTypeFullName, bool IsInherited);

public sealed class EdmProperty
{
    public EdmProperty(string name, EdmTypeRef type, bool isNullable, DeclarationSource declaredOn, bool isKey)
    {
        Name = name;
        Type = type;
        IsNullable = isNullable;
        DeclaredOn = declaredOn;
        IsKey = isKey;
    }

    public string Name { get; }
    public EdmTypeRef Type { get; }
    public bool IsNullable { get; }
    public DeclarationSource DeclaredOn { get; }
    public bool IsKey { get; }

    public bool IsBinary => Type.FullName is "Edm.Binary" or "Edm.Stream";
}

public sealed class EdmNavigationProperty
{
    public EdmNavigationProperty(
        string name,
        EdmTypeRef type,
        bool isNullable,
        bool containsTarget,
        DeclarationSource declaredOn,
        bool requiresTypeCast,
        string? targetEntitySetName)
    {
        Name = name;
        Type = type;
        IsNullable = isNullable;
        ContainsTarget = containsTarget;
        DeclaredOn = declaredOn;
        RequiresTypeCast = requiresTypeCast;
        TargetEntitySetName = targetEntitySetName;
    }

    public string Name { get; }

    /// <summary>Целевой тип. Для коллекций IsCollection = true.</summary>
    public EdmTypeRef Type { get; }

    public bool IsNullable { get; }
    public bool ContainsTarget { get; }
    public DeclarationSource DeclaredOn { get; }

    /// <summary>
    /// Истина, если навигация объявлена на базовом типе, а целевой тип — производный
    /// либо требует приведения. Такие связи не попадают в $expand без согласованного синтаксиса.
    /// </summary>
    public bool RequiresTypeCast { get; internal set; }

    /// <summary>Целевой EntitySet из NavigationPropertyBinding, либо null, если привязки нет.</summary>
    public string? TargetEntitySetName { get; internal set; }

    /// <summary>Связь доступна для $expand: известен целевой тип и не нужен type-cast.</summary>
    /// <summary>Копия с пометкой «объявлено в предке» — так связь выглядит в контексте типа-наследника.</summary>
    public EdmNavigationProperty WithInheritedDeclaration() =>
        new(Name, Type, IsNullable, ContainsTarget,
            new DeclarationSource(DeclaredOn.DeclaringTypeFullName, IsInherited: true),
            RequiresTypeCast, TargetEntitySetName);

    public bool IsExpandable => !RequiresTypeCast && !Type.IsPrimitive;

    public bool IsCollection => Type.IsCollection;
}
