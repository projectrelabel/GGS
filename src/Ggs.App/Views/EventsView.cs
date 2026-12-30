using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core;
using Ursa.Controls;
using Dir = Avalonia.Layout.Orientation;

namespace Ggs.App.Views;

/// <summary>
/// One event as When, If and Then cards. Each line is its sentence from the event catalogue with
/// the fields as controls in it, so the editor needs no code of its own for a new kind of line.
/// The controls are rebuilt only when lines are added, moved or removed; otherwise their values are
/// updated in place, so typing keeps the focus.
/// </summary>
public sealed partial class EventsView : UserControl
{
    private readonly StackPanel _rules = new() { Spacing = 12 };
    private readonly StackPanel _problems = new() { Spacing = 8 };
    private readonly List<Action> _updates = [];
    private readonly Avalonia.Controls.TextBox _name = new() { Name = "EventName", MaxLength = 40, Width = 220 };
    private readonly Avalonia.Controls.ComboBox _room = new() { Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Control _full, _empty;
    private EventEditor? _editor;
    private string _shape = "";
    private bool _updating;

    public EventsView()
    {
        AutomationProperties.SetName(_name, "Event name");
        AutomationProperties.SetName(_room, "Room");
        _name.TextChanged += (_, _) => { if (!_updating && _editor is not null) _editor.SheetName = _name.Text ?? ""; };
        _room.SelectionChanged += (_, _) => { if (!_updating && _editor is not null) _editor.RoomIndex = _room.SelectedIndex; };
        var delete = new Button { Content = "Delete event", Classes = { "danger" } };
        delete.Click += (_, _) => _editor?.Delete();
        var addRule = new Button { Content = "Add a rule", HorizontalAlignment = HorizontalAlignment.Left };
        addRule.Click += (_, _) => _editor?.AddRule();
        DockPanel.SetDock(delete, Avalonia.Controls.Dock.Right);
        var bar = new Border
        {
            Classes = { "bar" },
            Child = new DockPanel
            {
                LastChildFill = false,
                Children = { delete, new StackPanel { Orientation = Dir.Horizontal, Spacing = 8, Children = { _name, new TextBlock { Text = "in", VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } }, _room } } },
            },
        };
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Top);
        _full = new DockPanel { Children = { bar, new ScrollViewer { Content = new StackPanel { Margin = new(16), Spacing = 12, Children = { _rules, addRule, _problems } } } } };
        var first = new Button { Content = "Make an event", Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left };
        first.Click += (_, _) => _editor?.Add(_editor.Studio.Rooms.RoomId);
        _empty = new StackPanel
        {
            Margin = new(24), Spacing = 12, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                new TextBlock { Classes = { "heading" }, Text = "Make things happen" },
                new TextBlock { Classes = { "body" }, TextWrapping = TextWrapping.Wrap, Text = "An event says when something happens, what must be true, and what to do. For example: when the crate moves onto the plate, open the door." },
                first,
            },
        };
        Content = new Panel { Children = { _full, _empty } };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null) _editor.Changed -= Show;
        _editor = (DataContext as Studio)?.Events;
        if (_editor is not null) _editor.Changed += Show;
        Show();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible) Show();
    }

    private void Show()
    {
        if (_editor is null || !IsVisible) return;
        _updating = true;
        try
        {
            (_full.IsVisible, _empty.IsVisible) = (_editor.HasSheet, _editor.HasNoSheet);
            if (_editor.Sheet is not { } sheet) { _shape = ""; return; }
            Set(_name, _editor.SheetName);
            _room.ItemsSource = _editor.RoomNames;
            _room.SelectedIndex = _editor.RoomIndex;
            string shape = _editor.SheetId + (sheet.Room is null) + string.Join('|', sheet.Rules.Select(r => $"{r.When.Is};{string.Join(',', r.If.Select(p => p.Is))};{string.Join(',', r.Then.Select(p => p.Is))}"));
            if (shape != _shape)
            {
                _shape = shape;
                _updates.Clear();
                _rules.Children.Clear();
                for (int i = 0; i < sheet.Rules.Length; i++) _rules.Children.Add(RuleCard(_editor, i, sheet.Rules[i]));
            }
            foreach (var update in _updates) update();
            _problems.Children.Clear();
            foreach (var p in _editor.Problems)
                _problems.Children.Add(new StackPanel { Orientation = Dir.Horizontal, Spacing = 8, Children = { new Icon { Kind = "Error", Classes = { "error" } }, new TextBlock { Classes = { "body" }, Text = p.Message + (p.Fix is null ? "" : " " + p.Fix), TextWrapping = TextWrapping.Wrap, MaxWidth = 640 } } });
        }
        finally { _updating = false; }
    }

    private static void Set(Avalonia.Controls.TextBox box, string text) { if (box.Text != text && !(box.IsKeyboardFocusWithin && string.IsNullOrEmpty(box.Text))) box.Text = text; }

    private Border RuleCard(EventEditor editor, int rule, EventRule r)
    {
        var body = new StackPanel { Spacing = 8 };
        var kinds = editor.KindsFor(PartRole.When).ToList();
        var when = new Avalonia.Controls.ComboBox { ItemsSource = kinds.Select(k => k.Label).ToList(), SelectedIndex = kinds.FindIndex(k => k.Id == r.When.Is), Width = 230, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(when, "When");
        when.SelectionChanged += (_, _) => { if (!_updating && when.SelectedIndex >= 0) editor.ChooseWhen(rule, kinds[when.SelectedIndex]); };
        var delete = Small("Delete", "Delete this rule", () => editor.DeleteRule(rule));
        body.Children.Add(Line("When", new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { when } }, [delete]));
        if (EventCatalogue.Find(r.When.Is) is { Fields.Length: > 0 }) body.Children.Add(PartLine("", rule, PartRole.When, 0, r.When, editor));
        for (int i = 0; i < r.If.Length; i++) body.Children.Add(PartLine(i == 0 ? "If" : "and", rule, PartRole.If, i, r.If[i], editor));
        for (int i = 0; i < r.Then.Length; i++) body.Children.Add(PartLine(i == 0 ? "Then" : "", rule, PartRole.Then, i, r.Then[i], editor));
        body.Children.Add(Line("", new StackPanel { Orientation = Dir.Horizontal, Spacing = 8, Children = { Adder("Add an action", PartRole.Then), Adder("Add a condition", PartRole.If) } }, []));
        return new Border { Classes = { "note" }, Child = body };

        Button Adder(string text, PartRole role)
        {
            var menu = new MenuFlyout();
            foreach (var kind in editor.KindsFor(role))
            {
                var item = new MenuItem { Header = kind.Label };
                item.Click += (_, _) => editor.AddPart(rule, role, kind);
                menu.Items.Add(item);
            }
            return new Button { Content = text, Flyout = menu, Classes = { "outline" } };
        }
    }

    private static DockPanel Line(string word, Control content, Control[] buttons)
    {
        var label = new TextBlock { Text = word, Width = 48, Classes = { "title" }, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 6, 0, 0) };
        var right = new StackPanel { Orientation = Dir.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Top };
        right.Children.AddRange(buttons);
        DockPanel.SetDock(label, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(right, Avalonia.Controls.Dock.Right);
        return new DockPanel { Children = { label, right, content } };
    }

    private static Button Small(string icon, string tip, Action run)
    {
        var b = new Button { Classes = { "icon", "quiet" }, Content = new Icon { Kind = icon } };
        ToolTip.SetTip(b, tip);
        AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => run();
        return b;
    }

    private DockPanel PartLine(string word, int rule, PartRole role, int index, EventPart part, EventEditor editor)
    {
        var words = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        if (EventCatalogue.Find(part.Is) is { } kind)
        {
            // "set {variable} to {value}" becomes a word, a control, a word and a control.
            foreach (string piece in Pieces().Split(kind.Sentence.Replace("\"", "")).Where(s => s.Trim().Length > 0))
                words.Children.Add(piece[0] == '{' ? Field(kind.Fields.First(f => f.Name == piece.Trim('{', '}'))) : new TextBlock { Text = piece.Trim(), VerticalAlignment = VerticalAlignment.Center });
        }
        else words.Children.Add(new TextBlock { Text = $"This version of GGS does not know \"{part.Is}\".", Classes = { "error" } });
        Control[] buttons = role == PartRole.When ? []
            : [.. role == PartRole.Then ? new Control[] { Small("ArrowUp", "Do this earlier", () => editor.MovePart(rule, role, index, -1)), Small("ArrowDown", "Do this later", () => editor.MovePart(rule, role, index, 1)) } : [],
               Small("Delete", "Remove this line", () => editor.RemovePart(rule, role, index))];
        return Line(word, words, buttons);

        Control Field(EventField f)
        {
            string Value() => EventEditor.Parts(editor.Sheet!.Rules[rule], role)[index][f.Name];
            void Store(string value) { if (!_updating) editor.SetField(rule, role, index, f.Name, value); }
            Control made;
            if (f.Type == FieldType.Number)
            {
                var box = new NumericIntUpDown { Minimum = f.Least, Maximum = f.Most, Width = 96, HorizontalAlignment = HorizontalAlignment.Left };
                box.ValueChanged += (_, e) => { if (e.NewValue is { } n) Store(n.ToString(CultureInfo.InvariantCulture)); };
                _updates.Add(() => { int now = EventEditor.Parts(editor.Sheet!.Rules[rule], role)[index].Number(f.Name); if (box.Value != now) box.Value = now; });
                made = box;
            }
            else if (f.Type == FieldType.Text)
            {
                var box = new Avalonia.Controls.TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = f.Most, MinWidth = 260, MaxWidth = 420 };
                box.TextChanged += (_, _) => Store((box.Text ?? "").Replace("\r", ""));
                _updates.Add(() => { if (box.Text != Value()) box.Text = Value(); });
                made = box;
            }
            else
            {
                Kept labels = default;
                var box = new Avalonia.Controls.ComboBox { MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Left, PlaceholderText = "Choose" };
                box.SelectionChanged += (_, _) => { if (!_updating && box.SelectedIndex >= 0) Store(editor.Choices(f.Type)[box.SelectedIndex].Value); };
                _updates.Add(() =>
                {
                    var choices = editor.Choices(f.Type);
                    box.ItemsSource = labels.Of(choices.Select(c => c.Label));
                    box.SelectedIndex = choices.ToList().FindIndex(c => c.Value == Value());
                });
                made = box;
            }
            AutomationProperties.SetName(made, char.ToUpperInvariant(f.Name[0]) + f.Name[1..]);
            return made;
        }
    }

    [GeneratedRegex(@"(\{\w+\})")]
    private static partial Regex Pieces();
}

/// <summary>The list of events, and the variables they share.</summary>
public sealed class EventsSide : UserControl
{
    private readonly StackPanel _variables = new() { Spacing = 8 };
    private readonly Avalonia.Controls.ListBox _list = new() { Name = "EventList" };
    private EventEditor? _editor;
    private string _shape = "";
    private bool _updating;

    public EventsSide()
    {
        AutomationProperties.SetName(_list, "Events");
        _list.SelectionChanged += (_, _) => { if (!_updating && _editor is not null) _editor.SheetIndex = _list.SelectedIndex; };
        var add = new Button { Content = "New event", HorizontalAlignment = HorizontalAlignment.Stretch };
        add.Click += (_, _) => _editor?.Add(_editor.Studio.Rooms.RoomId);
        var addVariable = new Button { Content = "Add a variable", HorizontalAlignment = HorizontalAlignment.Stretch };
        addVariable.Click += (_, _) => _editor?.AddVariable();
        var status = new StatusLine { Margin = new(0, 12, 0, 0) };
        DockPanel.SetDock(status, Avalonia.Controls.Dock.Bottom);
        Content = new DockPanel
        {
            Margin = new(12),
            Children =
            {
                status,
                new ScrollViewer
                {
                    Content = new StackPanel
                    {
                        Spacing = 16,
                        Children =
                        {
                            new StackPanel { Spacing = 8, Children = { _list, add } },
                            new StackPanel { Spacing = 8, Children = { new TextBlock { Classes = { "title" }, Text = "Variables" }, new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = "Numbers the game remembers, from 0 to 255. The box is where each one starts." }, _variables, addVariable } },
                        },
                    },
                },
            },
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null) _editor.Changed -= Show;
        _editor = (DataContext as Studio)?.Events;
        if (_editor is not null) _editor.Changed += Show;
        Show();
    }

    private void Show()
    {
        if (_editor is null) return;
        _updating = true;
        _list.ItemsSource = _editor.SheetNames;
        _list.SelectedIndex = _editor.SheetIndex;
        _updating = false;
        string shape = string.Join('|', _editor.Variables);
        if (shape == _shape) return;
        _shape = shape;
        _variables.Children.Clear();
        foreach (var v in _editor.Variables) _variables.Children.Add(Row(_editor, v));
    }

    private static Grid Row(EventEditor editor, Variable v)
    {
        var name = new Avalonia.Controls.TextBox { Text = v.Name, MaxLength = 32 };
        AutomationProperties.SetName(name, "Variable name");
        // Renaming changes every event that uses it, so it waits until the name is finished.
        name.LostFocus += (_, _) => editor.RenameVariable(v.Name, name.Text ?? "");
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { editor.RenameVariable(v.Name, name.Text ?? ""); e.Handled = true; } };
        var start = new NumericIntUpDown { Value = v.Start, Minimum = 0, Maximum = 255, ShowButtonSpinner = false };
        AutomationProperties.SetName(start, $"{v.Name} starts at");
        start.LostFocus += (_, _) => { if (start.Value is { } n && n != v.Start) editor.SetStart(v.Name, (byte)n); };
        start.KeyDown += (_, e) => { if (e.Key == Key.Enter && start.Value is { } n && n != v.Start) editor.SetStart(v.Name, (byte)n); };
        var delete = new Button { Classes = { "icon", "quiet" }, Content = new Icon { Kind = "Delete" } };
        ToolTip.SetTip(delete, "Delete this variable");
        AutomationProperties.SetName(delete, $"Delete {v.Name}");
        delete.Click += async (_, _) => await editor.DeleteVariableAsync(v.Name);
        Grid.SetColumn(start, 1);
        Grid.SetColumn(delete, 2);
        return new Grid { ColumnDefinitions = new("*,56,Auto"), ColumnSpacing = 4, Children = { name, start, delete } };
    }
}

/// <summary>The event read back as sentences, so it can be checked at a glance.</summary>
public sealed class EventsReading : UserControl
{
    private readonly SelectableTextBlock _text = new() { Classes = { "body" }, TextWrapping = TextWrapping.Wrap };
    private EventEditor? _editor;

    public EventsReading() => Content = new ScrollViewer { Content = new Border { Padding = new(12), Child = _text } };

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null) _editor.Changed -= Show;
        _editor = (DataContext as Studio)?.Events;
        if (_editor is not null) _editor.Changed += Show;
        Show();
    }

    private void Show() => _text.Text = _editor is { HasSheet: true } ? _editor.Reading : "Your event will be read back here in plain words.";
}
