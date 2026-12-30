using System.Text.Json;
using Ggs.Compiler;
using Ggs.Core;

namespace Ggs.App.Services;

public enum LookChoice { Dark, Light, System }

/// <summary>The user's preferences for the app itself. Nothing here belongs to a project.</summary>
public sealed class AppSettings
{
    public LookChoice Theme { get; set; } = LookChoice.Dark;
    public bool Comfortable { get; set; }
    public bool ReduceMotion { get; set; }
    /// <summary>Per cent, 100 to 200.</summary>
    public int Scale { get; set; } = 100;
    public bool ReferenceNoteSeen { get; set; }
    public List<string> Recent { get; set; } = [];
    public string? Layout { get; set; }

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
                return found;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { } // start with defaults
        return new();
    }

    public void Save()
    {
        try { ProjectStore.WriteAtomic(FilePath, JsonSerializer.SerializeToUtf8Bytes(this, Json)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // preferences are not worth interrupting work for
    }

    public void Remember(string folder)
    {
        Recent.RemoveAll(r => r == folder);
        Recent.Insert(0, folder);
        if (Recent.Count > 8) Recent.RemoveRange(8, Recent.Count - 8);
        Save();
    }
}
