using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Views;

/// <summary>The history of changes in plain words, the latest at the top. Choosing a line goes back, or forward, to that point, and the list stays open.</summary>
public sealed class PastView : UserControl
{
    private readonly Studio _studio;
    private readonly ListBox _list = new() { Name = "PastList", MaxHeight = 380 };
    private bool _updating;

    public PastView(Studio studio)
    {
        _studio = studio;
        Width = 340;
        AutomationProperties.SetName(_list, "Changes");
        _list.ItemTemplate = new FuncDataTemplate<PastLine>((line, _) => line is null ? null : Row(line));
        _list.SelectionChanged += (_, _) => { if (!_updating && _list.SelectedItem is PastLine line) _studio.GoToPast(line.Steps); };
        Content = new StackPanel
        {
            Spacing = 8, Margin = new(4),
            Children =
            {
                new TextBlock { Classes = { "title" }, Text = "Undo history" },
                new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = "Click a line to go back to just after that change. Later ones stay until you change something new." },
                _list,
            },
        };
    }

    private static DockPanel Row(PastLine line)
    {
        var mark = new TextBlock { Text = line.Mark, Margin = new(12, 0, 0, 0), Opacity = line.IsNow ? 1 : 0.85, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(mark, Avalonia.Controls.Dock.Right);
        var words = new TextBlock { Text = line.Words, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(words, Avalonia.Controls.Dock.Left);
        var where = new TextBlock { Text = line.Where, Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (!line.IsNow) { where.Classes.Add("muted"); mark.Classes.Add("muted"); if (line.Undone) words.Classes.Add("muted"); }
        return new DockPanel { Children = { mark, words, where } };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _studio.ProjectChanged += OnChanged;
        Show();
        Dispatcher.UIThread.Post(() => { if (_list.SelectedIndex >= 0) { _list.ScrollIntoView(_list.SelectedIndex); _list.ContainerFromIndex(_list.SelectedIndex)?.Focus(); } }, DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _studio.ProjectChanged -= OnChanged;
        _list.ItemsSource = null; // a long list is not kept for nothing
    }

    private void OnChanged(Project? before) => Show();

    private void Show()
    {
        var scroll = _list.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        var at = scroll?.Offset;
        bool focused = _list.IsKeyboardFocusWithin;
        _updating = true;
        var lines = _studio.Past;
        _list.ItemsSource = lines;
        _list.SelectedIndex = lines.ToList().FindIndex(l => l.IsNow);
        _updating = false;
        if (scroll is null || at is not { } offset) return;
        _list.UpdateLayout();
        scroll.Offset = offset;
        if (focused) _list.ContainerFromIndex(_list.SelectedIndex)?.Focus();
    }
}
