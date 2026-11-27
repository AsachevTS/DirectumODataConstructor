using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;

namespace DirectumODataConstructor.Core.Http;

public enum FailureKind
{
    None = 0,
    Unreachable,
    Timeout,
    Tls,
    Unauthorized,
    Forbidden,
    HttpError,
    InvalidMetadata,
    InvalidUrl,
    Cancelled,
    Unknown,
}

public sealed record FailureInfo(FailureKind Kind, string Title, string Detail, int? StatusCode = null)
{
    public bool IsFailure => Kind != FailureKind.None;
}

/// <summary>Различает недоступность сервера, тайм-аут, TLS, 401/403 и прочие HTTP-ошибки.</summary>
public static class HttpErrorClassifier
{
    public static FailureInfo Classify(Exception exception)
    {
        switch (exception)
        {
            case OperationCanceledException:
                return new FailureInfo(FailureKind.Timeout, "Превышено время ожидания",
                    "Сервер не ответил за отведённое время. Проверьте доступность адреса и повторите попытку.");

            case AuthenticationException auth:
                return new FailureInfo(FailureKind.Tls, "Ошибка TLS",
                    "Не удалось установить защищённое соединение: " + auth.Message +
                    " Проверьте сертификат сервера — он проверяется штатными средствами ОС.");

            case HttpRequestException http:
            {
                var inner = http.InnerException;
                while (inner is not null)
                {
                    if (inner is AuthenticationException)
                    {
                        return new FailureInfo(FailureKind.Tls, "Ошибка TLS",
                            "Сертификат сервера не прошёл проверку: " + inner.Message);
                    }
                    inner = inner.InnerException;
                }

                if (http.StatusCode.HasValue)
                {
                    return FromStatus((int)http.StatusCode.Value, http.Message);
                }

                var text = http.Message ?? string.Empty;
                if (text.Contains("certificate", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("SSL", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("TLS", StringComparison.OrdinalIgnoreCase))
                {
                    return new FailureInfo(FailureKind.Tls, "Ошибка TLS", text);
                }

                return new FailureInfo(FailureKind.Unreachable, "Сервер недоступен",
                    "Не удалось подключиться: " + text);
            }

            case IOException io:
                return new FailureInfo(FailureKind.Unreachable, "Ошибка сети",
                    "Соединение прервано: " + io.Message);

            default:
                return new FailureInfo(FailureKind.Unknown, "Неизвестная ошибка", exception.Message);
        }
    }

    public static FailureInfo FromStatus(int statusCode, string? body = null)
    {
        var detail = string.IsNullOrWhiteSpace(body) ? string.Empty : " " + Trim(body!);

        return statusCode switch
        {
            401 => new FailureInfo(FailureKind.Unauthorized, "Требуется аутентификация (HTTP 401)",
                "Сервер отклонил учётные данные. Проверьте логин и пароль." + detail, 401),
            403 => new FailureInfo(FailureKind.Forbidden, "Доступ запрещён (HTTP 403)",
                "Учётная запись не имеет прав на эту операцию." + detail, 403),
            _ => new FailureInfo(FailureKind.HttpError, $"Ошибка сервера (HTTP {statusCode})",
                "Сервер вернул код " + statusCode + "." + detail, statusCode),
        };
    }

    private static string Trim(string text) =>
        text.Length <= 500 ? text.Trim() : text[..500].Trim() + "…";
}
