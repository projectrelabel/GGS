using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Ggs.App.Models;

namespace Ggs.App.Controls;

/// <summary>The words that are being written, as they will look in the game, a page at a time.</summary>
public sealed class TalkPreview : UserControl
{
    private readonly PixelImage _picture = new() { Name = "TalkPicture", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _pages = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _next = new() { Content = "Next page", HorizontalAlignment = HorizontalAlignment.Right };
    private readonly DockPanel _turn;
    private EventEditor? _editor;

    public TalkPreview()
    {
        AutomationProperties.SetName(_picture, "The words in the game");
        _next.Click += (_, _) => _editor?.TurnPage();
        DockPanel.SetDock(_next, Avalonia.Controls.Dock.Right);
        _turn = new() { Children = { _next, _pages } };
        Content = new StackPanel { Spacing = 8, Children = { _picture, _turn } };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null) _editor.TalkChanged -= Show;
        _editor = (DataContext as Studio)?.Events;
        if (_editor is not null) _editor.TalkChanged += Show;
        Show();
    }

    private void Show()
    {
        var talk = _editor?.Talk;
        IsVisible = talk is not null;
        if (talk is not { } t) return;
        _picture.Show((t.Pixels, t.Width, t.Height));
        _picture.Height = t.Height;
        _turn.IsVisible = t.Pages > 1;
        _pages.Text = $"Page {t.Page + 1} of {t.Pages}";
    }
}
