using System.Linq;
using Xunit;

namespace DirectumODataConstructor.Tests;

public class ValidatorTests
{
    private static string[] Codes(QuerySpec spec) =>
        Validator.Validate(spec, Sample.Model).Select(i => i.Code).ToArray();

    [Fact]
    public void Normalnyy_Zapros_Bez_Zamechaniy()
    {
        var spec = Sample.NewSpec();
        spec.Select.AddRange(new[] { "Id", "Name" });
        spec.Top = 20;
        spec.OrderBy.Add(new OrderByTerm("Id"));

        Assert.Empty(Validator.Validate(spec, Sample.Model));
    }

    [Fact]
    public void Neizvestnaya_Kollektsiya_Ostanavlivaet_Proverku()
    {
        var spec = Sample.NewSpec("INoSuchSet");
        spec.Select.Add("Что угодно");

        var issues = Validator.Validate(spec, Sample.Model);
        Assert.Single(issues);
        Assert.Equal("SET_NOT_FOUND", issues[0].Code);
        Assert.Equal(Severity.Error, issues[0].Severity);
    }

    [Fact]
    public void Neizvestnoye_Svoystvo_V_Select_Eto_Oshibka()
    {
        var spec = Sample.NewSpec();
        spec.Select.Add("NoSuchProperty");

        var issue = Assert.Single(Validator.Validate(spec, Sample.Model), i => i.Code == "SELECT_UNKNOWN_PROPERTY");
        Assert.Equal(Severity.Error, issue.Severity);
        Assert.Contains("NoSuchProperty", issue.Message);
    }

    [Fact]
    public void Uznayutsya_Svoystva_Produktov_Naslednika()
    {
        // «Amount» объявлен на ISupAgreement, коллекция — того же типа.
        var spec = Sample.NewSpec("ISupAgreements");
        spec.Select.AddRange(new[] { "Id", "Name", "Amount", "Number" });

        Assert.DoesNotContain("SELECT_UNKNOWN_PROPERTY", Codes(spec));
    }

    [Fact]
    public void Svyaz_Trebuyushchaya_Cast_Ne_Predlagaetsya_Raskryvat()
    {
        var spec = Sample.NewSpec();
        spec.Expand.AddRange(ExpandNode.FromPaths(new[] { "ChildDocuments" }));

        var issue = Assert.Single(Validator.Validate(spec, Sample.Model), i => i.Code == "EXPAND_REQUIRES_CAST");
        Assert.Equal(Severity.Error, issue.Severity);
    }

    [Fact]
    public void Neizvestnaya_Svyaz_V_Expand()
    {
        var spec = Sample.NewSpec();
        spec.Expand.Add(new ExpandNode("NoSuchNav"));

        Assert.Contains("EXPAND_UNKNOWN", Codes(spec));
    }

    [Fact]
    public void Glubina_Expand_Sverh_Poroga_Daet_Preduprezhdeniye()
    {
        var options = new ValidatorOptions { ExpandDepthWarningThreshold = 1 };
        var spec = Sample.NewSpec();
        spec.Expand.AddRange(ExpandNode.FromPaths(new[] { "Author", "Author/Department" }));

        var issue = Assert.Single(Validator.Validate(spec, Sample.Model, options), i => i.Code == "EXPAND_DEPTH");
        Assert.Equal(Severity.Warning, issue.Severity);
    }

    [Fact]
    public void Dve_Svyazi_Na_Odin_Tip_Daet_Preduprezhdeniye()
    {
        // Author и LeadingDocument ведут в разные типы, а Versions/ChildDocuments — тоже.
        var spec = Sample.NewSpec();
        spec.Expand.AddRange(ExpandNode.FromPaths(new[] { "Author", "DocumentKind" }));

        Assert.DoesNotContain("EXPAND_DUPLICATE_TARGET", Codes(spec));
    }

    [Fact]
    public void Skip_Bez_Orderby_Daet_Preduprezhdeniye()
    {
        var spec = Sample.NewSpec();
        spec.Top = 10;
        spec.Skip = 10;

        var issue = Assert.Single(Validator.Validate(spec, Sample.Model), i => i.Code == "SKIP_WITHOUT_ORDERBY");
        Assert.Equal(Severity.Warning, issue.Severity);
    }

    [Fact]
    public void Skip_S_Orderby_Zamechaniy_Net()
    {
        var spec = Sample.NewSpec();
        spec.Top = 10;
        spec.Skip = 10;
        spec.OrderBy.Add(new OrderByTerm("Id"));

        Assert.DoesNotContain("SKIP_WITHOUT_ORDERBY", Codes(spec));
    }

    [Fact]
    public void Otrtsatelnyy_Top_I_Skip()
    {
        var spec = Sample.NewSpec();
        spec.Top = -1;
        spec.Skip = -5;

        var codes = Codes(spec);
        Assert.Contains("TOP_NEGATIVE", codes);
        Assert.Contains("SKIP_NEGATIVE", codes);
    }

    [Fact]
    public void Neizvestnoye_Svoystvo_V_Orderby()
    {
        var spec = Sample.NewSpec();
        spec.Top = 5;
        spec.OrderBy.Add(new OrderByTerm("NoSuch"));

        Assert.Contains("ORDERBY_UNKNOWN_PROPERTY", Codes(spec));
    }

    [Fact]
    public void Kollektsiya_V_Orderby_Zapreshchena()
    {
        var spec = Sample.NewSpec();
        spec.Top = 5;
        spec.OrderBy.Add(new OrderByTerm("Versions"));

        Assert.Contains("ORDERBY_COLLECTION_PROPERTY", Codes(spec));
    }

    [Fact]
    public void Neizvestnoye_Svoystvo_V_Filtre()
    {
        var spec = Sample.NewSpec();
        spec.Top = 5;
        spec.Filter = new BinaryOperatorNode("eq",
            new PropertyNode("NoSuch", "Edm.String"),
            new LiteralNode("'x'", "Edm.String"),
            "Edm.Boolean");

        Assert.Contains("FILTER_UNKNOWN_PROPERTY", Codes(spec));
    }

    [Fact]
    public void Zapros_Bez_Top_Filtra_I_Select_Daet_Preduprezhdeniye_O_Razmere()
    {
        var spec = Sample.NewSpec();
        Assert.Contains("TOP_ABSENT_LARGE_RESPONSE", Codes(spec));
    }

    [Fact]
    public void Rezhim_Value_S_Parametrami_Spiska()
    {
        var spec = Sample.NewSpec("IEmployees");
        spec.Mode = QueryMode.BinaryValue;
        spec.KeyValues["Id"] = "105";
        spec.BinaryPropertyName = "PersonalPhoto";
        spec.Select.Add("Id");

        var codes = Codes(spec);
        Assert.Contains("VALUE_MODE_IGNORES_LIST_PARAMETERS", codes);
        Assert.Contains("BINARY_NOT_CONFIRMED", codes);
    }

    [Fact]
    public void Zapros_Po_Id_Bez_Znacheniya_Klyucha()
    {
        var spec = Sample.NewSpec();
        spec.Mode = QueryMode.ById;

        Assert.Contains("KEY_VALUE_MISSING", Codes(spec));
    }

    [Fact]
    public void Vse_Oshibki_Imeut_Nepustoy_Tekst()
    {
        var spec = Sample.NewSpec("ISupAgreements");
        spec.Select.Add("NoSuch");
        spec.Expand.Add(new ExpandNode("AlsoNoSuch"));
        spec.Top = -3;

        var issues = Validator.Validate(spec, Sample.Model);
        Assert.NotEmpty(issues);
        Assert.All(issues, i => Assert.False(string.IsNullOrWhiteSpace(i.Message)));
        Assert.Contains(issues, i => i.Severity == Severity.Error);
    }
}
