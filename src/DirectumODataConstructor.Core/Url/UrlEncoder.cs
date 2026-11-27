using System;
using System.Text;

namespace DirectumODataConstructor.Core.Url;

/// <summary>
/// Два независимых уровня кодирования:
/// 1) OData-экранирование (кавычки в литералах) — при построении выражений;
/// 2) URL-кодирование компонентов — здесь.
/// Смешивать нельзя: иначе кавычки и запятые уйдут в %27 / %2C и запрос сломается.
/// </summary>
public static class UrlEncoder
{
    private const string Unreserved =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~";

    // sub-delims + ":" + "@" + "/" — допустимы в значении query-параметра по RFC 3986.
    // «=» входит в sub-delims и допустим в query, поэтому вложенные выражения
    // вида $expand=A($expand=B) остаются читаемыми и не превращаются в %3D.
    private const string QuerySafeExtra = "$',()*/:@!,=";

    private static bool IsUnreserved(char c) => Unreserved.IndexOf(c) >= 0;

    /// <summary>Кодирование значения query-параметра: OData-выражение уже построено.</summary>
    public static string QueryValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        var sb = new StringBuilder(value.Length + 16);
        foreach (var ch in value)
        {
            if (IsUnreserved(ch) || QuerySafeExtra.IndexOf(ch) >= 0) sb.Append(ch);
            else AppendPercentEncoded(sb, ch);
        }
        return sb.ToString();
    }

    /// <summary>Кодирование сегмента пути: пробел и служебные символы кодируются.</summary>
    public static string PathSegment(string segment)
    {
        if (string.IsNullOrEmpty(segment)) return string.Empty;

        var sb = new StringBuilder(segment.Length + 16);
        foreach (var ch in segment)
        {
            if (IsUnreserved(ch)) sb.Append(ch);
            else AppendPercentEncoded(sb, ch);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Кодирование сегмента с сохранением структурных символов OData-пути:
    /// скобки, запятая, «=», апостроф и «$» — часть синтаксиса, а не данных.
    /// </summary>
    public static string ODataPathSegment(string segment)
    {
        if (string.IsNullOrEmpty(segment)) return string.Empty;

        var sb = new StringBuilder(segment.Length + 16);
        foreach (var ch in segment)
        {
            if (IsUnreserved(ch) || ch is '(' or ')' or ',' or '=' or '\'' or '$' or '/')
                sb.Append(ch);
            else
                AppendPercentEncoded(sb, ch);
        }
        return sb.ToString();
    }

    private static void AppendPercentEncoded(StringBuilder sb, char ch)
    {
        foreach (var b in Encoding.UTF8.GetBytes(ch.ToString()))
            sb.Append('%').Append(b.ToString("X2"));
    }
}
