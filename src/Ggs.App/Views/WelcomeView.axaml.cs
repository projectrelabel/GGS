using Avalonia.Controls;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Views;

public sealed partial class WelcomeView : UserControl
{
    public WelcomeView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not Studio studio) return;
        RecentList.Children.Clear();
        foreach (string folder in studio.Settings.Recent.Where(f => File.Exists(Path.Combine(f, ProjectStore.ProjectFile))))
        {
            var button = new Button { Classes = { "row", "quiet" }, Content = new TextBlock { Text = folder, TextTrimming = Avalonia.Media.TextTrimming.PathSegmentEllipsis } };
            button.Click += async (_, _) => { if (await studio.OpenAsync(folder) is { } error) studio.Shell.Notify(error, isError: true); };
            RecentList.Children.Add(button);
        }
        RecentPanel.IsVisible = RecentList.Children.Count > 0;
    }
}
