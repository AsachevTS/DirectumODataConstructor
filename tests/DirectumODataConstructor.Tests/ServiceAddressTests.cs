using System;
using Xunit;

namespace DirectumODataConstructor.Tests;

public class ServiceAddressTests
{
    [Fact]
    public void BaseUrl_Eto_Ahres_Servisa_Bez_Metadata()
    {
        var address = ServiceAddress.Parse("https://server.example/Integration/odata/$metadata");
        Assert.Equal("https://server.example/Integration/odata/", address.BaseUrl);
    }

    [Theory]
    [InlineData("https://server.example/Integration/odata/$metadata")]
    [InlineData("https://server.example/Integration/odata/$metadata/")]
    [InlineData("https://server.example/Integration/odata/$METADATA")]
    [InlineData("https://server.example/Integration/OData/$metadata")]
    public void Registr_I_Zavershayushchiy_Slesh_Ne_Vliyayut_Na_Bazovyy_Adres(string input)
    {
        Assert.True(ServiceAddress.TryParse(input, out var address, out var error), error);
        Assert.EndsWith("/odata/", address!.BaseUrl, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("/", address.BaseUrl);
    }

    [Fact]
    public void Adres_Metadata_Sohranyaetsya_Kak_Vveden()
    {
        const string input = "https://Server.Example/Integration/odata/$metadata";
        var address = ServiceAddress.Parse(input);
        Assert.Equal(input, address.MetadataUrl);
    }

    [Fact]
    public void Put_Sohranyaet_Registr_I_Ne_Podstavlyaet_Integration_Odata()
    {
        var address = ServiceAddress.Parse("https://server.example/custom/path/$metadata");
        Assert.Equal("https://server.example/custom/path/", address.BaseUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("server.example/Integration/odata/$metadata")]
    [InlineData("ftp://server.example/$metadata")]
    [InlineData("file:///c:/odata/$metadata")]
    public void Nekorrektnyye_Adresa_Otklonyayutsya(string input)
    {
        Assert.False(ServiceAddress.TryParse(input, out var address, out var error));
        Assert.Null(address);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Uchetnyye_Dannyye_V_URL_Zapreshcheny()
    {
        Assert.False(ServiceAddress.TryParse("https://user:pass@server.example/odata/$metadata", out _, out var error));
        Assert.Contains("отдельн", error);
    }

    [Fact]
    public void Bez_Metadata_V_Kontse_Adres_Otklonyaetsya()
    {
        Assert.False(ServiceAddress.TryParse("https://server.example/Integration/odata", out _, out var error));
        Assert.Contains("$metadata", error);
    }

    [Fact]
    public void Query_Parametry_V_Adrese_Metadata_Zapreshcheny()
    {
        Assert.False(ServiceAddress.TryParse("https://server.example/odata/$metadata?x=1", out _, out var error));
        Assert.Contains("query", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Port_Sohranyaetsya()
    {
        var address = ServiceAddress.Parse("https://server.example:8443/odata/$metadata");
        Assert.Contains(":8443", address.BaseUrl);
    }
}
