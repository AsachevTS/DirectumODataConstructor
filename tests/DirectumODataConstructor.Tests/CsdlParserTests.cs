using System.Linq;
using Xunit;

namespace DirectumODataConstructor.Tests;

public class CsdlParserTests
{
    [Fact]
    public void ImenaNaborov_Sohranyayutsya_Kak_Est()
    {
        // Техническое имя «IElectronicDocumentVersionss» (две «s») не «облагороживается».
        Assert.True(Sample.Model.EntitySets.ContainsKey("IElectronicDocumentVersionss"));
        Assert.Equal("IElectronicDocumentVersionss", Sample.Model.TryGetEntitySet("IElectronicDocumentVersionss")!.Name);
    }

    [Fact]
    public void Vse_Nabory_Razobrany()
    {
        Assert.Equal(8, Sample.Model.EntitySets.Count);
    }

    [Fact]
    public void Alias_Raskryvaetsya_V_Polnoye_Imya()
    {
        var type = Sample.Model.TryGetEntityType("DirectumRX.ISimpleDocument")!;
        var author = type.DeclaredNavigation.Single(n => n.Name == "Author");

        Assert.Equal("DirectumRX.IEmployee", author.Type.FullName);
        Assert.False(author.Type.IsPrimitive);
    }

    [Fact]
    public void Odinakovyye_Korotkiye_Imena_V_Raznyh_Namespace_Ne_Smeshivayutsya()
    {
        var main = Sample.Model.TryGetEntityType("DirectumRX.ISimpleDocument");
        var extra = Sample.Model.TryGetEntityType("DirectumRX.Additional.ISimpleDocument");

        Assert.NotNull(main);
        Assert.NotNull(extra);
        Assert.NotSame(main, extra);
        Assert.Equal(4, main!.DeclaredNavigation.Count);
        Assert.Empty(extra!.DeclaredNavigation);
    }

    [Fact]
    public void Nasledovaniye_Svoystv_I_Klyuchey()
    {
        var sup = Sample.Model.TryGetEntityType("DirectumRX.ISupAgreement")!;

        var props = Sample.Model.GetProperties(sup).Select(p => p.Name).ToList();
        Assert.Contains("Id", props);
        Assert.Contains("Name", props);
        Assert.Contains("Created", props);
        Assert.Contains("Number", props);
        Assert.Contains("Amount", props);

        // Собственное свойство типа идёт после унаследованных.
        Assert.True(props.IndexOf("Number") > props.IndexOf("Name"));

        var keys = Sample.Model.GetKeys(sup);
        Assert.Single(keys);
        Assert.Equal("Id", keys[0].Name);
        Assert.True(keys[0].IsKey);
    }

    [Fact]
    public void Svoystvo_Znaet_Gde_Ono_Obyavleno()
    {
        var sup = Sample.Model.TryGetEntityType("DirectumRX.ISupAgreement")!;
        var nameProp = Sample.Model.GetProperties(sup).Single(p => p.Name == "Name");

        Assert.True(nameProp.DeclaredOn.IsInherited);
        Assert.Equal("DirectumRX.ISimpleDocument", nameProp.DeclaredOn.DeclaringTypeFullName);

        var numberProp = Sample.Model.GetProperties(sup).Single(p => p.Name == "Number");
        Assert.False(numberProp.DeclaredOn.IsInherited);
    }

    [Fact]
    public void Nullable_Po_Umolchaniyu_True_Klyuch_Vsegda_Ne_Nullable()
    {
        var type = Sample.Model.TryGetEntityType("DirectumRX.ISimpleDocument")!;

        var name = type.DeclaredProperties.Single(p => p.Name == "Name");
        Assert.True(name.IsNullable); // атрибут отсутствует

        var id = type.DeclaredProperties.Single(p => p.Name == "Id");
        Assert.False(id.IsNullable);

        Assert.All(Sample.Model.GetKeys(type), k => Assert.False(k.IsNullable));
    }

    [Fact]
    public void Otsutstvuyushiy_BaseType_Ne_Brosaet_Isklyuchenie()
    {
        var orphan = Sample.Model.TryGetEntityType("DirectumRX.IOrphan")!;
        var props = Sample.Model.GetProperties(orphan).Select(p => p.Name).ToList();

        Assert.Equal(new[] { "Id", "Name" }, props);
        Assert.Single(Sample.Model.GetTypeChain(orphan));
    }

    [Fact]
    public void Tsiklicheskoye_Nasledovaniye_Zavershaetsya()
    {
        var a = Sample.Model.TryGetEntityType("DirectumRX.ICycleA")!;

        var chain = Sample.Model.GetTypeChain(a);
        Assert.Equal(2, chain.Count); // ICycleA + ICycleB, без зацикливания

        // Порядок объявления: базовый тип в цепочке идёт первым, поэтому B (ICycleB) выше A (ICycleA).
        var props = Sample.Model.GetProperties(a).Select(p => p.Name).ToList();
        Assert.Equal(new[] { "B", "A" }, props);
    }

    [Fact]
    public void Privyazki_Navigatsii_Chitayutsya_Iz_Nabora()
    {
        var set = Sample.Model.TryGetEntitySet("ISupAgreements")!;

        Assert.Equal("IEmployees", set.NavigationBindings["Author"]);
        Assert.Equal("ISimpleDocuments", set.NavigationBindings["LeadingDocument"]);

        var nav = Sample.Model.FindNavigation(Sample.Model.GetSetEntityType(set)!, "LeadingDocument")!;
        Assert.Equal("ISimpleDocuments", nav.TargetEntitySetName);
        Assert.False(nav.RequiresTypeCast);
        Assert.True(nav.IsExpandable);
    }

    [Fact]
    public void Svyaz_Cherez_Proizvodnyy_Tip_Pomechaetsya_Kak_Trebuyushchaya_Cast()
    {
        var type = Sample.Model.TryGetEntityType("DirectumRX.ISimpleDocument")!;
        var nav = type.DeclaredNavigation.Single(n => n.Name == "ChildDocuments");

        Assert.True(nav.RequiresTypeCast);
        Assert.False(nav.IsExpandable);
    }

    [Fact]
    public void Chastnoye_Svoystvo_Bez_Privyazki_Ne_Teryaet_Tip()
    {
        // У PersonalPhoto нет NavigationPropertyBinding в наборе IEmployees, но тип должен сохраниться:
        // именно по нему строится запрос /$value.
        var type = Sample.Model.TryGetEntityType("DirectumRX.IEmployee")!;
        var photo = Sample.Model.GetProperties(type).Single(p => p.Name == "PersonalPhoto");

        Assert.Equal("Edm.Binary", photo.Type.FullName);
        Assert.True(photo.IsBinary);
        Assert.False(photo.DeclaredOn.IsInherited);
    }

    [Fact]
    public void XML_S_DOCTYPE_Otklonyaetsya()
    {
        var xml = "<?xml version=\"1.0\"?><!DOCTYPE edmx:Edmx [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]>" +
                  "<edmx:Edmx Version=\"4.0\" xmlns:edmx=\"http://docs.oasis-open.org/odata/ns/edmx\"><edmx:DataServices>" +
                  "<Schema Namespace=\"A\" xmlns=\"http://docs.oasis-open.org/odata/ns/edm\"><EntityType Name=\"T\">&xxe;</EntityType></Schema>" +
                  "</edmx:DataServices></edmx:Edmx>";

        var ex = Assert.Throws<CsdlParseException>(() => CsdlParser.Parse(xml));
        Assert.IsType<System.Xml.XmlException>(ex.InnerException);
    }

    [Fact]
    public void Bityy_XML_Daet_Ponyatnuyu_Oshibku()
    {
        var ex = Assert.Throws<CsdlParseException>(() => CsdlParser.Parse("<edmx:Edmx"));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void Pustaya_Model_Ne_Privodit_K_Padeniyu()
    {
        var model = CsdlParser.Parse(
            "<edmx:Edmx Version=\"4.0\" xmlns:edmx=\"http://docs.oasis-open.org/odata/ns/edmx\"><edmx:DataServices/></edmx:Edmx>");

        Assert.Empty(model.EntitySets);
        Assert.Null(model.TryGetEntitySet("ISimpleDocuments"));
    }
}
