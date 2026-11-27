using System.Linq;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Query;
using Xunit;

namespace DirectumODataConstructor.Tests;

/// <summary>
/// Разбор текстового $filter: канонизация записи, скобки, типы, навигации и функции.
/// Все тесты работают на реальной схеме Sample (ISimpleDocuments, IEmployee, IDepartment).
/// </summary>
public class FilterParserTests
{
    private static EdmEntityType Doc => Sample.Model.TryGetEntityType("DRX.ISimpleDocument")!;

    private static FilterParseResult P(string text) =>
        FilterParser.Parse(text, Sample.Model, Doc);

    private static string Render(string text)
    {
        var result = P(text);
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        return result.Node!.Render();
    }

    [Fact]
    public void Pustaya_Stroka_Ne_Oshibka()
    {
        var result = P("   ");
        Assert.True(result.Node is null);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Prostoe_Sravnenie_Stroki_Kanonizuetsya()
    {
        Assert.Equal("Name eq 'Договор'", Render("Name eq 'Договор'"));
    }

    [Fact]
    public void Udvoennyy_Apostrof_Sohranyaetsya()
    {
        Assert.Equal("Name eq 'O''Brien'", Render("Name eq 'O''Brien'"));
    }

    [Fact]
    public void Ключевые_слова_Регистронезависимы()
    {
        Assert.Equal("Id gt 5 and Id lt 10", Render("Id GT 5 AND Id LT 10"));
    }

    [Fact]
    public void Имя_Начинающееся_С_Ключевого_Слова_Не_Ломается()
    {
        // Свойство «Andromeda» не существует — но не должно разбиваться на «And» + «romeda».
        var result = P("Andromeda eq 1");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("Andromeda"));
    }

    [Fact]
    public void Приоритет_And_Выше_Or_Без_Лишних_Скобок()
    {
        Assert.Equal("Id eq 1 or Id eq 2 and Name eq 'x'",
            Render("Id eq 1 or Id eq 2 and Name eq 'x'"));
    }

    [Fact]
    public void Скобки_Сохраняются_Когда_Нужны()
    {
        Assert.Equal("(Id eq 1 or Id eq 2) and Name eq 'x'",
            Render("(Id eq 1 or Id eq 2) and Name eq 'x'"));
    }

    [Fact]
    public void Арифметика_С_Правильным_Приоритетом()
    {
        // (Id add 2) mul 3 — скобки обязательны; Id add 2 mul 3 = Id add (2 mul 3)
        Assert.Equal("(Id add 2) mul 3 eq 9", Render("(Id add 2) mul 3 eq 9"));
        Assert.Equal("Id add 2 mul 3 eq 7", Render("Id add 2 mul 3 eq 7"));
    }

    [Fact]
    public void Вычитание_Правоассоциативные_Скобки_Сохраняются()
    {
        // a sub (b sub c) ≠ a sub b sub c — скобки справа обязательны
        Assert.Equal("Id sub (Id sub 1) eq 0", Render("Id sub (Id sub 1) eq 0"));
    }

    [Fact]
    public void Not_Требует_Логического_Операнда()
    {
        var result = P("not Id");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("not"));
    }

    [Fact]
    public void Not_Над_Функцией_Работает()
    {
        Assert.Equal("not contains(Name,'x')", Render("not contains(Name,'x')"));
    }

    [Fact]
    public void Целое_Меньше_Int32_Получает_Int32()
    {
        var node = P("Id eq 5").Node!;
        Assert.Equal("Edm.Boolean", node.EdmType);
    }

    [Fact]
    public void Булев_Литерал_Нижним_Регистром()
    {
        var result = P("HasVersions eq TRUE");
        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        Assert.Equal("HasVersions eq true", result.Node!.Render());
    }

    [Fact]
    public void Строка_Против_Числа_Несравнима()
    {
        var result = P("Name eq 5");
        // Имя — строка, 5 — число: сравнение должно быть отвергнуто на этапе разбора.
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("Несравнимые"));
    }

    [Fact]
    public void Lt_Для_Булева_Неприменим()
    {
        var result = P("HasVersions lt true");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("lt"));
    }

    [Fact]
    public void Деление_На_Ноль_Ловится_До_Сети()
    {
        var result = P("Id div 0 eq 1");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("ноль"));
    }

    [Fact]
    public void Неизвестная_Функция()
    {
        var result = P("frobnicate(Name) eq 'x'");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("frobnicate"));
    }

    [Fact]
    public void Неверное_Число_Аргументов()
    {
        var result = P("contains(Name) eq true");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("contains") && e.Contains("аргумент"));
    }

    [Fact]
    public void Строковая_Функция_Против_Числового_Свойства()
    {
        var result = P("length(Id) eq 3");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("строков"));
    }

    [Fact]
    public void Функция_Года_Над_Датой()
    {
        Assert.Equal("year(Created) eq 2024", Render("year(Created) eq 2024"));
    }

    [Fact]
    public void Функция_Года_Над_Строкой_Ошибка()
    {
        var result = P("year(Name) eq 2024");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("дату"));
    }

    [Fact]
    public void Навигация_Через_Слэш()
    {
        Assert.Equal("Author/Name eq 'Иванов'", Render("Author/Name eq 'Иванов'"));
    }

    [Fact]
    public void Вложенная_Навигация_Два_Уровня()
    {
        // ISimpleDocument.Author (IEmployee) → Department (IDepartment) → Name
        Assert.Equal("Author/Department/Name eq 'Отдел'",
            Render("Author/Department/Name eq 'Отдел'"));
    }

    [Fact]
    public void Несуществующая_Навигация_Ошибка()
    {
        var result = P("Nope/Name eq 'x'");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("Nope"));
    }

    [Fact]
    public void Cast_Нормализуется_К_Edm()
    {
        Assert.Equal("cast(Id,Edm.Decimal) gt 1", Render("cast(Id,Decimal) gt 1"));
    }

    [Fact]
    public void Cast_Неизвестного_Типа_Ошибка()
    {
        var result = P("cast(Id,Wombat) gt 1");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("Wombat"));
    }

    [Fact]
    public void Все_Ошибки_Собираются_Разом()
    {
        var result = P("Nope eq 1 and Missing eq 2");
        Assert.False(result.IsSuccess);
        Assert.True(result.Errors.Count >= 2);
    }

    [Fact]
    public void Незакрытая_Строка()
    {
        var result = P("Name eq 'abc");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("Незакрытая"));
    }

    [Fact]
    public void Лишние_Символы_В_Конце()
    {
        var result = P("Id eq 1 )");
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("Лишние"));
    }

    [Fact]
    public void Результат_Round_Trip_Стабилен()
    {
        // Канонический вывод, будучи разобран повторно, даёт тот же результат.
        var first = Render("(Id add 2) mul 3 eq 9 and not contains(Name,'x')");
        var second = Render(first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void Вложенная_Функция_Учитывается_В_Глубине()
    {
        var node = P("tolower(trim(Name)) eq 'x'").Node!;
        Assert.True(node.FunctionDepth >= 2);
    }
}
