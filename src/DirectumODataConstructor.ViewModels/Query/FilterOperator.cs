namespace DirectumODataConstructor.ViewModels.Query;

/// <summary>
/// Оператор сравнения для $filter. Пользователю показывается <see cref="Display"/>,
/// а в запрос уходит <see cref="Code"/> — служебное слово OData.
/// Держим их вместе, чтобы в выпадающем списке не приходилось читать «startswith».
/// </summary>
public sealed record FilterOperator(string Code, string Display, string Hint)
{
    /// <summary>ComboBox без ItemTemplate берёт именно ToString — поэтому здесь человеческий текст.</summary>
    public override string ToString() => Display;
}
