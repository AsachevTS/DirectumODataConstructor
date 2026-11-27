using DirectumODataConstructor.Core.Url;
using DirectumODataConstructor.ViewModels.Infrastructure;

namespace DirectumODataConstructor.ViewModels;

/// <summary>
/// Подключение к сервису. Учётные данные живут только в памяти процесса:
/// они не пишутся ни в URL, ни в файлы настроек.
/// </summary>
public sealed class ConnectionViewModel : ObservableObject
{
    private string _metadataUrl = "https://server.example/Integration/odata/$metadata";
    private string _login = string.Empty;
    private string _password = string.Empty;
    private bool _isBusy;

    public string MetadataUrl
    {
        get => _metadataUrl;
        set
        {
            if (!SetProperty(ref _metadataUrl, value)) return;
            Raise(nameof(IsAddressValid), nameof(AddressHint));
        }
    }

    public string Login
    {
        get => _login;
        set => SetProperty(ref _login, value);
    }

    /// <summary>
    /// Пароль хранится строкой в памяти, а не в настройках. Поле ввода
    /// связывается через код-behind PasswordBox: WPF не отдаёт Password свойством.
    /// </summary>
    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public bool UseAuthentication => !string.IsNullOrWhiteSpace(Login);

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public bool IsAddressValid => ServiceAddress.TryParse(MetadataUrl, out _, out _);

    public string AddressHint => IsAddressValid
        ? "Адрес $metadata корректен"
        : "Ожидается абсолютный адрес вида https://сервер/Integration/odata/$metadata";

    public bool TryBuildAddress(out ServiceAddress? address, out string? error) =>
        ServiceAddress.TryParse(MetadataUrl, out address, out error);
}
