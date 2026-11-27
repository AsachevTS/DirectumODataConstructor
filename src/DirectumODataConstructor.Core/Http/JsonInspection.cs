using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace DirectumODataConstructor.Core.Http;

/// <summary>
/// Разбор JSON-ответа: счётчики, признак коллекции, ссылка продолжения.
/// @odata.count и длина массива value — разные величины и показываются отдельно.
/// </summary>
public sealed class JsonInspection
{
    public bool IsJson { get; init; }
    public bool IsValid { get; init; }
    public string? Error { get; init; }

    public long? ODataCount { get; init; }
    public string? NextLink { get; init; }
    public int? ValueItemCount { get; init; }
    public bool HasValueArray { get; init; }
    public bool IsSingleEntity { get; init; }
    public bool HasODataContext { get; init; }

    /// <summary>Ссылка продолжения ведёт на другой хост — учётные данные туда не отправляются.</summary>
    public bool NextLinkIsForeign { get; init; }

    public string Pretty { get; init; } = string.Empty;

    public static JsonInspection Inspect(string body, string? baseUrl = null, int prettyLimit = 512 * 1024)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return new JsonInspection { IsJson = false, IsValid = false, Error = "Ответ пуст." };
        }

        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions
            {
                MaxDepth = 64,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
            });

            var root = document.RootElement;
            long? count = null;
            string? nextLink = null;
            int? valueCount = null;
            var hasValue = false;
            var hasContext = false;
            var isSingle = false;

            if (root.ValueKind == JsonValueKind.Object)
            {
                isSingle = true;

                foreach (var property in root.EnumerateObject())
                {
                    if (property.NameEquals("@odata.count") && property.Value.ValueKind == JsonValueKind.Number &&
                        property.Value.TryGetInt64(out var c))
                    {
                        count = c;
                    }
                    else if (property.NameEquals("@odata.nextLink") && property.Value.ValueKind == JsonValueKind.String)
                    {
                        nextLink = property.Value.GetString();
                    }
                    else if (property.NameEquals("@odata.context"))
                    {
                        hasContext = true;
                    }
                    else if (property.NameEquals("value") && property.Value.ValueKind == JsonValueKind.Array)
                    {
                        hasValue = true;
                        isSingle = false;
                        var n = 0;
                        foreach (var _ in property.Value.EnumerateArray()) n++;
                        valueCount = n;
                    }
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                var n = 0;
                foreach (var _ in root.EnumerateArray()) n++;
                valueCount = n;
                hasValue = true;
                isSingle = false;
            }

            var foreign = false;
            if (nextLink is not null && Uri.TryCreate(nextLink, UriKind.Absolute, out var nextUri) &&
                Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
            {
                foreign = !string.Equals(nextUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase);
            }
            else if (nextLink is not null && Uri.TryCreate(nextLink, UriKind.Relative, out _))
            {
                foreign = false;
            }

            var pretty = body.Length <= prettyLimit
                ? JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                })
                : "(ответ слишком велик для форматированного вывода — показан как есть)\n" + body[..Math.Min(body.Length, prettyLimit)];

            return new JsonInspection
            {
                IsJson = true,
                IsValid = true,
                ODataCount = count,
                NextLink = nextLink,
                ValueItemCount = valueCount,
                HasValueArray = hasValue,
                IsSingleEntity = isSingle,
                HasODataContext = hasContext,
                NextLinkIsForeign = foreign,
                Pretty = pretty,
            };
        }
        catch (JsonException ex)
        {
            return new JsonInspection
            {
                IsJson = true,
                IsValid = false,
                Error = "Ответ не является корректным JSON: " + ex.Message,
                Pretty = body.Length > prettyLimit ? body[..prettyLimit] : body,
            };
        }
    }
}
