using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ggs.App.Models;
using Ggs.App.Services;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Controls;

/// <summary>
/// Draws the room and takes every stroke. The room is one bitmap, so its cost does not depend
/// on zoom, and a stroke redraws nothing but this control.
/// </summary>
public sealed class RoomCanvas : Control
{
    public static readonly StyledProperty<RoomEditor?> EditorProperty = AvaloniaProperty.Register<RoomCanvas, RoomEditor?>(nameof(Editor));
    public static readonly DirectProperty<RoomCanvas, string> CursorTextProperty = AvaloniaProperty.RegisterDirect<RoomCanvas, string>(nameof(CursorText), c => c.CursorText);
    public static readonly DirectProperty<RoomCanvas, string> ZoomTextProperty = AvaloniaProperty.RegisterDirect<RoomCanvas, string>(nameof(ZoomText), c => c.ZoomText);

    private static readonly double[] ZoomSteps = [0.5, 1, 1.5, 2, 3, 4, 6, 8, 12, 16];
    private enum Drag { None, Pan, Stroke, Box, Thing, NewThing, Reference }

    private WriteableBitmap? _picture;
    private (ImmutableArray<Cell> Tiles, Tileset? Set, Palette? Palette, Target Target) _drawn;
    private (string Name, ImmutableArray<byte> Bytes, Bitmap? Picture) _reference = ("", default, null);
    private (Sprite? Sprite, Target Target, Bitmap? Picture) _player;
    private (Stamp? Stamp, Cell Brush, Tileset? Set, Target Target, Bitmap? Picture) _brush;
    private double _zoom = 3;
    private Point _origin;
    private bool _fitted = true; // until the user zooms or pans, the room follows the size of the window
    private string _room = "";
    private Drag _drag;
    private Point _dragStart, _dragOrigin;
    private (int X, int Y) _cursor = (1, 1), _anchor, _last;
    private bool _pointerInside, _spaceHeld, _keyboardCursor, _boxFromKeys;

    static RoomCanvas()
    {
        AffectsRender<RoomCanvas>(EditorProperty);
        FocusableProperty.OverrideDefaultValue<RoomCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<RoomCanvas>(true);
    }

    public RoomCanvas() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    public RoomEditor? Editor { get => GetValue(EditorProperty); set => SetValue(EditorProperty, value); }
    public string CursorText { get; private set => SetAndRaise(CursorTextProperty, ref field, value); } = "";
    public string ZoomText { get; private set => SetAndRaise(ZoomTextProperty, ref field, value); } = "";

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditorProperty)
        {
            if (change.OldValue is RoomEditor old) old.Redraw -= OnRedraw;
            if (change.NewValue is RoomEditor now) now.Redraw += OnRedraw;
        }
        else if (change.Property == BoundsProperty && _fitted) Fit();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Editor is { } editor) editor.Redraw -= OnRedraw;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Editor is not { } editor) return;
        editor.Redraw -= OnRedraw;
        editor.Redraw += OnRedraw;
    }

    private void OnRedraw()
    {
        if (Editor is { HasRoom: true } editor && editor.RoomId != _room)
        {
            // A room seen for the first time is not a change of rooms: the first stroke in a project must not be cut short.
            bool another = _room.Length > 0;
            _room = editor.RoomId;
            if (another || _drag == Drag.None)
            {
                EndDrag(finish: false);
                _boxFromKeys = false;
                Fit();
            }
        }
        // Esc and the arrow keys work at once, whatever was used to ask for this.
        if (Editor?.IsPicking == true && !_picking) Focus();
        _picking = Editor?.IsPicking == true;
        UpdateCursorText();
        InvalidateVisual();
    }
    private bool _picking;

    // ---- View

    public void Fit()
    {
        if (Editor is not { HasRoom: true } editor || Bounds.Width < 40 || Bounds.Height < 40) return;
        var room = editor.Room;
        double most = Math.Min((Bounds.Width - 48) / (room.Width * 8), (Bounds.Height - 48) / (room.Height * 8));
        // A long level fits by its height, and begins at the left. The strip below shows the rest.
        if (room.IsLong) most = Math.Min((Bounds.Width - 48) / (HardwareProfile.MapColumns * 8), (Bounds.Height - 48) / (room.Height * 8));
        _zoom = ZoomSteps.LastOrDefault(z => z <= most, ZoomSteps[0]);
        double left = Math.Round((Bounds.Width - room.Width * 8 * _zoom) / 2);
        _origin = new(room.IsLong ? Math.Max(24, left) : left, Math.Round((Bounds.Height - room.Height * 8 * _zoom) / 2));
        _fitted = true;
        ZoomText = $"{_zoom * 100:0}%";
        InvalidateVisual();
    }

    public void ZoomBy(int steps, Point? about = null)
    {
        var centre = about ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        int index = Array.FindIndex(ZoomSteps, z => z >= _zoom - 0.01);
        double next = ZoomSteps[Math.Clamp(index + steps, 0, ZoomSteps.Length - 1)];
        var fixedPoint = (centre - _origin) / _zoom;
        _origin = Rounded(centre - fixedPoint * next);
        _zoom = next;
        _fitted = false;
        ZoomText = $"{_zoom * 100:0}%";
        InvalidateVisual();
    }

    /// <summary>The part of the room that can be seen, in its own pixels.</summary>
    public Rect Seen => new(-_origin.X / _zoom, -_origin.Y / _zoom, Bounds.Width / _zoom, Bounds.Height / _zoom);
    /// <summary>The whole room as it was last drawn.</summary>
    internal Bitmap? Whole => _picture;
    /// <summary>Told whenever the room has been drawn again, or another part of it is seen.</summary>
    public event Action? Drawn;

    /// <summary>Puts a place of the room, in its own pixels, in the middle from left to right.</summary>
    public void CentreOn(double x)
    {
        if (Editor is not { HasRoom: true } editor) return;
        double wide = editor.Room.Width * 8 * _zoom;
        _origin = _origin.WithX(Math.Round(wide + 48 <= Bounds.Width ? (Bounds.Width - wide) / 2 : Math.Clamp(Bounds.Width / 2 - x * _zoom, Bounds.Width - 24 - wide, 24)));
        _fitted = false;
        InvalidateVisual();
    }

    /// <summary>The columns that can be seen, from the first to just after the last.</summary>
    private (int From, int To) Columns(Room room) => (Math.Clamp(CellAt(default).X, 0, room.Width), Math.Clamp(CellAt(new(Bounds.Width, 0)).X + 1, 0, room.Width));

    private static Point Rounded(Point p) => new(Math.Round(p.X), Math.Round(p.Y));
    private (int X, int Y) CellAt(Point p) => ((int)Math.Floor((p.X - _origin.X) / _zoom / 8), (int)Math.Floor((p.Y - _origin.Y) / _zoom / 8));
    private Rect CellRect(int x, int y, int w = 1, int h = 1) => new(_origin.X + x * 8 * _zoom, _origin.Y + y * 8 * _zoom, w * 8 * _zoom, h * 8 * _zoom);
    private static Rect Inner(Rect r, double pen) => r.Deflate(pen / 2);

    /// <summary>Where a cell's middle is on this control. Tests use it to click like a person would.</summary>
    internal Point CentreOf(int x, int y) => CellRect(x, y).Center;

    // ---- Drawing

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(this.Token("Canvas"), new(Bounds.Size));
        if (Editor is not { HasRoom: true } editor) return;
        var (project, room, set) = (editor.Studio.Project, editor.Room, editor.Tileset);
        var palette = project.Palettes[set.Palette];
        var target = editor.Studio.Target;
        if (_drawn != (room.Tiles, set, palette, target))
        {
            if (_picture is null || _picture.PixelSize != new PixelSize(room.Width * 8, room.Height * 8)) _picture = Pictures.Create(room.Width * 8, room.Height * 8);
            Pictures.Fill(_picture, Picture.DrawRoom(project, room, target));
            _drawn = (room.Tiles, set, palette, target);
        }

        var whole = CellRect(0, 0, room.Width, room.Height);
        var shadow = Application.Current!.TryGetResource("FloatShadow", ActualThemeVariant, out object? found) && found is BoxShadows s ? s : default;
        context.DrawRectangle(this.Token("Window"), null, new RoundedRect(whole), shadow);
        bool under = room.Reference is { Visible: true, Under: true };
        if (under) DrawReference(context, project, room, whole);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
        using (context.PushOpacity(under ? 0.6 : 1))
            context.DrawImage(_picture!, new(0, 0, room.Width * 8, room.Height * 8), whole);

        if (editor.ShowGrid && _zoom >= 2) DrawGrid(context, room, whole);
        if (editor.Layer == Layer.Collision) DrawCollision(context, room, set);
        DrawObjects(context, editor, project, room, target);
        if (editor.ShowsJumps) DrawJumps(context, editor, project, room);
        if (!under && room.Reference is { Visible: true }) DrawReference(context, project, room, whole);
        DrawCursor(context, editor, project, room, set, target);
        context.DrawRectangle(new Pen(this.Token("Accent"), 1), whole.Inflate(0.5));
        if (IsFocused && _keyboardCursor) context.DrawRectangle(new Pen(this.Token("Accent"), 2), new Rect(Bounds.Size).Deflate(1));
        // The strip draws the same picture, so it waits until this one is done.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Drawn?.Invoke(), Avalonia.Threading.DispatcherPriority.Background);
    }

    private (Room? Room, Project? Project, (int X, int Y) At, Jumps? Jumps, Jumps.Reach? Reach) _jumps;
    /// <summary>What was last shown about jumping, for tests and for the words in the corner.</summary>
    internal Jumps.Reach? Reach => _jumps.Reach;

    private Jumps.Reach? ReachFrom(Project project, Room room)
    {
        if (!ReferenceEquals(_jumps.Project, project) || !ReferenceEquals(_jumps.Room, room)) _jumps = (room, project, (-1, -1), new Jumps(project, room), null);
        if (_jumps.At != _cursor) (_jumps.At, _jumps.Reach) = (_cursor, _jumps.Jumps!.From(_cursor.X, _cursor.Y));
        return _jumps.Reach;
    }

    /// <summary>The farthest jumps from where the pointer is, and every place that one jump can reach.</summary>
    private void DrawJumps(DrawingContext context, RoomEditor editor, Project project, Room room)
    {
        if (!_pointerInside && !_keyboardCursor || !Inside(_cursor) || _drag == Drag.Pan || ReachFrom(project, room) is not { } reach) return;
        Point At(double x, double y) => new(_origin.X + x * _zoom, _origin.Y + y * _zoom);
        var accent = this.Token("Accent");
        var ground = new SolidColorBrush(((ISolidColorBrush)accent).Color, 0.9);
        foreach (var (x, y) in reach.Landings) context.FillRectangle(ground, new(At(x + 3, y + 16), At(x + 13, y + 18)));
        foreach (var pen in new[] { new Pen(Brushes.Black, 5) { LineCap = PenLineCap.Round }, new Pen(accent, 2.5) { LineCap = PenLineCap.Round } })
            foreach (var flight in new[] { reach.Across, reach.Back, reach.Up })
                for (int i = 1; i < flight.Places.Count; i++) context.DrawLine(pen, At(flight.Places[i - 1].X + 8, flight.Places[i - 1].Y + 8), At(flight.Places[i].X + 8, flight.Places[i].Y + 8));
        // The player where the jump begins, and faintly where it ends.
        if (!project.Sprites.TryGetValue(project.Settings.Player.Sprite, out var sprite)) return;
        var picture = PlayerPicture(project, sprite, editor.Studio.Target);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            foreach (var (place, strength) in new[] { (reach.From, 0.95), (reach.Across.Places[^1], 0.55), (reach.Back.Places[^1], 0.55) })
                using (context.PushOpacity(strength)) context.DrawImage(picture, new(At(place.X, place.Y + 16 - sprite.FrameHeight), At(place.X + sprite.FrameWidth, place.Y + 16)));
    }

    private void DrawGrid(DrawingContext context, Room room, Rect whole)
    {
        var pen = new Pen(new SolidColorBrush(Colors.Black, 0.35));
        var (from, to) = Columns(room);
        for (int x = Math.Max(1, from); x < to; x++) { double at = whole.X + x * 8 * _zoom - 0.5; context.DrawLine(pen, new(at, whole.Y), new(at, whole.Bottom)); }
        for (int y = 1; y < room.Height; y++) { double at = whole.Y + y * 8 * _zoom - 0.5; context.DrawLine(pen, new(whole.X, at), new(whole.Right, at)); }
    }

    private void DrawCollision(DrawingContext context, Room room, Tileset set)
    {
        // A cross as well as a colour, so that it reads without telling colours apart.
        var fill = new SolidColorBrush(((ISolidColorBrush)this.Token("Error")).Color, 0.35);
        var pen = new Pen(new SolidColorBrush(Colors.White, 0.85), 1.5);
        var (from, to) = Columns(room);
        foreach (var (x, y) in RoomEdit.Cells(new(from, 0, to - from, room.Height)))
        {
            if (room.IsLedge(x, y, set))
            {
                // Only its top holds anything.
                var l = CellRect(x, y);
                context.FillRectangle(fill, l.WithHeight(l.Height * 0.4));
                context.DrawLine(pen, l.TopLeft + new Point(0, 1), l.TopRight + new Point(0, 1));
                continue;
            }
            if (!room.IsSolid(x, y, set)) continue;
            var r = CellRect(x, y);
            context.FillRectangle(fill, r);
            var inner = r.Deflate(r.Width * 0.3);
            context.DrawLine(pen, inner.TopLeft, inner.BottomRight);
            context.DrawLine(pen, inner.TopRight, inner.BottomLeft);
        }
    }

    private void DrawObjects(DrawingContext context, RoomEditor editor, Project project, Room room, Target target)
    {
        bool active = editor.Layer == Layer.Objects;
        for (int i = 0; i < room.Exits.Length; i++)
        {
            var exit = room.Exits[i];
            var r = CellRect(exit.X, exit.Y, exit.Width, exit.Height);
            bool chosen = active && editor.Chosen == new ObjectChoice(Thing.Exit, i);
            context.DrawRectangle(active ? new SolidColorBrush(((ISolidColorBrush)this.Token("Accent")).Color, 0.3) : null,
                new Pen(this.Token("Accent"), chosen ? 3 : 1.5, chosen ? null : new DashStyle([3, 2], 0)), Inner(r, 2));
            if (!active || !project.Rooms.TryGetValue(exit.To, out var to)) continue;
            Label(context, to.Name, r);
        }
        if (active) DrawAreas(context, editor, room);
        DrawPlaced(context, editor, project, room, target);
        if (active) DrawPath(context, editor);

        var start = project.Settings.Player;
        if (start.Room != editor.RoomId || !project.Sprites.TryGetValue(start.Sprite, out var sprite)) return;
        var feet = CellRect(start.X, start.Y, 2, 2);
        var body = new Rect(feet.X, feet.Bottom - sprite.FrameHeight * _zoom, sprite.FrameWidth * _zoom, sprite.FrameHeight * _zoom);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            context.DrawImage(PlayerPicture(project, sprite, target), body);
        if (active) context.DrawRectangle(new Pen(this.Token("Accent"), editor.Chosen == ObjectChoice.Player ? 3 : 1.5), feet.Deflate(1));
    }

    private Bitmap PlayerPicture(Project project, Sprite sprite, Target target)
    {
        if (_player.Picture is { } drawn && _player.Sprite == sprite && _player.Target == target) return drawn;
        var cell = sprite.Animations.TryGetValue("down", out var walk) ? walk[0] : default;
        var picture = Pictures.From(Picture.DrawFrame(project, sprite, cell, target), sprite.FrameWidth, sprite.FrameHeight);
        _player = (sprite, target, picture);
        return picture;
    }

    private void Label(DrawingContext context, string text, Rect r)
    {
        var words = this.Words(text, "Text");
        double left = Math.Clamp(r.Center.X - words.Width / 2, 6, Math.Max(6, Bounds.Width - words.Width - 6)), top = r.Y - words.Height - 8;
        if (top < 4) top = r.Bottom + 6;
        context.DrawRectangle(this.Token("Float"), null, new Rect(left - 6, top - 2, words.Width + 12, words.Height + 4), 4, 4);
        context.DrawText(words, new(left, top));
    }

    private void DrawAreas(DrawingContext context, RoomEditor editor, Room room)
    {
        for (int i = 0; i < room.Triggers.Length; i++)
        {
            var t = room.Triggers[i];
            var r = CellRect(t.X, t.Y, t.Width, t.Height);
            bool chosen = editor.Chosen == new ObjectChoice(Thing.Area, i);
            context.DrawRectangle(new SolidColorBrush(((ISolidColorBrush)this.Token("Success")).Color, 0.25), new Pen(this.Token("Success"), chosen ? 3 : 1.5, chosen ? null : new DashStyle([1, 2], 0)), Inner(r, 2));
            Label(context, t.Name, r);
        }
    }

    private void DrawPlaced(DrawingContext context, RoomEditor editor, Project project, Room room, Target target)
    {
        for (int i = 0; i < room.Objects.Length; i++)
        {
            var o = room.Objects[i];
            var place = CellRect(o.X, o.Y, 2, 2);
            if (project.Objects.TryGetValue(o.Kind, out var kind) && project.Sprites.TryGetValue(kind.Sprite, out var sprite))
                using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
                    context.DrawImage(PictureOf(project, sprite, target), place);
            else context.DrawRectangle(new Pen(this.Token("Error"), 2), place.Deflate(1)); // its picture is missing
            if (editor.Layer == Layer.Objects) context.DrawRectangle(new Pen(this.Token("Accent"), editor.Chosen == new ObjectChoice(Thing.Object, i) ? 3 : 1.5), place.Deflate(1));
        }
    }

    /// <summary>The way the chosen thing walks: across first, then up or down, as it does in the game.</summary>
    private void DrawPath(DrawingContext context, RoomEditor editor)
    {
        if (!editor.HasPath || editor.PlaceOf(editor.Chosen) is not { } home) return;
        var dark = new Pen(Brushes.Black, 5) { LineCap = PenLineCap.Round };
        var light = new Pen(this.Token("Accent"), 2.5) { LineCap = PenLineCap.Round };
        Point Middle(int x, int y) => CellRect(x, y, 2, 2).Center;
        var corners = new List<Point> { Middle(home.X, home.Y) };
        var at = new MapPosition(home.X, home.Y);
        foreach (var stop in editor.Stops.Add(at))
        {
            corners.Add(Middle(stop.X, at.Y));
            corners.Add(Middle(stop.X, stop.Y));
            at = stop;
        }
        foreach (var pen in new[] { dark, light })
            for (int i = 1; i < corners.Count; i++) if (corners[i] != corners[i - 1]) context.DrawLine(pen, corners[i - 1], corners[i]);
        for (int i = 0; i < editor.Stops.Length; i++)
        {
            var place = CellRect(editor.Stops[i].X, editor.Stops[i].Y, 2, 2);
            bool chosen = editor.ChosenStop == i;
            context.DrawRectangle(null, new Pen(this.Token("Accent"), chosen ? 3 : 1.5), place.Deflate(1));
            var words = this.Words((i + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), "Text");
            context.DrawEllipse(this.Token("Float"), new Pen(this.Token("Accent"), chosen ? 3 : 1.5), place.Center, 11, 11);
            context.DrawText(words, new(place.Center.X - words.Width / 2, place.Center.Y - words.Height / 2));
        }
    }

    private readonly Dictionary<Sprite, Bitmap> _sprites = new(ReferenceEqualityComparer.Instance);
    private Target _spritesFor;
    private Palette? _spritePalette;
    private Bitmap PictureOf(Project project, Sprite sprite, Target target)
    {
        var palette = project.Palettes[sprite.Palette];
        if (_spritesFor != target || _spritePalette != palette) { _sprites.Clear(); (_spritesFor, _spritePalette) = (target, palette); }
        if (_sprites.TryGetValue(sprite, out var picture)) return picture;
        var cell = sprite.Animations.GetValueOrDefault("idle") is { IsDefaultOrEmpty: false } idle ? idle[0] : sprite.Animations.Values.FirstOrDefault() is { IsDefaultOrEmpty: false } any ? any[0] : default;
        return _sprites[sprite] = Pictures.From(Picture.DrawFrame(project, sprite, cell, target), sprite.FrameWidth, sprite.FrameHeight);
    }

    private Bitmap? ReferencePicture(Project project, Reference reference)
    {
        if (!project.References.TryGetValue(reference.Image, out var bytes)) return null;
        if (_reference.Name != reference.Image || _reference.Bytes != bytes)
            try { _reference = (reference.Image, bytes, new Bitmap(new MemoryStream([.. bytes]))); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { _reference = (reference.Image, bytes, null); }
        return _reference.Picture;
    }

    private Rect ReferenceRect(Reference r, Bitmap picture)
    {
        double scale = r.Scale / 100 * _zoom, w = picture.PixelSize.Width, h = picture.PixelSize.Height;
        return new(_origin.X + r.X * _zoom + w * r.CropLeft * scale, _origin.Y + r.Y * _zoom + h * r.CropTop * scale,
            w * (1 - r.CropLeft - r.CropRight) * scale, h * (1 - r.CropTop - r.CropBottom) * scale);
    }

    private void DrawReference(DrawingContext context, Project project, Room room, Rect whole)
    {
        var r = room.Reference!;
        if (ReferencePicture(project, r) is not { } picture) return;
        double w = picture.PixelSize.Width, h = picture.PixelSize.Height;
        var place = ReferenceRect(r, picture);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = r.Scale >= 100 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality }))
        using (context.PushOpacity(r.Opacity / 100))
            context.DrawImage(picture, new(w * r.CropLeft, h * r.CropTop, w * (1 - r.CropLeft - r.CropRight), h * (1 - r.CropTop - r.CropBottom)), place);
        if (Editor!.Layer == Layer.Reference) context.DrawRectangle(new Pen(this.Token("Accent"), 1.5, new DashStyle([4, 3], 0)), place);
    }

    private void DrawCursor(DrawingContext context, RoomEditor editor, Project project, Room room, Tileset set, Target target)
    {
        var light = new Pen(Brushes.White, 2);
        var dark = new Pen(Brushes.Black, 4);
        void Outline(Rect r) { context.DrawRectangle(dark, r); context.DrawRectangle(light, r); } // shows on any tile

        if (editor.Pick is { } pick)
        {
            // Where it is now, and where it would go.
            context.DrawRectangle(new Pen(Brushes.Black, 4), CellRect(pick.Now.X, pick.Now.Y, pick.Wide, pick.High));
            context.DrawRectangle(new Pen(Brushes.White, 2, new DashStyle([2, 2], 0)), CellRect(pick.Now.X, pick.Now.Y, pick.Wide, pick.High));
            if (!_pointerInside && !_keyboardCursor || !Inside(_cursor)) return;
            var (px, py) = (Math.Min(_cursor.X, room.Width - pick.Wide), Math.Min(_cursor.Y, room.Height - pick.High));
            var there = CellRect(px, py, pick.Wide, pick.High);
            Outline(there);
            if (!pick.Fits(px, py)) { var no = new Pen(this.Token("Error"), 3); context.DrawLine(no, there.TopLeft, there.BottomRight); context.DrawLine(no, there.TopRight, there.BottomLeft); }
            return;
        }

        if (editor.PickingSpot)
        {
            if (!_pointerInside && !_keyboardCursor || !Inside(_cursor)) return;
            var (x, y) = (Math.Min(_cursor.X, room.Width - 2), Math.Min(_cursor.Y, room.Height - 2));
            bool fits = ProjectEdit.CanStand(project, editor.RoomId, x, y);
            var place = CellRect(x, y, 2, 2);
            if (fits && project.Sprites.TryGetValue(project.Settings.Player.Sprite, out var hero))
                using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
                using (context.PushOpacity(0.75))
                    context.DrawImage(PlayerPicture(project, hero, target), new(place.X, place.Bottom - hero.FrameHeight * _zoom, hero.FrameWidth * _zoom, hero.FrameHeight * _zoom));
            Outline(place);
            if (!fits) { var cross = new Pen(this.Token("Error"), 3); context.DrawLine(cross, place.TopLeft, place.BottomRight); context.DrawLine(cross, place.TopRight, place.BottomLeft); }
            return;
        }

        if (editor.Selection is { } area) Outline(CellRect(area.X, area.Y, area.Width, area.Height));
        if (_drag is Drag.Box or Drag.NewThing || _boxFromKeys)
        {
            var box = Area.Between(_anchor.X, _anchor.Y, _cursor.X, _cursor.Y).Within(room.Width, room.Height);
            Outline(CellRect(box.X, box.Y, box.Width, box.Height));
            return;
        }
        if (!_pointerInside && !(IsFocused && _keyboardCursor) || _drag == Drag.Pan || editor.Layer == Layer.Reference) return;
        bool shows = editor.Layer == Layer.Tiles && editor.Tool is Tool.Paint or Tool.Fill or Tool.Rectangle;
        int w = 1, h = 1;
        if (shows && editor.Layer == Layer.Tiles)
        {
            var stamp = editor.Stamp ?? new Stamp(1, 1, [editor.Brush], [null]);
            (w, h) = (stamp.Width, stamp.Height);
            if (_brush.Stamp != editor.Stamp || _brush.Brush != editor.Brush || _brush.Set != set || _brush.Target != target)
            {
                var pixels = new uint[w * h * 64];
                var colours = Picture.Colours(project.Palettes[set.Palette], target);
                foreach (var (x, y) in RoomEdit.Cells(new(0, 0, w, h)))
                    if (stamp.Tiles[y * w + x] is var cell && cell.Index < set.Tiles.Length) Picture.DrawTile(set.Tiles[cell.Index].Pixels.AsSpan(), cell, colours, pixels, w * 8, x * 8, y * 8);
                _brush = (editor.Stamp, editor.Brush, set, target, Pictures.From(pixels, w * 8, h * 8));
            }
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
                context.DrawImage(_brush.Picture!, CellRect(_cursor.X, _cursor.Y, w, h));
        }
        if (_cursor.X >= -w && _cursor.Y >= -h && _cursor.X < room.Width && _cursor.Y < room.Height) Outline(CellRect(_cursor.X, _cursor.Y, w, h));
    }

    // ---- Pointer

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Editor is not { HasRoom: true } editor || _drag != Drag.None) return;
        Focus(NavigationMethod.Pointer);
        var point = e.GetCurrentPoint(this);
        (_dragStart, _keyboardCursor, _boxFromKeys) = (point.Position, false, false);
        MoveCursor(CellAt(point.Position));
        e.Pointer.Capture(this);
        e.Handled = true;

        if (point.Properties.IsMiddleButtonPressed || _spaceHeld) { (_drag, _dragOrigin) = (Drag.Pan, _origin); Cursor = new(StandardCursorType.SizeAll); return; }
        if (point.Properties.IsRightButtonPressed) { e.Pointer.Capture(null); ShowMenu(byPointer: true); return; }
        if (!point.Properties.IsLeftButtonPressed) return;
        if (editor.IsPicking) editor.PickAt(_cursor.X, _cursor.Y);
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) PickTile();
        else if (editor.Layer == Layer.Reference) BeginReferenceDrag(editor);
        else if (editor.Layer == Layer.Objects) BeginObjectDrag(editor);
        else if (editor.Tool is Tool.Rectangle or Tool.Select) { (_drag, _anchor) = (Drag.Box, _cursor); if (editor.Tool == Tool.Select) editor.Selection = null; }
        else BeginStroke(editor);
        InvalidateVisual();
    }

    private void PickTile()
    {
        if (Editor is not { } editor || !Inside(_cursor)) return;
        if (editor.Layer == Layer.Tiles) { editor.Brush = editor.Room[_cursor.X, _cursor.Y]; if (editor.Tool is Tool.Erase or Tool.Select) editor.Tool = Tool.Paint; }
    }

    /// <summary>The menu for the cell under the cursor, beside the mouse or, from the keyboard, beside the cell.</summary>
    private void ShowMenu(bool byPointer)
    {
        if (Editor is not { HasRoom: true } editor || !Inside(_cursor)) return;
        var at = _cursor;
        // On the Objects layer things can be chosen anyway, and then the side panel tells about this one.
        if (editor.Layer == Layer.Objects) editor.Choose(editor.ThingAt(at.X, at.Y));
        var menu = RoomMenu.For(editor, at, () => { if (editor.Layer != Layer.Tiles) editor.Layer = Layer.Tiles; _cursor = at; PickTile(); });
        if (byPointer) menu.Placement = PlacementMode.Pointer;
        else
        {
            var cell = CellRect(at.X, at.Y);
            (menu.HorizontalOffset, menu.VerticalOffset) = (cell.Right, cell.Bottom);
            (menu.PlacementAnchor, menu.PlacementGravity, menu.Placement) = (PopupAnchor.TopLeft, PopupGravity.BottomRight, PlacementMode.AnchorAndGravity);
        }
        menu.Closed += (_, _) => { if (_menu == menu) _menu = null; InvalidateVisual(); };
        _menu = menu;
        menu.ShowAt(this, byPointer);
        InvalidateVisual();
    }
    private MenuFlyout? _menu;
    /// <summary>The menu that is open, if any.</summary>
    internal MenuFlyout? Menu => _menu;

    private bool Inside((int X, int Y) c) => c.X >= 0 && c.Y >= 0 && c.X < Editor!.Room.Width && c.Y < Editor.Room.Height;

    private void BeginStroke(RoomEditor editor)
    {
        if (editor.Tool == Tool.Fill)
        {
            editor.Apply(Tool.Fill, RoomEdit.Connected(editor.Room, _cursor.X, _cursor.Y), _cursor.X, _cursor.Y);
            return;
        }
        editor.Studio.Session!.BeginGroup(editor.Layer == Layer.Collision ? "Change collision" : editor.Tool == Tool.Erase ? "Erase" : editor.Stamp is not null ? editor.StampLabel : "Paint");
        (_drag, _anchor, _last) = (Drag.Stroke, _cursor, _cursor);
        Dab(editor, _cursor);
    }

    private void Dab(RoomEditor editor, (int X, int Y) to)
    {
        if (editor.Stamp is { } stamp && !editor.IsJoining && editor.Tool == Tool.Paint && editor.Layer == Layer.Tiles)
        {
            // Copies line up with the first one, however far the pointer strays.
            int x = _anchor.X + (int)Math.Floor((to.X - _anchor.X) / (double)stamp.Width) * stamp.Width;
            int y = _anchor.Y + (int)Math.Floor((to.Y - _anchor.Y) / (double)stamp.Height) * stamp.Height;
            editor.PlaceStamp(x, y);
        }
        else editor.Apply(editor.Tool, RoomEdit.Line(_last.X, _last.Y, to.X, to.Y), _anchor.X, _anchor.Y);
        _last = to;
    }

    private void BeginObjectDrag(RoomEditor editor)
    {
        // The stops of a path lie on top while its walker is chosen.
        int stop = editor.StopAt(_cursor.X, _cursor.Y);
        if (stop >= 0) editor.ChosenStop = stop;
        var found = stop >= 0 ? editor.Chosen : editor.ThingAt(_cursor.X, _cursor.Y);
        if (stop < 0) editor.ChosenStop = -1;
        // Clicking empty floor with an object in hand puts one there, ready to be dragged.
        if (found == ObjectChoice.None && editor.Adding.Kind is not null && Inside(_cursor))
        {
            editor.AddObject(_cursor.X, _cursor.Y);
            found = editor.Chosen;
        }
        editor.Chosen = found;
        if (editor.ChosenPlace is { } place)
        {
            (_drag, _anchor) = (Drag.Thing, (_cursor.X - place.X, _cursor.Y - place.Y));
            editor.Studio.Session!.BeginGroup(editor.MoveLabel);
        }
        else if (Inside(_cursor)) (_drag, _anchor) = (Drag.NewThing, _cursor);
    }

    private void BeginReferenceDrag(RoomEditor editor)
    {
        if (editor.Reference is not { Visible: true, Locked: false } r) return;
        (_drag, _dragOrigin) = (Drag.Reference, new(r.X, r.Y));
        editor.Studio.Session!.BeginGroup("Move the reference");
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Editor is not { HasRoom: true } editor) return;
        _pointerInside = true;
        if (_drag == Drag.None) _keyboardCursor = false;
        var position = e.GetPosition(this);
        switch (_drag)
        {
            case Drag.Pan: _fitted = false; _origin = Rounded(_dragOrigin + (position - _dragStart)); InvalidateVisual(); return;
            case Drag.Reference:
                var by = (position - _dragStart) / _zoom;
                editor.EditReference("Move the reference", r => Placed(r, _dragOrigin.X + by.X, _dragOrigin.Y + by.Y));
                return;
        }
        var cell = CellAt(position);
        if (cell == _cursor) return;
        MoveCursor(cell);
        if (_drag == Drag.Stroke) Dab(editor, cell);
        else if (_drag == Drag.Thing) editor.MoveChosenTo(cell.X - _anchor.X, cell.Y - _anchor.Y);
    }

    private static Reference Placed(Reference r, double x, double y) =>
        r.Snap ? r with { X = Math.Round(x / 8) * 8, Y = Math.Round(y / 8) * 8 } : r with { X = Math.Round(x), Y = Math.Round(y) };

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag(finish: true);
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag(finish: false);
    }

    private void EndDrag(bool finish)
    {
        if (Editor is not { HasRoom: true } editor || _drag == Drag.None) return;
        var was = _drag;
        _drag = Drag.None;
        Cursor = null;
        if (finish && was is Drag.Box or Drag.NewThing) FinishBox(editor, was == Drag.NewThing);
        editor.Studio.Session!.EndGroup();
        editor.Studio.RefreshCommands();
        InvalidateVisual();
    }

    private void FinishBox(RoomEditor editor, bool newExit)
    {
        var area = Area.Between(_anchor.X, _anchor.Y, _cursor.X, _cursor.Y).Within(editor.Room.Width, editor.Room.Height);
        if (area.Width == 0 || area.Height == 0) return;
        if (newExit) { if (editor.Adding.IsArea) editor.AddArea(area); else editor.AddExit(area); }
        else if (editor.Tool == Tool.Select) editor.Selection = area;
        else editor.Apply(Tool.Rectangle, RoomEdit.Cells(area), area.X, area.Y);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerInside = false;
        if (Editor is { } editor) editor.Pointer = null;
        UpdateCursorText();
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            if (e.Delta.Y != 0) ZoomBy(Math.Sign(e.Delta.Y), e.GetPosition(this));
        }
        else
        {
            var by = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && e.Delta.X == 0 ? new Vector(e.Delta.Y, 0) : e.Delta;
            _fitted = false;
            _origin = Rounded(_origin + by * 48);
            InvalidateVisual();
        }
        e.Handled = true;
    }

    // ---- Keyboard

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Editor is not { HasRoom: true } editor || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) != 0) return;
        var step = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        e.Handled = true;
        if (step != (0, 0)) { Step(editor, step, e.KeyModifiers.HasFlag(KeyModifiers.Shift)); return; }
        switch (e.Key)
        {
            case Key.Enter: UseToolAtCursor(editor); break;
            case Key.Apps: case Key.F10 when e.KeyModifiers == KeyModifiers.Shift: ShowMenu(byPointer: false); break;
            case Key.Space: if (_pointerInside && !_keyboardCursor) _spaceHeld = true; else UseToolAtCursor(editor); break;
            case Key.Escape: Escape(editor); break;
            case Key.Delete or Key.Back: editor.DeleteChosen(); break;
            case Key.B: editor.Tool = Tool.Paint; break;
            case Key.G: editor.Tool = Tool.Fill; break;
            case Key.R: editor.Tool = Tool.Rectangle; break;
            case Key.E: editor.Tool = Tool.Erase; break;
            case Key.S: editor.Tool = Tool.Select; break;
            case Key.X: editor.FlipBrush(across: true); break;
            case Key.Y: editor.FlipBrush(across: false); break;
            case Key.OemOpenBrackets: editor.Brush = new((editor.Brush.Index + editor.Tileset.Tiles.Length - 1) % editor.Tileset.Tiles.Length); break;
            case Key.OemCloseBrackets: editor.Brush = new((editor.Brush.Index + 1) % editor.Tileset.Tiles.Length); break;
            case Key.OemPlus or Key.Add: ZoomBy(1); break;
            case Key.OemMinus or Key.Subtract: ZoomBy(-1); break;
            case Key.D0 or Key.NumPad0: Fit(); break;
            case Key.J when editor.Room.Side: editor.ShowJumps = !editor.ShowJumps; break;
            case Key.PageUp when editor.Room.IsLong: CentreOn(Seen.Center.X - Seen.Width * 0.8); break;
            case Key.PageDown when editor.Room.IsLong: CentreOn(Seen.Center.X + Seen.Width * 0.8); break;
            case Key.Home when editor.Room.IsLong: CentreOn(0); break;
            case Key.End when editor.Room.IsLong: CentreOn(editor.Room.Width * 8); break;
            default: e.Handled = false; break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) _spaceHeld = false;
    }

    private void Step(RoomEditor editor, (int X, int Y) by, bool extend)
    {
        if (editor.Layer == Layer.Reference)
        {
            int size = editor.ReferenceSnap ? 8 : 1;
            if (!editor.ReferenceLocked) editor.EditReference("Move the reference", r => Placed(r, r.X + by.X * size, r.Y + by.Y * size), "move");
            return;
        }
        if (editor.Layer == Layer.Objects && editor.ChosenPlace is { } place)
        {
            editor.MoveChosenTo(place.X + by.X, place.Y + by.Y, "step");
            return;
        }
        if (extend && editor.Tool == Tool.Select && !_boxFromKeys) (_boxFromKeys, _anchor) = (true, _cursor);
        _keyboardCursor = true;
        MoveCursor((Math.Clamp(_cursor.X + by.X, 0, editor.Room.Width - 1), Math.Clamp(_cursor.Y + by.Y, 0, editor.Room.Height - 1)));
        // Keep the cursor in sight.
        var r = CellRect(_cursor.X, _cursor.Y).Inflate(8);
        _origin += new Vector(r.X < 0 ? -r.X : r.Right > Bounds.Width ? Bounds.Width - r.Right : 0, r.Y < 0 ? -r.Y : r.Bottom > Bounds.Height ? Bounds.Height - r.Bottom : 0);
        if (_boxFromKeys && extend && editor.Tool == Tool.Select) editor.Selection = Area.Between(_anchor.X, _anchor.Y, _cursor.X, _cursor.Y);
    }

    private void UseToolAtCursor(RoomEditor editor)
    {
        _keyboardCursor = true;
        if (editor.Layer == Layer.Reference && !editor.IsPicking) return;
        bool box = editor.Layer == Layer.Objects || editor.Tool is Tool.Rectangle or Tool.Select;
        if (editor.IsPicking) { editor.PickAt(_cursor.X, _cursor.Y); return; }
        if (box && _boxFromKeys)
        {
            _boxFromKeys = false;
            FinishBox(editor, editor.Layer == Layer.Objects);
        }
        else if (box)
        {
            if (editor.Layer == Layer.Objects)
            {
                BeginObjectDrag(editor);
                bool found = _drag != Drag.NewThing;
                _drag = Drag.None;
                editor.Studio.Session!.EndGroup();
                if (found) return;
            }
            (_boxFromKeys, _anchor) = (true, _cursor);
        }
        else
        {
            BeginStroke(editor);
            _drag = Drag.None;
            editor.Studio.Session!.EndGroup();
        }
        InvalidateVisual();
    }

    private void Escape(RoomEditor editor)
    {
        if (editor.IsPicking) editor.StopPicking();
        else if (_boxFromKeys) _boxFromKeys = false;
        else if (_drag is Drag.Box or Drag.NewThing) _drag = Drag.None;
        else if (editor.Stamp is not null) editor.Stamp = null;
        else if (editor.HasStop) editor.ChosenStop = -1;
        else (editor.Selection, editor.Chosen) = (null, ObjectChoice.None);
        InvalidateVisual();
    }

    private void MoveCursor((int X, int Y) cell)
    {
        _cursor = cell;
        if (Editor is { HasRoom: true } editor) editor.Pointer = _pointerInside && Inside(cell) ? new(cell.X, cell.Y) : null;
        UpdateCursorText();
        InvalidateVisual();
    }

    private void UpdateCursorText()
    {
        if (Editor is not { HasRoom: true } editor || !_pointerInside && !_keyboardCursor || !Inside(_cursor)) { CursorText = ""; return; }
        var tile = editor.Tileset.Tiles[editor.Room[_cursor.X, _cursor.Y].Index];
        string name = tile.Name ?? $"tile {editor.Room[_cursor.X, _cursor.Y].Index}";
        if (editor.ShowsJumps && ReachFrom(editor.Studio.Project, editor.Room) is { } reach)
        {
            static string Tiles(int n) => n == 1 ? "1 tile" : $"{n} tiles";
            CursorText = $"From column {_cursor.X + 1} the player jumps {Tiles(reach.High)} high, and lands {Tiles(reach.FarLeft)} to the left and {Tiles(reach.FarRight)} to the right";
            return;
        }
        CursorText = $"Column {_cursor.X + 1}, row {_cursor.Y + 1}: {name}, {(editor.Room.IsSolid(_cursor.X, _cursor.Y, editor.Tileset) ? "solid" : editor.Room.IsLedge(_cursor.X, _cursor.Y, editor.Tileset) ? "ledge" : "open")}";
    }
}
