using System.Windows;
using System.Windows.Controls;
using DirectumODataConstructor.ViewModels;
using DirectumODataConstructor.ViewModels.Query;

namespace DirectumODataConstructor.Wpf.Views;

/// <summary>
/// Код-бихайнд содержит только то, что нельзя выразить привязкой:
/// выбор узла в TreeView, передачу пароля из PasswordBox и вызовы редактора
/// там, где элементы списка не имеют собственной команды.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    // ---------- Дерево метаданных ----------

    private void EntityTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (ViewModel is { } vm && e.NewValue is ViewModels.Tree.TreeNodeViewModel node)
        {
            vm.SelectedNode = node;
        }
    }

    // ---------- Авторизация ----------

    /// <summary>PasswordBox не отдаёт пароль свойством, поэтому передаём его явно.</summary>
    private void PasswordInput_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm && sender is PasswordBox box)
        {
            vm.Connection.Password = box.Password;
        }
    }

    // ---------- $filter ----------

    private void RemoveFilterRule_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FilterRuleViewModel rule })
        {
            ViewModel?.Editor?.RemoveFilterRule(rule);
        }
    }

    // ---------- $orderby ----------

    private void AddOrderBy_Click(object sender, RoutedEventArgs e)
    {
        var property = OrderByPropertyInput.Text;
        if (string.IsNullOrWhiteSpace(property)) return;

        ViewModel?.Editor?.AddOrderBy(property.Trim());
        OrderByPropertyInput.Text = string.Empty;
    }

    private void AddOrderByFromProperty_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PropertyItemViewModel property })
        {
            ViewModel?.Editor?.AddOrderBy(property.Name);
        }
    }

    private void RemoveOrderBy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: OrderByRowViewModel row })
        {
            ViewModel?.Editor?.RemoveOrderBy(row);
        }
    }

    // ---------- Копирование URL ----------

    /// <summary>
    /// Команда уже выполнилась и записала результат в LastCopied — остаётся положить его в буфер обмена.
    /// Разделено так, чтобы сам факт копирования не зависел от UI и покрывался тестами ViewModels.
    /// </summary>
    private void CopyUrl_Click(object sender, RoutedEventArgs e)
    {
        var value = ViewModel?.LastCopied;
        if (string.IsNullOrEmpty(value)) return;

        try
        {
            Clipboard.SetText(value);
        }
        catch (Exception)
        {
            // Буфер обмена может быть занят другим процессом — не прерываем работу окна.
            MessageBox.Show(this,
                "Не удалось скопировать в буфер обмена. Попробуйте ещё раз.",
                "Конструктор OData-запросов",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }
}
