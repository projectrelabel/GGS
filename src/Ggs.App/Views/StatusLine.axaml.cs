using Avalonia.Controls;
using Ggs.App.Models;

namespace Ggs.App.Views;

public sealed partial class StatusLine : UserControl
{
    public StatusLine()
    {
        InitializeComponent();
        var list = new StackPanel { Spacing = 4, Width = 360 };
        var flyout = new Flyout { Placement = PlacementMode.TopEdgeAlignedLeft, Content = new ScrollViewer { MaxHeight = 360, Content = list } };
        flyout.Opening += (_, _) =>
        {
            list.Children.Clear();
            if (DataContext is Studio studio) foreach (var problem in studio.ProblemsHere) list.Children.Add(new ProblemRow { Go = p => { flyout.Hide(); studio.GoTo(p); }, DataContext = problem });
        };
        Here.Flyout = flyout;
    }
}
