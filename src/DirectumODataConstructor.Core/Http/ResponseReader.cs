using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DirectumODataConstructor.Core.Http;

public sealed class ResponseReadResult
{
    public int StatusCode { get; init; }
    public string StatusText { get; init; } = string.Empty;
    public string? ContentType { get; init; }
    public string Body { get; init; } = string.Empty;
    public long BytesRead { get; init; }
    public long? ContentLength { get; init; }

    /// <summary>Ответ прочитан не полностью: достигнут предел объёма.</summary>
    public bool Truncated { get; init; }

    public TimeSpan Duration { get; init; }
    public bool IsSuccess => StatusCode is >= 200 and < 300;
}

/// <summary>
/// Потоковое чтение ответа с жёстким пределом объёма.
/// При усечении это явно сообщается: неполный JSON не выдаётся за полный результат.
/// </summary>
public static class ResponseReader
{
    public const int DefaultMaxBytes = 8 * 1024 * 1024;
    private const int BufferSize = 16 * 1024;

    public static async Task<ResponseReadResult> ReadAsync(
        HttpResponseMessage response,
        TimeSpan duration,
        int maxBytes = DefaultMaxBytes,
        CancellationToken cancellationToken = default)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

        var buffer = new byte[BufferSize];
        var builder = new StringBuilder();
        long total = 0;
        var truncated = false;

        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read <= 0) break;

            if (total + read > maxBytes)
            {
                var allowed = (int)Math.Max(0, maxBytes - total);
                if (allowed > 0)
                {
                    builder.Append(Decode(buffer, allowed));
                    total += allowed;
                }
                truncated = true;
                break;
            }

            builder.Append(Decode(buffer, read));
            total += read;
        }

        return new ResponseReadResult
        {
            StatusCode = (int)response.StatusCode,
            StatusText = response.ReasonPhrase ?? response.StatusCode.ToString(),
            ContentType = response.Content.Headers.ContentType?.ToString(),
            Body = builder.ToString(),
            BytesRead = total,
            ContentLength = response.Content.Headers.ContentLength,
            Truncated = truncated,
            Duration = duration,
        };
    }

    private static string Decode(byte[] buffer, int count)
    {
        // Ответы OData — UTF-8; декодер без BOM-эвристик, чтобы не портить края чанков.
        return Encoding.UTF8.GetString(buffer, 0, count);
    }

    /// <summary>
    /// Заголовок Authorization: схема, пробел, значение.
    /// Без логина и пароля заголовок не формируется.
    /// </summary>
    public static AuthenticationHeaderValue? BuildAuthorization(string? login, string? password)
    {
        if (string.IsNullOrEmpty(login) && string.IsNullOrEmpty(password))
            return null;

        // Если задан только один из параметров — это неполные учётные данные.
        if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            return null;

        var raw = Convert.ToBase64String(Encoding.UTF8.GetBytes(login + ":" + password));
        return new AuthenticationHeaderValue("Basic", raw);
    }
}
