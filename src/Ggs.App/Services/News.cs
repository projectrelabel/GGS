using System.Collections.Immutable;

namespace Ggs.App.Services;

/// <summary>What each version brought, in a few words. Shown once after an update, and whenever the user asks.</summary>
/// <param name="Version">As in Directory.Build.props. A test checks that the newest entry is this version.</param>
public sealed record News(string Version, ImmutableArray<(string Title, string Text)> Changes)
{
    public static readonly ImmutableArray<News> All =
    [
        new("0.3.0",
        [
            ("Things that move", "Objects can wander, walk a path that you draw, or follow the player."),
            ("Health, keys and coins", "Under Objects, \"New kind of object\" has an enemy, a coin, a key, a locked door and a heart that work as soon as you place them. Counts show in the corners of the screen."),
            ("Title screen, game over and ending", "The new Screens section has all three ready to edit, with Continue for saved games."),
            ("Glass buttons", "In see-through themes, buttons are now glass with a gradient edge."),
        ]),
        new("0.2.0",
        [
            ("Themes", "Glass, Arcade, Paper and High contrast join Dark and Light, and you can make your own in Preferences."),
            ("Updates", "GGS finds new versions by itself and installs them when you close it."),
        ]),
    ];

    /// <summary>The versions that are new to someone who last used this one. Null is a version from before GGS kept count.</summary>
    public static ImmutableArray<News> Since(string? last) => Parse(last) is not { } seen ? [All[0]] : [.. All.Where(n => Parse(n.Version) > seen)];

    private static Version? Parse(string? version) => System.Version.TryParse(version?.Split('-', '+')[0], out var v) ? v : null;
}
