using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DirectumODataConstructor.Core.Deployment;

namespace DirectumODataConstructor.Tests;

/// <summary>
/// Логика развёртывания проверяется целиком: копирование, ярлыки (через заглушку), удаление.
/// COM для ярлыков подключается только в WPF-проекте, поэтому тесты платформонезависимы.
/// </summary>
public class DeploymentTests : IDisposable
{
    private readonly string _root;
    private readonly string _sourceDir;
    private readonly string _localAppData;
    private readonly string _desktop;
    private readonly string _programs;
    private readonly FakeShortcutWriter _writer = new();

    public DeploymentTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "odc-deploy-" + Guid.NewGuid().ToString("N"));
        _sourceDir = Path.Combine(_root, "dist");
        _localAppData = Path.Combine(_root, "AppData");
        _desktop = Path.Combine(_root, "Desktop");
        _programs = Path.Combine(_root, "Programs");

        Directory.CreateDirectory(_sourceDir);
        Directory.CreateDirectory(_localAppData);
        Directory.CreateDirectory(_desktop);
        Directory.CreateDirectory(_programs);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* временная папка */ }
    }

    private string CreateSourceExe(string name = DeploymentPaths.ExecutableName)
    {
        var path = Path.Combine(_sourceDir, name);
        File.WriteAllText(path, "MZ-fake-exe");
        return path;
    }

    private DeploymentPaths Paths() => new(_localAppData, _desktop, _programs);

    private SelfDeployer Deployer(string exeName = DeploymentPaths.ExecutableName, string? sourceDir = null)
    {
        var dir = sourceDir ?? _sourceDir;
        return new SelfDeployer(Paths(), _writer, Path.Combine(dir, exeName), dir, "1.0.0");
    }

    [Theory]
    [InlineData("--install")]
    [InlineData("-i")]
    [InlineData("/install")]
    [InlineData("/i")]
    [InlineData("--INSTALL")]
    [InlineData(" \"--install\" ")]
    public void Parametry_Komandnoy_Stroki_Raspaznavut_Ustanovku(string arg)
    {
        Assert.Equal(DeploymentCommand.Install, DeploymentArguments.Parse(new[] { arg }));
    }

    [Theory]
    [InlineData("--uninstall")]
    [InlineData("-u")]
    [InlineData("/uninstall")]
    public void Parametry_Komandnoy_Stroki_Raspaznavut_Udalenie(string arg)
    {
        Assert.Equal(DeploymentCommand.Uninstall, DeploymentArguments.Parse(new[] { arg }));
    }

    [Fact]
    public void Bez_Parametrov_Prilozhenie_Zapuskaetsya_Obychno()
    {
        Assert.Equal(DeploymentCommand.Run, DeploymentArguments.Parse(null));
        Assert.Equal(DeploymentCommand.Run, DeploymentArguments.Parse(Array.Empty<string>()));
        Assert.Equal(DeploymentCommand.Run, DeploymentArguments.Parse(new[] { "--verbose", "file.txt" }));
    }

    [Fact]
    public void Udalenie_Vazhnee_Ustanovki_Esli_Ukazany_Oba_Parametra()
    {
        // Первым разбирается то, что встретилось раньше: порядок задаёт пользователь.
        Assert.Equal(DeploymentCommand.Uninstall,
            DeploymentArguments.Parse(new[] { "--uninstall", "--install" }));
    }

    [Theory]
    [InlineData("DirectumODataConstructor-Setup.exe", true)]
    [InlineData("Setup.exe", true)]
    [InlineData("setup-win-x64.exe", true)]
    [InlineData(@"C:\\dist\\v1.2\\DirectumODataConstructor-Setup.exe", true)]
    [InlineData("/home/user/build/DirectumODataConstructor-Setup.exe", true)]
    [InlineData(@"C:\\dist\\DirectumODataConstructor.exe", false)]
    [InlineData("DirectumODataConstructor.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Imya_Fayla_Setup_Vklyuchaet_Rezhim_Ustanovki(string? fileName, bool expected)
    {
        Assert.Equal(expected, DeploymentArguments.LooksLikeSetup(fileName));
    }

    [Fact]
    public void Puti_Ustanovki_I_Yarlykov_Vychislyayutsya_Pravilno()
    {
        var paths = Paths();

        Assert.Equal(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName), paths.InstallDirectory);
        Assert.Equal(Path.Combine(paths.InstallDirectory, DeploymentPaths.ExecutableName), paths.InstalledExePath);
        Assert.Equal(Path.Combine(_desktop, DeploymentPaths.ShortcutFileName), paths.DesktopShortcutPath);
        Assert.Equal(
            Path.Combine(_programs, DeploymentPaths.StartMenuFolderName, DeploymentPaths.ShortcutFileName),
            paths.StartMenuShortcutPath);
    }

    [Fact]
    public void Bez_Rabochego_Stola_Yarlyok_Na_Nego_Ne_Planiruetsya()
    {
        var paths = new DeploymentPaths(_localAppData, null, null);

        Assert.Null(paths.DesktopShortcutPath);
        Assert.Null(paths.StartMenuShortcutPath);
    }

    [Fact]
    public void Sravnenie_Papok_Ne_Zavisit_Ot_Registra_I_Zavershayuschego_Slesha()
    {
        var dir = Path.Combine(_localAppData, "DirectumODataConstructor");

        Assert.True(DeploymentPaths.AreSameDirectory(dir, dir + Path.DirectorySeparatorChar));
        Assert.True(DeploymentPaths.AreSameDirectory(dir.ToUpperInvariant(), dir.ToLowerInvariant()));
        Assert.False(DeploymentPaths.AreSameDirectory(dir, _localAppData));
        Assert.False(DeploymentPaths.AreSameDirectory(null, dir));
    }

    [Fact]
    public void Ustanovka_Kopiruet_Exe_I_Fayly_Podderzhki()
    {
        var exe = CreateSourceExe();
        File.WriteAllText(Path.Combine(_sourceDir, "DirectumODataConstructor.Core.dll"), "dll");
        var runtimeDir = Path.Combine(_sourceDir, "runtimes", "win-x64", "native");
        Directory.CreateDirectory(runtimeDir);
        File.WriteAllText(Path.Combine(runtimeDir, "e_sqlite3.dll"), "native");

        var outcome = Deployer().Install();

        Assert.True(outcome.Success, outcome.Error);
        Assert.Null(outcome.Error);
        Assert.True(File.Exists(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, DeploymentPaths.ExecutableName)));
        Assert.True(File.Exists(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, "DirectumODataConstructor.Core.dll")));
        Assert.True(File.Exists(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, "runtimes", "win-x64", "native", "e_sqlite3.dll")));
        Assert.True(outcome.FilesCopied >= 3);
    }

    [Fact]
    public void Ustanovka_Sozdaet_Yarlyk_Na_Rabochem_Stole_I_V_Puske()
    {
        CreateSourceExe();

        var outcome = Deployer().Install();

        Assert.True(outcome.Success);
        Assert.Equal(2, outcome.Shortcuts.Count);
        Assert.Contains(outcome.Shortcuts, s => s == Path.Combine(_desktop, DeploymentPaths.ShortcutFileName));

        var desktop = _writer.Created.Single(c => c.ShortcutPath.StartsWith(_desktop, StringComparison.Ordinal));
        Assert.Equal(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, DeploymentPaths.ExecutableName), desktop.TargetPath);
        Assert.Equal(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName), desktop.WorkingDirectory);
        Assert.Equal(desktop.TargetPath, desktop.IconPath);
        Assert.Equal(DeploymentPaths.ProductName, desktop.Description);
    }

    [Fact]
    public void Yarlyki_Mozhno_Otmenit()
    {
        CreateSourceExe();

        var outcome = Deployer().Install(desktopShortcut: false, startMenuShortcut: false);

        Assert.True(outcome.Success);
        Assert.Empty(outcome.Shortcuts);
        Assert.Empty(_writer.Created);
        // Само приложение при этом всё равно развёрнуто.
        Assert.True(File.Exists(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, DeploymentPaths.ExecutableName)));
    }

    [Fact]
    public void Ustanovka_Povtorno_Ne_Lomaetsya()
    {
        CreateSourceExe();

        var first = Deployer().Install();
        var second = Deployer().Install();

        Assert.True(first.Success);
        Assert.True(second.Success, second.Error);
        // Каждая установка заново ставит оба ярлыка — файлы просто перезаписываются.
        Assert.Equal(4, _writer.Created.Count);
        Assert.True(File.Exists(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, DeploymentPaths.ExecutableName)));
    }

    [Fact]
    public void Ustanovka_Sozdaet_Zapis_O_Versii()
    {
        CreateSourceExe();

        Deployer().Install();

        var info = Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, "install.json");
        Assert.True(File.Exists(info));
        var text = File.ReadAllText(info);
        Assert.Contains("1.0.0", text);
        Assert.Contains("product", text);
    }

    [Fact]
    public void Zapuschennyy_Setup_Stanovitsya_Pod_Kanonichnym_Imenem()
    {
        CreateSourceExe("DirectumODataConstructor-Setup.exe");

        var outcome = Deployer("DirectumODataConstructor-Setup.exe").Install();

        Assert.True(outcome.Success, outcome.Error);
        Assert.True(File.Exists(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, DeploymentPaths.ExecutableName)));
        Assert.Equal(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, DeploymentPaths.ExecutableName),
            _writer.Created.First().TargetPath);
    }

    [Fact]
    public void Zapusk_Iz_Papki_Ustanovki_Tolko_Obnovlyaet_Yarlyki()
    {
        CreateSourceExe();
        Deployer().Install();
        var installDir = Path.Combine(_localAppData, DeploymentPaths.InstallFolderName);
        _writer.Created.Clear();

        var deployer = Deployer(sourceDir: installDir);
        Assert.True(deployer.IsRunningFromInstallDirectory);

        var outcome = deployer.Install();

        Assert.True(outcome.Success, outcome.Error);
        Assert.Equal(0, outcome.FilesCopied);
        Assert.Equal(2, outcome.Shortcuts.Count);
        Assert.True(File.Exists(Path.Combine(installDir, DeploymentPaths.ExecutableName)));
    }

    [Fact]
    public void Udalenie_Ubiraet_Yarlyki_I_Papku()
    {
        CreateSourceExe();
        Deployer().Install();
        var installDir = Path.Combine(_localAppData, DeploymentPaths.InstallFolderName);
        var desktopShortcut = Path.Combine(_desktop, DeploymentPaths.ShortcutFileName);
        Assert.True(File.Exists(desktopShortcut));

        var outcome = Deployer().Uninstall();

        Assert.True(outcome.Success);
        Assert.False(outcome.DirectoryRemovalPending);
        Assert.False(File.Exists(desktopShortcut));
        Assert.False(Directory.Exists(installDir));
        Assert.False(Directory.Exists(Path.Combine(_programs, DeploymentPaths.StartMenuFolderName)));
    }

    [Fact]
    public void Udalenie_Iz_Papki_Ustanovki_Otkladyvaet_Udalenie_Faylov()
    {
        CreateSourceExe();
        Deployer().Install();
        var installDir = Path.Combine(_localAppData, DeploymentPaths.InstallFolderName);

        var outcome = Deployer(sourceDir: installDir).Uninstall();

        Assert.True(outcome.Success);
        Assert.True(outcome.DirectoryRemovalPending);
        Assert.False(File.Exists(Path.Combine(_desktop, DeploymentPaths.ShortcutFileName)));
        // Сама папка остаётся: exe занят запущенным процессом, его удалит вызывающий код.
        Assert.True(Directory.Exists(installDir));
    }

    [Fact]
    public void Otsutstvuyuschiy_Exe_Daet_oshibku_Bez_Isklyucheniya()
    {
        var outcome = Deployer().Install();

        Assert.False(outcome.Success);
        Assert.Contains("Не найден", outcome.Error);
        Assert.Empty(_writer.Created);
    }

    [Fact]
    public void Oshibka_Yarlyka_Ne_Otmenyaet_Ustanovku()
    {
        CreateSourceExe();
        _writer.FailWith = new InvalidOperationException("WScript.Shell недоступен");

        var outcome = Deployer().Install();

        Assert.True(outcome.Success);
        Assert.Empty(outcome.Shortcuts);
        Assert.Equal(2, outcome.Warnings.Count);
        Assert.Contains("WScript.Shell недоступен", outcome.Warnings[0]);
        Assert.True(File.Exists(Path.Combine(_localAppData, DeploymentPaths.InstallFolderName, DeploymentPaths.ExecutableName)));
    }

    private sealed record ShortcutCall(
        string ShortcutPath,
        string TargetPath,
        string? WorkingDirectory,
        string? Description,
        string? IconPath);

    private sealed class FakeShortcutWriter : IShortcutWriter
    {
        public List<ShortcutCall> Created { get; } = new();
        public Exception? FailWith { get; set; }

        public void Create(string shortcutPath, string targetPath, string? workingDirectory = null,
            string? description = null, string? iconPath = null)
        {
            if (FailWith is not null) throw FailWith;

            // Заглушка ведёт себя как настоящий COM: файл ярлыка действительно появляется на диске,
            // иначе нельзя проверить ни повторную установку, ни удаление.
            Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
            File.WriteAllText(shortcutPath, "lnk");

            Created.Add(new ShortcutCall(shortcutPath, targetPath, workingDirectory, description, iconPath));
        }
    }
}
