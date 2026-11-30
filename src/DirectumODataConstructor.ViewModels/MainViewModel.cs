using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DirectumODataConstructor.Core.Deployment;
using DirectumODataConstructor.Core.Http;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Url;
using DirectumODataConstructor.ViewModels.Infrastructure;
using DirectumODataConstructor.ViewModels.Query;
using DirectumODataConstructor.ViewModels.Services;
using DirectumODataConstructor.ViewModels.Tree;

namespace DirectumODataConstructor.ViewModels;

public enum StatusKind
{
    Info,
    Success,
    Error,
}

/// <summary>
/// Главная модель окна: подключение, дерево метаданных, редактор запроса,
/// предпросмотр и выполнение. Вся логика — здесь; XAML только связывается.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly IODataGateway _gateway;
    private readonly IDeploymentHost? _deployment;

    private string _treeFilterText = string.Empty;
    private TreeNodeViewModel? _selectedNode;
    private QueryEditorViewModel? _editor;
    private string _statusMessage = "Укажите адрес $metadata и нажмите «Загрузить метаданные».";
    private StatusKind _statusKind = StatusKind.Info;
    private bool _isBusy;
    private string _responseInfo = string.Empty;
    private string _metadataSummary = string.Empty;
    private MetadataModel? _model;
    private ServiceAddress? _address;

    private readonly IClipboardService? _clipboard;
    private string _rawResponse = string.Empty;
    private ResponseFormat _viewFormat = ResponseFormat.Auto;

    /// <param name="gateway">Сеть.</param>
    /// <param name="deployment">
    /// Развёртывание приложения. Необязательно: без него кнопка установки недоступна,
    /// а моделям представления в тестах не нужен Windows.
    /// </param>
    /// <param name="clipboard">
    /// Буфер обмена. Без него команды копирования не падают, а просто сообщают,
    /// что копирование недоступно — так модель остаётся платформенно независимой.
    /// </param>
    public MainViewModel(IODataGateway gateway, IDeploymentHost? deployment = null,
        IClipboardService? clipboard = null)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _deployment = deployment;
        _clipboard = clipboard;

        LoadMetadataCommand = new AsyncRelayCommand(LoadMetadataAsync, () => !IsBusy, OnCommandError);
        ExecuteCommand = new AsyncRelayCommand(ExecuteAsync, () => CanExecute, OnCommandError);
        CopyUrlCommand = new RelayCommand(_ => CopyUrl(), () => !string.IsNullOrEmpty(Url));
        CopyWireUrlCommand = new RelayCommand(_ => CopyWireUrl(), () => !string.IsNullOrEmpty(WireUrl));
        AddFilterRuleCommand = new RelayCommand(_ => Editor?.AddFilterRule(), () => Editor is not null);
        ClearSelectionCommand = new RelayCommand(_ => Editor?.SelectNone(), () => Editor is not null);
        InstallCommand = new RelayCommand(_ => InstallApplication(), () => CanInstall);

        FormatAutoCommand = new RelayCommand(_ => ViewFormat = ResponseFormat.Auto);
        FormatPlainCommand = new RelayCommand(_ => ViewFormat = ResponseFormat.Plain);
        FormatJsonCommand = new RelayCommand(_ => ViewFormat = ResponseFormat.Json);
        FormatXmlCommand = new RelayCommand(_ => ViewFormat = ResponseFormat.Xml);
    }

    public ConnectionViewModel Connection { get; } = new();

    public ObservableCollection<TreeNodeViewModel> EntitySets { get; } = new();
    public ObservableCollection<NavigationItemViewModel> Navigations { get; } = new();

    public AsyncRelayCommand LoadMetadataCommand { get; }
    public AsyncRelayCommand ExecuteCommand { get; }
    public RelayCommand CopyUrlCommand { get; }
    public RelayCommand CopyWireUrlCommand { get; }
    public RelayCommand AddFilterRuleCommand { get; }
    public RelayCommand ClearSelectionCommand { get; }

    /// <summary>Переключатели вида панели «Ответ сервера»: авто, как есть, JSON, XML.</summary>
    public RelayCommand FormatAutoCommand { get; }
    public RelayCommand FormatPlainCommand { get; }
    public RelayCommand FormatJsonCommand { get; }
    public RelayCommand FormatXmlCommand { get; }

    /// <summary>«Установить на компьютер»: разворачивает копию приложения и создаёт ярлык.</summary>
    public RelayCommand InstallCommand { get; }

    /// <summary>Доступна ли установка: нужен хост развёртывания (в тестах его нет).</summary>
    public bool CanInstall => _deployment is { IsAvailable: true };

    /// <summary>Приложение уже запущено из папки установки — тогда кнопка означает «обновить ярлык».</summary>
    public bool IsInstalled => _deployment is { IsInstalled: true };

    /// <summary>
    /// Разворачивает приложение и сообщает результат в строке состояния. Исключения наружу не
    /// выходят: пользователю нужен понятный текст, а не стектрейс.
    /// </summary>
    public void InstallApplication()
    {
        if (_deployment is null || !_deployment.IsAvailable)
        {
            SetStatus("Развёртывание доступно только в сборке для Windows.", StatusKind.Error);
            return;
        }

        DeploymentOutcome outcome;

        try
        {
            SetStatus("Развёртывание приложения…", StatusKind.Info);
            outcome = _deployment.Install();
        }
        catch (Exception ex)
        {
            SetStatus("Установка не выполнена: " + ex.Message, StatusKind.Error);
            return;
        }

        if (!outcome.Success)
        {
            SetStatus("Установка не выполнена: " + outcome.Error, StatusKind.Error);
            return;
        }

        var text = outcome.FilesCopied > 0
            ? $"Приложение развёрнуто в {outcome.InstallDirectory} ({outcome.FilesCopied} файлов)."
            : $"Файлы уже развёрнуты в {outcome.InstallDirectory} — обновлены ярлыки.";

        if (outcome.Shortcuts.Count > 0)
            text += " Ярлык на рабочем столе создан.";

        if (outcome.Warnings.Count > 0)
        {
            text += " " + string.Join(" ", outcome.Warnings);
            SetStatus(text, StatusKind.Error);
            return;
        }

        SetStatus(text, StatusKind.Success);
    }

    /// <summary>Последнее скопированное значение — для строки состояния.</summary>
    public string LastCopied { get; private set; } = string.Empty;

    /// <summary>
    /// Копирует адрес в буфер обмена. Копирование делает сама модель, а не обработчик клика:
    /// иначе нажатие не даёт эффекта, если Click сработал раньше команды или команда была недоступна.
    /// </summary>
    private void CopyUrl() => CopyToClipboard(Url, "Полный URL скопирован в буфер обмена.");

    private void CopyWireUrl() =>
        CopyToClipboard(WireUrl, "URL с литералами для HTTP-клиента скопирован в буфер обмена.");

    private void CopyToClipboard(string? value, string successMessage)
    {
        if (string.IsNullOrEmpty(value))
        {
            SetStatus("Копировать нечего: адрес запроса пуст.", StatusKind.Error);
            return;
        }

        var previous = LastCopied;
        LastCopied = value;
        if (previous != value) Raise(nameof(LastCopied));

        if (_clipboard is null)
        {
            SetStatus("Буфер обмена недоступен в этой среде.", StatusKind.Error);
            return;
        }

        if (_clipboard.TrySetText(value))
        {
            SetStatus(successMessage, StatusKind.Success);
        }
        else
        {
            SetStatus("Буфер обмена занят другим приложением — повторите нажатие.", StatusKind.Error);
        }
    }

    public string TreeFilterText
    {
        get => _treeFilterText;
        set
        {
            if (!SetProperty(ref _treeFilterText, value)) return;
            ApplyTreeFilter();
        }
    }

    /// <summary>Выбранный в дереве набор (или связь) — из него строится редактор.</summary>
    public TreeNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (!SetProperty(ref _selectedNode, value)) return;
            OpenEditorFor(value);
        }
    }

    public QueryEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (!SetProperty(ref _editor, value)) return;
            Raise(nameof(HasEditor), nameof(Url), nameof(WireUrl), nameof(QueryString),
                nameof(HasErrors), nameof(IssueSummary), nameof(CanExecute), nameof(EntityTitle));
            Navigations.Clear();
            if (value is not null)
                foreach (var navigation in value.Navigations) Navigations.Add(navigation);
            ExecuteCommand.RaiseCanExecuteChanged();
            AddFilterRuleCommand.RaiseCanExecuteChanged();
            ClearSelectionCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasEditor => Editor is not null;

    public string EntityTitle => Editor is null
        ? "Коллекция не выбрана"
        : $"{Editor.EntitySetName} · {Editor.EntityTypeShortName}";

    public string Url => Editor?.Url ?? string.Empty;
    public string WireUrl => Editor?.WireUrl ?? string.Empty;
    public string QueryString => Editor?.QueryString ?? string.Empty;
    public bool HasErrors => Editor?.HasErrors ?? false;
    public string IssueSummary => Editor?.IssueSummary ?? string.Empty;

    public IReadOnlyList<IssueViewModel> Issues =>
        Editor is null ? Array.Empty<IssueViewModel>() : Editor.Issues;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public StatusKind StatusKind
    {
        get => _statusKind;
        private set
        {
            if (!SetProperty(ref _statusKind, value)) return;
            Raise(nameof(IsStatusError), nameof(IsStatusSuccess));
        }
    }

    public bool IsStatusError => StatusKind == StatusKind.Error;
    public bool IsStatusSuccess => StatusKind == StatusKind.Success;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            Connection.IsBusy = value;
            LoadMetadataCommand.RaiseCanExecuteChanged();
            ExecuteCommand.RaiseCanExecuteChanged();
        }
    }

    public string MetadataSummary
    {
        get => _metadataSummary;
        private set => SetProperty(ref _metadataSummary, value);
    }

    /// <summary>
    /// Как показывать тело ответа: как пришло, с отступами JSON или с отступами XML.
    /// Значение «авто» (по умолчанию) распознаёт формат по содержимому.
    /// </summary>
    public ResponseFormat ViewFormat
    {
        get => _viewFormat;
        set
        {
            if (!SetProperty(ref _viewFormat, value)) return;
            Raise(nameof(ResponseText), nameof(IsFormatAuto), nameof(IsFormatPlain),
                nameof(IsFormatJson), nameof(IsFormatXml));
        }
    }

    public bool IsFormatAuto => ViewFormat == ResponseFormat.Auto;
    public bool IsFormatPlain => ViewFormat == ResponseFormat.Plain;
    public bool IsFormatJson => ViewFormat == ResponseFormat.Json;
    public bool IsFormatXml => ViewFormat == ResponseFormat.Xml;

    /// <summary>
    /// Тело ответа в выбранном виде. Хранится сырым, а форматирование применяется на чтение:
    /// переключение вида не требует повторного запроса к серверу.
    /// </summary>
    public string ResponseText => ResponseFormatter.Apply(_rawResponse, ViewFormat);

    /// <summary>Сырое тело ответа — без отступов, ровно как пришло по сети.</summary>
    public string RawResponse => _rawResponse;

    private void SetResponse(string? body)
    {
        _rawResponse = body ?? string.Empty;
        Raise(nameof(ResponseText), nameof(RawResponse));
    }

    public string ResponseInfo
    {
        get => _responseInfo;
        private set => SetProperty(ref _responseInfo, value);
    }

    public bool CanExecute => Editor is not null && !Editor.HasErrors &&
                              string.IsNullOrEmpty(Editor.BuildError) && !IsBusy;

    /// <summary>Загрузка $metadata и построение дерева.</summary>
    public async Task LoadMetadataAsync()
    {
        if (!Connection.TryBuildAddress(out _, out var addressError))
        {
            SetStatus(addressError ?? "Адрес $metadata некорректен.", StatusKind.Error);
            return;
        }

        IsBusy = true;
        SetStatus("Загрузка метаданных…", StatusKind.Info);

        try
        {
            var outcome = await _gateway.LoadMetadataAsync(
                Connection.MetadataUrl, Connection.Login, Connection.Password, CancellationToken.None)
                .ConfigureAwait(true);

            if (!outcome.IsSuccess || outcome.Model is null || outcome.Address is null)
            {
                SetStatus(Describe(outcome.Failure, "Метаданные не загружены."), StatusKind.Error);
                return;
            }

            _model = outcome.Model;
            _address = outcome.Address;
            BuildTree(outcome.Model);
            MetadataSummary = $"{outcome.Model.EntitySets.Count} наборов · " +
                              $"{outcome.Model.EntityTypes.Count} типов · {outcome.Duration.TotalMilliseconds:F0} мс";

            SelectedNode = EntitySets.FirstOrDefault();
            SetStatus($"Метаданные загружены за {outcome.Duration.TotalMilliseconds:F0} мс.", StatusKind.Success);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Выполнение GET-запроса на сервере.</summary>
    public async Task ExecuteAsync()
    {
        if (Editor is null) return;

        if (Editor.HasErrors)
        {
            SetStatus("Запрос содержит ошибки — выполнение заблокировано.", StatusKind.Error);
            return;
        }

        IsBusy = true;
        SetStatus("Выполнение запроса…", StatusKind.Info);

        try
        {
            var outcome = await _gateway.ExecuteAsync(
                Editor.WireUrl, Connection.Login, Connection.Password, CancellationToken.None)
                .ConfigureAwait(true);

            if (!outcome.IsSuccess)
            {
                SetStatus(Describe(outcome.Failure, "Запрос завершился ошибкой."), StatusKind.Error);
                SetResponse(outcome.HasBody ? outcome.Body : string.Empty);
                ResponseInfo = outcome.StatusCode is null ? string.Empty : $"HTTP {outcome.StatusCode}";
                return;
            }

            SetResponse(outcome.IsBinary
                ? $"Двоичный ответ: {outcome.BytesCounted:N0} байт. Содержимое не отображается."
                : outcome.Body);
            ResponseInfo = $"HTTP {outcome.StatusCode} · {outcome.BytesCounted:N0} байт · {outcome.Duration.TotalMilliseconds:F0} мс";
            SetStatus($"Запрос выполнен: HTTP {outcome.StatusCode}.", StatusKind.Success);
        }
        finally
        {
            IsBusy = false;
            ExecuteCommand.RaiseCanExecuteChanged();
        }
    }

    private void BuildTree(MetadataModel model)
    {
        EntitySets.Clear();

        foreach (var set in model.EntitySets.Values.OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            var type = model.GetSetEntityType(set);
            var node = new TreeNodeViewModel(
                set.Name,
                TreeNodeKind.EntitySet,
                subtitle: type is null ? set.EntityTypeFullName : type.Name,
                fullName: set.EntityTypeFullName,
                isBroken: type is null);

            if (type is not null)
            {
                foreach (var navigation in model.GetNavigation(type))
                {
                    var target = model.TryGetEntityType(navigation.Type.FullName);
                    var child = new TreeNodeViewModel(
                        navigation.Name,
                        TreeNodeKind.Navigation,
                        subtitle: target?.Name ?? navigation.Type.FullName,
                        fullName: navigation.Type.FullName,
                        isCollection: navigation.IsCollection,
                        isBroken: target is null || navigation.RequiresTypeCast);

                    AppendNavigationChildren(child, model, target, depth: 2);
                    node.Add(child);
                }
            }

            EntitySets.Add(node);
        }

        ApplyTreeFilter();
    }

    /// <summary>Два уровня вложенности в дереве достаточно для выбора пути $expand.</summary>
    private static void AppendNavigationChildren(
        TreeNodeViewModel parent,
        MetadataModel model,
        EdmEntityType? type,
        int depth)
    {
        if (type is null || depth > 2) return;

        foreach (var navigation in model.GetNavigation(type))
        {
            var target = model.TryGetEntityType(navigation.Type.FullName);
            var child = new TreeNodeViewModel(
                navigation.Name,
                TreeNodeKind.Navigation,
                subtitle: target?.Name ?? navigation.Type.FullName,
                fullName: navigation.Type.FullName,
                isCollection: navigation.IsCollection,
                isBroken: target is null || navigation.RequiresTypeCast);

            parent.Add(child);
        }
    }

    private void ApplyTreeFilter()
    {
        foreach (var node in EntitySets) node.ApplyFilter(TreeFilterText);
    }

    private void OpenEditorFor(TreeNodeViewModel? node)
    {
        if (node is null || _model is null || _address is null)
        {
            Editor = null;
            return;
        }

        // Работаем только с наборами: связи в дереве служат подсказкой при выборе $expand.
        var setName = node.IsEntitySet ? node.Name : FindOwningSetName(node);
        if (setName is null)
        {
            Editor = null;
            return;
        }

        var editor = new QueryEditorViewModel(_model, _address, setName);
        editor.Changed += OnEditorChanged;
        Editor = editor;
    }

    private void OnEditorChanged(object? sender, EventArgs e) =>
        Raise(nameof(Url), nameof(WireUrl), nameof(QueryString),
            nameof(HasErrors), nameof(IssueSummary), nameof(CanExecute));

    private string? FindOwningSetName(TreeNodeViewModel node)
    {
        foreach (var set in EntitySets)
            if (set.Flatten().Contains(node))
                return set.Name;
        return null;
    }

    private void OnCommandError(Exception exception)
    {
        // Сеть и разбор не должны ронять окно: показываем текст и продолжаем.
        var failure = HttpErrorClassifier.Classify(exception);
        SetStatus(Describe(failure, exception.Message), StatusKind.Error);
        IsBusy = false;
    }

    private static string Describe(FailureInfo? failure, string fallback) =>
        failure is null
            ? fallback
            : $"{failure.Title}. {failure.Detail}".Trim();

    private void SetStatus(string message, StatusKind kind)
    {
        StatusMessage = message;
        StatusKind = kind;
    }
}
