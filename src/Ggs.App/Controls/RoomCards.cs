using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Controls;

/// <summary>A small picture of a room, redrawn only when that room's own tiles change.</summary>
public sealed class RoomPicture : Control
{
    public RoomPicture() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    private (ImmutableArray<Cell>, Tileset?, Palette?, Target) _drawn;
    private Bitmap? _picture;
    private Size _size;
    /// <summary>Cover the whole of the space, and cut off what does not fit.</summary>
    public bool Fills { get; init; }
    private bool _low;

    public void Show(Project project, Room room, Target target)
    {
        var set = project.Tilesets[room.Tileset];
        if (_low != room.Side) { _low = room.Side; InvalidateVisual(); }
        var now = (room.Tiles, set, project.Palettes[set.Palette], target);
        if (_drawn == now) return;
        (_drawn, _picture) = (now, Pictures.From(Picture.DrawRoom(project, room, target), room.Width * 8, room.Height * 8));
        _size = new(room.Width * 8, room.Height * 8);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var all = new Rect(Bounds.Size);
        using var clip = context.PushClip(new RoundedRect(all, 4));
        context.FillRectangle(this.Token("Canvas"), all);
        if (_picture is null) return;
        // The whole of a long level would be a thin line, so this is how it begins.
        var shown = _size.WithWidth(Math.Min(_size.Width, 32 * 8));
        var (across, down) = (all.Width / shown.Width, all.Height / shown.Height);
        double scale = Fills ? Math.Max(across, down) : Math.Min(across, down);
        var place = all.CenterRect(new Rect(shown * scale));
        // Seen from the side, what matters is on the ground, and the top is sky.
        if (Fills && _low) place = place.WithY(all.Bottom - place.Height);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality })) context.DrawImage(_picture, new(shown), place);
    }
}

public sealed class RoomCard : Button
{
    protected override Type StyleKeyOverride => typeof(Button);
    private readonly RoomPicture _picture = new() { Height = 58 };
    private readonly TextBlock _name = new() { TextTrimming = TextTrimming.CharacterEllipsis }, _note = new() { Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis };
    public const double CardWidth = 158, CardHeight = 118;

    public RoomCard(Studio studio, string id)
    {
        RoomId = id;
        Classes.Add("card");
        (Width, Height) = (CardWidth, CardHeight);
        Content = new StackPanel { Spacing = 4, Children = { _picture, _name, _note } };
        var menu = new MenuFlyout();
        void Item(string text, Action run, Func<bool>? can = null)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
            if (can is not null) menu.Opening += (_, _) => item.IsEnabled = can();
        }
        Item("Open", () => studio.Rooms.Open(id));
        Item("Play from this room", () => _ = studio.PlayAsync(id));
        var connect = new MenuItem { Header = "Connect to" };
        menu.Items.Add(connect);
        menu.Opening += (_, _) =>
        {
            connect.Items.Clear();
            foreach (var (other, room) in studio.Project.Rooms.Where(r => r.Key != id))
            {
                var item = new MenuItem { Header = room.Name };
                item.Click += (_, _) => studio.Edit("Connect two rooms", p => ProjectEdit.Connect(p, id, other));
                connect.Items.Add(item);
            }
            connect.IsEnabled = connect.Items.Count > 0;
        };
        Item("Copy", () => { studio.Rooms.Open(id); studio.Rooms.DuplicateRoom(); });
        Item("Delete", () => _ = studio.Rooms.DeleteRoomAsync(id), () => studio.Project.Rooms.Count > 1 && studio.Project.Settings.Player.Room != id);
        ContextFlyout = menu;
    }

    public string RoomId { get; }

    public void Update(Studio studio)
    {
        var room = studio.Project.Rooms[RoomId];
        _picture.Show(studio.Project, room, studio.Target);
        bool editing = studio.Rooms.RoomId == RoomId, first = studio.Project.Settings.Player.Room == RoomId;
        _name.Text = room.Name;
        _note.Text = (first, editing) switch { (true, true) => "Start, editing", (true, _) => "Start", (_, true) => "Editing", _ => room.Exits.IsEmpty ? "No exits" : room.Exits.Length == 1 ? "1 exit" : $"{room.Exits.Length} exits" };
        Classes.Set("current", editing);
        AutomationProperties.SetName(this, $"{room.Name}, {_note.Text}");
    }
}

/// <summary>Keeps one card for each room, in step with the project.</summary>
internal sealed class CardSet(Studio studio)
{
    public Dictionary<string, RoomCard> Cards { get; } = [];
    /// <returns>True when rooms were added or removed.</returns>
    public bool Update(Action<RoomCard> added, Action<RoomCard> removed)
    {
        var rooms = studio.IsOpen ? studio.Project.Rooms : ImmutableSortedDictionary<string, Room>.Empty;
        bool changed = false;
        foreach (string gone in Cards.Keys.Where(k => !rooms.ContainsKey(k)).ToList()) { removed(Cards[gone]); Cards.Remove(gone); changed = true; }
        foreach (string id in rooms.Keys)
        {
            if (!Cards.TryGetValue(id, out var card)) { added(card = Cards[id] = new(studio, id)); changed = true; }
            card.Update(studio);
        }
        return changed;
    }
}

/// <summary>The strip under the editor: rooms in map order, joined by a line where an exit leads to the next.</summary>
public sealed class RoomStrip : UserControl
{
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
    private Studio? _studio;
    private CardSet? _cards;
    private string _shape = "";

    public RoomStrip() => Content = new ScrollViewer { Content = _row, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_studio is not null) _studio.PropertyChanged -= OnStudioChanged;
        _studio = DataContext as Studio;
        if (_studio is null) return;
        _studio.PropertyChanged += OnStudioChanged;
        _cards = new(_studio);
        (_shape, _) = ("", 0);
        Refresh();
    }

    private void OnStudioChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(Studio.Target)) Refresh();
    }

    private void Refresh()
    {
        _cards!.Update(card => card.Click += (_, _) => _studio!.Rooms.Open(card.RoomId), _ => { });
        if (!_studio!.IsOpen) { _row.Children.Clear(); _shape = ""; return; }
        var places = ProjectEdit.MapLayout(_studio.Project);
        var order = places.OrderBy(p => p.Value.X).ThenBy(p => p.Value.Y).Select(p => p.Key).ToList();
        bool Joined(string a, string b) => _studio.Project.Rooms[a].Exits.Any(x => x.To == b) || _studio.Project.Rooms[b].Exits.Any(x => x.To == a);
        var joins = order.Zip(order.Skip(1), Joined).ToList();
        string shape = string.Join('|', order) + string.Join("", joins.Select(j => j ? '1' : '0'));
        if (shape == _shape) return; // rebuilding would drop keyboard focus
        _shape = shape;
        _row.Children.Clear();
        for (int i = 0; i < order.Count; i++)
        {
            _row.Children.Add(_cards.Cards[order[i]]);
            if (i < joins.Count) _row.Children.Add(new Rectangle { Classes = { joins[i] ? "join" : "gap" }, VerticalAlignment = VerticalAlignment.Center });
        }
    }
}

/// <summary>
/// The full map: drag a card to move it, drag from its handle to another card to connect them.
/// A custom control rather than a node editor library, because rooms need thumbnails, one kind
/// of link, and the same cards as the strip.
/// </summary>
public sealed class RoomMap : UserControl
{
    private const double StepX = 230, StepY = 158, Margin0 = 24, HandleSize = 16;
    private sealed class Links : Control { public Action<DrawingContext>? Draw; public override void Render(DrawingContext c) => Draw?.Invoke(c); }

    private readonly Canvas _canvas = new();
    private readonly Links _links = new() { IsHitTestVisible = false };
    private readonly Dictionary<string, Border> _handles = [];
    private Studio? _studio;
    private CardSet? _cards;
    private Dictionary<string, MapPosition> _places = [];
    private (int X, int Y) _least;
    private RoomCard? _moving;
    private string? _linking;
    private Point _start, _now;
    private bool _moved;

    public RoomMap()
    {
        _links.Draw = DrawLinks;
        _canvas.Children.Add(_links);
        _canvas.Background = Brushes.Transparent; // so that it can be dragged
        _canvas.HorizontalAlignment = HorizontalAlignment.Left;
        _canvas.VerticalAlignment = VerticalAlignment.Top;
        _sized = new() { Child = _canvas, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        Content = _scroll = new ScrollViewer { Content = _sized, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        ActualThemeVariantChanged += (_, _) => _links.InvalidateVisual();
        SizeChanged += (_, _) => { if (_fits) Fit(); };
        AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Delta.Y != 0) ZoomBy(Math.Sign(e.Delta.Y), e.GetPosition(_scroll));
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Point from = default;
        Vector? at = null;
        _canvas.PointerPressed += (_, e) => { if (e.Source == _canvas && e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed) { (from, at) = (e.GetPosition(_scroll), _scroll.Offset); e.Pointer.Capture(_canvas); } };
        _canvas.PointerMoved += (_, e) => { if (at is { } was) _scroll.Offset = was - (e.GetPosition(_scroll) - from); };
        _canvas.PointerReleased += (_, _) => at = null;
        _canvas.PointerCaptureLost += (_, _) => at = null;
    }

    // ---- Zoom

    public static readonly DirectProperty<RoomMap, string> ZoomTextProperty = AvaloniaProperty.RegisterDirect<RoomMap, string>(nameof(ZoomText), m => m.ZoomText);
    private static readonly double[] Steps = [0.2, 0.3, 0.4, 0.5, 0.65, 0.8, 1, 1.25, 1.5];
    private readonly ScrollViewer _scroll;
    private readonly LayoutTransformControl _sized;
    private double _zoom = 1;
    private bool _fits = true;
    public string ZoomText { get; private set => SetAndRaise(ZoomTextProperty, ref field, value); } = "100%";
    internal double Zoom => _zoom;

    /// <summary>Every room in sight, and none larger than it is made.</summary>
    public void Fit()
    {
        _fits = true;
        if (_places.Count == 0 || Bounds.Width < 1) return;
        // With a free place at the right and below, to drag a room to.
        double wide = _canvas.Width, high = _canvas.Height;
        Use(Math.Clamp(Math.Floor(Math.Min(Bounds.Width / wide, Bounds.Height / high) * 100) / 100, 0.1, 1));
        _scroll.Offset = default;
    }

    public void ZoomBy(int steps, Point? round = null)
    {
        double to = steps > 0 ? Steps.FirstOrDefault(s => s > _zoom + 0.001, Steps[^1]) : Steps.LastOrDefault(s => s < _zoom - 0.001, Math.Min(_zoom, Steps[0]));
        var centre = round ?? new Point(_scroll.Viewport.Width / 2, _scroll.Viewport.Height / 2);
        var under = (centre + _scroll.Offset) / _zoom;
        _fits = false;
        Use(to);
        _scroll.UpdateLayout();
        // What was there stays there.
        var offset = under * _zoom - centre;
        _scroll.Offset = new(Math.Max(0, offset.X), Math.Max(0, offset.Y));
    }

    private void Use(double zoom)
    {
        _zoom = zoom;
        _sized.LayoutTransform = zoom == 1 ? null : new ScaleTransform(zoom, zoom);
        ZoomText = $"{zoom * 100:0}%";
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return;
        if (e.Key is Key.Add or Key.OemPlus) ZoomBy(1);
        else if (e.Key is Key.Subtract or Key.OemMinus) ZoomBy(-1);
        else if (e.Key is Key.D0 or Key.NumPad0) Fit();
        else return;
        e.Handled = true;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_studio is not null) _studio.PropertyChanged -= OnStudioChanged;
        _studio = DataContext as Studio;
        if (_studio is null) return;
        _studio.PropertyChanged += OnStudioChanged;
        _cards = new(_studio);
        _studio.Rooms.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(RoomEditor.ShowMap) && _studio is { IsOpen: true, Rooms.ShowMap: true }) Fit(); };
        Refresh();
    }

    private void OnStudioChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(Studio.Target)) Refresh();
    }

    private void Refresh()
    {
        _cards!.Update(Add, card => { _canvas.Children.Remove(card); _canvas.Children.Remove(_handles[card.RoomId]); _handles.Remove(card.RoomId); });
        if (!_studio!.IsOpen) return;
        _places = ProjectEdit.MapLayout(_studio.Project);
        _least = (_places.Values.Min(p => p.X), _places.Values.Min(p => p.Y));
        foreach (var (id, place) in _places) if (_cards.Cards[id] != _moving) Put(_cards.Cards[id], CornerOf(place));
        _canvas.Width = (_places.Values.Max(p => p.X) - _least.X + 2) * StepX;
        _canvas.Height = (_places.Values.Max(p => p.Y) - _least.Y + 2) * StepY;
        (_links.Width, _links.Height) = (_canvas.Width, _canvas.Height);
        _links.InvalidateVisual();
    }

    private Point CornerOf(MapPosition p) => new(Margin0 + (p.X - _least.X) * StepX, Margin0 + (p.Y - _least.Y) * StepY);

    private void Put(RoomCard card, Point at)
    {
        Canvas.SetLeft(card, at.X); Canvas.SetTop(card, at.Y);
        Canvas.SetLeft(_handles[card.RoomId], at.X + RoomCard.CardWidth - HandleSize / 2);
        Canvas.SetTop(_handles[card.RoomId], at.Y + (RoomCard.CardHeight - HandleSize) / 2);
    }

    private void Add(RoomCard card)
    {
        var handle = new Border { Classes = { "handle" }, Width = HandleSize, Height = HandleSize, Cursor = new(StandardCursorType.Hand) };
        ToolTip.SetTip(handle, "Drag to another room to connect them");
        handle.PointerPressed += (_, e) => { (_linking, _now) = (card.RoomId, e.GetPosition(_canvas)); e.Pointer.Capture(handle); e.Handled = true; };
        handle.PointerMoved += (_, e) => { if (_linking is null) return; _now = e.GetPosition(_canvas); _links.InvalidateVisual(); };
        handle.PointerReleased += (_, e) =>
        {
            if (_linking is not { } from) return;
            _linking = null;
            e.Pointer.Capture(null);
            var at = e.GetPosition(_canvas);
            if (_places.FirstOrDefault(p => new Rect(CornerOf(p.Value), new Size(RoomCard.CardWidth, RoomCard.CardHeight)).Contains(at)) is { Key: { } to } && to != from)
                _studio!.Edit("Connect two rooms", p => ProjectEdit.Connect(p, from, to));
            _links.InvalidateVisual();
        };
        _handles[card.RoomId] = handle;
        card.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) (_moving, _start, _moved) = (card, e.GetPosition(_canvas), false);
        }, RoutingStrategies.Tunnel);
        card.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_moving != card) return;
            var by = e.GetPosition(_canvas) - _start;
            if (!_moved && Math.Abs(by.X) + Math.Abs(by.Y) < 6) return;
            _moved = true;
            card.ZIndex = 1;
            Put(card, CornerOf(_places[card.RoomId]) + by);
            _links.InvalidateVisual();
        }, RoutingStrategies.Tunnel);
        card.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (_moving != card) return;
            _moving = null;
            card.ZIndex = 0;
            if (!_moved) return;
            var corner = new Point(Canvas.GetLeft(card), Canvas.GetTop(card));
            Move(card.RoomId, new((int)Math.Round((corner.X - Margin0) / StepX) + _least.X, (int)Math.Round((corner.Y - Margin0) / StepY) + _least.Y));
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        card.Click += (_, _) => { if (!_moved) _studio!.Rooms.Open(card.RoomId); _moved = false; };
        card.KeyDown += (_, e) =>
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            var by = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
            if (by == (0, 0)) return;
            Move(card.RoomId, new(_places[card.RoomId].X + by.Item1, _places[card.RoomId].Y + by.Item2));
            e.Handled = true;
        };
        _canvas.Children.Add(card);
        _canvas.Children.Add(handle);
    }

    private void Move(string id, MapPosition to)
    {
        var places = new Dictionary<string, MapPosition>(_places);
        // A card dropped on another trades places with it. Every place is stored, so nothing else shifts.
        if (places.FirstOrDefault(p => p.Key != id && p.Value == to) is { Key: { } other }) places[other] = places[id];
        places[id] = to;
        _studio!.Edit("Move a room on the map", p => _places[id] == to ? p : places.Aggregate(p, (all, place) => all.EditRoom(place.Key, r => r.Position == place.Value ? r : r with { Position = place.Value })));
        Refresh();
    }

    private void DrawLinks(DrawingContext context)
    {
        if (_studio is not { IsOpen: true } || _cards is null) return;
        var pen = new Pen(this.Token("Connector"), 2);
        Point Corner(string id) => new(Canvas.GetLeft(_cards.Cards[id]), Canvas.GetTop(_cards.Cards[id]));
        var drawn = new HashSet<(string, string)>();
        foreach (var (id, room) in _studio.Project.Rooms)
            foreach (var exit in room.Exits)
            {
                var pair = string.CompareOrdinal(id, exit.To) < 0 ? (id, exit.To) : (exit.To, id);
                if (!_cards.Cards.ContainsKey(exit.To) || !drawn.Add(pair)) continue;
                var (a, b) = (Corner(pair.Item1), Corner(pair.Item2));
                if (a.X > b.X) (a, b) = (b, a);
                double half = RoomCard.CardHeight / 2;
                if (b.X - a.X >= RoomCard.CardWidth) Curve(new(a.X + RoomCard.CardWidth, a.Y + half), new(b.X, b.Y + half), new(40, 0));
                else { if (a.Y > b.Y) (a, b) = (b, a); Curve(new(a.X + RoomCard.CardWidth / 2, a.Y + RoomCard.CardHeight), new(b.X + RoomCard.CardWidth / 2, b.Y), new(0, 20)); }
            }
        if (_linking is { } from) context.DrawLine(new Pen(this.Token("Accent"), 2), Corner(from) + new Vector(RoomCard.CardWidth, RoomCard.CardHeight / 2), _now);

        void Curve(Point a, Point b, Vector pull)
        {
            var shape = new StreamGeometry();
            using (var g = shape.Open()) { g.BeginFigure(a, false); g.CubicBezierTo(a + pull, b - pull, b); }
            context.DrawGeometry(null, pen, shape);
        }
    }
}
