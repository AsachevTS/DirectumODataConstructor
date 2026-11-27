using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DirectumODataConstructor.Core.Http;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Url;

namespace DirectumODataConstructor.ViewModels.Tests;

/// <summary>Заглушка шлюза: сервер Directum RX в тестах не нужен.</summary>
public sealed class FakeGateway : IODataGateway
{
    public const string MetadataUrl = "https://server.example/Integration/odata/$metadata";

    public MetadataModel? Model { get; set; }
    public ServiceAddress? Address { get; set; }
    public FailureInfo? LoadFailure { get; set; }
    public QueryExecutionOutcome? Execution { get; set; }

    public string? LastExecutedUrl { get; private set; }
    public string? LastLogin { get; private set; }
    public string? LastPassword { get; private set; }

    public static string SampleXml =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "DirectumSample.csdl.xml"));

    public static FakeGateway WithSampleModel()
    {
        var xml = SampleXml;
        return new FakeGateway
        {
            Model = CsdlParser.Parse(xml),
            Address = ServiceAddress.Parse(MetadataUrl),
            Execution = new QueryExecutionOutcome(true, null, 200, "OK",
                "{\"value\":[{\"Id\":1}]}", IsBinary: false, BytesCounted: 18, Duration: TimeSpan.FromMilliseconds(12)),
        };
    }

    public Task<MetadataLoadOutcome> LoadMetadataAsync(
        string metadataUrl, string? login, string? password, CancellationToken cancellationToken = default)
    {
        if (LoadFailure is not null)
            return Task.FromResult(new MetadataLoadOutcome(null, null, LoadFailure, TimeSpan.Zero));

        return Task.FromResult(new MetadataLoadOutcome(Model, Address, null, TimeSpan.FromMilliseconds(5)));
    }

    public Task<QueryExecutionOutcome> ExecuteAsync(
        string url, string? login, string? password, CancellationToken cancellationToken = default)
    {
        LastExecutedUrl = url;
        LastLogin = login;
        LastPassword = password;

        return Task.FromResult(Execution ?? new QueryExecutionOutcome(
            false, new FailureInfo(FailureKind.Unreachable, "Нет связи", "Сервер недоступен"),
            null, string.Empty, string.Empty, false, 0, TimeSpan.Zero));
    }
}
