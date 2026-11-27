using System;
using System.Linq;
using Xunit;

namespace DirectumODataConstructor.Tests;

public class UrlBuilderTests
{
    private static BuiltRequest Build(Action<QuerySpec> configure, string set = "ISimpleDocuments")
    {
        var spec = Sample.NewSpec(set);
        configure(spec);
        return UrlBuilder.Build(Sample.Address, spec, Sample.Model);
    }

    [Fact]
    public void Prostaya_Vyborka_S_Select()
    {
        var result = Build(s =>
        {
            s.Select.AddRange(new[] { "Id", "Name", "Created" });
        });

        Assert.True(result.IsValid);
        Assert.Equal("/ISimpleDocuments?$select=Id,Name,Created", result.RelativePath);
        Assert.Equal("https://server.example/Integration/odata/ISimpleDocuments?$select=Id,Name,Created", result.Url);
    }

    [Fact]
    public void Raskrytiye_Odnogo_Urovnya()
    {
        var result = Build(s => s.Expand.AddRange(ExpandNode.FromPaths(new[] { "Author", "DocumentKind" })));

        Assert.Equal("/ISimpleDocuments?$expand=Author,DocumentKind", result.RelativePath);
    }

    [Fact]
    public void Vlozhennoye_Raskrytiye_Skleivaetsya_V_Skobki()
    {
        var result = Build(s => s.Expand.AddRange(
            ExpandNode.FromPaths(new[] { "LeadingDocument", "LeadingDocument/Author" })), "ISupAgreements");

        Assert.Equal("/ISupAgreements?$expand=LeadingDocument($expand=Author)", result.RelativePath);
    }

    [Fact]
    public void Kollektsiya_S_Vlozhennym_Raskrytiyem()
    {
        var result = Build(s => s.Expand.AddRange(ExpandNode.FromPaths(new[] { "Versions/Body" })));

        Assert.Equal("$expand=Versions($expand=Body)", result.QueryString.TrimStart('?'));
    }

    [Fact]
    public void Odinakovyye_Vetki_Ne_Dubliruyutsya()
    {
        var result = Build(s => s.Expand.AddRange(
            ExpandNode.FromPaths(new[] { "Author", "Author/Department", "Author/Department", "Author" })));

        Assert.Equal("/ISimpleDocuments?$expand=Author($expand=Department)", result.RelativePath);
        Assert.Single(result.Parameters);
    }

    [Fact]
    public void Glubokaya_Vlozhennost_Treh_Urovney()
    {
        var result = Build(s => s.Expand.AddRange(
            ExpandNode.FromPaths(new[] { "A/B/C" })));

        Assert.Equal("$expand=A($expand=B($expand=C))", result.QueryString.TrimStart('?'));
    }

    [Fact]
    public void Sortirovka_S_Napravleniyami()
    {
        var result = Build(s =>
        {
            s.OrderBy.Add(new OrderByTerm("Created"));
            s.OrderBy.Add(new OrderByTerm("Modified", descending: true));
        });

        Assert.Equal("$orderby=Created asc,Modified desc", result.QueryString.TrimStart('?'));
    }

    [Fact]
    public void Poryadok_Parametrov_Fiksirovan()
    {
        var result = Build(s =>
        {
            s.Top = 10;
            s.Skip = 20;
            s.Count = true;
            s.Select.Add("Id");
            s.OrderBy.Add(new OrderByTerm("Id"));
        });

        Assert.Equal(
            new[] { "$select", "$orderby", "$skip", "$top", "$count" },
            result.Parameters.Select(p => p.Name).ToArray());
    }

    [Fact]
    public void Zapis_Po_Identifikatoru()
    {
        var result = Build(s =>
        {
            s.Mode = QueryMode.ById;
            s.KeyValues["Id"] = "79";
        });

        Assert.Equal("/ISimpleDocuments(79)", result.RelativePath);
    }

    [Fact]
    public void Zapis_Docherney_Kollektsii()
    {
        var result = Build(s =>
        {
            s.Mode = QueryMode.ChildRecord;
            s.KeyValues["Id"] = "83";
            s.ChildCollectionName = "Versions";
            s.ChildKeyValues["Id"] = "51";
        }, "ISupAgreements");

        Assert.Equal("/ISupAgreements(83)/Versions(51)", result.RelativePath);
    }

    [Fact]
    public void Binarnoye_Svoystvo_Value()
    {
        var result = Build(s =>
        {
            s.Mode = QueryMode.BinaryValue;
            s.KeyValues["Id"] = "105";
            s.BinaryPropertyName = "PersonalPhoto";
        }, "IEmployees");

        Assert.Equal("/IEmployees(105)/PersonalPhoto/$value", result.RelativePath);
    }

    [Fact]
    public void Rezhim_Value_Otbrasyvaet_Parametry_Spiska()
    {
        var result = Build(s =>
        {
            s.Mode = QueryMode.BinaryValue;
            s.KeyValues["Id"] = "105";
            s.BinaryPropertyName = "PersonalPhoto";
            s.Top = 5;
            s.Select.Add("Id");
            s.OrderBy.Add(new OrderByTerm("Id"));
        }, "IEmployees");

        Assert.Equal("/IEmployees(105)/PersonalPhoto/$value", result.RelativePath);
    }

    [Fact]
    public void Nenaydennaya_Kollektsiya_Daet_Oshibku_A_Ne_URL()
    {
        var result = Build(_ => { }, "INoSuchSet");

        Assert.False(result.IsValid);
        Assert.Contains("INoSuchSet", result.Error);
        Assert.Equal(string.Empty, result.Url);
    }

    [Fact]
    public void Nechislovoy_Klyuch_Daet_Oshibku()
    {
        var result = Build(s =>
        {
            s.Mode = QueryMode.ById;
            s.KeyValues["Id"] = "не число";
        });

        Assert.False(result.IsValid);
        Assert.Contains("Id", result.Error);
    }

    [Fact]
    public void Imya_Nabora_Sohranyaet_Registr()
    {
        var result = Build(_ => { }, "IElectronicDocumentVersionss");
        Assert.Equal("/IElectronicDocumentVersionss", result.RelativePath);
    }

    [Fact]
    public void Itogovyy_URL_Vsegda_Absolyutnyy_I_Razbiraemyy()
    {
        var result = Build(s =>
        {
            s.Select.Add("Id");
            s.Filter = new BinaryOperatorNode("eq",
                new PropertyNode("Name", "Edm.String"),
                new LiteralNode(ODataLiteral.StringValue("Договор №1 'Тест'"), "Edm.String"),
                "Edm.Boolean");
            s.Top = 10;
        });

        Assert.True(Uri.TryCreate(result.Url, UriKind.Absolute, out var uri));
        Assert.Equal("https", uri!.Scheme);
        Assert.Equal("server.example", uri.Host);
        Assert.False(string.IsNullOrEmpty(uri.Query));
    }
}
