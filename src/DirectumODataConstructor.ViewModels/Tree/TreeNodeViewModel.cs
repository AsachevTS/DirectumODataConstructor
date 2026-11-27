using System.Collections.ObjectModel;
using System.Linq;
using DirectumODataConstructor.ViewModels.Infrastructure;

namespace DirectumODataConstructor.ViewModels.Tree;

public enum TreeNodeKind
{
    EntitySet,
    Navigation,
    Property,
    Key,
}

/// <summary>
/// Узел левого дерева «Сущности и зависимости». Дерево строится из метаданных:
/// набор → связи → связи связей, чтобы вложенный $expand выбирался мышью.
/// </summary>
public sealed class TreeNodeViewModel : ObservableObject
{
    private bool _isExpanded;
    private bool _isSelected;
    private bool _isVisible = true;

    public TreeNodeViewModel(
        string name,
        TreeNodeKind kind,
        string? subtitle = null,
        string? fullName = null,
        bool isCollection = false,
        bool isBroken = false)
    {
        Name = name;
        Kind = kind;
        Subtitle = subtitle;
        FullName = fullName;
        IsCollection = isCollection;
        IsBroken = isBroken;
    }

    public string Name { get; }
    public TreeNodeKind Kind { get; }
    public string? Subtitle { get; }
    public string? FullName { get; }
    public bool IsCollection { get; }

    /// <summary>Тип набора или связи не разрешился в метаданных — узел помечается предупреждением.</summary>
    public bool IsBroken { get; }

    public ObservableCollection<TreeNodeViewModel> Children { get; } = new();

    public bool HasChildren => Children.Count > 0;
    public bool IsEntitySet => Kind == TreeNodeKind.EntitySet;

    public string Glyph => Kind switch
    {
        TreeNodeKind.EntitySet => "▦",
        TreeNodeKind.Navigation => IsCollection ? "⇉" : "→",
        TreeNodeKind.Key => "★",
        _ => "·",
    };

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Результат поиска по дереву: несовпавшие узлы скрываются вместе с поддеревом.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        private set => SetProperty(ref _isVisible, value);
    }

    public void Add(TreeNodeViewModel child) => Children.Add(child);

    /// <summary>
    /// Фильтрация по подстроке. Совпадение внутри поддерева оставляет родителя видимым,
    /// чтобы не терять путь к найденной связи.
    /// </summary>
    public bool ApplyFilter(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            IsVisible = true;
            foreach (var child in Children) child.ApplyFilter(null);
            return true;
        }

        var self = Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                   || (Subtitle?.Contains(text, StringComparison.CurrentCultureIgnoreCase) ?? false);

        var childMatch = false;
        foreach (var child in Children)
            childMatch |= child.ApplyFilter(text);

        IsVisible = self || childMatch;
        if (childMatch) IsExpanded = true;

        return IsVisible;
    }

    public IEnumerable<TreeNodeViewModel> Flatten()
    {
        yield return this;
        foreach (var child in Children)
            foreach (var node in child.Flatten())
                yield return node;
    }
}
