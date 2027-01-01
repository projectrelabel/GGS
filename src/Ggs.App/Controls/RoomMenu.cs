using Avalonia.Controls;
using Avalonia.Input;
using Ggs.App.Models;
using Ggs.Core;
using Ggs.Core.Editing;

namespace Ggs.App.Controls;

/// <summary>What the right mouse button offers in a room: everything about the thing, or the piece of floor, that was clicked.</summary>
internal static class RoomMenu
{
    /// <param name="pick">Takes the tile there as the brush.</param>
    public static MenuFlyout For(RoomEditor rooms, (int X, int Y) at, Action pick)
    {
        var menu = new MenuFlyout();
        var studio = rooms.Studio;
        var found = rooms.ThingAt(at.X, at.Y);

        MenuItem Item(string words, string icon, Action run, KeyGesture? key = null)
        {
            var item = new MenuItem { Header = words, Icon = new Icon { Kind = icon }, InputGesture = key };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
            return item;
        }
        void Line() { if (menu.Items.Count > 0 && menu.Items[^1] is not Separator) menu.Items.Add(new Separator()); }
        // The thing is chosen only when something is done with it, so that a look at the menu changes nothing.
        Action With(Action run) => () => { rooms.Choose(found); run(); };

        switch (found.Thing)
        {
            case Thing.Object:
                var placed = rooms.Room.Objects[found.Index];
                var kind = studio.Project.Objects.GetValueOrDefault(placed.Kind);
                Item($"Edit {placed.Name}", "Pencil", With(() => { }));
                Item("Make an event for it", "Events", With(rooms.MakeEvent));
                if (kind is { Moves: Movement.Path or Movement.Guard }) { if (placed.Path.Length < PlacedObject.MostStops) Item("Add a stop to its path", "Move", With(rooms.AddStop)); }
                else if (kind is not null)
                    Item(studio.Project.Rooms.Values.Sum(r => r.Objects.Count(o => o.Kind == placed.Kind)) > 1 ? $"Give every {kind.Name.ToLowerInvariant()} a path" : "Give it a path", "Move", With(() => rooms.KindMoves = (int)Movement.Path));
                if (kind is not null) Item($"Find where {kind.Name.ToLowerInvariant()} is used", "Search", () => _ = studio.ShowUsesAsync(Sought.Kind, placed.Kind));
                if (kind is not null) Item("Draw it", "Sprites", With(rooms.DrawKind));
                Item("Copy", "Copy", With(() => _ = rooms.CopyAsync()), new(Key.C, KeyModifiers.Control));
                break;
            case Thing.Player:
                Item("Edit the player", "Pencil", With(() => { }));
                Item("Draw the player", "Sprites", () => { studio.Section = Section.Sprites; studio.Art.Open(studio.Project.Settings.Player.Sprite, false); });
                break;
            case Thing.Exit:
                string to = rooms.Room.Exits[found.Index].To;
                Item("Edit the exit", "Pencil", With(() => { }));
                Item($"Go to {studio.Project.Rooms[to].Name}", "Exit", () => rooms.Open(to));
                break;
            case Thing.Area:
                Item($"Edit {rooms.Room.Triggers[found.Index].Name}", "Pencil", With(() => { }));
                Item("Make an event for it", "Events", With(rooms.MakeEvent));
                Item("Copy", "Copy", With(() => _ = rooms.CopyAsync()), new(Key.C, KeyModifiers.Control));
                break;
        }
        // People stand on areas, so the floor of one offers what any floor does.
        if (found.Thing is Thing.None or Thing.Area)
        {
            if (found.Thing == Thing.None && rooms.Selection is { } area && area.Contains(at.X, at.Y))
            {
                Item("Copy these tiles", "Copy", () => _ = rooms.CopyAsync(), new(Key.C, KeyModifiers.Control));
                if (rooms.CanKeepGroup) Item("Keep as a group", "Layers", () => rooms.KeepGroup());
                if (rooms.CanKeepWall) Item("Keep as a joining wall", "Grid", () => rooms.KeepGroup(joins: true));
                Item("Erase these tiles", "Erase", rooms.DeleteChosen);
            }
            Line();
            Item("Paste", "Copy", () => { rooms.Pointer = new(at.X, at.Y); _ = rooms.PasteAsync(); }, new(Key.V, KeyModifiers.Control));
            var add = new MenuItem { Header = "Put here", Icon = new Icon { Kind = "Plus" }, IsEnabled = studio.Project.Objects.Count > 0 };
            foreach (var (id, kind) in studio.Project.Objects)
            {
                var item = new MenuItem { Header = kind.Name, Icon = new SpritePicture { Studio = studio, Sprite = kind.Sprite, Width = 16, Height = 16 } };
                item.Click += (_, _) => rooms.AddObject(id, at.X, at.Y);
                add.Items.Add(item);
            }
            menu.Items.Add(add);
            Item("Start the player here", "Gamepad", () => studio.Edit("Move the player's start", p => ProjectEdit.SetPlayerStart(p, rooms.RoomId, at.X, at.Y)));
        }
        Line();
        Item("Play from here", "Flag", () => rooms.PlayFrom(at.X, at.Y));
        Item("Pick up this tile, or Alt+click it", "Pipette", pick);
        if (found.Thing is Thing.Object or Thing.Exit or Thing.Area)
        {
            Line();
            string name = found.Thing switch { Thing.Object => rooms.Room.Objects[found.Index].Name, Thing.Area => rooms.Room.Triggers[found.Index].Name, _ => "the exit" };
            var delete = Item($"Delete {name}", "Delete", With(rooms.DeleteChosen), new(Key.Delete));
            delete.Classes.Add("danger");
        }
        return menu;
    }
}
