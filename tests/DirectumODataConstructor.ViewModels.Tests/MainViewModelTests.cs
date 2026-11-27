using System;
using System.Linq;
using System.Threading.Tasks;
using DirectumODataConstructor.Core.Http;
using DirectumODataConstructor.Core.Url;

namespace DirectumODataConstructor.ViewModels.Tests;

public class MainViewModelTests
{
    private static async Task<MainViewModel> LoadedAsync(FakeGateway? gateway = null)
    {
        var vm = new MainViewModel(gateway ?? FakeGateway.WithSampleModel());
        vm.Connection.MetadataUrl = FakeGateway.MetadataUrl;
        await vm.LoadMetadataAsync();
        return vm;
    }

    [Fact]
    public async Task Zagruzka_Metadannyh_Stroit_Derevo_Naborov()
    {
        var vm = await LoadedAsync();

        Assert.Equal(8, vm.EntitySets.Count);
        Assert.Contains(vm.EntitySets.Select(n => n.Name), n => n == "ISimpleDocuments");
        Assert.Contains("наборов", vm.MetadataSummary);
        Assert.Equal(StatusKind.Success, vm.StatusKind);

        // Редактор открывается на первом наборе сразу после загрузки.
        Assert.NotNull(vm.Editor);
        Assert.Equal(vm.EntitySets[0].Name, vm.Editor!.EntitySetName);
    }

    [Fact]
    public async Task Derevo_Pokazyvaet_Svyazi_Nabora()
    {
        var vm = await LoadedAsync();
        var simple = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        Assert.Contains(simple.Children, c => c.Name == "Author");
        Assert.Contains(simple.Children, c => c.Name == "Versions" && c.IsCollection);

        // Связь, требующая приведения типа, помечается как проблемная.
        Assert.True(simple.Children.Single(c => c.Name == "ChildDocuments").IsBroken);
    }

    [Fact]
    public async Task Poisk_Po_Derevu_Skryvaet_Nesovpadeniya_No_Ostavlyaet_Put()
    {
        var vm = await LoadedAsync();

        vm.TreeFilterText = "Depart";

        var employee = vm.EntitySets.Single(n => n.Name == "IEmployees");
        Assert.True(employee.IsVisible);
        Assert.False(vm.EntitySets.Single(n => n.Name == "IDocumentKinds").IsVisible);

        vm.TreeFilterText = string.Empty;
        Assert.All(vm.EntitySets, n => Assert.True(n.IsVisible));
    }

    [Fact]
    public async Task Vybor_Nabora_Stroit_Chitaemyy_I_Provodnoy_URL()
    {
        var vm = await LoadedAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        var editor = vm.Editor!;
        editor.Properties.Single(p => p.Name == "Name").IsSelected = true;

        Assert.EndsWith("/ISimpleDocuments?$select=Name", vm.Url);
        Assert.Equal(vm.Url, vm.WireUrl); // здесь кодировать нечего
    }

    [Fact]
    public async Task Filter_S_Kirillitsey_Kodiruetsya_Tolko_V_Provodnom_VIDE()
    {
        var vm = await LoadedAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        var editor = vm.Editor!;
        editor.AddFilterRule();
        var rule = editor.FilterRules.Single();
        rule.Property = "Name";
        rule.Value = "Договор №1";

        Assert.Contains("$filter=Name eq 'Договор №1'", vm.Url);
        Assert.Contains("%D0%94", vm.WireUrl);
        Assert.DoesNotContain(" ", vm.WireUrl.Split("$filter=")[1]);
    }

    [Fact]
    public async Task Vlozhennoe_Raskrytiye_Stroitsya_Galochkami()
    {
        var vm = await LoadedAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        var editor = vm.Editor!;
        var author = editor.Navigations.Single(n => n.Name == "Author");
        author.IsSelected = true;

        var department = author.Children.Single(n => n.Name == "Department");
        department.IsSelected = true;

        Assert.Contains("$expand=Author($expand=Department)", vm.Url);
    }

    [Fact]
    public async Task Rezhim_Value_Stroit_Put_K_Binarnomu_Svoystvu()
    {
        var vm = await LoadedAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "IEmployees");

        var editor = vm.Editor!;
        editor.Mode = Core.Query.QueryMode.BinaryValue;
        editor.KeyFields.Single().Value = "105";
        editor.BinaryPropertyName = "PersonalPhoto";

        Assert.EndsWith("/IEmployees(105)/PersonalPhoto/$value", vm.Url);
    }

    [Fact]
    public async Task Nekorrektnyy_Top_Blokiruet_Vypolnenie()
    {
        var vm = await LoadedAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        vm.Editor!.TopText = "десять";

        Assert.True(vm.HasErrors);
        Assert.False(vm.CanExecute);
        Assert.Contains(vm.Editor!.Issues, i => i.Code == "TOP_NOT_A_NUMBER");
    }

    [Fact]
    public async Task Vypolnenie_Otpravlyaet_Provodnoy_URL_I_Pokazyvaet_OtvEt()
    {
        var gateway = FakeGateway.WithSampleModel();
        var vm = await LoadedAsync(gateway);
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        var editor = vm.Editor!;
        editor.TopText = "1";
        editor.AddFilterRule();
        editor.FilterRules.Single().Property = "Name";
        editor.FilterRules.Single().Value = "Договор";

        await vm.ExecuteAsync();

        Assert.Equal(vm.WireUrl, gateway.LastExecutedUrl);
        Assert.Contains("%D0%94", gateway.LastExecutedUrl);
        Assert.Contains("\"value\"", vm.ResponseText);
        Assert.Contains("HTTP 200", vm.ResponseInfo);
        Assert.Equal(StatusKind.Success, vm.StatusKind);
    }

    [Fact]
    public async Task Oshibka_Zagruzki_Pokazyvaetsya_Statusom_A_Ne_Isklyucheniem()
    {
        var gateway = FakeGateway.WithSampleModel();
        gateway.LoadFailure = new FailureInfo(FailureKind.Unauthorized, "Требуется авторизация",
            "Сервер ответил 401. Проверьте логин и пароль.");

        var vm = await LoadedAsync(gateway);

        Assert.Empty(vm.EntitySets);
        Assert.Null(vm.Editor);
        Assert.Equal(StatusKind.Error, vm.StatusKind);
        Assert.Contains("401", vm.StatusMessage);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Oshibka_Vypolneniya_Ostavlyaet_Telo_Otveta_Dlya_Razbora()
    {
        var gateway = FakeGateway.WithSampleModel();
        gateway.Execution = new QueryExecutionOutcome(
            false,
            new FailureInfo(FailureKind.HttpError, "Ошибка сервера", "Сервер ответил 400.", 400),
            400, "Bad Request", "{\"error\":{\"code\":\"BAD_REQUEST\"}}", false, 30, TimeSpan.FromMilliseconds(8));

        var vm = await LoadedAsync(gateway);
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");
        vm.Editor!.TopText = "1";

        await vm.ExecuteAsync();

        Assert.Equal(StatusKind.Error, vm.StatusKind);
        Assert.Contains("BAD_REQUEST", vm.ResponseText);
        Assert.Contains("400", vm.ResponseInfo);
    }

    [Fact]
    public void Bez_Metadannyh_Vybor_Nabora_Nichego_Ne_Lomaet()
    {
        var vm = new MainViewModel(FakeGateway.WithSampleModel())
        {
            SelectedNode = new TreeNodeViewModel("ISimpleDocuments", TreeNodeKind.EntitySet),
        };

        Assert.Null(vm.Editor);
        Assert.Equal(string.Empty, vm.Url);
        Assert.False(vm.CanExecute);
    }
}
