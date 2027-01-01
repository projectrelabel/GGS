using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Ggs.App.Controls;

/// <summary>A menu whose entries depend on the moment. A menu shows only what it held before it began to open, so each time it is made anew.</summary>
public static class FreshMenu
{
    public static void Attach(Button button, PlacementMode placement, Action<MenuFlyout> fill)
    {
        FlyoutBase.SetAttachedFlyout(button, new MenuFlyout()); // tells that there is one
        button.Click += (_, _) => Open(button, placement, fill);
    }

    private static void Open(Button button, PlacementMode placement, Action<MenuFlyout> fill)
    {
        var menu = new MenuFlyout { Placement = placement };
        fill(menu);
        if (menu.Items.Count == 0) return;
        FlyoutBase.SetAttachedFlyout(button, menu);
        menu.ShowAt(button);
    }
}
