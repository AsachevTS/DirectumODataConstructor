using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Query;
using DirectumODataConstructor.Core.Serialization;

namespace DirectumODataConstructor.Core.Url;

public sealed record QueryParameter(string Name, string RawValue)
{
    /// <summary>
    /// Читаемый вид «$name=значение» — для показа пользователю:
    /// кириллица, пробелы и скобки не заменяются на %XX.
    /// </summary>
    public override string ToString() => Name + "=" + RawValue;

    /// <summary>
    /// Проводной вид: то, что уходит в HTTP-запрос. Кодируется только то,
    /// что нельзя оставить как есть (пробел, кириллица, &, #).
    /// </summary>
    public string ToEncodedString() => Name + "=" + UrlEncoder.QueryValue(RawValue);
}

public sealed class BuiltRequest
{
    /// <summary>Проводной абсолютный URL: именно он отправляется на сервер.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Тот #6е адрес в читаемом виде — для предпросмотра и печати.</summary>
    public string DisplayUrl { get; init; } = string.Empty;

    /// <summary>Путь без кодирования — с параметрами, как их видит человек.</summary>
    public string RelativePath { get; init; } = string.Empty;
    public IReadOnlyList<QueryParameter> Parameters { get; init; } = Array.Empty<QueryParameter>();
    public string? Error { get; init; }
    public bool IsValid => string.IsNullOrEmpty(Error);

    /// <summary>Строка параметров без базового адреса — удобно для наглядного сравнения.</summary>
    public string QueryString => Parameters.Count == 0
        ? string.Empty
        : "?" + string.Join("&", Parameters.Select(p => p.ToString()));

    /// <summary>Строка параметров в проводном виде.</summary>
    public string EncodedQueryString => Parameters.Count == 0
        ? string.Empty
        : "?" + string.Join("&", Parameters.Select(p => p.ToEncodedString()));
}

/// <summary>
/// Сборка итогового GET-URL. Единственное место, где формируется строка запроса.
/// </summary>
public static class UrlBuilder
{
    public static BuiltRequest Build(ServiceAddress address, QuerySpec spec, MetadataModel model)
    {
        if (address is null) throw new ArgumentNullException(nameof(address));
        if (spec is null) throw new ArgumentNullException(nameof(spec));
        if (model is null) throw new ArgumentNullException(nameof(model));

        var set = model.TryGetEntitySet(spec.EntitySetName);
        if (set is null)
            return Fail($"Коллекция «{spec.EntitySetName}» не найдена в метаданных.");

        var entityType = model.GetSetEntityType(set);
        if (entityType is null)
            return Fail($"Тип сущности «{set.EntityTypeFullName}» для коллекции «{set.Name}» не найден в метаданных.");

        var path = new StringBuilder();
        // Имя набора берётся из атрибута Name как есть, без «облагороживания».
        path.Append('/').Append(UrlEncoder.ODataPathSegment(set.Name));

        switch (spec.Mode)
        {
            case QueryMode.Collection:
                break;

            case QueryMode.ById:
            {
                var keyPath = BuildKeyPath(entityType, spec.KeyValues, model, out var keyError);
                if (keyError is not null) return Fail(keyError);
                path.Append(keyPath);
                break;
            }

            case QueryMode.ChildRecord:
            {
                var keyPath = BuildKeyPath(entityType, spec.KeyValues, model, out var keyError);
                if (keyError is not null) return Fail(keyError);
                path.Append(keyPath);

                if (string.IsNullOrWhiteSpace(spec.ChildCollectionName))
                    return Fail("Укажите дочернюю коллекцию.");

                var nav = model.FindNavigation(entityType, spec.ChildCollectionName!);
                if (nav is null)
                    return Fail($"У типа «{entityType.Name}» нет связи «{spec.ChildCollectionName}».");
                if (!nav.IsCollection)
                    return Fail($"Связь «{nav.Name}» не является коллекцией.");

                var childType = nav.Type.IsPrimitive ? null : model.TryGetEntityType(nav.Type.FullName);
                if (childType is null)
                    return Fail($"Тип дочерней коллекции «{nav.Type.FullName}» не найден в метаданных.");

                var childKeyPath = BuildKeyPath(childType, spec.ChildKeyValues, model, out var childKeyError);
                if (childKeyError is not null)
                    return Fail("Дочерняя запись: " + childKeyError);

                path.Append('/').Append(UrlEncoder.ODataPathSegment(nav.Name)).Append(childKeyPath);
                break;
            }

            case QueryMode.BinaryValue:
            {
                var keyPath = BuildKeyPath(entityType, spec.KeyValues, model, out var keyError);
                if (keyError is not null) return Fail(keyError);
                path.Append(keyPath);

                if (string.IsNullOrWhiteSpace(spec.BinaryPropertyName))
                    return Fail("Выберите бинарное свойство для режима $value.");

                path.Append('/').Append(UrlEncoder.ODataPathSegment(spec.BinaryPropertyName!)).Append("/$value");
                break;
            }

            default:
                return Fail("Неизвестный режим запроса.");
        }

        var parameters = new List<QueryParameter>();

        // В режиме $value параметры списка не применяются — они не отключаются молча,
        // а отбрасываются только потому, что пользователь подтвердил смену режима.
        if (spec.AllowsListParameters)
        {
            if (spec.Filter is not null)
                parameters.Add(new QueryParameter("$filter", spec.Filter.Render()));

            if (spec.Select.Count > 0)
                parameters.Add(new QueryParameter("$select", string.Join(",", spec.Select)));

            var expandText = RenderExpand(spec.Expand);
            if (expandText.Length > 0)
                parameters.Add(new QueryParameter("$expand", expandText));

            if (spec.OrderBy.Count > 0)
                parameters.Add(new QueryParameter("$orderby",
                    string.Join(",", spec.OrderBy.Select(o => o.Property + " " + o.Direction))));

            if (spec.Skip.HasValue)
                parameters.Add(new QueryParameter("$skip", spec.Skip.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));

            if (spec.Top.HasValue)
                parameters.Add(new QueryParameter("$top", spec.Top.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));

            if (spec.Count)
                parameters.Add(new QueryParameter("$count", "true"));
        }

        var readableQuery = parameters.Count == 0
            ? string.Empty
            : "?" + string.Join("&", parameters.Select(p => p.ToString()));

        var encodedQuery = parameters.Count == 0
            ? string.Empty
            : "?" + string.Join("&", parameters.Select(p => p.ToEncodedString()));

        var readablePath = path + readableQuery;
        var encodedPath = path + encodedQuery;
        var baseUrl = address.BaseUrl.TrimEnd('/');

        return new BuiltRequest
        {
            RelativePath = readablePath,
            Parameters = parameters,
            Url = baseUrl + encodedPath,
            DisplayUrl = baseUrl + readablePath,
        };
    }

    private static BuiltRequest Fail(string error) => new() { Error = error };

    /// <summary>Часть пути в скобках: (79) либо (Id=1,Code='A') для составного ключа.</summary>
    private static string BuildKeyPath(
        EdmEntityType type,
        IReadOnlyDictionary<string, string> values,
        MetadataModel model,
        out string? error)
    {
        error = null;
        var keys = model.GetKeys(type);

        if (keys.Count == 0)
        {
            error = $"У типа «{type.Name}» не объявлен ключ — запрос по идентификатору невозможен.";
            return string.Empty;
        }

        var parts = new List<string>();
        foreach (var key in keys)
        {
            if (!values.TryGetValue(key.Name, out var raw) || string.IsNullOrWhiteSpace(raw))
            {
                error = $"Не задано значение ключа «{key.Name}».";
                return string.Empty;
            }

            try
            {
                var literal = ODataLiteral.KeyLiteral(raw, key.Type.FullName);
                parts.Add(keys.Count == 1 ? literal : $"{key.Name}={literal}");
            }
            catch (FormatException ex)
            {
                error = $"Ключ «{key.Name}»: {ex.Message}";
                return string.Empty;
            }
        }

        return "(" + string.Join(",", parts) + ")";
    }

    /// <summary>
    /// $expand: одноуровневые связи — через запятую, вложенные — вложенным $expand в скобках.
    /// Верхний уровень не дублируется.
    /// </summary>
    internal static string RenderExpand(IReadOnlyList<ExpandNode> nodes)
    {
        var parts = new List<string>();
        foreach (var node in nodes)
        {
            var children = RenderExpand(node.Children);
            parts.Add(children.Length > 0
                ? $"{node.Name}($expand={children})"
                : node.Name);
        }
        return string.Join(",", parts);
    }
}
