using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Views;

/// <summary>One problem in plain words, with how to fix it. Clicking it goes to the cause.</summary>
public sealed class ProblemRow : UserControl
{
    /// <summary>What a click does, for a row that is not on the page of problems.</summary>
    public Action<Diagnostic>? Go { get; init; }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not Diagnostic problem) return;
        bool error = problem.Severity == Severity.Error;
        var words = new StackPanel { Spacing = 2, Children = { new TextBlock { Classes = { "body" }, Text = problem.Message, TextWrapping = TextWrapping.Wrap } } };
        if (problem.Fix is { } fix) words.Children.Add(new TextBlock { Classes = { "body", "muted" }, Text = fix, TextWrapping = TextWrapping.Wrap });
        string place = $"{problem.File}{(problem.Line is { } line ? $", line {line}" : "")}{(problem.File is null ? "" : "  ")}{problem.Code}";
        words.Children.Add(new TextBlock { Classes = { "code", "muted" }, Text = place, TextWrapping = TextWrapping.Wrap });
        var icon = new Icon { Kind = error ? "Error" : "Warning", Classes = { error ? "error" : "warning" }, Margin = new(0, 2, 12, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        DockPanel.SetDock(icon, Avalonia.Controls.Dock.Left);
        var button = new Button { Classes = { "row", "problem" }, Content = new DockPanel { Children = { icon, words } } };
        AutomationProperties.SetName(button, $"{(error ? "Error" : "Warning")}: {problem.Message}");
        button.Click += (_, _) => { if (Go is not null) Go(problem); else (this.FindAncestorOfType<CentreView>()?.DataContext as Studio)?.GoTo(problem); };
        Content = button;
    }
}
