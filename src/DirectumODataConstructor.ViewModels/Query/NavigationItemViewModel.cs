using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.ViewModels.Infrastructure;

namespace DirectumODataConstructor.ViewModels.Query;

/// <summary>
/// Связь в списках $expand. Вложенность выражается дочерними узлами, поэтому
/// пользователь не пишет «Author/Department» руками, а отмечает галочки.
/// </summary>
public sealed class NavigationItemViewModel : ObservableObject
{
    /// <summary>Ограничение глубины дерева связей: защита от циклов вида ChildDocuments → ChildDocuments.</summary>
    public const int MaxDepth = 4;

    private readonly MetadataModel _model;
    private readonly Action? _onChanged;
    private bool _isSelected;
    private bool _isExpanded;

    public NavigationItemViewModel(
        EdmNavigationProperty navigation,
        MetadataModel model,
        int depth,
        Action? onChanged = null,
        IEnumerable<string>? openPaths = null)
    {
        Navigation = navigation;
        _model = model;
        Depth = depth;
        _onChanged = onChanged;

        var open = openPaths?.ToList();
        if (open is { Count: > 0 })
        {
            foreach (var child in Children)
                child.IsExpanded = open.Contains(child.Name, StringComparer.Ordinal);
        }
    }

    public EdmNavigationProperty Navigation { get; }
    public int Depth { get; }

    public string Name => Navigation.Name;
    public bool IsCollection => Navigation.IsCollection;
    public bool RequiresTypeCast => Navigation.RequiresTypeCast;
    public string TargetTypeFullName => Navigation.Type.FullName;
    public string TargetTypeShortName
    {
        get
        {
            var name = TargetTypeFullName;
            var i = name.LastIndexOf('.');
            return i < 0 ? name : name[(i + 1)..];
        }
    }

    /// <summary>Раскрывать можно только связи между сущностями: примитив и приведение типа запрещены.</summary>
    public bool IsExpandable => Navigation.IsExpandable;

    public string Badge => RequiresTypeCast ? "нужен cast" : IsCollection ? "коллекция" : "одиночная";

    public string ToolTip =>
        $"{Name} → {TargetTypeShortName}" +
        (IsCollection ? "\nКоллекция: раскрывается как есть" : string.Empty) +
        (RequiresTypeCast ? "\nСвязь объявлена на производном типе — в $expand требуется приведение" : string.Empty) +
        (Navigation.TargetEntitySetName is { Length: > 0 } set ? $"\nЦелевой набор: {set}" : "\nЦелевой набор не привязан в контейнере");

    public ObservableCollection<NavigationItemViewModel> Children { get; } = new();

    /// <summary>Путь от корня: «Author», «Author/Department».</summary>
    public string Path => BuildPath();

    private string BuildPath()
    {
        var segments = new List<string>();
        var node = this;
        while (node is not null)
        {
            segments.Insert(0, node.Name);
            node = node.Parent;
        }
        return string.Join("/", segments);
    }

    internal NavigationItemViewModel? Parent { get; private set; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value)) return;

            // Отметка родителя подразумевает отметку детей? Нет: в $expand попадает
            // ровно то, что отмечено. Но снятие родителя снимает и потомков.
            if (!value)
                foreach (var child in Children) child.IsSelected = false;
            else
                IsExpanded = true;

            _onChanged?.Invoke();
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>Готовое поддерево для показа; строится один раз при создании корней.</summary>
    public void BuildChildren()
    {
        if (Depth >= MaxDepth || !IsExpandable) return;

        var targetType = _model.TryGetEntityType(TargetTypeFullName);
        if (targetType is null) return;

        foreach (var child in _model.GetNavigation(targetType))
        {
            if (!child.IsExpandable) continue;
            var node = new NavigationItemViewModel(child, _model, Depth + 1, _onChanged) { Parent = this };
            node.BuildChildren();
            Children.Add(node);
        }
    }

    public IEnumerable<NavigationItemViewModel> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
            foreach (var node in child.SelfAndDescendants())
                yield return node;
    }
}
