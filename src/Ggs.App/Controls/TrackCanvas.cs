using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Ggs.App.Models;
using Ggs.Core.Sound;

namespace Ggs.App.Controls;

/// <summary>One pattern of a song: rows down, four channels across. Letters on the keyboard play and write notes.</summary>
public sealed class TrackCanvas : Control
{
    private const double RowHeight = 20, HeaderHeight = 28, Gutter = 44, Glyph = 8;
    /// <summary>The bottom letter row is one octave and the top row the next, laid out like a piano.</summary>
    private static readonly Dictionary<Key, int> Piano = new()
    {
        [Key.Z] = 0, [Key.S] = 1, [Key.X] = 2, [Key.D] = 3, [Key.C] = 4, [Key.V] = 5, [Key.G] = 6, [Key.B] = 7, [Key.H] = 8, [Key.N] = 9, [Key.J] = 10, [Key.M] = 11,
        [Key.Q] = 12, [Key.D2] = 13, [Key.W] = 14, [Key.D3] = 15, [Key.E] = 16, [Key.R] = 17, [Key.D5] = 18, [Key.T] = 19, [Key.D6] = 20, [Key.Y] = 21, [Key.D7] = 22, [Key.U] = 23, [Key.I] = 24, [Key.D9] = 25, [Key.O] = 26, [Key.D0] = 27, [Key.P] = 28,
    };
    private static readonly Key[] Noises = [Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.OemComma];
    /// <summary>Hisses first, because those are the ones drums are made of.</summary>
    private static readonly byte[] NoiseNotes = [6, 7, 8, 9, 2, 3, 4, 5];

    private readonly Dictionary<(string, IBrush), FormattedText> _words = [];
    private readonly DispatcherTimer _timer;
    private MusicEditor? _editor;
    private double _top;
    private TrackPlace? _dragFrom;

    public TrackCanvas()
    {
        (Focusable, ClipToBounds) = (true, true);
        FocusAdorner = null; // the cursor shows it
        _timer = new(TimeSpan.FromMilliseconds(25), DispatcherPriority.Render, (_, _) => Follow());
        _timer.Stop();
        ActualThemeVariantChanged += (_, _) => { _words.Clear(); InvalidateVisual(); };
    }

    public MusicEditor? Editor
    {
        get => _editor;
        set
        {
            if (_editor is not null) { _editor.Changed -= Show; _editor.PropertyChanged -= Playing; }
            _editor = value;
            if (value is not null) { value.Changed += Show; value.PropertyChanged += Playing; }
        }
    }

    private void Playing(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MusicEditor.IsPlayingSong) && _editor!.IsPlayingSong) _timer.Start();
    }

    private void Follow()
    {
        if (_editor is null || !_editor.IsPlayingSong) { _timer.Stop(); _editor?.PlayingChanged(); InvalidateVisual(); return; }
        if (_editor.Heard is { } at)
        {
            _editor.Step = at.Step;
            ScrollTo(at.Row, centre: true);
        }
        InvalidateVisual();
    }

    private void Show()
    {
        if (_editor is not { HasTracks: true } editor) return;
        if (!editor.IsPlayingSong) ScrollTo(editor.Place.Row, centre: false);
        var (row, channel, field) = editor.Place;
        AutomationProperties.SetName(this, $"Tracks. Row {row}, {MusicEditor.ChannelNames[channel]}, {(field == 0 ? "note" : field == 1 ? "instrument" : "volume")}: {editor.Pattern![row, channel]}");
        InvalidateVisual();
    }

    private double Room => Math.Max(RowHeight, Bounds.Height - HeaderHeight);
    private void ScrollTo(int row, bool centre)
    {
        double y = row * RowHeight;
        if (centre) _top = y - Room / 2;
        else if (y < _top + RowHeight) _top = y - RowHeight;
        else if (y > _top + Room - RowHeight * 2) _top = y - Room + RowHeight * 2;
        Limit();
    }
    private void Limit() => _top = Math.Clamp(_top, 0, Math.Max(0, (_editor?.Pattern?.Rows ?? 0) * RowHeight - Room));

    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Show(); }
    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

    private double ChannelWidth => Math.Min(150, (Bounds.Width - Gutter) / Pattern.Channels);
    private static double FieldAt(int field) => 12 + (field switch { 0 => 0, 1 => 4, _ => 6 }) * Glyph;

    /// <summary>The middle of a square, for tests and for scrolling.</summary>
    internal Point CentreOf(TrackPlace p) => new(Gutter + p.Channel * ChannelWidth + FieldAt(p.Field) + (p.Field == 0 ? 12 : 4), HeaderHeight + (p.Row + 0.5) * RowHeight - _top);

    private TrackPlace? PlaceAt(Point p)
    {
        if (_editor?.Pattern is not { } pattern || p.Y < HeaderHeight || p.X < Gutter) return null;
        int row = (int)((p.Y - HeaderHeight + _top) / RowHeight), channel = (int)((p.X - Gutter) / ChannelWidth);
        if (row >= pattern.Rows || channel >= Pattern.Channels) return null;
        double x = p.X - Gutter - channel * ChannelWidth;
        return new(row, channel, x < FieldAt(1) - 4 ? 0 : x < FieldAt(2) - 4 ? 1 : 2);
    }

    // ---- Drawing

    private FormattedText Words(string text, string brush)
    {
        var colour = this.Token(brush);
        if (_words.TryGetValue((text, colour), out var made)) return made;
        if (_words.Count > 4000) _words.Clear();
        return _words[(text, colour)] = new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current!.FindResource("CodeFont")!), 13, colour);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(this.Token("Canvas"), new(Bounds.Size));
        if (_editor?.Pattern is not { } pattern) return;
        var editor = _editor;
        double wide = Gutter + ChannelWidth * Pattern.Channels;
        int heard = editor.Heard is { } h && h.Step == editor.Step ? h.Row : -1;
        using (context.PushClip(new Rect(0, HeaderHeight, Bounds.Width, Room)))
            for (int row = Math.Max(0, (int)(_top / RowHeight)); row < pattern.Rows && row * RowHeight < _top + Room; row++)
            {
                double y = HeaderHeight + row * RowHeight - _top;
                var line = new Rect(0, y, wide, RowHeight);
                if (row == heard) context.FillRectangle(this.Token("Selection"), line);
                else if (row % 4 == 0) context.FillRectangle(this.Token("Panel"), line);
                string number = heard == row ? "OnSelection" : "Muted";
                context.DrawText(Words(row.ToString("00", CultureInfo.InvariantCulture), number), new(14, y + 2));
                for (int c = 0; c < Pattern.Channels; c++)
                {
                    double x = Gutter + c * ChannelWidth;
                    if (editor.Selected(row, c)) context.FillRectangle(this.Token("Selection"), new(x + 4, y, ChannelWidth - 8, RowHeight));
                    bool lit = row == heard || editor.Selected(row, c);
                    string text = pattern[row, c].ToString();
                    for (int f = 0; f < 3; f++)
                    {
                        string part = f switch { 0 => text[..3], 1 => text[4..5], _ => text[6..7] };
                        context.DrawText(Words(part, lit ? "OnSelection" : part[0] == '.' ? "Dashed" : f == 0 ? "Text" : "Muted"), new(x + FieldAt(f), y + 2));
                        if (new TrackPlace(row, c, f) != editor.Place) continue;
                        var box = new Rect(x + FieldAt(f) - 3, y + 1, (f == 0 ? 3 : 1) * Glyph + 6, RowHeight - 2);
                        context.DrawRectangle(null, new Pen(this.Token(IsFocused ? "Accent" : "Muted"), IsFocused ? 2 : 1), box, 3, 3);
                    }
                }
            }
        for (int c = 0; c < Pattern.Channels; c++) context.DrawText(Tokens.Words(this, MusicEditor.ChannelNames[c], "Muted"), new(Gutter + c * ChannelWidth + 12, 6));
        context.FillRectangle(this.Token("Line"), new(0, HeaderHeight - 1, wide, 1));
        for (int c = 0; c <= Pattern.Channels; c++) context.FillRectangle(this.Token("Line"), new(Gutter + c * ChannelWidth, 0, 1, Math.Min(Bounds.Height, HeaderHeight + pattern.Rows * RowHeight - _top)));
    }

    // ---- Mouse

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (PlaceAt(e.GetPosition(this)) is not { } at) return;
        _editor!.GoTo(at, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        _dragFrom = at;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is not { } from || PlaceAt(e.GetPosition(this)) is not { } at || _editor is null) return;
        if (at.Row == from.Row && at.Channel == from.Channel && _editor.Mark is null || at.Row == _editor.Place.Row && at.Channel == _editor.Place.Channel) return;
        _editor.GoTo(at, select: true);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _dragFrom = null; }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _dragFrom = null; }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _top -= e.Delta.Y * RowHeight * 3;
        Limit();
        InvalidateVisual();
        e.Handled = true;
    }

    // ---- Keys

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _editor is not { HasTracks: true } editor) return;
        e.Handled = Press(editor, e.Key, e.KeyModifiers);
    }

    private static bool Press(MusicEditor editor, Key key, KeyModifiers modifiers)
    {
        bool shift = modifiers.HasFlag(KeyModifiers.Shift);
        if ((modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            switch (key)
            {
                case Key.C: editor.Copy(); return true;
                case Key.X: editor.Copy(); editor.Clear(); return true;
                case Key.V: editor.Paste(); return true;
                case Key.A: editor.SelectAll(); return true;
                case Key.Up: editor.Transpose(shift ? 12 : 1); return true;
                case Key.Down: editor.Transpose(shift ? -12 : -1); return true;
                default: return false;
            }
        }
        if (modifiers.HasFlag(KeyModifiers.Alt)) return false;
        switch (key)
        {
            case Key.Up: editor.Move(-1, 0, shift); return true;
            case Key.Down: editor.Move(1, 0, shift); return true;
            case Key.Left: editor.Move(0, -1, shift); return true;
            case Key.Right: editor.Move(0, 1, shift); return true;
            case Key.PageUp: editor.Move(-8, 0, shift); return true;
            case Key.PageDown: editor.Move(8, 0, shift); return true;
            case Key.Home: editor.GoTo(editor.Place with { Row = 0 }, shift); return true;
            case Key.End: editor.GoTo(editor.Place with { Row = editor.Rows - 1 }, shift); return true;
            case Key.Delete: editor.Clear(); return true;
            case Key.Back: editor.Move(-1, 0); editor.Clear(); return true;
            case Key.Space: if (editor.IsPlayingSong) editor.Stop(); else if (shift) editor.PlayAll(); else editor.PlayHere(); return true;
            case Key.OemMinus or Key.Subtract: editor.Octave--; return true;
            case Key.OemPlus or Key.Add: editor.Octave++; return true;
        }
        if (editor.Place.Field > 0)
        {
            int digit = key switch { >= Key.D0 and <= Key.D9 => key - Key.D0, >= Key.NumPad0 and <= Key.NumPad9 => key - Key.NumPad0, >= Key.A and <= Key.F => key - Key.A + 10, _ => -1 };
            if (digit < 0) return false;
            editor.WriteDigit(digit);
            return true;
        }
        if (key is Key.D1 or Key.OemPeriod) { editor.Write(NoteCell.Stop); return true; }
        if (editor.Place.Channel == NoteCell.NoiseChannel)
        {
            if (Array.IndexOf(Noises, key) is not (>= 0 and var n)) return false;
            editor.Write(NoiseNotes[n]);
            return true;
        }
        if (!Piano.TryGetValue(key, out int semitone)) return false;
        editor.Write((byte)(editor.Octave * 12 + 12 + semitone));
        return true;
    }
}

/// <summary>Piano keys to click, for writing notes without learning which letter is which.</summary>
public sealed class PianoStrip : Control
{
    private const double KeyWidth = 26;
    private static readonly int[] White = [0, 2, 4, 5, 7, 9, 11];
    private static readonly (string Name, byte Note)[] Noises = [("High hiss", 6), ("Hiss", 7), ("Low hiss", 8), ("Tuned hiss", 9), ("High buzz", 2), ("Buzz", 3), ("Low buzz", 4), ("Tuned buzz", 5)];
    private MusicEditor? _editor;

    public PianoStrip() => (Height, ClipToBounds) = (64, true);
    public MusicEditor? Editor
    {
        get => _editor;
        set { if (_editor is not null) _editor.Changed -= InvalidateVisual; _editor = value; if (value is not null) value.Changed += InvalidateVisual; }
    }
    private bool IsNoise => _editor?.Place.Channel == NoteCell.NoiseChannel;
    private int First => (_editor?.Octave ?? 4) * 12 + 12;
    private int Whites => Math.Min((int)(Bounds.Width / KeyWidth), 21);

    /// <summary>White keys, then the black ones over them, so the last that holds a point is the one on top.</summary>
    private IEnumerable<(Rect Place, byte Note, bool Black, string Name)> Keys()
    {
        if (IsNoise)
        {
            double wide = Math.Min(110, Bounds.Width / Noises.Length);
            for (int i = 0; i < Noises.Length; i++) yield return (new(i * wide, 0, wide - 2, Bounds.Height), Noises[i].Note, false, Noises[i].Name);
            yield break;
        }
        for (int i = 0; i < Whites; i++)
            if (First + i / 7 * 12 + White[i % 7] is var note && note <= NoteCell.Highest) yield return (new(i * KeyWidth, 0, KeyWidth - 1, Bounds.Height), (byte)note, false, i % 7 == 0 ? $"C{i / 7 + _editor?.Octave}" : "");
        for (int i = 0; i < Whites - 1; i++)
            if (i % 7 is not (2 or 6) && First + i / 7 * 12 + White[i % 7] + 1 is var note && note <= NoteCell.Highest) yield return (new((i + 1) * KeyWidth - 8, 0, 15, Bounds.Height * 0.6), (byte)note, true, "");
    }

    internal Point CentreOf(byte note) => Keys().First(k => k.Note == note).Place is var r ? new(r.Center.X, r.Bottom - 8) : default;

    public override void Render(DrawingContext context)
    {
        if (_editor is null) return;
        var line = new Pen(this.Token("Muted"));
        foreach (var (place, _, black, name) in Keys())
        {
            context.DrawRectangle(this.Token(IsNoise ? "Raised" : black ? "PianoBlack" : "PianoWhite"), IsNoise ? null : line, place, 3, 3);
            if (name.Length == 0) continue;
            var text = IsNoise ? this.Words(name, "Text") : new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)Application.Current!.FindResource("UiFont")!), 12, this.Token("PianoBlack"));
            context.DrawText(text, new(place.Center.X - text.Width / 2, IsNoise ? place.Center.Y - text.Height / 2 : place.Bottom - 20));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var at = e.GetPosition(this);
        if (Keys().LastOrDefault(k => k.Place.Contains(at)) is { Note: > 0 } key) _editor!.Write(key.Note);
        e.Handled = true; // the tracks keep the keyboard
    }
}

/// <summary>An instrument's volume, one bar for each sixtieth of a second. Drag across to draw it.</summary>
public sealed class VolumeBars : Control
{
    private MusicEditor? _editor;
    private int _at;
    private bool _drawing;

    public VolumeBars() => (Height, Focusable, ClipToBounds) = (96, true, true);
    public MusicEditor? Editor
    {
        get => _editor;
        set { if (_editor is not null) _editor.Changed -= Show; _editor = value; if (value is not null) value.Changed += Show; }
    }

    private void Show()
    {
        if (_editor?.Instrument is { } i && !i.Volume.IsEmpty)
        {
            _at = Math.Clamp(_at, 0, i.Volume.Length - 1);
            AutomationProperties.SetName(this, $"Volume over time. Step {_at + 1} of {i.Volume.Length}: {i.Volume[_at]}");
        }
        InvalidateVisual();
    }

    private double BarWidth => _editor?.Instrument is { } i ? Math.Min(24, Bounds.Width / Math.Max(1, i.Volume.Length)) : 24;

    public override void Render(DrawingContext context)
    {
        using var clip = context.PushClip(new RoundedRect(new(Bounds.Size), 6));
        context.FillRectangle(this.Token("Input"), new(Bounds.Size));
        if (_editor?.Instrument is not { } instrument) return;
        for (int i = 0; i < instrument.Volume.Length; i++)
        {
            double high = Math.Max(2, instrument.Volume[i] / 15.0 * (Bounds.Height - 8));
            var bar = new Rect(i * BarWidth + 1, Bounds.Height - high, Math.Max(1, BarWidth - 2), high);
            context.FillRectangle(this.Token(IsFocused && i == _at ? "Accent" : "AccentText"), bar);
        }
    }

    protected override void OnGotFocus(FocusChangedEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
    protected override void OnLostFocus(FocusChangedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

    private void Draw(Point p)
    {
        if (_editor?.Instrument is not { } i) return;
        _at = Math.Clamp((int)(p.X / BarWidth), 0, i.Volume.Length - 1);
        _editor.SetVolume(_at, (int)Math.Round((Bounds.Height - p.Y) / (Bounds.Height - 8) * 15));
        Show();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        _editor?.Studio.Session?.BeginGroup("Shape the instrument");
        _drawing = true;
        e.Pointer.Capture(this);
        Draw(e.GetPosition(this));
        e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); if (_drawing) Draw(e.GetPosition(this)); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); End(); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); End(); }
    private void End()
    {
        if (!_drawing) return;
        _drawing = false;
        _editor?.Studio.Session?.EndGroup();
        _editor?.HearInstrument();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_editor?.Instrument is not { } i || e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.Left: _at--; break;
            case Key.Right: _at++; break;
            case Key.Up: _editor.SetVolume(_at, i.Volume[_at] + 1); break;
            case Key.Down: _editor.SetVolume(_at, i.Volume[_at] - 1); break;
            case Key.Space: _editor.HearInstrument(); break;
            default: return;
        }
        Show();
        e.Handled = true;
    }
}

/// <summary>What an effect or recording does over its length: pitch as a line and volume as its thickness.</summary>
public sealed class SoundShape : Control
{
    private MusicEditor? _editor;
    private object? _of;
    private PsgStream? _stream;

    public SoundShape() => (Height, ClipToBounds, IsHitTestVisible) = (160, true, false);
    public MusicEditor? Editor
    {
        get => _editor;
        set { if (_editor is not null) _editor.Changed -= InvalidateVisual; _editor = value; if (value is not null) value.Changed += InvalidateVisual; }
    }

    public override void Render(DrawingContext context)
    {
        using var clip = context.PushClip(new RoundedRect(new(Bounds.Size), 6));
        context.FillRectangle(this.Token("Canvas"), new(Bounds.Size));
        object? of = _editor?.Sound;
        of ??= _editor?.Song;
        if (of is null) return;
        if (!ReferenceEquals(of, _of)) (_of, _stream) = (of, of is SoundEffect s ? s.Play() : ((Song)of).Play());
        var frames = _stream!.Frames;
        double step = Math.Max(1, frames.Length / Bounds.Width), wide = Math.Min(8, Bounds.Width / Math.Max(1, frames.Length / step));
        for (int column = 0; column * step < frames.Length; column++)
        {
            var f = frames[(int)(column * step)];
            for (int c = 0; c < 4; c++)
            {
                if (f.Loud(c) == 0) continue;
                // An octave is an octave anywhere on the drawing. The chip's lowest is at the bottom.
                int period = Math.Max(1, c < 3 ? f.Tone(c) : (f.Noise & 3) == 3 ? f.Tone2 : 32 << (f.Noise & 3));
                double y = Math.Clamp(Math.Log2(period / 25.0) / Math.Log2(1023 / 25.0), 0, 1) * (Bounds.Height - 32) + 16;
                double thick = 2 + f.Loud(c) * 1.4;
                context.FillRectangle(this.Token(c == 3 ? "Warning" : "AccentText"), new(column * wide, y - thick / 2, Math.Max(1, wide - 1), thick));
            }
        }
    }
}
