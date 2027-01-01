using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ggs.App.Models;

namespace Ggs.App.Views;

/// <summary>
/// Builds the sections that have not been opened yet, one piece at a time while the user does nothing, so that the first click
/// on each is as quick as the next. A hidden control has no insides until it is measured, so each piece is measured once.
/// </summary>
internal sealed class Readiness
{
    private static readonly TimeSpan Between = TimeSpan.FromMilliseconds(60), Quiet = TimeSpan.FromMilliseconds(500);
    private readonly Studio _studio;
    private readonly Visual _bench;
    private readonly DispatcherTimer _timer;
    private readonly Queue<(Control Page, int Pieces)> _waiting = [];
    private readonly HashSet<Section> _filled = [];
    private string? _folder;
    private long _touched;

    public Readiness(Studio studio, Visual bench)
    {
        (_studio, _bench) = (studio, bench);
        _timer = new(Between, DispatcherPriority.Background, (_, _) => { long from = System.Diagnostics.Stopwatch.GetTimestamp(); Step(); Longest = Math.Max(Longest, System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds); }) { IsEnabled = false };
        studio.PropertyChanged += (_, _) => { if (studio.Folder != _folder) Start(); };
    }

    /// <summary>Whether everything has been built.</summary>
    internal bool IsDone => _waiting.Count == 0 && !_timer.IsEnabled;

    /// <summary>The longest that one piece has kept the window busy, in milliseconds.</summary>
    internal double Longest { get; private set; }

    /// <summary>The user did something, so the rest waits.</summary>
    public void Touch() => _touched = Environment.TickCount64;

    public void Stop() { _timer.Stop(); _waiting.Clear(); }

    private void Start()
    {
        Stop();
        _folder = _studio.Folder;
        _filled.Clear();
        if (_folder is null) return;
        Touch();
        _timer.Start();
    }

    private void Step()
    {
        if (Environment.TickCount64 - _touched < Quiet.TotalMilliseconds) return;
        // What the sections show comes first, one section at a time.
        foreach (var (section, fill) in new (Section, Action)[] { (Section.Sprites, _studio.Art.Refresh), (Section.Events, _studio.Events.Refresh), (Section.Music, _studio.Music.Refresh), (Section.Screens, _studio.Screens.Refresh) })
            if (_filled.Add(section) && _studio.Section != section) { fill(); return; }
        if (_filled.Add(Section.Rooms))
            foreach (var page in _bench.GetVisualDescendants().OfType<Panel>().Where(p => p.Classes.Contains("pages")).SelectMany(p => p.Children)) _waiting.Enqueue((page, 0));
        while (_waiting.TryDequeue(out var next))
        {
            var (page, pieces) = next;
            if (!page.IsVisible && page.GetVisualParent() is Control { IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } room })
            {
                if (Build(page, room.Size, pieces)) _waiting.Enqueue((page, pieces + 1));
                return;
            }
        }
        _timer.Stop();
    }

    /// <summary>
    /// It is hidden again before anything is drawn. A long list of complicated rows, which is a panel of the class "pieces",
    /// is built a row at a time. True means there are more rows than this.
    /// </summary>
    private static bool Build(Control page, Size room, int pieces)
    {
        List<Control> later = [];
        page.SetCurrentValue(Visual.IsVisibleProperty, true);
        try
        {
            foreach (var panel in page.GetLogicalDescendants().OfType<Panel>().Where(p => p.Classes.Contains("pieces")).ToList())
            {
                later.AddRange(panel.Children.Skip(pieces).Where(c => c.IsVisible));
                // What is round the rows was measured without them.
                for (ILogical? part = panel; part is not null && part != page; part = part.LogicalParent) (part as Layoutable)?.InvalidateMeasure();
                for (Visual? part = panel; part is not null && part != page; part = part.GetVisualParent()) (part as Layoutable)?.InvalidateMeasure();
            }
            foreach (var piece in later) piece.IsVisible = false;
            page.InvalidateMeasure();
            page.Measure(room);
            page.Arrange(new(room));
        }
        finally
        {
            page.SetCurrentValue(Visual.IsVisibleProperty, false);
            foreach (var piece in later) piece.IsVisible = true;
        }
        return later.Count > 0;
    }
}
