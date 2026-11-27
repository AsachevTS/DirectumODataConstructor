namespace DirectumODataConstructor.Core;

public enum DiagnosticSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2
}

/// <summary>Код + серьёзность + текст. Ошибки блокируют отправку и копирование, предупреждения — нет.</summary>
public sealed record Diagnostic(string Code, DiagnosticSeverity Severity, string Message)
{
    public static Diagnostic Error(string code, string message) => new(code, DiagnosticSeverity.Error, message);
    public static Diagnostic Warning(string code, string message) => new(code, DiagnosticSeverity.Warning, message);
    public static Diagnostic Info(string code, string message) => new(code, DiagnosticSeverity.Info, message);

    public override string ToString() => Message;
}

public static class DiagnosticCodes
{
    // Ошибки адреса и подключения
    public const string MetadataUrlRequired = "E_METADATA_URL_REQUIRED";
    public const string MetadataUrlScheme = "E_METADATA_URL_SCHEME";
    public const string MetadataUrlCredentials = "E_METADATA_URL_CREDENTIALS";
    public const string MetadataUrlQuery = "E_METADATA_URL_QUERY";
    public const string BasicOverHttpBlocked = "E_BASIC_OVER_HTTP";
    public const string Network = "E_NETWORK";
    public const string Timeout = "E_TIMEOUT";
    public const string Tls = "E_TLS";
    public const string Unauthorized = "E_HTTP_401";
    public const string Forbidden = "E_HTTP_403";
    public const string HttpOther = "E_HTTP";
    public const string InvalidMetadataXml = "E_METADATA_XML";
    public const string ResponseTooLarge = "W_RESPONSE_TRUNCATED";

    // Ошибки модели
    public const string UnknownType = "E_UNKNOWN_TYPE";
    public const string BaseTypeCycle = "E_BASETYPE_CYCLE";
    public const string MissingBaseType = "E_BASETYPE_MISSING";
    public const string NoKey = "E_NO_KEY";
    public const string InvalidKey = "E_INVALID_KEY";
    public const string InvalidSkip = "E_INVALID_SKIP";
    public const string InvalidTop = "E_INVALID_TOP";
    public const string InvalidLiteral = "E_INVALID_LITERAL";
    public const string DivisionByZero = "E_DIV_BY_ZERO";
    public const string CollectionRequired = "E_COLLECTION_REQUIRED";
    public const string NavigationNotFound = "E_NAV_NOT_FOUND";
    public const string PropertyNotFound = "E_PROPERTY_NOT_FOUND";
    public const string ValueSegmentNotTerminal = "E_VALUE_NOT_TERMINAL";
    public const string BinaryUnconfirmed = "E_BINARY_UNCONFIRMED";

    // Предупреждения
    public const string ExpandDepth = "W_EXPAND_DEPTH";
    public const string SkipWithoutOrderBy = "W_SKIP_WITHOUT_ORDERBY";
    public const string UnboundedRequest = "W_UNBOUNDED_REQUEST";
    public const string FunctionDepth = "W_FUNCTION_DEPTH";
    public const string CastRequired = "W_CAST_REQUIRED";
    public const string SensitiveValues = "W_SENSITIVE_VALUES";
    public const string SameTypeCollections = "W_SAME_TYPE_COLLECTIONS";
    public const string MetadataIncomplete = "W_METADATA_INCOMPLETE";
}
