using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core;
using Ggs.Core.Editing;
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
    private readonly StackPanel _rules = new() { Classes = { "pieces" }, Spacing = 12 };
    private readonly StackPanel _problems = new() { Spacing = 8 };
    private readonly TextBlock _added = new() { Name = "AddedNote", Classes = { "body" }, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly List<Action> _updates = [];
    private readonly Avalonia.Controls.TextBox _name = new() { Name = "EventName", MaxLength = 40, Width = 220 };
    private readonly Avalonia.Controls.ComboBox _room = new() { Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Control _full, _empty;
    private readonly Button _paste = new() { Name = "PasteEvent", Content = "Paste event", Classes = { "quiet" } };
    private readonly Button _pasteRule = new() { Name = "PasteRule", Content = "Paste the rule", Classes = { "outline" } };
    private readonly Button _foldAll = new() { Name = "FoldRules", Classes = { "quiet" } };
    private EventEditor? _editor;
    private string _shape = "";
    private bool _updating;
    private (int Rule, int Action)? _moved;

    public EventsView()
    {
        AutomationProperties.SetName(_name, "Event name");
        AutomationProperties.SetName(_room, "Room");
        _name.TextChanged += (_, _) => { if (!_updating && _editor is not null) _editor.SheetName = _name.Text ?? ""; };
        _room.SelectionChanged += (_, _) => { if (!_updating && _editor is not null) _editor.RoomIndex = _room.SelectedIndex; };
        var delete = new Button { Content = "Delete event", Classes = { "danger" } };
        delete.Click += (_, _) => _editor?.Delete();
        var copy = new Button { Content = "Copy event", Classes = { "quiet" } };
        ToolTip.SetTip(copy, "Ctrl+C. Paste it with Ctrl+V, here or in Rooms.");
        copy.Click += async (_, _) => { if (_editor is not null) await _editor.CopySheetAsync(); };
        _paste.Click += async (_, _) => { if (_editor is not null) await _editor.PasteAsync(); };
        _pasteRule.Click += async (_, _) => { if (_editor is not null) await _editor.PasteAsync(); };
        var addRule = new Button { Content = "Add a rule", HorizontalAlignment = HorizontalAlignment.Left };
        addRule.Click += (_, _) => _editor?.AddRule();
        _foldAll.Click += (_, _) => _editor?.FoldAll(!_editor.AllFolded);
        var ends = new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { _foldAll, _paste, copy, delete } };
        var bar = new Border
        {
            Classes = { "bar" },
            Child = new SpreadPanel { Children = { new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { _name, new TextBlock { Text = "in", VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } }, _room } }, ends } },
        };
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Top);
        _full = new DockPanel { Children = { bar, new ScrollViewer { Content = new StackPanel { Margin = new(16), Spacing = 12, Children = { _added, _rules, new StackPanel { Orientation = Dir.Horizontal, Spacing = 8, Children = { addRule, _pasteRule } }, _problems } } } } };
        var first = new Button { Content = "Make an event", Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left };
        first.Click += (_, _) => _editor?.Add(_editor.Studio.Rooms.RoomId);
        _empty = new ScrollViewer { Content = new StackPanel
        {
            Margin = new(24), Spacing = 12, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                new TextBlock { Classes = { "heading" }, Text = "Make things happen" },
                new TextBlock { Classes = { "body" }, TextWrapping = TextWrapping.Wrap, Text = "An event says when something happens, what must be true, and what to do. For example: when the crate moves onto the plate, open the door." },
                new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { first, ReadyButton(() => _editor) } },
            },
        } };
        Content = new Panel { Children = { _full, _empty } };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null) { _editor.Changed -= Show; _editor.Pointed -= PointAt; }
        _editor = (DataContext as Studio)?.Events;
        if (_editor is not null) { _editor.Changed += Show; _editor.Pointed += PointAt; }
        Show();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible) Show();
    }

    /// <summary>Scrolls to a rule, and gives the focus to it.</summary>
    private void PointAt(int rule) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (rule >= _rules.Children.Count) return;
        UpdateLayout();
        _rules.Children[rule].BringIntoView();
        _rules.Children[rule].GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>().FirstOrDefault()?.Focus();
    }, Avalonia.Threading.DispatcherPriority.Background);

    /// <summary>A button that offers events which work as soon as they are added.</summary>
    internal static Button ReadyButton(Func<EventEditor?> editor)
    {
        var menu = new MenuFlyout();
        foreach (var ready in ReadyEvent.All)
        {
            var item = new MenuItem { Header = new StackPanel { Spacing = 2, Margin = new(0, 4), Children = { new TextBlock { Text = ready.Name }, new TextBlock { Text = ready.About, Classes = { "muted" } } } } };
            AutomationProperties.SetName(item, ready.Name);
            item.Click += (_, _) => editor()?.AddReady(ready);
            menu.Items.Add(item);
        }
        return new Button { Name = "ReadyMade", Content = "Ready-made event", Flyout = menu };
    }

    private void Show()
    {
        if (_editor is null || !IsVisible) return;
        _updating = true;
        try
        {
            (_added.IsVisible, _added.Text) = (_editor.ShowsAddedNote, _editor.AddedNote);
            (_full.IsVisible, _empty.IsVisible) = (_editor.HasSheet, _editor.HasNoSheet);
            (_paste.IsVisible, _pasteRule.IsVisible) = (_editor.Studio.Copied is EventSheet, _editor.HasRuleToPaste);
            if (_editor.Sheet is not { } sheet) { _shape = ""; return; }
            Set(_name, _editor.SheetName);
            _room.ItemsSource = _editor.RoomNames;
            _room.SelectedIndex = _editor.RoomIndex;
            (_foldAll.IsVisible, _foldAll.Content) = (sheet.Rules.Length > 1, _editor.AllFolded ? "Unfold all" : "Fold all");
            string shape = _editor.SheetId + (sheet.Room is null) + string.Join('|', sheet.Rules.Select(r => _editor.IsFolded(r) ? "-" : $"{r.When.Is};{string.Join(',', r.If.Select(p => p.Is))};{string.Join(',', r.Then.Select(p => p.Is))}"));
            if (shape != _shape)
            {
                _shape = shape;
                _updates.Clear();
                _rules.Children.Clear();
                for (int i = 0; i < sheet.Rules.Length; i++) _rules.Children.Add(_editor.IsFolded(sheet.Rules[i]) ? FoldedCard(_editor, i) : RuleCard(_editor, i, sheet.Rules[i]));
            }
            foreach (var update in _updates) update();
            if (_moved is var (at, action)) { _moved = null; FocusGrip(at, action); }
            _problems.Children.Clear();
            foreach (var p in _editor.Problems)
                _problems.Children.Add(new StackPanel { Orientation = Dir.Horizontal, Spacing = 8, Children = { new Icon { Kind = "Error", Classes = { "error" } }, new TextBlock { Classes = { "body" }, Text = p.Message + (p.Fix is null ? "" : " " + p.Fix), TextWrapping = TextWrapping.Wrap, MaxWidth = 640 } } });
        }
        finally { _updating = false; }
    }

    private static void Set(Avalonia.Controls.TextBox box, string text) { if (box.Text != text && !(box.IsKeyboardFocusWithin && string.IsNullOrEmpty(box.Text))) box.Text = text; }

    /// <summary>After a move with the keys, the handle keeps the focus, so that the next press moves it again.</summary>
    private void FocusGrip(int rule, int action) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (rule >= _rules.Children.Count) return;
        UpdateLayout();
        var grips = _rules.Children[rule].GetVisualDescendants().OfType<Grip>().ToList();
        if (action + 1 >= grips.Count) return;
        grips[action + 1].Focus(NavigationMethod.Directional);
        grips[action + 1].BringIntoView();
    }, Avalonia.Threading.DispatcherPriority.Background);

    private Grip RuleGrip(EventEditor editor, int rule) => new("this rule", rule, () => _rules.Children, to => { _moved = (to, -1); editor.MoveRule(rule, to); });

    /// <summary>A rule as one line that says what it does.</summary>
    private Border FoldedCard(EventEditor editor, int rule)
    {
        var words = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        _updates.Add(() => words.Text = editor.Read(editor.Sheet!.Rules[rule]).ReplaceLineEndings(" "));
        var open = new Button { Classes = { "quiet", "row", "place" }, Padding = new(4, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = words };
        ToolTip.SetTip(open, "Open this rule");
        open.Click += (_, _) => editor.Fold(rule, false);
        var right = new StackPanel { Orientation = Dir.Horizontal, Spacing = 2, Children = { RuleGrip(editor, rule), Small("ChevronRight", "Open this rule", () => editor.Fold(rule, false)) } };
        DockPanel.SetDock(right, Avalonia.Controls.Dock.Right);
        return new Border { Classes = { "note", "folded" }, Child = new DockPanel { Children = { right, open } } };
    }

    private Border RuleCard(EventEditor editor, int rule, EventRule r)
    {
        var body = new StackPanel { Spacing = 8 };
        var kinds = editor.KindsFor(PartRole.When).ToList();
        var when = new Avalonia.Controls.ComboBox { ItemsSource = kinds.Select(k => k.Label).ToList(), SelectedIndex = kinds.FindIndex(k => k.Id == r.When.Is), HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(when, "When");
        when.SelectionChanged += (_, _) => { if (!_updating && when.SelectedIndex >= 0) editor.ChooseWhen(rule, kinds[when.SelectedIndex]); };
        var delete = Small("Delete", "Delete this rule", () => editor.DeleteRule(rule));
        var parts = new StackPanel { Spacing = 8 };
        void Part(string role) => body.Children.Add(new Border { Classes = { "part", role }, Child = parts = new() { Spacing = 8 } });
        Part("when");
        parts.Children.Add(Line("When", new Grid { ColumnDefinitions = { new() { MaxWidth = 230 } }, Children = { when } }, [RuleGrip(editor, rule), Small("Copy", "Copy this rule", async () => await editor.CopyRuleAsync(rule)), delete, Small("ChevronDown", "Fold this rule to one line", () => editor.Fold(rule, true))]));
        if (EventCatalogue.Find(r.When.Is) is { Fields.Length: > 0 }) parts.Children.Add(PartLine("", rule, PartRole.When, 0, r.When, editor));
        if (!r.If.IsEmpty) Part("if");
        for (int i = 0; i < r.If.Length; i++) parts.Children.Add(PartLine(i == 0 ? "If" : "and", rule, PartRole.If, i, r.If[i], editor));
        Part("then");
        var actions = new StackPanel { Spacing = 8 };
        parts.Children.Add(actions);
        for (int i = 0; i < r.Then.Length; i++) actions.Children.Add(PartLine(i == 0 ? "Then" : "", rule, PartRole.Then, i, r.Then[i], editor, actions));
        parts.Children.Add(Line("", new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { Adder(editor, "Add an action", rule), Adder(editor, "Add a condition", rule, role: PartRole.If) } }, []));
        return new Border { Classes = { "note" }, Child = body };
    }

    private Button Adder(EventEditor editor, string text, int rule, int divider = -1, PartRole role = PartRole.Then)
    {
        var menu = new MenuFlyout();
        // What can be added changes while the answers of a question are typed.
        _updates.Add(() =>
        {
            var kinds = (role == PartRole.Then ? editor.ActionsFor(rule, divider) : editor.KindsFor(role)).ToList();
            if (menu.Items.OfType<MenuItem>().Select(i => i.Header as string).SequenceEqual(kinds.Select(k => k.Label))) return;
            menu.Items.Clear();
            foreach (var kind in kinds)
            {
                var item = new MenuItem { Header = kind.Label };
                item.Click += (_, _) => { if (role == PartRole.Then) editor.AddAction(rule, kind, divider); else editor.AddPart(rule, role, kind); };
                menu.Items.Add(item);
            }
        });
        return new Button { Content = text, Flyout = menu, Classes = { "outline" } };
    }

    private static DockPanel Line(string word, Control content, Control[] buttons)
    {
        var label = new TextBlock { Text = word, Width = 44, Classes = { "title", "word" }, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 6, 0, 0) };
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

    private DockPanel PartLine(string word, int rule, PartRole role, int index, EventPart part, EventEditor editor, StackPanel? actions = null)
    {
        var words = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        if (EventCatalogue.Find(part.Is) is { } kind)
        {
            // "set {variable} to {value}" becomes a word, a control, a word and a control.
            foreach (string piece in Pieces().Split(kind.Sentence.Replace("\"", "").Replace("[", "").Replace("]", "")).Where(s => s.Trim().Length > 0))
                words.Children.Add(piece[0] == '{' ? Field(kind.Fields.First(f => f.Name == piece.Trim('{', '}'))) : new TextBlock { Text = piece.Trim(), VerticalAlignment = VerticalAlignment.Center });
        }
        if (EventCatalogue.Find(part.Is) is { Fields.Length: 0 }) words.VerticalAlignment = VerticalAlignment.Center;
        if (EventEditor.HasPlace(part))
        {
            var pick = new Button { Classes = { "outline" }, Content = "Show in the room" };
            Mark.SetIcon(pick, "Target");
            ToolTip.SetTip(pick, "See the place in the room, and click another one if you like");
            pick.Click += (_, _) => editor.PickPlace(rule, role, index);
            words.Children.Add(pick);
        }
        if (EventCatalogue.IsDivider(part)) words.Children.Add(Adder(editor, "Add an action", rule, index));
        if (part.Is is "say" or "ask") words.AddHandler(GotFocusEvent, (_, _) => editor.Look(rule, index), handledEventsToo: true);
        if (EventCatalogue.Find(part.Is) is null) words.Children.Add(new TextBlock { Text = $"This version of GGS does not know \"{part.Is}\".", Classes = { "error" } });
        Control[] buttons = role == PartRole.When ? []
            : [.. actions is not null ? new Control[] { new Grip("this action", index, () => actions.Children, to => { _moved = (rule, to); editor.MovePart(rule, role, index, to - index); }) } : [],
               Small("Delete", "Remove this line", () => editor.RemovePart(rule, role, index))];
        if (role == PartRole.Then && EventEditor.IsInBranch(editor.Sheet!.Rules[rule].Then, index)) words.Margin = new(24, 0, 0, 0);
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
            else if (f.Type == FieldType.Text && f.Most <= Dialogue.LongestAnswer)
            {
                var box = new Avalonia.Controls.TextBox { MaxLength = f.Most, Width = 112, PlaceholderText = f.Optional ? "no more" : "" };
                box.TextChanged += (_, _) => Store(box.Text ?? "");
                _updates.Add(() => { if ((box.Text ?? "") != Value()) box.Text = Value(); });
                made = box;
            }
            else if (f.Type == FieldType.Text)
            {
                var box = new Avalonia.Controls.TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = f.Most, MinWidth = 180, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
                box.TextChanged += (_, _) => Store((box.Text ?? "").Replace("\r", ""));
                _updates.Add(() => { if (box.Text != Value()) box.Text = Value(); });
                made = box;
            }
            else
            {
                Kept labels = default;
                var box = new Avalonia.Controls.ComboBox { MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Left, PlaceholderText = "Choose" };
                box.SelectionChanged += (_, _) => { if (!_updating && box.SelectedIndex >= 0) Store(editor.ChoicesAt(f.Type, rule, index)[box.SelectedIndex].Value); };
                _updates.Add(() =>
                {
                    var choices = editor.ChoicesAt(f.Type, rule, index);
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

/// <summary>The list of events, and the variables and people they share.</summary>
public sealed class EventsSide : UserControl
{
    private readonly StackPanel _variables = new() { Classes = { "pieces" }, Spacing = 8 };
    private readonly PlaceList _list = new() { Name = "EventList", Section = Section.Events, Kind = "Event", Title = "Events" };
    private EventEditor? _editor;
    private string _shape = "", _peopleShape = "";
    private readonly StackPanel _people = new() { Name = "People", Classes = { "pieces" }, Spacing = 8 };
    private readonly Button _addPerson = new() { Content = "Add a person", HorizontalAlignment = HorizontalAlignment.Stretch };

    public EventsSide()
    {
        var add = new Button { Content = "New event", HorizontalAlignment = HorizontalAlignment.Stretch };
        add.Click += (_, _) => _editor?.Add(_editor.Studio.Rooms.RoomId);
        var ready = EventsView.ReadyButton(() => _editor);
        ready.HorizontalAlignment = HorizontalAlignment.Stretch;
        var addVariable = new Button { Content = "Add a variable", HorizontalAlignment = HorizontalAlignment.Stretch };
        addVariable.Click += (_, _) => _editor?.AddVariable();
        _addPerson.Click += (_, _) => _editor?.AddPerson();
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
                    Margin = new(0, 0, -12, 0),
                    Content = new StackPanel
                    {
                        Margin = new(0, 0, 12, 0), // room for the scroll bar
                        Spacing = 16,
                        Children =
                        {
                            new StackPanel { Spacing = 8, Children = { _list, add, ready } },
                            new Fold { Header = "People who speak", Key = "events-people", Content = new StackPanel { Spacing = 8, Children = { new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = "A name over the words, and if you like a picture beside them and a sound while they appear." }, _people, _addPerson } } },
                            new Fold { Header = "Variables", Key = "events-variables", Content = new StackPanel { Spacing = 8, Children = { new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = "Numbers the game remembers, from 0 to 255. The box is where each one starts." }, _variables, addVariable } } },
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
        ShowPeople();
        string shape = string.Join('|', _editor.Variables);
        if (shape == _shape) return;
        _shape = shape;
        _variables.Children.Clear();
        foreach (var v in _editor.Variables) _variables.Children.Add(Row(_editor, v));
    }

    private void ShowPeople()
    {
        _addPerson.IsEnabled = _editor!.CanAddPerson;
        var sounds = _editor.Choices(FieldType.Sound);
        string shape = string.Join('|', _editor.People) + "/" + string.Join('|', _editor.Portraits) + "/" + string.Join('|', sounds);
        if (shape == _peopleShape) return;
        _peopleShape = shape;
        _people.Children.Clear();
        foreach (var (id, person) in _editor.People) _people.Children.Add(Person(_editor, id, person, sounds));
    }

    private static Border Person(EventEditor editor, string id, Speaker person, IReadOnlyList<(string Value, string Label)> sounds)
    {
        var name = new Avalonia.Controls.TextBox { Text = person.Name, MaxLength = Speaker.LongestName };
        AutomationProperties.SetName(name, "Name of the person");
        name.LostFocus += (_, _) => editor.RenamePerson(id, name.Text ?? "");
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { editor.RenamePerson(id, name.Text ?? ""); e.Handled = true; } };
        var delete = new Button { Classes = { "icon", "quiet" }, Content = new Icon { Kind = "Delete" } };
        ToolTip.SetTip(delete, "Delete this person. Their words stay.");
        AutomationProperties.SetName(delete, $"Delete {person.Name}");
        delete.Click += (_, _) => editor.DeletePerson(id);
        Grid.SetColumn(delete, 1);
        var looks = editor.Portraits;
        return new()
        {
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4, Children = { name, delete } },
                    Choice("Picture", "No picture", looks, looks.ToList().IndexOf(person.Sprite ?? ""), i => editor.ChangePerson(id, s => s with { Sprite = i < 0 ? null : looks[i] })),
                    Choice("Voice", "No voice", [.. sounds.Select(s => s.Label)], sounds.ToList().FindIndex(s => s.Value == person.Voice), i => editor.ChangePerson(id, s => s with { Voice = i < 0 ? null : sounds[i].Value })),
                },
            },
        };

        Grid Choice(string label, string none, IReadOnlyList<string> all, int now, Action<int> choose)
        {
            var box = new Avalonia.Controls.ComboBox { ItemsSource = new[] { none }.Concat(all).ToList(), SelectedIndex = now + 1, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(box, $"{label} of {person.Name}");
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) choose(box.SelectedIndex - 1); };
            Grid.SetColumn(box, 1);
            return new() { ColumnDefinitions = new("56,*"), ColumnSpacing = 4, Children = { new TextBlock { Text = label, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center }, box } };
        }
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
        var find = new Button { Classes = { "icon", "quiet" }, Content = new Icon { Kind = "Search" } };
        ToolTip.SetTip(find, "Where is it used?");
        AutomationProperties.SetName(find, $"Where {v.Name} is used");
        find.Click += async (_, _) => await editor.Studio.ShowUsesAsync(Sought.Variable, v.Name);
        Grid.SetColumn(start, 1);
        Grid.SetColumn(find, 2);
        Grid.SetColumn(delete, 3);
        return new Grid { ColumnDefinitions = new("*,48,Auto,Auto"), ColumnSpacing = 2, Children = { name, start, find, delete } };
    }
}

/// <summary>A picture of the words being written, and the event read back as sentences, so it can be checked at a glance.</summary>
public sealed class EventsReading : UserControl
{
    private readonly SelectableTextBlock _text = new() { Classes = { "body" }, TextWrapping = TextWrapping.Wrap };
    private EventEditor? _editor;

    public EventsReading() => Content = new ScrollViewer { Content = new Border { Padding = new(12), Child = new StackPanel { Spacing = 12, Children = { new TalkPreview(), _text } } } };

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
