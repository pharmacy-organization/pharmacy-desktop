using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Pharmacy.Desktop.ViewModels.Navigation;

/// <summary>
/// One entry in the sidebar. The XAML picks a template by concrete type:
/// <see cref="NavLink"/> renders a button, <see cref="NavGroup"/> renders a
/// collapsible section — the desktop equivalent of the &lt;details&gt; groups
/// in dashboard/layout.blade.php.
/// </summary>
public abstract partial class NavNode : ObservableObject
{
    public required string Title { get; init; }

    /// <summary>Key of a geometry in Theme/Icons.axaml.</summary>
    public required string IconKey { get; init; }
}

public sealed partial class NavLink : NavNode
{
    /// <summary>
    /// Stable id used for selection and, later, to resolve the page view model.
    /// Matches the web route name minus the prefix (e.g. "products").
    /// </summary>
    public required string Key { get; init; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

public sealed partial class NavGroup : NavNode
{
    public required IReadOnlyList<NavLink> Children { get; init; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }
}
