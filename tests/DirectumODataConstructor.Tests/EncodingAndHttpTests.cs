using System;
using System.Linq;
using System.Text;
using DirectumODataConstructor.Core.Http;
using Xunit;

namespace DirectumODataConstructor.Tests;

public class UrlEncoderTests
{
    [Fact]
    public void Kavyчки_I_Zapyatye_Ne_Kodiruyutsya_V_Znachenii_Parametra()
    {
        // Уровни кодирования не смешиваются: ' и , остаются как есть.
        var encoded = UrlEncoder.QueryValue("Name eq 'Договор' and Id gt 5, 7");

        Assert.DoesNotContain("%27", encoded);   // апостроф остаётся апострофом
        Assert.DoesNotContain("%2C", encoded);   // запятая тоже
        Assert.Contains("'", encoded);
        Assert.Equal("Name%20eq%20'%D0%94%D0%BE%D0%B3%D0%BE%D0%B2%D0%BE%D1%80'%20and%20Id%20gt%205,%207", encoded);
    }

    [Fact]
    public void Kirillitsa_Kodiruetsya_UTF8()
    {
        var encoded = UrlEncoder.QueryValue("Договор");
        Assert.Equal("%D0%94%D0%BE%D0%B3%D0%BE%D0%B2%D0%BE%D1%80", encoded);
    }

    [Fact]
    public void Probel_Kodiruetsya_Kak_Pct20_A_Ne_Plyus()
    {
        Assert.Equal("a%20b", UrlEncoder.QueryValue("a b"));
    }

    [Fact]
    public void Simvol_Dollara_Ne_Kodiruetsya()
    {
        Assert.Equal("$select", UrlEncoder.QueryValue("$select"));
    }

    [Fact]
    public void Ampersand_V_Znanii_Parametra_Kodiruetsya()
    {
        // Иначе & разорвал бы строку параметров.
        Assert.Equal("%26", UrlEncoder.QueryValue("&"));
    }

    [Fact]
    public void Polnyy_URL_Filtra_Razbiraemy_I_Soderzhit_Kirillitsu()
    {
        var spec = Sample.NewSpec();
        spec.Top = 1;
        spec.Filter = new BinaryOperatorNode("eq",
            new PropertyNode("Name", "Edm.String"),
            new LiteralNode(ODataLiteral.StringValue("Договор №1"), "Edm.String"),
            "Edm.Boolean");

        var result = UrlBuilder.Build(Sample.Address, spec, Sample.Model);

        Assert.True(Uri.TryCreate(result.Url, UriKind.Absolute, out var uri));
        var query = uri!.Query;
        Assert.Contains("%D0%94", query);
        Assert.Contains("$filter=", query);
        Assert.DoesNotContain(" ", result.Url);
        Assert.Contains("'Договор", Uri.UnescapeDataString(query));
    }

    [Fact]
    public void Klyuch_Stroka_V_Puti_Kodiruetsya_Po_Segmentam()
    {
        var encoded = UrlEncoder.ODataPathSegment("A B/C");
        Assert.DoesNotContain(" ", encoded);
        Assert.Contains("%20", encoded);
    }
}

public class ResponseTests
{
    [Fact]
    public void Schetchik_I_Dlina_Massiva_Razlichayutsya()
    {
        var json = "{\"@odata.context\":\"...\",\"@odata.count\":4321,\"value\":[{\"Id\":1},{\"Id\":2}]}";
        var inspection = JsonInspection.Inspect(json, "https://server.example/odata/ISimpleDocuments");

        Assert.True(inspection.IsValid);
        Assert.Equal(4321, inspection.ODataCount);
        Assert.Equal(2, inspection.ValueItemCount);
        Assert.False(inspection.IsSingleEntity);
    }

    [Fact]
    public void Odinochnaya_Sushchnost_Bez_Value()
    {
        var inspection = JsonInspection.Inspect("{\"Id\":79,\"Name\":\"Договор\"}",
            "https://server.example/odata/ISimpleDocuments(79)");

        Assert.True(inspection.IsSingleEntity);
        Assert.Null(inspection.ValueItemCount);
        Assert.Null(inspection.ODataCount);
    }

    [Fact]
    public void Ssylka_Prodolzheniya_Na_Drugoy_Host_Otmechaetsya()
    {
        var json = "{\"value\":[],\"@odata.nextLink\":\"https://evil.example/odata/ISimpleDocuments?$skiptoken=1\"}";
        var inspection = JsonInspection.Inspect(json, "https://server.example/odata/ISimpleDocuments");

        Assert.NotNull(inspection.NextLink);
        Assert.True(inspection.NextLinkIsForeign);
    }

    [Fact]
    public void Ssylka_Prodolzheniya_Togo_Zhe_Hosta_Ne_Chuzhaya()
    {
        var json = "{\"value\":[],\"@odata.nextLink\":\"https://server.example/odata/ISimpleDocuments?$skiptoken=1\"}";
        var inspection = JsonInspection.Inspect(json, "https://server.example/odata/ISimpleDocuments");

        Assert.False(inspection.NextLinkIsForeign);
    }

    [Fact]
    public void Bityy_JSON_Ne_Brosaet_Isklyuchenie()
    {
        var inspection = JsonInspection.Inspect("{\"value\": [", "https://server.example/odata");

        Assert.True(inspection.IsJson);
        Assert.False(inspection.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(inspection.Error));
    }

    [Fact]
    public void Pustoy_Otvет()
    {
        var inspection = JsonInspection.Inspect(string.Empty);
        Assert.False(inspection.IsJson);
        Assert.False(inspection.IsValid);
    }

    [Fact]
    public void Massiv_Bez_Obektnoy_Obertki()
    {
        var inspection = JsonInspection.Inspect("[{\"Id\":1},{\"Id\":2},{\"Id\":3}]", "https://server.example/odata/X");
        Assert.True(inspection.IsValid);
        Assert.Equal(3, inspection.ValueItemCount);
        Assert.True(inspection.HasValueArray);
    }

    [Fact]
    public void Formatirovannyy_Vyvod_Ne_Teryaet_Kirillitsu()
    {
        var inspection = JsonInspection.Inspect("{\"Name\":\"Договор\"}", "https://server.example/odata/X");
        Assert.Contains("Договор", inspection.Pretty);
    }
}

public class HttpAuthTests
{
    [Fact]
    public void Bez_Uchetnyh_Dannyh_Zagolovok_Ne_Stavitsya()
    {
        Assert.Null(ResponseReader.BuildAuthorization(null, null));
        Assert.Null(ResponseReader.BuildAuthorization("", ""));
    }

    [Fact]
    public void Basic_Formiruetsya_Iz_Logina_I_Parolya()
    {
        var header = ResponseReader.BuildAuthorization("user", "p@ss:word");

        Assert.NotNull(header);
        Assert.Equal("Basic", header!.Scheme);
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter!));
        Assert.Equal("user:p@ss:word", decoded);
    }

    [Fact]
    public void Klassifikator_Oshibok_Daet_Ponyatnyy_Tekst()
    {
        var unauthorized = HttpErrorClassifier.FromStatus(401, "");
        Assert.Equal(401, unauthorized.StatusCode);
        Assert.Equal(FailureKind.Unauthorized, unauthorized.Kind);
        Assert.False(string.IsNullOrWhiteSpace(unauthorized.Detail));

        var notFound = HttpErrorClassifier.FromStatus(404, "");
        Assert.Equal(404, notFound.StatusCode);
        Assert.Equal(FailureKind.HttpError, notFound.Kind);

        var server = HttpErrorClassifier.FromStatus(500, "stack trace");
        Assert.Equal(FailureKind.HttpError, server.Kind);
        // Тело ошибки сервера не выводится как есть — только в Detail, без разметки.
        Assert.DoesNotContain("<html", server.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Oshibka_Seti_Daet_Ponyatnuyu_Prichinu()
    {
        var failure = HttpErrorClassifier.Classify(new System.Net.Http.HttpRequestException("no such host"));

        Assert.False(string.IsNullOrWhiteSpace(failure.Title));
        Assert.False(string.IsNullOrWhiteSpace(failure.Detail));
    }
}
