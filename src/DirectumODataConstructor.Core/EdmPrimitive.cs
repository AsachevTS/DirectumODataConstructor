namespace DirectumODataConstructor.Core;

/// <summary>Примитивные типы EDM, с которыми работает конструктор.</summary>
public enum EdmPrimitiveKind
{
    Unknown = 0,
    String,
    Boolean,
    Int32,
    Int64,
    Decimal,
    Single,
    Double,
    Guid,
    DateTimeOffset,
    Date,
    TimeOfDay,
    Duration,
    Binary,
    Untyped
}

public static class EdmPrimitive
{
    private static readonly Dictionary<string, EdmPrimitiveKind> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Edm.String"] = EdmPrimitiveKind.String,
        ["Edm.Boolean"] = EdmPrimitiveKind.Boolean,
        ["Edm.Byte"] = EdmPrimitiveKind.Int32,
        ["Edm.SByte"] = EdmPrimitiveKind.Int32,
        ["Edm.Int16"] = EdmPrimitiveKind.Int32,
        ["Edm.Int32"] = EdmPrimitiveKind.Int32,
        ["Edm.Int64"] = EdmPrimitiveKind.Int64,
        ["Edm.Decimal"] = EdmPrimitiveKind.Decimal,
        ["Edm.Single"] = EdmPrimitiveKind.Single,
        ["Edm.Double"] = EdmPrimitiveKind.Double,
        ["Edm.Guid"] = EdmPrimitiveKind.Guid,
        ["Edm.DateTimeOffset"] = EdmPrimitiveKind.DateTimeOffset,
        ["Edm.Date"] = EdmPrimitiveKind.Date,
        ["Edm.TimeOfDay"] = EdmPrimitiveKind.TimeOfDay,
        ["Edm.Duration"] = EdmPrimitiveKind.Duration,
        ["Edm.Binary"] = EdmPrimitiveKind.Binary,
        ["Edm.Untyped"] = EdmPrimitiveKind.Untyped
    };

    /// <summary>Разбирает имя типа из CSDL. Коллекция ("Collection(Edm.X)") распознаётся отдельно.</summary>
    public static EdmPrimitiveKind Parse(string? typeName, out bool isCollection)
    {
        isCollection = false;
        if (string.IsNullOrWhiteSpace(typeName))
            return EdmPrimitiveKind.Unknown;

        var name = typeName!.Trim();
        if (name.StartsWith("Collection(", StringComparison.OrdinalIgnoreCase) && name.EndsWith(")"))
        {
            isCollection = true;
            name = name["Collection(".Length..^1].Trim();
        }

        return Map.TryGetValue(name, out var kind) ? kind : EdmPrimitiveKind.Unknown;
    }

    public static bool IsNumeric(EdmPrimitiveKind kind) => kind
        is EdmPrimitiveKind.Int32 or EdmPrimitiveKind.Int64 or EdmPrimitiveKind.Decimal
        or EdmPrimitiveKind.Single or EdmPrimitiveKind.Double;

    public static bool IsTemporal(EdmPrimitiveKind kind) => kind
        is EdmPrimitiveKind.DateTimeOffset or EdmPrimitiveKind.Date or EdmPrimitiveKind.TimeOfDay;

    /// <summary>
    /// Поддерживает ли тип упорядочивание (gt/ge/lt/le). По OData 4.0 у <c>Edm.Boolean</c> есть только eq/ne:
    /// <c>HasVersions lt true</c> — ошибка, а не «false меньше true».
    /// </summary>
    public static bool IsComparable(EdmPrimitiveKind kind) => IsNumeric(kind)
        || IsTemporal(kind)
        || kind is EdmPrimitiveKind.String or EdmPrimitiveKind.Guid or EdmPrimitiveKind.Duration;

    /// <summary>Допускает ли тип сравнение на равенство (eq/ne). Двоичные данные сравнивать нельзя.</summary>
    public static bool IsEquatable(EdmPrimitiveKind kind) =>
        kind is not (EdmPrimitiveKind.Unknown or EdmPrimitiveKind.Binary);
}
