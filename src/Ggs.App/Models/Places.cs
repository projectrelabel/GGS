using System.Collections.Immutable;
using Avalonia.Threading;
using Ggs.Core;

namespace Ggs.App.Models;

/// <summary>Something that can be open in the middle of the window.</summary>
/// <param name="Kind">What it is, in a word. It also tells a set of tiles from a sprite, and a sound from music.</param>
public sealed record Place(Section Section, string Kind, string Id);

/// <summary>Everything that can be opened, and the way the user came, so that they can go back.</summary>
public sealed class Places(Studio studio)
{
    private const int Longest = 100;
    private readonly List<Place> _back = [], _forward = [];
    private Place? _now;
    private bool _waiting;

    public Place Here => studio.Section switch
    {
        Section.Rooms => new(Section.Rooms, "Room", studio.Rooms.RoomId),
        Section.Sprites => studio.Art.IsTiles ? new(Section.Sprites, "Set of tiles", studio.Art.Id) : new(Section.Sprites, "Sprite", studio.Art.Id),
        Section.Events => new(Section.Events, "Event", studio.Events.SheetId ?? ""),
        Section.Music => new(Section.Music, studio.Music.IsSound ? "Sound" : "Music", studio.Music.Id),
        Section.Screens => new(Section.Screens, "Screen", studio.Screens.PlaceId),
        Section.Code => new(Section.Code, "Script", studio.Code.File?.Name ?? ""),
        _ => new(Section.Build, "Page", ""),
    };

    /// <summary>What can be opened in a section, in the order of its own list.</summary>
    public ImmutableArray<(Place Place, string Name)> In(Section section)
    {
        if (!studio.IsOpen) return [];
        var p = studio.Project;
        return section switch
        {
            Section.Rooms => [.. p.Rooms.Select(r => (new Place(section, "Room", r.Key), r.Value.Name))],
            Section.Sprites => [.. p.Sprites.Keys.Select(id => (new Place(section, "Sprite", id), id)), .. p.Tilesets.Keys.Select(id => (new Place(section, "Set of tiles", id), id))],
            Section.Events => [.. p.Events.Keys.Zip(studio.Events.SheetNames, (id, name) => (new Place(section, "Event", id), name))],
            Section.Music => [.. p.Songs.Select(s => (new Place(section, "Music", s.Key), s.Value.Name)), .. p.Sounds.Select(s => (new Place(section, "Sound", s.Key), s.Value.Name))],
            Section.Screens => [.. studio.Screens.Names.Select((name, i) => (new Place(section, "Screen", studio.Screens.PlaceIdOf(i)), name))],
            Section.Code => [.. studio.Code.Files.Select(f => (new Place(section, "Script", f.Name), f.Title))],
            _ => [],
        };
    }

    public void Open(Place place)
    {
        switch (place.Section)
        {
            case Section.Rooms: studio.Rooms.Open(place.Id); break;
            case Section.Sprites: studio.Art.Open(place.Id, place.Kind == "Set of tiles"); studio.Section = Section.Sprites; break;
            case Section.Events when place.Id.Length > 0: studio.Events.Open(place.Id); break;
            case Section.Music when place.Id.Length > 0: studio.Music.Open(place.Id, place.Kind == "Sound"); break;
            case Section.Screens: studio.Screens.Open(studio.Screens.IndexOfPlace(place.Id)); break;
            case Section.Code: studio.Code.Open(place.Id); break;
            default: studio.Section = place.Section; break;
        }
    }

    // ---- Folders

    public const int LongestFolder = 24;
    public string FolderOf(Place at) => !studio.IsOpen ? "" : at.Kind switch
    {
        "Sprite" => studio.Project.Sprites.GetValueOrDefault(at.Id)?.Folder,
        "Set of tiles" => studio.Project.Tilesets.GetValueOrDefault(at.Id)?.Folder,
        "Event" => studio.Project.Events.GetValueOrDefault(at.Id)?.Folder,
        "Music" => studio.Project.Songs.GetValueOrDefault(at.Id)?.Folder,
        "Sound" => studio.Project.Sounds.GetValueOrDefault(at.Id)?.Folder,
        _ => null,
    } ?? "";
    private IEnumerable<Place> Of(string kind) => Enum.GetValues<Section>().SelectMany(s => In(s)).Select(p => p.Place).Where(p => p.Kind == kind);
    public ImmutableArray<string> FoldersOf(string kind) => [.. Of(kind).Select(FolderOf).Where(f => f.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <param name="folder">Where it goes, or nothing to take it out of its folder.</param>
    public void PutIn(Place at, string folder) { if (FolderOf(at) != folder) studio.Edit(folder.Length > 0 ? "Put it in a folder" : "Take it out of the folder", p => Put(p, at, folder)); }
    public void RenameFolder(string kind, string from, string to)
    {
        if (from == to) return;
        Place[] held = [.. Of(kind).Where(p => FolderOf(p) == from)];
        studio.Edit(to.Length > 0 ? "Rename the folder" : "Take the folder away", p => held.Aggregate(p, (now, at) => Put(now, at, to)));
    }

    private static Project Put(Project p, Place at, string folder)
    {
        folder = folder.Trim();
        if (folder.Length > LongestFolder) folder = folder[..LongestFolder].Trim();
        return at.Kind switch
        {
            "Sprite" => p with { Sprites = p.Sprites.SetItem(at.Id, p.Sprites[at.Id] with { Folder = folder }) },
            "Set of tiles" => p with { Tilesets = p.Tilesets.SetItem(at.Id, p.Tilesets[at.Id] with { Folder = folder }) },
            "Event" => p with { Events = p.Events.SetItem(at.Id, p.Events[at.Id] with { Folder = folder }) },
            "Music" => p with { Songs = p.Songs.SetItem(at.Id, p.Songs[at.Id] with { Folder = folder }) },
            "Sound" => p with { Sounds = p.Sounds.SetItem(at.Id, p.Sounds[at.Id] with { Folder = folder }) },
            _ => p,
        };
    }

    // ---- Back and forward

    private bool Exists(Place place) => place.Section == Section.Build || In(place.Section) is var all && (all.IsEmpty ? place.Id.Length == 0 : all.Any(a => a.Place == place));
    public bool CanGoBack => studio.IsOpen && _back.Any(Exists);
    public bool CanGoForward => studio.IsOpen && _forward.Any(Exists);

    public void Clear()
    {
        _back.Clear();
        _forward.Clear();
        _now = null;
    }

    /// <summary>To be called whenever something else may be open. Opening a thing takes several steps, so it looks when they are over.</summary>
    public void Touch()
    {
        if (_waiting) return;
        _waiting = true;
        Dispatcher.UIThread.Post(() => { _waiting = false; Note(); }, DispatcherPriority.Input);
    }

    private void Note()
    {
        if (!studio.IsOpen || Here is var here && here == _now) return;
        // What was deleted or renamed is no place to go back to, and did not take the user anywhere.
        if (_now is { } before && Exists(before))
        {
            _back.Add(before);
            if (_back.Count > Longest) _back.RemoveAt(0);
            _forward.Clear();
        }
        _now = here;
        studio.Back.Refresh();
        studio.Forward.Refresh();
    }

    public void GoBack() => Go(_back, _forward);
    public void GoForward() => Go(_forward, _back);

    private void Go(List<Place> from, List<Place> to)
    {
        Note();
        int at = from.FindLastIndex(Exists);
        if (at < 0) return;
        var place = from[at];
        from.RemoveRange(at, from.Count - at);
        if (_now is not null) to.Add(_now);
        _now = place;
        Open(place);
        studio.Back.Refresh();
        studio.Forward.Refresh();
    }
}
