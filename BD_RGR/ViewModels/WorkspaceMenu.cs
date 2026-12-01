using BD_RGR.Models;

namespace BD_RGR.ViewModels;

public sealed class MenuEntry : ViewModel
{
    private bool _isActive;

    private MenuEntry(WorkspaceItem item, MenuEntry? parent, ILookup<int?, WorkspaceItem> children, Action<MenuEntry> activate)
    {
        Item = item;
        Parent = parent;
        Activate = new Command(() => activate(this));
        Children = children[item.Id].Select(child => new MenuEntry(child, this, children, activate)).ToArray();
    }

    internal WorkspaceItem Item { get; }
    public string TitleKey => Item.TitleKey;
    public bool IsGroup => Item.Kind == "group";
    public bool IsSidebarGroup => IsGroup && (Parent?.IsSidebarGroup ??
        (Item.ItemKey is "tables" or "directories" or "analytics"));
    public bool ExpandedByDefault => Item.ItemKey == "tables";
    public IReadOnlyList<MenuEntry> Children { get; }
    public MenuEntry? Parent { get; }
    public Command Activate { get; }
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    internal static MenuEntry[] Create(WorkspaceItem[] items, Action<MenuEntry> activate)
    {
        var children = items.ToLookup(item => item.ParentId);
        return children[null].Select(item => new MenuEntry(item, null, children, activate)).ToArray();
    }

    internal IEnumerable<MenuEntry> Descendants() => Children.SelectMany(child => child.Descendants().Prepend(child));
}
