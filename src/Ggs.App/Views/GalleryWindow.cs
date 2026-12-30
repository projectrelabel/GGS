using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Ggs.App.Controls;
using Ursa.Controls;

namespace Ggs.App.Views;

/// <summary>Every control in every state, for checking the theme. Open it with: dotnet run --project src/Ggs.App -- --gallery</summary>
public sealed class GalleryWindow : Window
{
    private static readonly string[] States = ["Normal", "Hover", "Pressed", "Focus", "Disabled"];

    public GalleryWindow()
    {
        (Title, Width, Height) = ("GGS component gallery", 860, 2100);
        var page = new StackPanel { Spacing = 16, Margin = new(16) };
        var theme = new ToggleSwitch { Content = "Light theme", IsChecked = Application.Current!.ActualThemeVariant == ThemeVariant.Light };
        theme.IsCheckedChanged += (_, _) => Application.Current!.RequestedThemeVariant = theme.IsChecked == true ? ThemeVariant.Light : ThemeVariant.Dark;
        page.Children.Add(new DockPanel { Children = { theme, Text("Component gallery", "display") } });
        DockPanel.SetDock(theme, Avalonia.Controls.Dock.Right);
        Content = new ScrollViewer { Content = page };
        Fill(page);
        // Buttons clear their own pressed state while they load, so set it afterwards.
        Opened += (_, _) => { foreach (var (control, state) in _forced) ((IPseudoClasses)control.Classes).Set(state, true); };
    }

    private readonly List<(Control Control, string State)> _forced = [];

    private void Fill(StackPanel page)
    {
        var type = new StackPanel { Spacing = 4 };
        foreach (var (words, style) in new[] { ("Heading 18", "heading"), ("Panel title 14", "title"), ("Label 12, and numbers 0123456789", "number"),
                     ("Body 13. Use this for help and descriptions, which can run over more than one line in a narrow panel.", "body"),
                     ("Muted body text", "body muted"), ("code 0x3F #8FB4FF", "code"), ("ROM ready, 128 KB", "success"), ("6 of 8 sprites on a line", "warning"), ("The room has no way in", "error") })
            type.Children.Add(Text(words, style));
        page.Children.Add(Panel("Text", type));

        page.Children.Add(Panel("Buttons", StateGrid(
            ("Default", () => new Button { Content = "Align to grid" }),
            ("Primary", () => With(new Button { Content = "Play" }, "primary")),
            ("Outline", () => With(new Button { Content = "Game Gear" }, "outline")),
            ("Quiet", () => With(new Button { Content = "Cancel" }, "quiet")),
            ("Danger", () => With(new Button { Content = "Delete" }, "danger")),
            ("Icon", () => With(new Button { Content = new Icon { Kind = "Undo" } }, "icon quiet")),
            ("Link", () => With(new Button { Content = "Open full map" }, "link")),
            ("Toggle on", () => With(new ToggleButton { Content = "Hide reference", IsChecked = true }, "outline")),
            ("Tool", () => With(new RadioButton { Content = "Fill" }, "tool")),
            ("Tool, current", () => With(new RadioButton { Content = "Paint", IsChecked = true, GroupName = Guid.NewGuid().ToString() }, "tool")),
            ("Navigation", () => With(new RadioButton { Content = "Sprites" }, "nav")),
            ("Navigation, current", () => With(new RadioButton { Content = "Rooms", IsChecked = true, GroupName = Guid.NewGuid().ToString() }, "nav")))));

        page.Children.Add(Panel("Inputs", StateGrid(
            ("Text", () => new TextBox { Text = "Pump hall" }),
            ("Empty text", () => new TextBox { PlaceholderText = "Room name" }),
            ("Choice", () => new ComboBox { ItemsSource = new[] { "Game Gear", "Master System" }, SelectedIndex = 0 }),
            ("Number", () => new Ursa.Controls.NumericIntUpDown { Value = 12 }),
            ("Tick box", () => new CheckBox { Content = "Snap", IsChecked = true }),
            ("Tick box, off", () => new CheckBox { Content = "Snap" }),
            ("One of", () => new RadioButton { Content = "Over", IsChecked = true, GroupName = Guid.NewGuid().ToString() }),
            ("Switch", () => new ToggleSwitch { IsChecked = true }),
            ("Slider", () => new Slider { Value = 55, Maximum = 100 }))));

        var lists = new StackPanel { Spacing = 8 };
        var list = new ListBox { ItemsSource = new[] { "Objects", "Tiles", "Collision", "Reference image" }, SelectedIndex = 1 };
        lists.Children.Add(list);
        lists.Children.Add(new TabControl { ItemsSource = new[] { new TabItem { Header = "Problems", Content = Text("Tab content", "body") }, new TabItem { Header = "Build output" } } });
        page.Children.Add(Panel("Lists and tabs", lists));

        var status = new StackPanel { Spacing = 8 };
        foreach (var (value, style) in new[] { (47, ""), (75, "warning"), (100, "error") }) status.Children.Add(With(new ProgressBar { Value = value }, style));
        foreach (var (kind, words, style) in new[] { ("Check", "Saved", "success"), ("Warning", "Close to the limit", "warning"), ("Error", "Will not build", "error") })
            status.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { With(new Icon { Kind = kind }, style), Text(words, style) } });
        status.Children.Add(With(new Border { Child = Text("References should be your own work, or something you have permission to adapt.", "body") }, "note"));
        page.Children.Add(Panel("Status", status));

        var icons = new WrapPanel { ItemSpacing = 12, LineSpacing = 12 };
        foreach (string name in new[] { "Play", "Stop", "Paint", "Fill", "Erase", "Rectangle", "Select", "Collision", "Eye", "EyeOff", "Search", "Undo", "Redo", "Rooms", "Sprites", "Events", "Music", "Code", "Build", "Settings", "Lock", "Image", "Door", "Flag", "Delete", "Copy", "ZoomIn", "Palette", "Gamepad", "Help" })
            icons.Children.Add(new Icon { Kind = name });
        page.Children.Add(Panel("Icons", icons));

        page.Children.Add(Panel("Code editor", new TextEditor { Height = 74, ShowLineNumbers = true, Text = "void tide_update(void) {\n  if (tide_level > 0) tide_level--;\n}\n" }));
    }

    private static Border Panel(string title, Control content) => With(new Border { Padding = new(12), Child = new StackPanel { Spacing = 12, Children = { Text(title, "title"), content } } }, "panel");

    private Grid StateGrid(params (string Name, Func<Control> Make)[] rows)
    {
        var grid = new Grid { ColumnDefinitions = new("112,*,*,*,*,*"), RowSpacing = 8, ColumnSpacing = 8 };
        for (int i = 0; i <= rows.Length; i++) grid.RowDefinitions.Add(new(GridLength.Auto));
        for (int s = 0; s < States.Length; s++) Place(Text(States[s], "muted"), 0, s + 1);
        for (int r = 0; r < rows.Length; r++)
        {
            var name = Text(rows[r].Name, "muted");
            name.VerticalAlignment = VerticalAlignment.Center;
            Place(name, r + 1, 0);
            for (int s = 0; s < States.Length; s++)
            {
                var control = rows[r].Make();
                if (control is Button or ToggleButton) control.HorizontalAlignment = HorizontalAlignment.Left;
                control.IsEnabled = States[s] != "Disabled";
                string? state = States[s] switch { "Hover" => ":pointerover", "Pressed" => ":pressed", _ => null };
                if (state is not null) _forced.Add((control, state));
                if (States[s] == "Focus") Place(Focused(control), r + 1, s + 1);
                else Place(control, r + 1, s + 1);
            }
        }
        return grid;

        void Place(Control c, int row, int column) { Grid.SetRow(c, row); Grid.SetColumn(c, column); grid.Children.Add(c); }
    }

    private static TextBlock Text(string text, string classes) => With(new TextBlock { Text = text }, classes);
    private static T With<T>(T control, string classes) where T : StyledElement
    {
        control.Classes.AddRange(classes.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return control;
    }

    /// <summary>Draws the same outline as keyboard focus. Only one control can really hold the focus at a time.</summary>
    private static Panel Focused(Control control) => new()
    {
        HorizontalAlignment = control.HorizontalAlignment, VerticalAlignment = VerticalAlignment.Center,
        Children = { control, new Border { Theme = (ControlTheme)Application.Current!.FindResource("AdornerLayerBorder")!, IsHitTestVisible = false } },
    };
}
