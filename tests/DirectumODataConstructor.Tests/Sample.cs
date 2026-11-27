using System;
using System.IO;

namespace DirectumODataConstructor.Tests;

internal static class Sample
{
    private static string? _cached;

    /// <summary>Реалистичный фрагмент CSDL Directum RX (см. Samples/DirectumSample.csdl.xml).</summary>
    public static string Csdl => _cached ??= File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "DirectumSample.csdl.xml"));

    public static MetadataModel Model { get; } = CsdlParser.Parse(Csdl);

    public const string MetadataUrl = "https://server.example/Integration/odata/$metadata";

    public static ServiceAddress Address => ServiceAddress.Parse(MetadataUrl);

    public static QuerySpec NewSpec(string set = "ISimpleDocuments") => new() { EntitySetName = set };
}
