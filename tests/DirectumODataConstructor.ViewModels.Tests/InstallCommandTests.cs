using System;
using System.Collections.Generic;
using DirectumODataConstructor.Core.Deployment;
using DirectumODataConstructor.ViewModels.Services;

namespace DirectumODataConstructor.ViewModels.Tests;

/// <summary>
/// Кнопка «Установить на компьютер» в модели представления: без хоста развёртывания она
/// недоступна, а результат установки попадает в строку состояния.
/// </summary>
public class InstallCommandTests
{
    private static MainViewModel Create(IDeploymentHost? host) =>
        new(FakeGateway.WithSampleModel(), host);

    [Fact]
    public void Bez_Hosta_Razvertivaniya_Komanda_Nedostupna()
    {
        var vm = Create(null);

        Assert.False(vm.CanInstall);
        Assert.False(vm.InstallCommand.CanExecute(null));
        // Никакой установки не произошло: статус остался стартовой подсказкой.
        Assert.Equal(StatusKind.Info, vm.StatusKind);
    }

    [Fact]
    public void Nedostupnyy_Host_Ostavlyaet_Komandu_Neaktivnoy()
    {
        var vm = Create(new FakeDeploymentHost { IsAvailable = false });

        Assert.False(vm.CanInstall);
        Assert.False(vm.InstallCommand.CanExecute(null));
    }

    [Fact]
    public void Ustanovka_Soobschaet_Papku_I_Yarlyk()
    {
        var host = new FakeDeploymentHost
        {
            InstallDirectory = @"C:\Users\user\AppData\Local\DirectumODataConstructor",
            Outcome = Success(3, 2, @"C:\Users\user\AppData\Local\DirectumODataConstructor"),
        };

        var vm = Create(host);
        vm.InstallCommand.Execute(null);

        Assert.Equal(1, host.InstallCalls);
        Assert.Contains(host.InstallDirectory, vm.StatusMessage);
        Assert.Contains("3 файлов", vm.StatusMessage);
        Assert.Contains("Ярлык на рабочем столе создан", vm.StatusMessage);
        Assert.Equal(StatusKind.Success, vm.StatusKind);
    }

    [Fact]
    public void Povtornaya_Ustanovka_Soobschaet_Ob_Obnovlenii_Yarlykov()
    {
        var host = new FakeDeploymentHost
        {
            InstallDirectory = @"C:\App",
            Outcome = Success(filesCopied: 0, shortcuts: 2),
        };

        Create(host).InstallApplication();

        var vm = Create(host);
        vm.InstallApplication();

        Assert.Contains("обновлены ярлыки", vm.StatusMessage);
        Assert.Equal(StatusKind.Success, vm.StatusKind);
    }

    [Fact]
    public void Oshibka_Ustanovki_Pokazyvaetsya_V_Statuse()
    {
        var host = new FakeDeploymentHost
        {
            Outcome = new DeploymentOutcome(false, "Нет доступа к папке", @"C:\App", 0,
                Array.Empty<string>(), Array.Empty<string>(), false),
        };

        var vm = Create(host);
        vm.InstallApplication();

        Assert.Contains("Нет доступа к папке", vm.StatusMessage);
        Assert.Equal(StatusKind.Error, vm.StatusKind);
    }

    [Fact]
    public void Iskluchenie_Hosta_Ne_Vyhodit_Naruzhu()
    {
        var host = new FakeDeploymentHost { Throw = new InvalidOperationException("WScript.Shell недоступен") };

        var vm = Create(host);
        vm.InstallApplication();

        Assert.Contains("WScript.Shell недоступен", vm.StatusMessage);
        Assert.Equal(StatusKind.Error, vm.StatusKind);
    }

    [Fact]
    public void Zamechaniya_Ob_Yarlykah_Popadayut_V_Status()
    {
        var host = new FakeDeploymentHost
        {
            InstallDirectory = @"C:\App",
            Outcome = new DeploymentOutcome(true, null, @"C:\App", 3,
                Array.Empty<string>(), new[] { "Ярлык на рабочем столе не создан: нет прав" }, false),
        };

        var vm = Create(host);
        vm.InstallApplication();

        Assert.Contains("нет прав", vm.StatusMessage);
        Assert.Equal(StatusKind.Error, vm.StatusKind);
    }

    private static DeploymentOutcome Success(int filesCopied, int shortcuts, string installDirectory = @"C:\App") =>
        new(true, null, installDirectory, filesCopied,
            shortcuts == 0 ? Array.Empty<string>() : new List<string> { @"C:\Desktop\app.lnk", @"C:\Start\app.lnk" },
            Array.Empty<string>(), false);

    private sealed class FakeDeploymentHost : IDeploymentHost
    {
        public bool IsAvailable { get; init; } = true;
        public bool IsInstalled { get; init; }
        public string InstallDirectory { get; init; } = @"C:\App";
        public DeploymentOutcome? Outcome { get; init; }
        public Exception? Throw { get; init; }
        public int InstallCalls { get; private set; }

        public DeploymentOutcome Install()
        {
            InstallCalls++;
            if (Throw is not null) throw Throw;
            return Outcome ?? Success(0, 0);
        }
    }
}
