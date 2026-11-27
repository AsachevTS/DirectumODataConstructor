using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Serialization;

namespace DirectumODataConstructor.Core.Query;

/// <summary>Итог разбора текстового выражения $filter: дерево либо список ошибок.</summary>
public sealed record FilterParseResult(FilterNode? Node, IReadOnlyList<string> Errors)
{
    public bool IsSuccess => Node is not null && Errors.Count == 0;
}

/// <summary>
/// Разбор текстового $filter по грамматике OData 4.0 (ABNF, раздел 5.1.1).
/// Выражение сначала превращается в дерево типизированных узлов, затем
/// UrlBuilder сериализует его заново — так пользователь может писать и
/// <c>doc.Date ge 2024-01-01</c>, и <c>(a add b) mul 2</c>, и <c>not contains(x,'y')</c>,
/// а на выходе получается каноническая запись с правильными скобками.
///
/// Типы проверяются по метаданным: свойство должно существовать (включая унаследованные),
/// функция — быть в справочнике <see cref="FilterFunctions"/>, литерал — соответствовать
/// типу сравниваемого свойства. Ошибки собираются все сразу, чтобы пользователь
/// видел не первую проблему, а весь список.
/// </summary>
public sealed class FilterParser
{
    private readonly MetadataModel _model;
    private readonly EdmEntityType _rootType;
    private readonly List<string> _errors = new();

    private string _text = string.Empty;
    private int _pos;

    /// <summary>Текущий тип «контекста свойства» — через него разрешаются имена после навигаций.</summary>
    private EdmEntityType? _contextType;

    private FilterParser(MetadataModel model, EdmEntityType rootType)
    {
        _model = model;
        _rootType = rootType;
    }

    /// <summary>
    /// Разобрать выражение в контексте типа сущности <paramref name="entityType"/>.
    /// Пустая строка — это отсутствие фильтра, а не ошибка.
    /// </summary>
    public static FilterParseResult Parse(string? expression, MetadataModel model, EdmEntityType entityType)
    {
        if (string.IsNullOrWhiteSpace(expression))
            return new FilterParseResult(null, Array.Empty<string>());

        var parser = new FilterParser(model, entityType);
        var node = parser.ParseRoot(expression.Trim());

        if (parser._pos < parser._text.Length)
            parser.Error($"Лишние символы в позиции {parser._pos + 1}: «{parser._text[parser._pos..]}».");

        return new FilterParseResult(parser._errors.Count == 0 ? node : null, parser._errors.ToArray());
    }

    private FilterNode? ParseRoot(string text)
    {
        _text = text;
        _pos = 0;
        _contextType = _rootType;

        var node = ParseOr();

        // Корень filter — логическое выражение: сравнение, функция-предикат или and/or/not.
        if (node is not null && !IsBoolean(node.EdmType))
            Error($"Выражение $filter должно быть логическим, а получено «{node.EdmType}».");

        return node;
    }

    // ---------- Уровни грамматики ----------

    private FilterNode? ParseOr()
    {
        var left = ParseAnd();

        while (MatchKeyword("or"))
        {
            var right = ParseAnd();
            left = Combine("or", left, right, "Edm.Boolean");
        }

        return left;
    }

    private FilterNode? ParseAnd()
    {
        var left = ParseComparison();

        while (MatchKeyword("and"))
        {
            var right = ParseComparison();
            left = Combine("and", left, right, "Edm.Boolean");
        }

        return left;
    }

    private FilterNode? ParseComparison()
    {
        var left = ParseAdditive();
        if (left is null) return null;

        var op = MatchAnyKeyword("eq", "ne", "gt", "ge", "lt", "le");
        if (op is null) return left;

        var right = ParseAdditive();
        CheckComparable(left, right, op);
        return Combine(op, left, right, "Edm.Boolean");
    }

    private FilterNode? ParseAdditive()
    {
        var left = ParseMultiplicative();
        if (left is null) return null;

        while (true)
        {
            var op = MatchAnyKeyword("add", "sub");
            if (op is null) return left;

            var right = ParseMultiplicative();
            left = CombineArithmetic(op, left, right);
        }
    }

    private FilterNode? ParseMultiplicative()
    {
        var left = ParseUnary();
        if (left is null) return null;

        while (true)
        {
            var op = MatchAnyKeyword("mul", "div", "mod");
            if (op is null) return left;

            var right = ParseUnary();

            // Деление на нулевой литерал ловится до сети: сервер вернул бы 400 без пояснений.
            if (op == "div" && right is LiteralNode { Rendered: "0" or "0.0" })
                Error("Деление на ноль в выражении $filter.");

            left = CombineArithmetic(op, left, right);
        }
    }

    private FilterNode? ParseUnary()
    {
        if (MatchKeyword("not"))
        {
            var operand = ParseUnary();
            if (operand is null) return null;

            if (!IsBoolean(operand.EdmType))
                Error($"Оператор not требует логического операнда, получено «{operand.EdmType}».");

            return new NotNode(operand);
        }

        if (MatchKeyword("cast"))
            return ParseCast();

        return ParsePrimary();
    }

    private FilterNode? ParseCast()
    {
        Expect('(');
        var operand = ParseOr();
        Expect(',');

        var typeName = ReadIdentifierPath();
        Expect(')');

        if (operand is null) return null;

        var target = NormalizeTypeName(typeName);
        if (target is null)
        {
            Error($"Неизвестный тип в cast: «{typeName}».");
            return null;
        }

        return new CastNode(operand, target);
    }

    private FilterNode? ParsePrimary()
    {
        SkipSpaces();
        if (_pos >= _text.Length)
        {
            Error("Неожиданный конец выражения.");
            return null;
        }

        var c = _text[_pos];

        if (c == '(')
        {
            _pos++;
            var inner = ParseOr();
            Expect(')');
            return inner;
        }

        if (c == '\'')
            return ParseStringLiteral();

        if (char.IsDigit(c) || (c == '-' && _pos + 1 < _text.Length && char.IsDigit(_text[_pos + 1])))
            return ParseNumericLiteral();

        if (c == '$')
            return ParseParameter();

        if (char.IsLetter(c) || c == '_')
            return ParseIdentifierOrCall();

        Error($"Неожиданный символ «{c}» в позиции {_pos + 1}.");
        _pos++;
        return null;
    }

    private FilterNode ParseStringLiteral()
    {
        _pos++; // открывающая кавычка

        var sb = new StringBuilder();
        while (_pos < _text.Length)
        {
            if (_text[_pos] == '\'')
            {
                // Удвоенный апостроф внутри строки — это сам апостроф (OData 4.0, 5.1.1.1).
                if (_pos + 1 < _text.Length && _text[_pos + 1] == '\'')
                {
                    sb.Append('\'');
                    _pos += 2;
                    continue;
                }

                _pos++;
                return new LiteralNode(ODataLiteral.StringValue(sb.ToString()), "Edm.String");
            }

            sb.Append(_text[_pos]);
            _pos++;
        }

        Error("Незакрытая строковая константа.");
        return new LiteralNode(ODataLiteral.StringValue(sb.ToString()), "Edm.String");
    }

    private FilterNode ParseNumericLiteral()
    {
        var start = _pos;
        if (_text[_pos] == '-') _pos++;

        var hasDot = false;
        var hasExponent = false;

        while (_pos < _text.Length)
        {
            var ch = _text[_pos];
            if (char.IsDigit(ch)) { _pos++; continue; }
            if (ch == '.' && !hasDot && !hasExponent) { hasDot = true; _pos++; continue; }
            if ((ch == 'e' || ch == 'E') && !hasExponent)
            {
                hasExponent = true;
                _pos++;
                if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-')) _pos++;
                continue;
            }
            break;
        }

        var raw = _text[start.._pos];

        if (hasDot || hasExponent)
        {
            if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            {
                Error($"Некорректное число «{raw}».");
                return new LiteralNode("0", "Edm.Decimal");
            }

            return new LiteralNode(ODataLiteral.DecimalValue(d), "Edm.Decimal");
        }

        if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l))
        {
            Error($"Некорректное число «{raw}».");
            return new LiteralNode("0", "Edm.Int32");
        }

        // Int64, только если значение действительно не помещается в Int32.
        var type = l is >= int.MinValue and <= int.MaxValue ? "Edm.Int32" : "Edm.Int64";
        return new LiteralNode(ODataLiteral.IntegerValue(l), type);
    }

    /// <summary>Системный параметр вида $it — в Directum RX встречается в фильтрах по коллекциям.</summary>
    private FilterNode ParseParameter()
    {
        var start = _pos;
        _pos++; // $
        while (_pos < _text.Length && (char.IsLetterOrDigit(_text[_pos]) || _text[_pos] == '_')) _pos++;

        var name = _text[start.._pos];
        if (name.Length == 1)
            Error("После «$» ожидалось имя параметра.");

        return new LiteralNode(name, "Edm.Untyped");
    }

    private FilterNode? ParseIdentifierOrCall()
    {
        var start = _pos;
        var identifier = ReadIdentifierPath();

        SkipSpaces();

        // Вызов функции: contains(Name,'x'), year(Date) и т.п.
        if (_pos < _text.Length && _text[_pos] == '(')
        {
            _pos++;
            var args = new List<FilterNode>();

            if (!PeekIs(')'))
            {
                do
                {
                    var arg = ParseOr();
                    if (arg is not null) args.Add(arg);
                }
                while (Match(','));
            }

            Expect(')');
            return BuildFunction(identifier, args, start);
        }

        return ResolveProperty(identifier);
    }

    private FilterNode BuildFunction(string name, List<FilterNode> args, int position)
    {
        var signature = FilterFunctions.Find(name);
        if (signature is null)
        {
            Error($"Неизвестная функция «{name}» в позиции {position + 1}.");
            return new LiteralNode("null", "Edm.Untyped");
        }

        if (args.Count < signature.MinArgs || args.Count > signature.MaxArgs)
        {
            var expected = signature.MinArgs == signature.MaxArgs
                ? signature.MinArgs.ToString(CultureInfo.InvariantCulture)
                : $"{signature.MinArgs}..{signature.MaxArgs}";
            Error($"Функция «{name}» ожидает {expected} аргумент(ов), передано {args.Count}.");
        }

        CheckFunctionArguments(signature, args);

        return new FunctionNode(signature.Name, signature.ReturnType, args, signature.Kind);
    }

    private void CheckFunctionArguments(FilterFunctions.Signature signature, List<FilterNode> args)
    {
        // Строковые функции Directum RX принимают первым аргументом строковое свойство:
        // length(Counterparty) вместо length(Number) — типичная ошибка, которую лучше поймать локально.
        if (signature.Kind == FilterFunctionKind.String && signature.Name != "concat" && args.Count > 0)
        {
            var first = args[0];
            if (first.EdmType is not ("Edm.String" or "Edm.Untyped"))
                Error($"Функция «{signature.Name}» ожидает строковый аргумент, получено «{first.EdmType}».");
        }

        if (signature.Kind == FilterFunctionKind.DateTime && signature.Name != "now" && args.Count > 0)
        {
            var first = args[0];
            var primitive = EdmPrimitive.Parse(first.EdmType, out _);
            var acceptable = EdmPrimitive.IsTemporal(primitive) || first.EdmType == "Edm.Untyped";

            // year(now()) допустим: аргумент — результат функции, её тип проверен выше.
            if (!acceptable && first is PropertyNode)
                Error($"Функция «{signature.Name}» ожидает дату или время, получено «{first.EdmType}».");
        }
    }

    private FilterNode? ResolveProperty(string identifier)
    {
        var property = _model.FindProperty(_contextType ?? _rootType, identifier);
        if (property is not null)
            return new PropertyNode(property.Name, property.Type.FullName);

        // Путь через навигацию: Author/Name или Author.Name — OData допускает оба варианта.
        var segments = identifier.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > 1)
            return ResolveNavigationPath(segments);

        if (string.Equals(identifier, "null", StringComparison.OrdinalIgnoreCase))
            return new LiteralNode("null", "Edm.Untyped");

        if (string.Equals(identifier, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(identifier, "false", StringComparison.OrdinalIgnoreCase))
            return new LiteralNode(identifier.ToLowerInvariant(), "Edm.Boolean");

        Error($"Свойство «{identifier}» не найдено в типе «{(_contextType ?? _rootType).Name}».");
        return null;
    }

    /// <summary>Свойство, доступное через навигацию: <c>Author/Name</c>.</summary>
    private FilterNode? ResolveNavigationPath(string[] segments)
    {
        var type = _contextType ?? _rootType;
        var rendered = new StringBuilder();

        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            var isLast = i == segments.Length - 1;

            if (!isLast)
            {
                var navigation = _model.FindNavigation(type, segment);
                if (navigation is null)
                {
                    Error($"Связь «{segment}» не найдена в типе «{type.Name}».");
                    return null;
                }

                var target = _model.TryGetEntityType(navigation.Type.FullName);
                if (target is null)
                {
                    Error($"Тип «{navigation.Type.FullName}» связи «{segment}» не найден в метаданных.");
                    return null;
                }

                if (rendered.Length > 0) rendered.Append('/');
                rendered.Append(navigation.Name);
                type = target;
                continue;
            }

            var property = _model.FindProperty(type, segment);
            if (property is null)
            {
                Error($"Свойство «{segment}» не найдено в типе «{type.Name}».");
                return null;
            }

            if (rendered.Length > 0) rendered.Append('/');
            rendered.Append(property.Name);

            return new PropertyNode(rendered.ToString(), property.Type.FullName);
        }

        return null;
    }

    // ---------- Проверки совместимости ----------

    private void CheckComparable(FilterNode? left, FilterNode? right, string op)
    {
        if (left is null || right is null) return;

        var leftKind = EdmPrimitive.Parse(left.EdmType, out _);
        var rightKind = EdmPrimitive.Parse(right.EdmType, out _);

        // null сравнивается с чем угодно — сервер сам применит правило для nullable.
        if (left.EdmType == "Edm.Untyped" || right.EdmType == "Edm.Untyped") return;

        if (leftKind == EdmPrimitiveKind.Unknown || rightKind == EdmPrimitiveKind.Unknown) return;

        if (op is "gt" or "ge" or "lt" or "le")
        {
            if (!EdmPrimitive.IsComparable(leftKind) || !EdmPrimitive.IsComparable(rightKind))
            {
                Error($"Операция «{op}» неприменима к «{left.EdmType}» и «{right.EdmType}».");
                return;
            }
        }

        // Число сравнивать со строкой бессмысленно: сервер ответит 400.
        if (EdmPrimitive.IsNumeric(leftKind) != EdmPrimitive.IsNumeric(rightKind) &&
            (EdmPrimitive.IsNumeric(leftKind) || EdmPrimitive.IsNumeric(rightKind)))
        {
            Error($"Несравнимые типы: «{left.EdmType}» и «{right.EdmType}».");
        }
    }

    private FilterNode Combine(string op, FilterNode? left, FilterNode? right, string resultType)
    {
        if (left is null || right is null)
            return left ?? right ?? new LiteralNode("null", "Edm.Untyped");

        if (BinaryOperatorNode.IsLogical(op))
        {
            if (!IsBoolean(left.EdmType) || !IsBoolean(right.EdmType))
                Error($"Операция «{op}» требует логических операндов, получено «{left.EdmType}» и «{right.EdmType}».");
        }

        return new BinaryOperatorNode(op, left, right, resultType);
    }

    private FilterNode CombineArithmetic(string op, FilterNode? left, FilterNode? right)
    {
        if (left is null || right is null)
            return left ?? right ?? new LiteralNode("0", "Edm.Int32");

        var leftKind = EdmPrimitive.Parse(left.EdmType, out _);
        var rightKind = EdmPrimitive.Parse(right.EdmType, out _);

        if (!EdmPrimitive.IsNumeric(leftKind) || !EdmPrimitive.IsNumeric(rightKind))
            Error($"Арифметика «{op}» применима только к числам, получено «{left.EdmType}» и «{right.EdmType}».");

        // Decimal «побеждает» при смешении: Int32 + Decimal = Decimal.
        var resultType = leftKind == EdmPrimitiveKind.Decimal || rightKind == EdmPrimitiveKind.Decimal
            ? "Edm.Decimal"
            : left.EdmType;

        return new BinaryOperatorNode(op, left, right, resultType);
    }

    private static bool IsBoolean(string edmType) => edmType == "Edm.Boolean";

    // ---------- Лексер ----------

    private string ReadIdentifierPath()
    {
        SkipSpaces();
        var start = _pos;

        while (_pos < _text.Length)
        {
            var ch = _text[_pos];
            if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '.' || ch == '/') { _pos++; continue; }
            break;
        }

        if (start == _pos)
        {
            Error($"Ожидалось имя в позиции {_pos + 1}.");
            return string.Empty;
        }

        return _text[start.._pos];
    }

    private bool MatchKeyword(string keyword)
    {
        SkipSpaces();
        var end = _pos + keyword.Length;
        if (end > _text.Length) return false;

        if (!string.Equals(_text[_pos..end], keyword, StringComparison.OrdinalIgnoreCase)) return false;

        // Ключевое слово должно быть отдельным словом: andromeda — это имя свойства, не and.
        if (end < _text.Length && (char.IsLetterOrDigit(_text[end]) || _text[end] == '_')) return false;

        _pos = end;
        return true;
    }

    private string? MatchAnyKeyword(params string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            var save = _pos;
            if (MatchKeyword(keyword)) return keyword;
            _pos = save;
        }

        return null;
    }

    private bool Match(char symbol)
    {
        SkipSpaces();
        if (_pos < _text.Length && _text[_pos] == symbol)
        {
            _pos++;
            return true;
        }

        return false;
    }

    private void Expect(char symbol)
    {
        SkipSpaces();
        if (_pos < _text.Length && _text[_pos] == symbol)
        {
            _pos++;
            return;
        }

        var found = _pos < _text.Length ? $"«{_text[_pos]}»" : "конец выражения";
        Error($"Ожидался символ «{symbol}», найден {found} в позиции {_pos + 1}.");
    }

    private bool PeekIs(char symbol)
    {
        SkipSpaces();
        return _pos < _text.Length && _text[_pos] == symbol;
    }

    private void SkipSpaces()
    {
        while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos])) _pos++;
    }

    private void Error(string message)
    {
        if (!_errors.Contains(message)) _errors.Add(message);
    }

    /// <summary>Привести запись типа из cast() к каноническому виду Edm.X / Namespace.Type.</summary>
    private string? NormalizeTypeName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        // Короткая запись: cast(X,String) — Directum RX понимает и её, но канон — Edm.String.
        if (!raw.Contains('.'))
        {
            var primitive = EdmPrimitive.Parse("Edm." + raw, out _);
            return primitive != EdmPrimitiveKind.Unknown ? "Edm." + raw : null;
        }

        if (raw.StartsWith("Edm.", StringComparison.OrdinalIgnoreCase))
        {
            var name = "Edm." + raw[4..];
            return EdmPrimitive.Parse(name, out _) != EdmPrimitiveKind.Unknown ? name : null;
        }

        return _model.TryGetEntityType(raw) is not null || _model.TryGetComplexType(raw) is not null ? raw : null;
    }
}
