using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace DirectumODataConstructor.Core.Http;

/// <summary>Как показывать тело ответа в окне «Ответ сервера».</summary>
public enum ResponseFormat
{
    /// <summary>Определяется по содержимому: JSON → XML → как есть.</summary>
    Auto = 0,

    /// <summary>Без форматирования — ровно то, что пришло по сети, одной строкой.</summary>
    Plain = 1,

    /// <summary>Отступы и переводы строк для JSON.</summary>
    Json = 2,

    /// <summary>Отступы и переводы строк для XML (OData ATD / Atom).</summary>
    Xml = 3,
}

/// <summary>
/// Приведение тела ответа к читаемому виду. Ошибки разбора не считаются ошибкой запроса:
/// если текст не является корректным JSON/XML (например, ответ обрезан лимитом размера),
/// возвращается исходная строка — пользователь видит ровно то, что прислал сервер.
/// </summary>
public static class ResponseFormatter
{
    /// <summary>Ответы длиннее этого порога не форматируем — иначе окно подвисает на прокрутке.</summary>
    public const int MaxFormatLength = 4 * 1024 * 1024;

    private const string TooLargeNote =
        "\n\n[ форматирование пропущено: ответ больше 4 МБ ]";

    private const string NotJsonNote =
        "\n\n[ форматирование не выполнено: текст не является корректным JSON (возможно, ответ обрезан) ]";

    private const string NotXmlNote =
        "\n\n[ форматирование не выполнено: текст не является корректным XML (возможно, ответ обрезан) ]";

    private static readonly JsonDocumentOptions JsonReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = 256,
    };

    private static readonly JsonSerializerOptions JsonWriteOptions = new()
    {
        WriteIndented = true,
        // OData-ответы полны кириллицы и @-имён — не экранируем их в \uXXXX.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Достраивает заголовок редактора: «HTTP 200 · 1 234 байт · 87 мс».</summary>
    public static string DescribeInfo(int? statusCode, long bytes, TimeSpan duration)
    {
        var text = new StringBuilder();
        if (statusCode is { } code) text.Append("HTTP ").Append(code.ToString(CultureInfo.InvariantCulture));
        if (bytes >= 0)
        {
            if (text.Length > 0) text.Append(" · ");
            text.Append(bytes.ToString("N0", CultureInfo.CurrentCulture)).Append(" байт");
        }

        if (text.Length > 0) text.Append(" · ");
        text.Append(duration.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture)).Append(" мс");
        return text.ToString();
    }

    /// <summary>Применяет выбранный режим показа к телу ответа.</summary>
    public static string Apply(string? body, ResponseFormat format)
    {
        if (string.IsNullOrEmpty(body)) return string.Empty;
        if (format == ResponseFormat.Plain) return body;

        if (body.Length > MaxFormatLength) return body + TooLargeNote;

        switch (format)
        {
            case ResponseFormat.Json:
                return TryFormatJson(body, out var json) ? json : body + NotJsonNote;

            case ResponseFormat.Xml:
                return TryFormatXml(body, out var xml) ? xml : body + NotXmlNote;

            case ResponseFormat.Auto:
            default:
                if (LooksLikeJson(body) && TryFormatJson(body, out var autoJson)) return autoJson;
                if (LooksLikeXml(body) && TryFormatXml(body, out var autoXml)) return autoXml;
                return body;
        }
    }

    /// <summary>Форматирует JSON с отступами. Возвращает false, если текст не JSON.</summary>
    public static bool TryFormatJson(string? text, out string formatted)
    {
        formatted = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var trimmed = text.Trim();
        if (trimmed.Length == 0) return false;
        if (trimmed[0] is not ('{' or '[')) return false;

        try
        {
            using var document = JsonDocument.Parse(trimmed, JsonReadOptions);
            formatted = JsonSerializer.Serialize(document.RootElement, JsonWriteOptions);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Форматирует XML с отступами. Возвращает false, если текст не XML.</summary>
    public static bool TryFormatXml(string? text, out string formatted)
    {
        formatted = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed[0] != '<') return false;

        try
        {
            // DTD запрещены: внешние сущности в ответе сервера нам не нужны, а XXE — не наша история.
            var readerSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = false,
                IgnoreProcessingInstructions = false,
            };

            XDocument document;
            using (var stringReader = new StringReader(trimmed))
            using (var reader = XmlReader.Create(stringReader, readerSettings))
            {
                document = XDocument.Load(reader, LoadOptions.None);
            }

            var writerSettings = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "  ",
                NewLineChars = "\n",
                NewLineHandling = NewLineHandling.Replace,
                // Объявление допишем вручную: XmlWriter в StringBuilder поставил бы encoding="utf-16".
                OmitXmlDeclaration = true,
            };

            var builder = new StringBuilder(trimmed.Length + 256);
            using (var writer = XmlWriter.Create(builder, writerSettings))
            {
                document.Save(writer);
            }

            if (document.Declaration is not null)
            {
                builder.Insert(0, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            }

            formatted = builder.ToString();
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool LooksLikeJson(string body)
    {
        var index = 0;
        while (index < body.Length && char.IsWhiteSpace(body[index])) index++;
        return index < body.Length && body[index] is '{' or '[';
    }

    private static bool LooksLikeXml(string body)
    {
        var index = 0;
        while (index < body.Length && char.IsWhiteSpace(body[index])) index++;
        return index < body.Length && body[index] == '<';
    }
}
