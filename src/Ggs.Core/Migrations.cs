using System.Text.Json.Nodes;

namespace Ggs.Core;

/// <summary>Upgrades project files one format number at a time.</summary>
public sealed class Migrator
{
    public const int CurrentFormat = 2;
    // Format 2 added movement, touch, health, on-screen counts and screens. Nothing that was there before changed.
    public static readonly Migrator Default = new(CurrentFormat, new Dictionary<(string, int), Action<JsonObject>>());

    private readonly int _current;
    private readonly IReadOnlyDictionary<(string Kind, int From), Action<JsonObject>> _steps;

    /// <param name="steps">Keyed by file kind and the format it upgrades from. A missing step means that kind did not change.</param>
    public Migrator(int current, IReadOnlyDictionary<(string Kind, int From), Action<JsonObject>> steps) =>
        (_current, _steps) = (current, steps);

    /// <returns>True if the document was changed.</returns>
    public bool Migrate(string kind, JsonObject document, string file)
    {
        if (document["format"] is not JsonValue value || !value.TryGetValue(out int format) || format < 1)
            throw new ProjectException(new(Severity.Error, "GGS010", "The file has no valid \"format\" number.", file));
        if (format > _current)
            throw new ProjectException(new(Severity.Error, "GGS011",
                $"This file uses format {format}, but this version of GGS only knows up to {_current}.", file, Fix: "Update GGS to open it."));
        if (format == _current) return false;
        for (; format < _current; format++)
            if (_steps.TryGetValue((kind, format), out var step)) step(document);
        document["format"] = _current;
        return true;
    }
}
