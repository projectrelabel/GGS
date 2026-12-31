using Avalonia;
using Avalonia.Controls;

namespace Ggs.App.Services;

/// <summary>Keeps windows inside the screen. With Windows set to 150%, a laptop's screen is only about 1280 by 670 of the units that windows are measured in.</summary>
public static class Fitting
{
    /// <summary>The title bar and edges, which are not part of a window's own size.</summary>
    private static readonly Size Frame = new(16, 40);

    /// <summary>The largest a window can be on this screen, or null if the screen is not known.</summary>
    public static Size? Room(Window window) =>
        // Not every system names a main screen, and a window that is open may be on another one.
        ((window.IsVisible ? window.Screens.ScreenFromWindow(window) : null) ?? window.Screens.Primary ?? window.Screens.All.FirstOrDefault()) is { } screen && screen.WorkingArea is { Width: > 0, Height: > 0 } area ? Room(area.Size.ToSize(screen.Scaling)) : null;

    public static Size Room(Size free) => new(Math.Max(320, free.Width - Frame.Width), Math.Max(240, free.Height - Frame.Height));

    /// <summary>Fits the window now, and once more when it is open and its screen is certain.</summary>
    /// <param name="fill">Whether a window that had to become smaller should take the whole screen.</param>
    public static void FitItsScreen(this Window window, bool fill = false)
    {
        void Once() { if (window.WindowState == WindowState.Normal && window.Fit() && fill) window.WindowState = WindowState.Maximized; }
        Once();
        window.Opened += (_, _) => Once();
    }

    /// <summary>Makes the window no larger than its screen. Returns whether it had to become smaller.</summary>
    public static bool Fit(this Window window, Size? room = null)
    {
        if ((room ?? Room(window)) is not { } most) return false;
        bool smaller = window.Width > most.Width || window.Height > most.Height;
        (window.MinWidth, window.MinHeight) = (Math.Min(window.MinWidth, most.Width), Math.Min(window.MinHeight, most.Height));
        (window.Width, window.Height) = (Math.Min(window.Width, most.Width), Math.Min(window.Height, most.Height));
        return smaller;
    }
}
