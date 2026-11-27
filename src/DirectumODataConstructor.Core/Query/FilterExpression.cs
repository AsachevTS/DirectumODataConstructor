using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DirectumODataConstructor.Core.Query;

/// <summary>
/// Дерево типизированных выражений $filter. Каждый узел знает свой EDM-тип,
/// поэтому результат можно сравнивать и вкладывать в функции.
/// </summary>
public abstract class FilterNode
{
    public abstract string EdmType { get; }

    /// <summary>Максимальная глубина вложенных вызовов функций и cast.</summary>
    public virtual int FunctionDepth => 0;

    public string Render()
    {
        var sb = new StringBuilder();
        Render(sb);
        return sb.ToString();
    }

    protected internal abstract void Render(StringBuilder sb);
}

public sealed class PropertyNode : FilterNode
{
    public PropertyNode(string name, string edmType)
    {
        Name = name;
        Type = edmType;
    }

    public string Name { get; }
    public string Type { get; }
    public override string EdmType => Type;

    protected internal override void Render(StringBuilder sb) => sb.Append(Name);
}

public sealed class LiteralNode : FilterNode
{
    public LiteralNode(string rendered, string edmType)
    {
        Rendered = rendered;
        Type = edmType;
    }

    public string Rendered { get; }
    public string Type { get; }
    public override string EdmType => Type;

    protected internal override void Render(StringBuilder sb) => sb.Append(Rendered);
}

public sealed class BinaryOperatorNode : FilterNode
{
    private static readonly Dictionary<string, int> Precedence = new(StringComparer.Ordinal)
    {
        ["or"] = 1,
        ["and"] = 2,
        ["eq"] = 3, ["ne"] = 3, ["gt"] = 3, ["ge"] = 3, ["lt"] = 3, ["le"] = 3,
        ["add"] = 4, ["sub"] = 4,
        ["mul"] = 5, ["div"] = 5, ["mod"] = 5,
    };

    public BinaryOperatorNode(string op, FilterNode left, FilterNode right, string edmType)
    {
        if (!Precedence.ContainsKey(op)) throw new ArgumentException($"Неизвестная операция «{op}».", nameof(op));
        Op = op;
        Left = left;
        Right = right;
        Type = edmType;
    }

    public string Op { get; }
    public FilterNode Left { get; }
    public FilterNode Right { get; }
    public string Type { get; }

    public override string EdmType => Type;
    public override int FunctionDepth => Math.Max(Left.FunctionDepth, Right.FunctionDepth);

    public static bool IsLogical(string op) => op is "and" or "or";
    public static bool IsComparison(string op) => op is "eq" or "ne" or "gt" or "ge" or "lt" or "le";
    public static bool IsArithmetic(string op) => op is "add" or "sub" or "mul" or "div" or "mod";

    protected internal override void Render(StringBuilder sb)
    {
        var myPrecedence = Precedence[Op];

        // Скобки нужны там, где приоритет ребёнка ниже; на равном приоритете — только если
        // порядок вычислений изменится: справа «a op (b op c)» ≠ «a op b op c» для неассоциативных
        // sub/div/mod, а также для случая, когда операции разные (a sub (b add c)).
        var needLeftParens = Left is BinaryOperatorNode lb && Precedence[lb.Op] < myPrecedence;
        var needRightParens = Right is BinaryOperatorNode rb &&
                              (Precedence[rb.Op] < myPrecedence ||
                               (Precedence[rb.Op] == myPrecedence && !CanDropRightParens(Op, rb.Op)));

        if (needLeftParens) sb.Append('(');
        Left.Render(sb);
        if (needLeftParens) sb.Append(')');

        sb.Append(' ').Append(Op).Append(' ');

        if (needRightParens) sb.Append('(');
        Right.Render(sb);
        if (needRightParens) sb.Append(')');
    }

    /// <summary>
    /// Можно ли опустить скобки у правого операнда с тем же приоритетом. Только для ассоциативных
    /// операций (and, or, add, mul) и только когда операция ребёнка совпадает с родительской.
    /// </summary>
    private static bool CanDropRightParens(string parentOp, string childOp) =>
        string.Equals(parentOp, childOp, StringComparison.Ordinal) && IsAssociative(parentOp);

    private static bool IsAssociative(string op) => op is "and" or "or" or "add" or "mul";
}

public sealed class NotNode : FilterNode
{
    public NotNode(FilterNode operand) => Operand = operand;

    public FilterNode Operand { get; }
    public override string EdmType => "Edm.Boolean";
    public override int FunctionDepth => Operand.FunctionDepth;

    protected internal override void Render(StringBuilder sb)
    {
        sb.Append("not ");
        var needsParens = Operand is BinaryOperatorNode or NotNode;
        if (needsParens) sb.Append('(');
        Operand.Render(sb);
        if (needsParens) sb.Append(')');
    }
}

public enum FilterFunctionKind
{
    String,
    DateTime,
    Numeric,
}

public sealed class FunctionNode : FilterNode
{
    public FunctionNode(string name, string edmType, IReadOnlyList<FilterNode> args, FilterFunctionKind kind = FilterFunctionKind.String)
    {
        Name = name;
        Type = edmType;
        Args = args;
        Kind = kind;
    }

    public string Name { get; }
    public string Type { get; }
    public IReadOnlyList<FilterNode> Args { get; }
    public FilterFunctionKind Kind { get; }

    public override string EdmType => Type;
    public override int FunctionDepth => 1 + Args.Select(a => a.FunctionDepth).DefaultIfEmpty(-1).Max();

    protected internal override void Render(StringBuilder sb)
    {
        sb.Append(Name).Append('(');
        for (var i = 0; i < Args.Count; i++)
        {
            if (i > 0) sb.Append(',');
            Args[i].Render(sb);
        }
        sb.Append(')');
    }
}

/// <summary>Явное приведение типа: cast(выражение,Edm.String).</summary>
public sealed class CastNode : FilterNode
{
    public CastNode(FilterNode operand, string targetEdmType)
    {
        Operand = operand;
        Type = targetEdmType;
    }

    public FilterNode Operand { get; }
    public string Type { get; }

    public override string EdmType => Type;
    public override int FunctionDepth => 1 + Operand.FunctionDepth;

    protected internal override void Render(StringBuilder sb)
    {
        sb.Append("cast(");
        Operand.Render(sb);
        sb.Append(',').Append(Type).Append(')');
    }
}

/// <summary>Справочник функций: число аргументов, тип результата и категория.</summary>
public static class FilterFunctions
{
    public sealed record Signature(string Name, int MinArgs, int MaxArgs, string ReturnType, FilterFunctionKind Kind);

    public static readonly IReadOnlyList<Signature> All = new List<Signature>
    {
        new("contains", 2, 2, "Edm.Boolean", FilterFunctionKind.String),
        new("startswith", 2, 2, "Edm.Boolean", FilterFunctionKind.String),
        new("endswith", 2, 2, "Edm.Boolean", FilterFunctionKind.String),
        new("indexof", 2, 2, "Edm.Int32", FilterFunctionKind.String),
        new("length", 1, 1, "Edm.Int32", FilterFunctionKind.String),
        new("substring", 2, 3, "Edm.String", FilterFunctionKind.String),
        new("tolower", 1, 1, "Edm.String", FilterFunctionKind.String),
        new("toupper", 1, 1, "Edm.String", FilterFunctionKind.String),
        new("trim", 1, 1, "Edm.String", FilterFunctionKind.String),
        new("concat", 2, 2, "Edm.String", FilterFunctionKind.String),

        new("date", 1, 1, "Edm.Date", FilterFunctionKind.DateTime),
        new("time", 1, 1, "Edm.TimeOfDay", FilterFunctionKind.DateTime),
        new("year", 1, 1, "Edm.Int32", FilterFunctionKind.DateTime),
        new("month", 1, 1, "Edm.Int32", FilterFunctionKind.DateTime),
        new("day", 1, 1, "Edm.Int32", FilterFunctionKind.DateTime),
        new("hour", 1, 1, "Edm.Int32", FilterFunctionKind.DateTime),
        new("minute", 1, 1, "Edm.Int32", FilterFunctionKind.DateTime),
        new("second", 1, 1, "Edm.Int32", FilterFunctionKind.DateTime),
        new("now", 0, 0, "Edm.DateTimeOffset", FilterFunctionKind.DateTime),

        new("ceiling", 1, 1, "Edm.Decimal", FilterFunctionKind.Numeric),
        new("floor", 1, 1, "Edm.Decimal", FilterFunctionKind.Numeric),
        new("round", 1, 1, "Edm.Decimal", FilterFunctionKind.Numeric),
    };

    public static Signature? Find(string name) =>
        All.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
}
