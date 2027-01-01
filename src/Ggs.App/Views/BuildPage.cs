using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Compiler;
using Ggs.Core;

namespace Ggs.App.Views;

/// <summary>The head of the build page: whether the game is ready, and for each thing in its way one button that leads to it.</summary>
public sealed class BuildPage : UserControl
{
    private readonly Icon _icon = new() { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 2, 12, 0) };
    private readonly TextBlock _head = new() { Name = "ReadyHead", Classes = { "heading" }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _words = new() { Name = "ReadyWords", Classes = { "body" }, TextWrapping = TextWrapping.Wrap };
    private readonly Button _next = new() { Name = "ReadyNext", Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 8, 0, 0) };
    private readonly StackPanel _things = new() { Name = "ReadyThings", Spacing = 8 };
    private Studio? _studio;
    private Action? _do;

    public BuildPage()
    {
        DockPanel.SetDock(_icon, Avalonia.Controls.Dock.Left);
        _next.Click += (_, _) => _do?.Invoke();
        Content = new StackPanel
        {
            Spacing = 12,
            Children = { new DockPanel { Children = { _icon, new StackPanel { Spacing = 4, Children = { _head, _words, _next } } } }, _things },
        };
    }

    protected override void OnDataContextChanged(EventArgs e) { base.OnDataContextChanged(e); Listen(false); _studio = DataContext as Studio; if (this.IsAttachedToVisualTree()) Listen(true); }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Listen(false); Listen(true); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); Listen(false); }
    private void Listen(bool on)
    {
        if (_studio is null) return;
        _studio.PropertyChanged -= OnChanged;
        _studio.Speed.PropertyChanged -= OnChanged;
        if (!on) return;
        _studio.PropertyChanged += OnChanged;
        _studio.Speed.PropertyChanged += OnChanged;
        Show();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(Studio.Section) or nameof(Studio.Findings) or nameof(Studio.Problems) or nameof(Studio.BuildWorked) or nameof(Studio.IsBuilding) or nameof(Studio.Budget) or nameof(Studio.NeedsCompiler) or nameof(SpeedMeter.Lines) or nameof(SpeedMeter.Note)) Show();
    }

    private void Show()
    {
        if (_studio is not { IsOpen: true, IsBuild: true } s) return;
        // What the last build found is still true only if nothing has changed.
        var found = s.AllProblems.Concat(s.BuildWorked == true ? s.Problems.Where(p => p.Severity != Severity.Info) : []).Distinct().ToList();
        int stops = found.Count(p => p.Severity == Severity.Error);
        _things.Children.Clear();
        if (!s.NeedsCompiler) foreach (var problem in found) _things.Children.Add(Row(s, problem));
        if (stops == 0 && !s.NeedsCompiler)
        {
            foreach (var line in s.Budget.Where(l => l.Level == BudgetLevel.Over || l.Level == BudgetLevel.Close && l.Advice is not null))
                _things.Children.Add(Row(line.Level == BudgetLevel.Over, $"{line.Name}: {line.Text}", line.Advice, null, line.Room is { } room && s.Project.Rooms.TryGetValue(room, out var there) ? ($"Open {there.Name}", () => s.Rooms.Open(room))
                    : line.Name is "Background tiles" or "Sprite tiles" ? ("Open Sprites", () => s.Section = Section.Sprites) : null));
            if (!s.Speed.IsOld) foreach (var slow in s.Speed.Lines.Where(l => l.IsSlow && s.Project.Rooms.ContainsKey(l.Id)))
                _things.Children.Add(Row(false, $"{slow.Name} slows the game down", "Fewer enemies near each other help the most.", null, ($"Open {slow.Name}", () => s.Rooms.Open(slow.Id))));
        }
        int look = _things.Children.Count - stops;
        string also = look switch { <= 0 => "", 1 => " One thing below is worth a look.", _ => $" {look} things below are worth a look." };
        var export = ("Export the game", (Action)(() => s.Export.Execute()));
        (string icon, string state, _head.Text, _words.Text, (string Words, Action Run)? next) = s switch
        {
            { IsBuilding: true } => ("Build", "accent", "Building your game", "This takes a few seconds.", ((string, Action)?)null),
            { NeedsCompiler: true } => ("Download", "warning", "GGS needs a compiler", "SDCC is a free program that turns your game into a ROM. GGS can download the right version from sourceforge.net, about 60 MB, and keep it apart from anything else on this computer.", ("Download SDCC", () => _ = s.InstallCompilerAsync())),
            _ when stops > 0 => ("Error", "error", "Not ready yet", stops == 1 ? "One thing stops the game from building." : $"{stops} things stop the game from building. Start with the first.", null),
            { BuildWorked: true } => ("Check", "success", "Your game is ready", $"It builds without errors.{also}", export),
            { CannotMeasure: false, Budget.IsEmpty: true } => ("Info", "accent", "Checking your game", "This takes a moment.", null),
            _ => ("Check", "success", "Ready to build", $"{(s.Project.Scripts.IsEmpty ? "Nothing stops the game from building." : "Nothing was found that stops the game from building. Your C code is checked when you build.")}{also}", ("Build ROM", () => s.Build.Execute())),
        };
        _icon.Kind = icon;
        foreach (string one in (string[])["accent", "warning", "error", "success"]) _icon.Classes.Set(one, one == state);
        (_next.IsVisible, _next.Content, _do) = (next is not null, next?.Words, next?.Run);
    }

    private static Border Row(Studio s, Diagnostic problem) => Row(problem.Severity == Severity.Error, problem.Message, problem.Fix,
        $"{problem.File}{(problem.Line is { } line ? $", line {line}" : "")}{(problem.File is null ? "" : "  ")}{problem.Code}",
        problem.File is null ? null : ("Show me", () => s.GoTo(problem)));

    private static Border Row(bool error, string message, string? advice, string? place, (string Words, Action Run)? go)
    {
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Classes = { "body" }, Text = message, TextWrapping = TextWrapping.Wrap } } };
        if (advice is not null) words.Children.Add(new TextBlock { Classes = { "body", "muted" }, Text = advice, TextWrapping = TextWrapping.Wrap });
        if (place is not null) words.Children.Add(new TextBlock { Classes = { "code", "muted" }, Text = place, TextWrapping = TextWrapping.Wrap });
        var icon = new Icon { Kind = error ? "Error" : "Warning", Classes = { error ? "error" : "warning" }, Margin = new(0, 2, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        var row = new DockPanel { Children = { icon } };
        DockPanel.SetDock(icon, Avalonia.Controls.Dock.Left);
        if (go is var (say, run))
        {
            var button = new Button { Content = say, Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetHelpText(button, message);
            button.Click += (_, _) => run();
            DockPanel.SetDock(button, Avalonia.Controls.Dock.Right);
            row.Children.Add(button);
        }
        row.Children.Add(words);
        return new Border { Classes = { "note" }, Child = row };
    }
}
