using System.Linq;
using System.Threading.Tasks;
using DirectumODataConstructor.Core.Http;
using DirectumODataConstructor.ViewModels.Services;
using Xunit;

namespace DirectumODataConstructor.ViewModels.Tests;

public class ClipboardAndFormatTests
{
    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Text { get; private set; }
        public int Calls { get; private set; }
        public bool Busy { get; set; }

        public bool TrySetText(string text)
        {
            Calls++;
            if (Busy) return false;
            Text = text;
            return true;
        }
    }

    private static async Task<MainViewModel> LoadedAsync(RecordingClipboard clipboard, FakeGateway? gateway = null)
    {
        var vm = new MainViewModel(gateway ?? FakeGateway.WithSampleModel(), null, clipboard);
        vm.Connection.MetadataUrl = FakeGateway.MetadataUrl;
        await vm.LoadMetadataAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");
        return vm;
    }

    [Fact]
    public async Task Kopirovanie_URL_dejstvitelno_pishet_v_bufer()
    {
        var clipboard = new RecordingClipboard();
        var vm = await LoadedAsync(clipboard);

        Assert.True(vm.CopyUrlCommand.CanExecute(null));
        vm.CopyUrlCommand.Execute(null);

        Assert.Equal(1, clipboard.Calls);
        Assert.Equal(vm.Url, clipboard.Text);
        Assert.False(string.IsNullOrEmpty(clipboard.Text));
        Assert.Equal(StatusKind.Success, vm.StatusKind);
        Assert.Contains("скопирован", vm.StatusMessage);
    }

    [Fact]
    public async Task Kopirovanie_dlya_HTTP_beret_provodnoj_URL()
    {
        var clipboard = new RecordingClipboard();
        var vm = await LoadedAsync(clipboard);

        vm.Editor!.AddFilterRule();
        vm.Editor.FilterRules.Single().Property = "Name";
        vm.Editor.FilterRules.Single().Value = "Договор";

        vm.CopyWireUrlCommand.Execute(null);

        Assert.Equal(vm.WireUrl, clipboard.Text);
        Assert.Contains("%D0%94", clipboard.Text);
    }

    [Fact]
    public async Task Knopka_kopirovaniya_stanovitsya_aktivnoj_pri_vybore_nabora()
    {
        var clipboard = new RecordingClipboard();
        var vm = new MainViewModel(FakeGateway.WithSampleModel(), null, clipboard);
        vm.Connection.MetadataUrl = FakeGateway.MetadataUrl;

        // До загрузки метаданных копировать нечего — кнопка серая.
        Assert.False(vm.CopyUrlCommand.CanExecute(null));
        Assert.False(vm.CopyWireUrlCommand.CanExecute(null));

        await vm.LoadMetadataAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        // После выбора набора команда обязана сообщить об этом WPF, иначе кнопка осталась бы серой.
        Assert.True(vm.CopyUrlCommand.CanExecute(null));
        Assert.True(vm.CopyWireUrlCommand.CanExecute(null));
    }

    [Fact]
    public async Task Zanyatyj_bufer_ne_ronyaet_okno()
    {
        var clipboard = new RecordingClipboard { Busy = true };
        var vm = await LoadedAsync(clipboard);

        vm.CopyUrlCommand.Execute(null);

        Assert.Equal(StatusKind.Error, vm.StatusKind);
        Assert.Contains("занят", vm.StatusMessage);
        Assert.Equal(vm.Url, vm.LastCopied);
    }

    [Fact]
    public async Task Operatory_pokazyvayut_nazvanie_a_v_zapros_idet_kod()
    {
        var vm = await LoadedAsync(new RecordingClipboard());
        var operators = vm.Editor!.FilterOperators;

        Assert.Equal(9, operators.Count);
        Assert.Equal("Равно", operators.Single(o => o.Code == "eq").Display);
        Assert.Equal("Начинается с", operators.Single(o => o.Code == "startswith").Display);

        // В ComboBox без ItemTemplate показывается ToString — он обязан быть человеческим.
        Assert.All(operators, o => Assert.Equal(o.Display, o.ToString()));

        vm.Editor.AddFilterRule();
        var rule = vm.Editor.FilterRules.Single();
        rule.Property = "Name";
        rule.Operator = "contains";
        rule.Value = "акт";

        Assert.Contains("contains(Name,'акт')", vm.Url);
    }

    [Fact]
    public async Task Vid_otveta_perekluchaetsya_bez_povtornogo_zaprosa()
    {
        var gateway = FakeGateway.WithSampleModel();
        var vm = await LoadedAsync(new RecordingClipboard(), gateway);
        await vm.ExecuteAsync();
        var firstUrl = gateway.LastExecutedUrl;
        Assert.False(string.IsNullOrEmpty(firstUrl));

        vm.FormatPlainCommand.Execute(null);
        Assert.True(vm.IsFormatPlain);
        Assert.Equal(vm.RawResponse, vm.ResponseText);

        vm.FormatJsonCommand.Execute(null);
        Assert.True(vm.IsFormatJson);
        Assert.Contains("\n", vm.ResponseText);
        Assert.NotEqual(vm.RawResponse, vm.ResponseText);

        // Форматирование — это только показ: повторного запроса к серверу не было.
        Assert.Equal(firstUrl, gateway.LastExecutedUrl);
    }

    [Fact]
    public async Task Rabotaet_i_bez_bufera_obmena()
    {
        var vm = new MainViewModel(FakeGateway.WithSampleModel());
        vm.Connection.MetadataUrl = FakeGateway.MetadataUrl;
        await vm.LoadMetadataAsync();
        vm.SelectedNode = vm.EntitySets.Single(n => n.Name == "ISimpleDocuments");

        vm.CopyUrlCommand.Execute(null);

        Assert.Equal(StatusKind.Error, vm.StatusKind);
        Assert.Contains("недоступен", vm.StatusMessage);
    }
}
