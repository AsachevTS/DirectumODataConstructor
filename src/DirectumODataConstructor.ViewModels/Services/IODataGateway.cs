using System.Threading;
using System.Threading.Tasks;
using DirectumODataConstructor.Core.Http;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Url;

namespace DirectumODataConstructor.ViewModels.Services;

/// <summary>Итог загрузки метаданных. Ошибка передаётся объектом, а не исключением.</summary>
public sealed record MetadataLoadOutcome(
    MetadataModel? Model,
    ServiceAddress? Address,
    FailureInfo? Failure,
    TimeSpan Duration)
{
    public bool IsSuccess => Model is not null && Address is not null;
}

/// <summary>Итог выполнения GET-запроса.</summary>
public sealed record QueryExecutionOutcome(
    bool IsSuccess,
    FailureInfo? Failure,
    int? StatusCode,
    string StatusText,
    string Body,
    bool IsBinary,
    long BytesCounted,
    TimeSpan Duration)
{
    public bool HasBody => !string.IsNullOrEmpty(Body);
}

/// <summary>
/// Всё, что моделям представления нужно от сети. Интерфейс отдельный, чтобы
/// приложение можно было прогонять на заглушке без сервера Directum RX.
/// </summary>
public interface IODataGateway
{
    Task<MetadataLoadOutcome> LoadMetadataAsync(
        string metadataUrl,
        string? login,
        string? password,
        CancellationToken cancellationToken = default);

    Task<QueryExecutionOutcome> ExecuteAsync(
        string url,
        string? login,
        string? password,
        CancellationToken cancellationToken = default);
}

/// <summary>Реализация поверх основного HTTP-клиента ядра.</summary>
public sealed class CoreODataGateway : IODataGateway, IDisposable
{
    private readonly ODataHttpService _service;

    public CoreODataGateway(ODataHttpService? service = null) => _service = service ?? new ODataHttpService();

    public async Task<MetadataLoadOutcome> LoadMetadataAsync(
        string metadataUrl,
        string? login,
        string? password,
        CancellationToken cancellationToken = default)
    {
        var fetched = await _service.FetchMetadataAsync(metadataUrl, login, password, cancellationToken)
            .ConfigureAwait(false);

        if (!fetched.IsSuccess || string.IsNullOrWhiteSpace(fetched.Xml))
            return new MetadataLoadOutcome(null, null, fetched.Failure, fetched.Duration);

        try
        {
            var model = CsdlParser.Parse(fetched.Xml!);
            var address = ServiceAddress.Parse(metadataUrl);
            return new MetadataLoadOutcome(model, address, null, fetched.Duration);
        }
        catch (CsdlParseException ex)
        {
            return new MetadataLoadOutcome(null, null,
                new FailureInfo(FailureKind.InvalidMetadata, "Метаданные не разобраны", ex.Message),
                fetched.Duration);
        }
    }

    public async Task<QueryExecutionOutcome> ExecuteAsync(
        string url,
        string? login,
        string? password,
        CancellationToken cancellationToken = default)
    {
        var result = await _service.ExecuteAsync(url, login, password, cancellationToken).ConfigureAwait(false);

        return new QueryExecutionOutcome(
            result.IsSuccess,
            result.Failure,
            result.Response?.StatusCode,
            result.Response?.StatusText ?? string.Empty,
            result.Response?.Body ?? string.Empty,
            result.IsBinary,
            result.BytesCounted,
            result.Response?.Duration ?? TimeSpan.Zero);
    }

    public void Dispose() => _service.Dispose();
}
