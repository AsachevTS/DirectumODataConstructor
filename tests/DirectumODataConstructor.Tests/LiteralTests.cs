using System;
using System.Linq;
using Xunit;

namespace DirectumODataConstructor.Tests;

public class LiteralTests
{
    [Fact]
    public void Strokа_Ekraniruet_Odinarnuyu_Kavychku()
    {
        Assert.Equal("'Договор №1 ''Тест'''", ODataLiteral.StringValue("Договор №1 'Тест'"));
    }

    [Fact]
    public void Null_Stroka_Daet_Pustoy_Literal()
    {
        Assert.Equal("''", ODataLiteral.StringValue(null!));
    }

    [Fact]
    public void Bool_Literal_Nizhnim_Registrom()
    {
        Assert.Equal("true", ODataLiteral.BoolValue(true));
        Assert.Equal("false", ODataLiteral.BoolValue(false));
    }

    [Fact]
    public void Int64_Ne_Teryaet_Tochnost()
    {
        const string raw = "9223372036854775807";
        Assert.True(ODataLiteral.TryParseInput(raw, "Edm.Int64", out var literal, out var error));
        Assert.Null(error);
        Assert.Equal("9223372036854775807", literal);
        Assert.DoesNotContain(".0", literal);
    }

    [Fact]
    public void Int64_Vne_Diapazona_Daet_Oshibku()
    {
        Assert.False(ODataLiteral.TryParseInput("9223372036854775808", "Edm.Int64", out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("2020-01-10T12:00:00Z", "2020-01-10T12:00:00Z")]
    [InlineData("2020-01-10T12:00:00+03:00", "2020-01-10T12:00:00+03:00")]
    [InlineData("2020-01-10T12:00:00", "2020-01-10T12:00:00Z")]
    public void DataSoVremenem_Sohranyaet_Smeshchenie(string input, string expected)
    {
        Assert.True(ODataLiteral.TryParseInput(input, "Edm.DateTimeOffset", out var literal, out var error));
        Assert.Null(error);
        Assert.Equal(expected, literal);
    }

    [Fact]
    public void DataBezVremeni()
    {
        Assert.True(ODataLiteral.TryParseInput("2020-01-10", "Edm.Date", out var literal, out _));
        Assert.Equal("2020-01-10", literal);
    }

    [Fact]
    public void Data_V_Nevere_Format_Daet_Oshibku()
    {
        Assert.False(ODataLiteral.TryParseInput("10.01.2020", "Edm.Date", out _, out var error));
        Assert.Contains("ГГГГ", error);
    }

    [Fact]
    public void Decimal_Sohranyaet_Masshtab()
    {
        Assert.True(ODataLiteral.TryParseInput("100.50", "Edm.Decimal", out var literal, out _));
        Assert.Equal("100.50", literal);
    }

    [Fact]
    public void Decimal_S_Zapyatoy_Ponimaetsya_Kak_Razdelitel()
    {
        // Русская запятая — частая ошибка ввода; literal не должен получить запятую.
        Assert.True(ODataLiteral.TryParseInput("100,50", "Edm.Decimal", out var literal, out var error));
        Assert.Null(error);
        Assert.DoesNotContain(",", literal);
    }

    [Fact]
    public void Guid()
    {
        Assert.True(ODataLiteral.TryParseInput("{6F9619FF-8B86-D011-B42D-00C04FC964FF}", "Edm.Guid", out var literal, out _));
        Assert.Equal("6f9619ff-8b86-d011-b42d-00c04fc964ff", literal);
    }

    [Fact]
    public void Klyuch_Chisla_Bez_Kavychek_Stroki_V_Kavychekah()
    {
        Assert.Equal("79", ODataLiteral.KeyLiteral("79", "Edm.Int64"));
        Assert.Equal("'A-1'", ODataLiteral.KeyLiteral("A-1", "Edm.String"));
    }

    [Fact]
    public void Klyuch_Stroka_S_Kavychkoy_Ekraniruetsya_Dvazhdy()
    {
        Assert.Equal("'A''B'", ODataLiteral.KeyLiteral("A'B", "Edm.String"));
    }

    [Fact]
    public void Nedopustimyy_Klyuch_Daet_FormatException()
    {
        Assert.Throws<FormatException>(() => ODataLiteral.KeyLiteral("abc", "Edm.Int64"));
    }

    [Fact]
    public void Oshibka_Vvoda_Ne_Podstavlyaet_Nichego_V_Literal()
    {
        Assert.False(ODataLiteral.TryParseInput("", "Edm.Int32", out var literal, out var error));
        Assert.Equal(string.Empty, literal);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
