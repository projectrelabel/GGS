using System.Text.Json;
using Ggs.App.Theme;
using Ggs.Compiler;
using Ggs.Core;

namespace Ggs.App.Services;

/// <summary>Saved as a number, so new ones go at the end.</summary>
public enum LookChoice { Dark, Light, System, Glass, Arcade, Paper, Contrast, Own }

/// <summary>The user's preferences for the app itself. Nothing here belongs to a project.</summary>
public sealed class AppSettings
{
    public LookChoice Theme { get; set; } = LookChoice.Dark;
    public OwnColours Own { get; set; } = new();
    public bool Comfortable { get; set; }
    public bool ReduceMotion { get; set; }
    /// <summary>Leave the top of each window to Windows, instead of drawing it in the theme.</summary>
    public bool WindowsTitleBar { get; set; }
    /// <summary>Per cent, 100 to 200.</summary>
    public int Scale { get; set; } = 100;
    /// <summary>Look for a newer GGS at the start, and fetch it.</summary>
    public bool AutoUpdate { get; set; } = true;
    /// <summary>The version that last ran here, or null for one from before this was kept.</summary>
    public string? LastVersion { get; set; }
    /// <summary>There were no settings yet, so nothing can be news.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsFirstRun { get; init; }
    /// <summary>Show the picture before this one, faintly, while drawing.</summary>
    public bool SeePrevious { get; set; }
    /// <summary>Choose colours with a slider for each part, instead of from a grid of them all.</summary>
    public bool ColourSliders { get; set; }
    /// <summary>The section bar shows only its icons.</summary>
    public bool SmallBar { get; set; }
    public bool ReferenceNoteSeen { get; set; }
    /// <summary>Save by itself, a moment after each change.</summary>
    public bool AutoSave { get; set; }
    public Buttons Buttons { get; set; } = new();
    /// <summary>How far the lesson is in each project that has one, by folder.</summary>
    public Dictionary<string, int> Lessons { get; set; } = [];
    public List<string> Recent { get; set; } = [];
    public string? Layout { get; set; }
    /// <summary>Sections of the side panels that are folded away.</summary>
    public SortedSet<string> Folded { get; set; } = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static string FilePath => Path.Combine(Toolchain.DataFolder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(FilePath), Json) is { } found)
            {
                found.Scale = Math.Clamp(found.Scale, 100, 200);
                found.Recent ??= [];
                found.Lessons ??= [];
                found.Own ??= new();
                found.Buttons ??= new();
                found.Buttons.Keyboard ??= [];
                found.Buttons.Controller ??= [];
                found.Folded ??= new(StringComparer.Ordinal);
                if (!Enum.IsDefined(found.Theme)) found.Theme = LookChoice.Dark;
                return found;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { } // start with defaults
        return new() { IsFirstRun = !File.Exists(FilePath) };
    }

    public void Save()
    {
        try { ProjectStore.WriteAtomic(FilePath, JsonSerializer.SerializeToUtf8Bytes(this, Json)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // preferences are not worth interrupting work for
    }

    /// <summary>Whether a section is folded away: as the user left it, or else as it starts. One that was opened by hand is kept with a plus.</summary>
    public bool IsFolded(string key, bool starts) => Folded.Contains(key) || starts && !Folded.Contains("+" + key);

    public void KeepFold(string key, bool folded, bool starts = false)
    {
        bool changed = Folded.Remove(key) | Folded.Remove("+" + key);
        if (folded != starts) changed |= Folded.Add(folded ? key : "+" + key);
        if (changed) Save();
    }

    public void Remember(string folder)
    {
        Recent.RemoveAll(r => r == folder);
        Recent.Insert(0, folder);
        if (Recent.Count > 8) Recent.RemoveRange(8, Recent.Count - 8);
        Save();
    }
}
