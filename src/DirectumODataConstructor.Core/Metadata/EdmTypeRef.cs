using System.Collections.Generic;

namespace DirectumODataConstructor.Core.Metadata;

/// <summary>
/// Ссылка на тип из CSDL. Хранит полное имя (namespace + имя) и признак коллекции.
/// Алиасы разворачиваются на этапе разбора, чтобы дальше сравнение шло по полному имени.
/// </summary>
public sealed class EdmTypeRef
{
    public EdmTypeRef(string fullName, bool isCollection = false)
    {
        FullName = fullName;
        IsCollection = isCollection;
    }

    /// <summary>Полное имя вида "DirectumRX.ISimpleDocuments".</summary>
    public string FullName { get; }

    public bool IsCollection { get; }

    public bool IsPrimitive => FullName.StartsWith("Edm.", System.StringComparison.Ordinal);

    /// <summary>Короткое имя без namespace — только для отображения, не для URL.</summary>
    public string ShortName
    {
        get
        {
            var i = FullName.LastIndexOf('.');
            return i < 0 ? FullName : FullName[(i + 1)..];
        }
    }

    public override string ToString() => IsCollection ? $"Collection({FullName})" : FullName;
}
