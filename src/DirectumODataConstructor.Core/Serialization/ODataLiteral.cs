using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DirectumODataConstructor.Core.Serialization;

/// <summary>
/// Сериализация литералов OData v4 и обратный разбор пользовательского ввода.
/// Здесь формируется синтаксис OData; URL-кодирование выполняется отдельно (UrlEncoder).
/// </summary>
public static class ODataLiteral
{
    private static readonly Regex GuidRegex = new(
        @"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>ISO 8601: только такой ввод принимается. «10.01.2020» — уже неоднозначно.</summary>
    private static readonly Regex IsoDateTimeRegex = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d{1,7})?)?(Z|[+-]\d{2}:\d{2})?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex IsoDateRegex = new(
        @"^\d{4}-\d{2}-\d{2}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex IsoTimeRegex = new(
        @"^\d{2}:\d{2}(:\d{2}(\.\d{1,7})?)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Строка: одинарные кавычки, внутренний апостроф удваивается.</summary>
    public static string StringValue(string value) => "'" + (value ?? string.Empty).Replace("'", "''") + "'";

    /// <summary>Число без локальной запятой и разделителей групп.</summary>
    public static string IntegerValue(long value) => value.ToString(CultureInfo.InvariantCulture);

    public static string DecimalValue(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    public static string DoubleValue(double value) =>
        value.ToString("R", CultureInfo.InvariantCulture);

    public static string BoolValue(bool value) => value ? "true" : "false";

    /// <summary>DateTimeOffset с явным смещением. Момент времени не сдвигается.</summary>
    public static string TimestampValue(DateTimeOffset value)
    {
        var text = value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
        return value.Offset == TimeSpan.Zero
            ? text + "Z"
            : text + value.ToString("zzz", CultureInfo.InvariantCulture);
    }

    /// <summary>Дата без времени.</summary>
    public static string DateValue(DateOnly value) =>
        value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string TimeValue(TimeOnly value) =>
        value.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);

    public static string GuidValue(Guid value) => value.ToString("D");

    /// <summary>Литерал для значения ключа в пути: числа и GUID без кавычек, строки — в кавычках.</summary>
    public static string KeyLiteral(string rawValue, string edmType)
    {
        rawValue = (rawValue ?? string.Empty).Trim();

        if (edmType is "Edm.Int16" or "Edm.Int32" or "Edm.Int64" or "Edm.Byte" or "Edm.SByte")
        {
            if (!long.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l))
                throw new FormatException($"Значение ключа «{rawValue}» не является целым числом.");
            return IntegerValue(l);
        }

        if (edmType is "Edm.Decimal" or "Edm.Double" or "Edm.Single")
        {
            if (!decimal.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                throw new FormatException($"Значение ключа «{rawValue}» не является числом.");
            return DecimalValue(d);
        }

        if (edmType == "Edm.Guid")
        {
            if (!GuidRegex.IsMatch(rawValue))
                throw new FormatException($"Значение «{rawValue}» не соответствует формату GUID.");
            return GuidValue(System.Guid.Parse(rawValue));
        }

        if (edmType == "Edm.Boolean")
        {
            if (!bool.TryParse(rawValue, out var b))
                throw new FormatException($"Значение «{rawValue}» не является true/false.");
            return BoolValue(b);
        }

        return StringValue(rawValue);
    }

    /// <summary>
    /// Разбирает ввод пользователя в литерал по EDM-типу свойства.
    /// Возвращает false и текст ошибки, если ввод не соответствует типу.
    /// </summary>
    public static bool TryParseInput(string input, string edmType, out string literal, out string? error)
    {
        literal = string.Empty;
        error = null;
        input ??= string.Empty;

        switch (edmType)
        {
            case "Edm.String":
                literal = StringValue(input);
                return true;

            case "Edm.Int16":
            case "Edm.Int32":
            case "Edm.Int64":
            case "Edm.Byte":
            case "Edm.SByte":
                // Int64 без потери точности: только long, без double.
                if (!long.TryParse(input.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l))
                {
                    error = "Введите целое число без пробелов, разделителей групп и запятой.";
                    return false;
                }
                literal = IntegerValue(l);
                return true;

            case "Edm.Decimal":
            case "Edm.Double":
            case "Edm.Single":
                if (!decimal.TryParse(NormalizeDecimal(input), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                {
                    error = "Введите число с точкой в качестве разделителя дробной части.";
                    return false;
                }
                literal = edmType == "Edm.Decimal" ? DecimalValue(d) : DoubleValue((double)d);
                return true;

            case "Edm.Boolean":
                if (!bool.TryParse(input.Trim(), out var b))
                {
                    error = "Допустимые значения: true или false.";
                    return false;
                }
                literal = BoolValue(b);
                return true;

            case "Edm.Guid":
                if (!System.Guid.TryParse(input.Trim(), out var parsedGuid))
                {
                    error = "Введите GUID в формате 00000000-0000-0000-0000-000000000000.";
                    return false;
                }
                literal = GuidValue(parsedGuid);
                return true;

            case "Edm.DateTimeOffset":
                // None, а не AdjustToUniversal: смещение из строки должно сохраниться.
                if (!IsoDateTimeRegex.IsMatch(input.Trim()) ||
                    !DateTimeOffset.TryParse(input.Trim(), CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var dto))
                {
                    error = "Введите дату и время, например 2020-01-10T12:00:00Z.";
                    return false;
                }

                // Смещение указано времени — оставляем как есть.
                // Смещения нет — время считается UTC, настенные часы не пересчитываются.
                literal = HasExplicitOffset(input)
                    ? TimestampValue(dto)
                    : TimestampValue(new DateTimeOffset(DateTime.SpecifyKind(dto.DateTime, DateTimeKind.Unspecified), TimeSpan.Zero));
                return true;

            case "Edm.Date":
                if (!IsoDateRegex.IsMatch(input.Trim()) ||
                    !DateOnly.TryParseExact(input.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date))
                {
                    error = "Введите дату в формате ГГГГ-ММ-ДД.";
                    return false;
                }
                literal = DateValue(date);
                return true;

            default:
                literal = StringValue(input);
                return true;
        }
    }

    /// <summary>
    /// Русская запятая как разделитель дробной части. Заменяется только при отсутствии точки,
    /// чтобы «1,234.56» не превратилось в мусор.
    /// </summary>
    private static string NormalizeDecimal(string input)
    {
        var text = input.Trim().Replace("\u00A0", string.Empty).Replace(" ", string.Empty);
        return text.Contains(',') && !text.Contains('.') ? text.Replace(',', '.') : text;
    }

    private static bool HasExplicitOffset(string input)
    {
        var s = input.Trim();
        if (s.EndsWith("Z", StringComparison.OrdinalIgnoreCase)) return true;
        var tIndex = s.IndexOf('T');
        var tail = tIndex >= 0 ? s[tIndex..] : s;
        return tail.Contains('+') || tail.LastIndexOf('-') > 0;
    }

    /// <summary>Экранирование только для OData: кавычки. Используется в строках $filter.</summary>
    public static string EscapeForDisplay(string value) => (value ?? string.Empty).Replace("'", "''");
}
