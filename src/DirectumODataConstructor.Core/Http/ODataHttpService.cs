using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace DirectumODataConstructor.Core.Http;

public sealed class MetadataFetchResult
{
    public string? Xml { get; init; }
    public FailureInfo? Failure { get; init; }
    public int? StatusCode { get; init; }
    public TimeSpan Duration { get; init; }
    public bool Truncated { get; init; }
    public bool IsSuccess => Failure is null || !Failure.IsFailure;
}

public sealed class QueryExecutionResult
{
    public string Url { get; init; } = string.Empty;
    public ResponseReadResult? Response { get; init; }
    public JsonInspection? Json { get; init; }
    public FailureInfo? Failure { get; init; }
    public bool IsSuccess { get; init; }

    /// <summary>Ответ бинарный (не JSON): показываем размер, но не содержимое.</summary>
    public bool IsBinary { get; init; }
    public long BytesCounted { get; init; }
    public string? RequestContentType { get; init; }
}

/// <summary>
/// HTTP-клиент подключения. Учётные данные живут только на время запроса
/// и не попадают ни в URL, ни в копируемые заголовки, ни на диск.
/// </summary>
public sealed class ODataHttpService : IDisposable
{
    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    public ODataHttpService(TimeSpan? timeout = null, HttpMessageHandler? handler = null)
    {
        handler ??= new HttpClientHandler
        {
            // Сертификат проверяется штатными средствами ОС: отключения проверки нет.
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate,
        };

        _client = new HttpClient(handler, disposeHandler: true);
        _client.Timeout = timeout ?? TimeSpan.FromSeconds(60);
        _ownsClient = true;
    }

    public ODataHttpService(HttpClient client)
    {
        _client = client;
        _ownsClient = false;
    }

    public async Task<MetadataFetchResult> FetchMetadataAsync(
        string metadataUrl,
        string? login,
        string? password,
        CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;

        if (!Uri.TryCreate(metadataUrl, UriKind.Absolute, out var uri))
        {
            return new MetadataFetchResult
            {
                Failure = new FailureInfo(FailureKind.InvalidUrl, "Некорректный адрес",
                    "Адрес $metadata не является абсолютным URL."),
            };
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !string.IsNullOrEmpty(login))
        {
            return new MetadataFetchResult
            {
                Failure = new FailureInfo(FailureKind.InvalidUrl, "Basic поверх HTTP заблокирован",
                    "Передача пароля по незащищённому HTTP запрещена. Используйте HTTPS."),
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/xml"));

        var authorization = ResponseReader.BuildAuthorization(login, password);
        if (authorization is not null) request.Headers.Authorization = authorization;

        try
        {
            using var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            var duration = DateTime.UtcNow - started;
            var read = await ResponseReader.ReadAsync(response, duration, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (!read.IsSuccess)
            {
                return new MetadataFetchResult
                {
                    StatusCode = read.StatusCode,
                    Duration = read.Duration,
                    Failure = HttpErrorClassifier.FromStatus(read.StatusCode, read.Body),
                };
            }

            if (read.Truncated)
            {
                return new MetadataFetchResult
                {
                    StatusCode = read.StatusCode,
                    Duration = read.Duration,
                    Truncated = true,
                    Failure = new FailureInfo(FailureKind.InvalidMetadata, "Метаданные слишком велики",
                        "Документ метаданных превысил предел чтения и был прочитан не полностью."),
                };
            }

            return new MetadataFetchResult
            {
                Xml = read.Body,
                StatusCode = read.StatusCode,
                Duration = read.Duration,
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new MetadataFetchResult
            {
                Failure = new FailureInfo(FailureKind.Cancelled, "Запрос отменён", "Операция отменена пользователем."),
            };
        }
        catch (TaskCanceledException)
        {
            return new MetadataFetchResult
            {
                Failure = new FailureInfo(FailureKind.Timeout, "Превышено время ожидания",
                    "Сервер не ответил за отведённое время."),
            };
        }
        catch (Exception ex)
        {
            return new MetadataFetchResult { Failure = HttpErrorClassifier.Classify(ex) };
        }
    }

    /// <summary>
    /// Тестовое выполнение запроса. URL отправляется ровно в том виде, в каком построен:
    /// ни $top, ни прочие параметры не добавляются и не изменяются.
    /// </summary>
    public async Task<QueryExecutionResult> ExecuteAsync(
        string url,
        string? login,
        string? password,
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return new QueryExecutionResult
            {
                Url = url,
                Failure = new FailureInfo(FailureKind.InvalidUrl, "Некорректный адрес", "URL не является абсолютным."),
            };
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !string.IsNullOrEmpty(login))
        {
            return new QueryExecutionResult
            {
                Url = url,
                Failure = new FailureInfo(FailureKind.InvalidUrl, "Basic поверх HTTP заблокирован",
                    "Передача пароля по незащищённому HTTP запрещена. Используйте HTTPS."),
            };
        }

        var started = DateTime.UtcNow;

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream", 0.9));

        var authorization = ResponseReader.BuildAuthorization(login, password);
        if (authorization is not null) request.Headers.Authorization = authorization;

        try
        {
            using var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            var duration = DateTime.UtcNow - started;
            var read = await ResponseReader.ReadAsync(response, duration, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (!read.IsSuccess)
            {
                return new QueryExecutionResult
                {
                    Url = url,
                    Response = read,
                    Failure = HttpErrorClassifier.FromStatus(read.StatusCode, read.Body),
                };
            }

            var isJson = read.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;
            if (!isJson && read.Body.Length > 0)
            {
                var trimmed = read.Body.TrimStart();
                isJson = trimmed.StartsWith("{", StringComparison.Ordinal) ||
                         trimmed.StartsWith("[", StringComparison.Ordinal);
            }

            if (!isJson)
            {
                return new QueryExecutionResult
                {
                    Url = url,
                    Response = read,
                    IsBinary = true,
                    BytesCounted = read.BytesRead,
                    IsSuccess = true,
                };
            }

            return new QueryExecutionResult
            {
                Url = url,
                Response = read,
                Json = JsonInspection.Inspect(read.Body, url),
                IsSuccess = true,
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new QueryExecutionResult
            {
                Url = url,
                Failure = new FailureInfo(FailureKind.Cancelled, "Запрос отменён", "Операция отменена пользователем."),
            };
        }
        catch (TaskCanceledException)
        {
            return new QueryExecutionResult
            {
                Url = url,
                Failure = new FailureInfo(FailureKind.Timeout, "Превышено время ожидания",
                    "Сервер не ответил за отведённое время."),
            };
        }
        catch (Exception ex)
        {
            return new QueryExecutionResult { Url = url, Failure = HttpErrorClassifier.Classify(ex) };
        }
    }

    public void Dispose()
    {
        if (_ownsClient) _client.Dispose();
    }
}
