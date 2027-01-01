using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ggs.App.Controls;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Views;

public sealed partial class WelcomeView : UserControl
{
    private const double Wide = 940;
    private const int MostRecent = 7;
    private bool? _wide;

    public WelcomeView()
    {
        InitializeComponent();
        Page.SizeChanged += (_, e) => Arrange(e.NewSize.Width);
    }

    /// <summary>The latest game beside the rest, or above them where there is no room.</summary>
    private void Arrange(double width)
    {
        bool wide = width >= Wide && Latest.IsVisible;
        if (_wide == wide) return;
        _wide = wide;
        Top.ColumnDefinitions = wide ? new("5*,24,8*") : new("*");
        Top.RowDefinitions = wide || !Latest.IsVisible ? new("Auto") : new("Auto,24,Auto");
        Grid.SetColumn(Beside, wide ? 2 : 0);
        Grid.SetRow(Beside, wide || !Latest.IsVisible ? 0 : 2);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not Studio studio) return;
        foreach (var list in new[] { RecentList, StarterList, ExampleList }) list.Children.Clear();

        var recent = studio.Settings.Recent.Where(f => File.Exists(Path.Combine(f, ProjectStore.ProjectFile))).Take(MostRecent).ToList();
        foreach (var (folder, first) in recent.Select((f, i) => (f, i == 0)))
        {
            var card = new GameCard(Path.GetFileName(folder), "", first ? 200 : 84) { Title = { FontSize = first ? 18 : 13 } };
            ToolTip.SetTip(card, folder);
            card.Click += async (_, _) => { if (await studio.OpenAsync(folder) is { } error) studio.Shell.Notify(error, isError: true); };
            if (first) { card.Classes.Add("current"); card.Say("Carry on"); Latest.Content = card; } else RecentList.Children.Add(card);
            Draw(card, () => ProjectStore.Load(folder).Project, p => $"{Ago(Changed(folder), DateTime.Now)}, {(p.Rooms.Count == 1 ? "1 room" : $"{p.Rooms.Count} rooms")}");
        }
        Latest.IsVisible = recent.Count > 0;
        RecentPanel.IsVisible = recent.Count > 1;
        _wide = null;
        Arrange(Page.Bounds.Width);

        foreach (var (starter, i) in Starter.All.Select((s, i) => (s, i)))
        {
            var card = new GameCard(starter.Name, starter.About, 84);
            card.Click += (_, _) => studio.Shell.ShowDialogAsync(new NewProjectDialog(studio) { StartIndex = i });
            StarterList.Children.Add(card);
            Draw(card, starter.Load);
        }
        Example("FairButton", "Clockwork Fair", "Uses everything GGS can do. You get your own copy to play and take apart.", Studio.Fair, studio.OpenFair);
        Example("AnnexButton", "Tidewick Annex", "A longer look at puzzles and scripts. You get your own copy of this one too.", Studio.Annex, studio.OpenAnnex);
    }

    private void Example(string name, string title, string about, string id, Command open)
    {
        var card = new GameCard(title, about, 84) { Name = name, Command = open };
        ExampleList.Children.Add(card);
        Draw(card, () => ProjectStore.Load(Studio.ExampleFolder(id)).Project);
    }

    /// <summary>Reads a game in the background, because the window should not wait for eight of them, and then shows its first room.</summary>
    private static async void Draw(GameCard card, Func<Project?> load, Func<Project, string>? about = null)
    {
        try
        {
            var (project, words) = await Task.Run(() => load() is { } p ? (p, about?.Invoke(p)) : (null, null));
            if (project is null) { card.Show("GGS cannot read this project. Open it to see why."); return; }
            card.Show(project, words);
        }
        // It may have been moved or deleted meanwhile. Opening it then says so.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException) { }
    }

    /// <summary>When anything of the project was last saved.</summary>
    private static DateTime Changed(string folder) =>
        new[] { "", "rooms", "events", "sprites", "tiles", "music", "scripts" }.Select(f => Path.Combine(folder, f)).Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*.*")).Select(File.GetLastWriteTime).DefaultIfEmpty().Max();

    internal static string Ago(DateTime then, DateTime now) => (now.Date - then.Date).Days switch
    {
        <= 0 => "Changed today", 1 => "Changed yesterday", < 7 and var d => $"Changed {d} days ago", < 14 => "Changed last week",
        _ => $"Changed {then.ToString(then.Year == now.Year ? "d MMMM" : "d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}",
    };
}

/// <summary>A game as a card: one of its rooms, its name, and a line about it.</summary>
public sealed class GameCard : Button
{
    protected override Type StyleKeyOverride => typeof(Button);
    private readonly RoomPicture _picture;
    private readonly TextBlock _about;
    private readonly Grid _words = new() { ColumnDefinitions = new("*,Auto"), Margin = new(12, 8, 12, 10) };
    public TextBlock Title { get; }

    public GameCard(string title, string about, double height)
    {
        Classes.Add("card");
        Padding = new(0);
        ClipToBounds = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        _picture = new() { MinHeight = height, Fills = true };
        Title = new() { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        _about = new() { Classes = { "muted" }, Text = about, TextWrapping = TextWrapping.Wrap };
        _words.Children.Add(new StackPanel { Spacing = 2, Children = { Title, _about } });
        // A card that is stretched gets a taller picture.
        VerticalContentAlignment = VerticalAlignment.Stretch;
        DockPanel.SetDock(_words, Avalonia.Controls.Dock.Bottom);
        Content = new DockPanel { Children = { _words, _picture } };
        Tell();
    }

    /// <summary>A word at the right that looks like a button. The whole card is one.</summary>
    public void Say(string words)
    {
        var word = new Border { Classes = { "word" }, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = words } };
        Grid.SetColumn(word, 1);
        _words.Children.Add(word);
    }

    public void Show(string about) { _about.Text = about; Tell(); }
    public void Show(Project project, string? about)
    {
        _picture.Show(project, project.Rooms[project.Settings.Player.Room], project.Settings.Targets[0]);
        if (about is null) return;
        (Title.Text, _about.Text) = (project.Settings.Name, about);
        Tell();
    }

    private void Tell() => AutomationProperties.SetName(this, _about.Text is { Length: > 0 } about ? $"{Title.Text}. {about}" : Title.Text ?? "");
}
