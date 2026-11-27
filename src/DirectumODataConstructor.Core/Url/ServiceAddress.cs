using System;

namespace DirectumODataConstructor.Core.Url;

/// <summary>
/// Адрес сервиса, полученный из полного адреса $metadata.
/// Имя пути и регистр сохраняются: подставлять /Integration/odata/ жёстко нельзя.
/// </summary>
public sealed class ServiceAddress
{
    private ServiceAddress(Uri serviceUri, string metadataUrl)
    {
        ServiceUri = serviceUri;
        MetadataUrl = metadataUrl;
    }

    public Uri ServiceUri { get; }

    /// <summary>Адрес метаданных ровно так, как его ввёл пользователь.</summary>
    public string MetadataUrl { get; }

    /// <summary>Адрес сервиса со завершающим «/».</summary>
    public string BaseUrl
    {
        get
        {
            var s = ServiceUri.ToString();
            return s.EndsWith("/", StringComparison.Ordinal) ? s : s + "/";
        }
    }

    public static bool TryParse(string? metadataUrl, out ServiceAddress? address, out string? error)
    {
        address = null;
        error = null;

        if (string.IsNullOrWhiteSpace(metadataUrl))
        {
            error = "Укажите полный адрес $metadata.";
            return false;
        }

        var raw = metadataUrl.Trim();

        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            error = "Адрес не является абсолютным URL.";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            error = $"Схема «{uri.Scheme}» не поддерживается. Допустимы только HTTP и HTTPS.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "Логин и пароль внутри URL недопустимы: укажите их в отдельных полях.";
            return false;
        }

        if (!uri.AbsolutePath.EndsWith("/$metadata", StringComparison.OrdinalIgnoreCase) &&
            !uri.AbsolutePath.EndsWith("/$metadata/", StringComparison.OrdinalIgnoreCase))
        {
            error = "Адрес должен оканчиваться на /$metadata, например https://server.example/Integration/odata/$metadata.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            // Молча отбрасывать компоненты нельзя: решение должно быть явным.
            error = "Адрес $metadata не должен содержать query-параметры или фрагмент.";
            return false;
        }

        var path = uri.AbsolutePath;
        var index = path.LastIndexOf("/$metadata", StringComparison.OrdinalIgnoreCase);
        var servicePath = path[..index];
        if (!servicePath.EndsWith("/", StringComparison.Ordinal)) servicePath += "/";

        var builder = new UriBuilder(uri) { Path = servicePath, Query = string.Empty, Fragment = string.Empty };
        address = new ServiceAddress(builder.Uri, raw);
        return true;
    }

    public static ServiceAddress Parse(string metadataUrl)
    {
        if (!TryParse(metadataUrl, out var address, out var error))
            throw new FormatException(error);
        return address!;
    }
}
