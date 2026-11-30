using DirectumODataConstructor.Core.Http;
using Xunit;

namespace DirectumODataConstructor.Tests;

public class ResponseFormatterTests
{
    private const string CompactJson = "{\"value\":[{\"Id\":1,\"Наименование\":\"Договор\"}]}";

    private const string CompactXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
        "<feed xmlns=\"http://www.w3.org/2005/Atom\"><entry><id>1</id></entry></feed>";

    [Fact]
    public void Json_razvorachivaetsya_s_otstupami()
    {
        var formatted = ResponseFormatter.Apply(CompactJson, ResponseFormat.Json);

        Assert.Contains("\n", formatted);
        Assert.Contains("  \"value\"", formatted);
        Assert.Contains("\"Id\": 1", formatted);
    }

    [Fact]
    public void Json_ne_ekraniruet_kirillicu()
    {
        var formatted = ResponseFormatter.Apply(CompactJson, ResponseFormat.Json);

        Assert.Contains("Договор", formatted);
        Assert.DoesNotContain("\\u04", formatted);
    }

    [Fact]
    public void Xml_razvorachivaetsya_s_otstupami_i_sohranyaet_obyavlenie()
    {
        var formatted = ResponseFormatter.Apply(CompactXml, ResponseFormat.Xml);

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", formatted);
        Assert.Contains("\n  <entry>", formatted);
        Assert.Contains("<id>1</id>", formatted);
    }

    [Fact]
    public void Kak_est_vozvrashchaet_tekst_bez_izmeneniy()
    {
        Assert.Equal(CompactJson, ResponseFormatter.Apply(CompactJson, ResponseFormat.Plain));
        Assert.Equal(CompactXml, ResponseFormatter.Apply(CompactXml, ResponseFormat.Plain));
    }

    [Fact]
    public void Avto_raspoznaet_json_i_xml()
    {
        Assert.Contains("\n  \"value\"", ResponseFormatter.Apply(CompactJson, ResponseFormat.Auto));
        Assert.Contains("\n  <entry>", ResponseFormatter.Apply(CompactXml, ResponseFormat.Auto));
    }

    [Fact]
    public void Avto_ostavlyaet_proizvolnyi_tekst_kak_est()
    {
        const string text = "просто текст, не JSON и не XML";

        Assert.Equal(text, ResponseFormatter.Apply(text, ResponseFormat.Auto));
    }

    [Fact]
    public void Obtrannyi_json_ne_daet_isklyucheniya()
    {
        // Сервер оборвал ответ на лимите размера — показываем как есть, но с пояснением.
        const string broken = "{\"value\":[{\"Id\":1";

        var formatted = ResponseFormatter.Apply(broken, ResponseFormat.Json);

        Assert.StartsWith(broken, formatted);
        Assert.Contains("не выполнен", formatted);
        Assert.False(ResponseFormatter.TryFormatJson(broken, out _));
    }

    [Fact]
    public void Pustoe_telo_daet_pustuyu_stroku()
    {
        Assert.Equal(string.Empty, ResponseFormatter.Apply(null, ResponseFormat.Json));
        Assert.Equal(string.Empty, ResponseFormatter.Apply(string.Empty, ResponseFormat.Auto));
    }
}
