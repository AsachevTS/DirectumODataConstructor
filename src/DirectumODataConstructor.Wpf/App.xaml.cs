using System;
using System.Windows;
using System.Windows.Threading;
using DirectumODataConstructor.Core.Deployment;
using DirectumODataConstructor.ViewModels;
using DirectumODataConstructor.ViewModels.Services;
using DirectumODataConstructor.Wpf.Installation;
using DirectumODataConstructor.Wpf.Views;

namespace DirectumODataConstructor.Wpf;

/// <summary>
/// Точка сборки приложения. Тот же exe работает и программой, и развёртывателем:
///
///   DirectumODataConstructor.exe              — обычный запуск;
///   DirectumODataConstructor.exe --install    — тихая установка в %LOCALAPPDATA% + ярлыки;
///   DirectumODataConstructor.exe --uninstall  — удаление ярлыков и папки установки;
///   DirectumODataConstructor-Setup.exe        — установка с подтверждением и запуском.
///
/// В single-file сборке exe содержит всё необходимое, поэтому «развёртка» — это копирование
/// самого себя в постоянную папку, а не распаковка архива.
/// </summary>
public partial class App : Application
{
    private CoreODataGateway? _gateway;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var command = DeploymentArguments.Parse(e.Args);
        var launchedAsSetup = DeploymentArguments.LooksLikeSetup(Environment.ProcessPath);
        var host = new DeploymentHost();

        if (command == DeploymentCommand.Uninstall)
        {
            RunUninstall(host);
            return;
        }

        if (command == DeploymentCommand.Install)
        {
            // Тихий режим: без окон и подтверждений — для сценариев развёртывания.
            RunSilentInstall(host);
            return;
        }

        if (launchedAsSetup && host.IsAvailable)
        {
            RunSetup(host);
            return;
        }

        StartMainWindow(host);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _gateway?.Dispose();
        base.OnExit(e);
    }

    private void StartMainWindow(DeploymentHost host)
    {
        _gateway = new CoreODataGateway();
        var viewModel = new MainViewModel(_gateway, host);

        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Show();
    }

    /// <summary>Установщик: спрашиваем, разворачиваем, запускаем установленную копию.</summary>
    private void RunSetup(DeploymentHost host)
    {
        var question =
            $"Развернуть «{DeploymentPaths.ProductName}» на этом компьютере?\n\n" +
            $"Папка: {host.InstallDirectory}\n" +
            $"Ярлык: {host.DesktopShortcutPath ?? "рабочий стол недоступен"}";

        var answer = MessageBox.Show(question, "Установка",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);

        if (answer != MessageBoxResult.Yes)
        {
            Shutdown(0);
            return;
        }

        var outcome = host.Install();

        if (!outcome.Success)
        {
            MessageBox.Show("Установка не выполнена:\n\n" + outcome.Error, "Установка",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var report = Describe(outcome);
        if (host.LaunchInstalled())
        {
            MessageBox.Show(report + "\n\nПриложение запущено.",
                "Установка завершена", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(report, "Установка завершена", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        Shutdown(0);
    }

    private void RunSilentInstall(DeploymentHost host)
    {
        if (!host.IsAvailable)
        {
            Shutdown(1);
            return;
        }

        var outcome = host.Install();
        Shutdown(outcome.Success ? 0 : 1);
    }

    private void RunUninstall(DeploymentHost host)
    {
        if (!host.IsAvailable)
        {
            MessageBox.Show("Удаление доступно только в сборке для Windows.", "Удаление",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
            return;
        }

        var confirm = MessageBox.Show(
            $"Удалить «{DeploymentPaths.ProductName}»?\n\nБудут удалены ярлыки и папка:\n{host.InstallDirectory}",
            "Удаление", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
        {
            Shutdown(0);
            return;
        }

        var outcome = host.Uninstall();

        if (outcome.DirectoryRemovalPending)
        {
            // Приложение запущено из удаляемой папки: файлы освободятся после выхода.
            host.ScheduleDirectoryRemoval();
        }

        MessageBox.Show(Describe(outcome), "Удаление", MessageBoxButton.OK, MessageBoxImage.Information);
        Shutdown(0);
    }

    private static string Describe(DeploymentOutcome outcome)
    {
        var text = $"Папка установки: {outcome.InstallDirectory}\n" +
                   $"Скопировано файлов: {outcome.FilesCopied}\n" +
                   $"Создано ярлыков: {outcome.Shortcuts.Count}";

        if (outcome.DirectoryRemovalPending)
            text += "\n\nФайлы программы будут удалены автоматически после закрытия приложения.";

        if (outcome.Warnings.Count > 0)
            text += "\n\nЗамечания:\n• " + string.Join("\n• ", outcome.Warnings);

        return text;
    }

    /// <summary>
    /// Необработанное исключение не должно закрывать окно с потерянными настройками:
    /// показываем сообщение и продолжаем работу.
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            "Непредвиденная ошибка:\n\n" + e.Exception.Message,
            "Конструктор OData-запросов",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }
}
