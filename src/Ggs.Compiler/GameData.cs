using System.Collections.Immutable;
using System.Text;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>A project converted for one console: everything the generated C needs, before it is written as text.</summary>
public sealed record GameData(
    Target Target, Project Project, BankPlan Banks,
    IReadOnlyList<string> RoomIds, IReadOnlyList<string> TilesetIds,
    IReadOnlyDictionary<string, int> TilesetBytes, int PlayerTiles, ImmutableArray<int> PlayerFrames)
{
    public int BackgroundTiles => TilesetBytes.Count == 0 ? 0 : TilesetBytes.Values.Max() / HardwareProfile.BytesPerTile;

    public static GameData Convert(Project project, Target target)
    {
        var blocks = new List<DataBlock>();
        var roomIds = project.Rooms.Keys.ToList();
        // Only tilesets that a room uses are worth their space.
        var tilesetIds = project.Rooms.Values.Select(r => r.Tileset).Distinct().Order(StringComparer.Ordinal).ToList();
        var mapped = new Dictionary<string, Cell[]>();
        var sizes = new Dictionary<string, int>();

        foreach (string id in tilesetIds)
        {
            var pool = new TilePool(matchFlips: true);
            pool.Add([.. new byte[64]]); // tile 0 is blank: it fills the screen outside the room
            var used = project.Rooms.Values.Where(r => r.Tileset == id).SelectMany(r => r.Tiles).Select(c => c.Index).ToHashSet();
            var tiles = project.Tilesets[id].Tiles;
            mapped[id] = [.. tiles.Select((t, i) => used.Contains(i) ? pool.Add(t.Pixels) : default)];
            if (pool.Tiles.Count > HardwareProfile.BackgroundTiles)
                throw new ProjectException(new(Severity.Error, "GGS220",
                    $"Tileset \"{id}\" uses {pool.Tiles.Count} different tiles; at most {HardwareProfile.BackgroundTiles} fit beside the sprites.",
                    $"tiles/{id}.json", Fix: "Reuse tiles, or move some rooms to another tileset."));
            var bytes = pool.ToBytes();
            sizes[id] = bytes.Length;
            blocks.Add(new($"tiles_{C(id)}", $"Tileset \"{id}\"", bytes, [($"tiles_{C(id)}", "unsigned char", 0)]));
        }

        foreach (string id in roomIds)
        {
            var room = project.Rooms[id];
            var cells = mapped[room.Tileset];
            var bytes = new List<byte>();
            foreach (var cell in room.Tiles)
            {
                var tile = cells[cell.Index]; // may itself be a mirror image of an earlier tile
                ushort entry = TileConverter.MapEntry(new(tile.Index, tile.FlipX ^ cell.FlipX, tile.FlipY ^ cell.FlipY));
                bytes.Add((byte)entry);
                bytes.Add((byte)(entry >> 8));
            }
            int solidAt = bytes.Count;
            var set = project.Tilesets[room.Tileset];
            for (int y = 0; y < room.Height; y++)
                for (int x = 0; x < room.Width; x++) bytes.Add(room.IsSolid(x, y, set) ? (byte)1 : (byte)0);
            blocks.Add(new($"room_{C(id)}", $"Room \"{id}\"", [.. bytes],
                [($"map_{C(id)}", "unsigned int", 0), ($"solid_{C(id)}", "unsigned char", solidAt)]));
        }

        var (playerBytes, frames) = ConvertPlayer(project);
        blocks.Add(new("player", "Player sprite", playerBytes, [("ggs_player_tiles", "unsigned char", 0)]));
        return new(target, project, BankAllocator.Plan(blocks), roomIds, tilesetIds, sizes, playerBytes.Length / HardwareProfile.BytesPerTile, frames);
    }

    /// <summary>Two frames for each of down, up, left and right. Sprites cannot be mirrored by the hardware, so mirrored frames are stored.</summary>
    private static (byte[] Bytes, ImmutableArray<int> Frames) ConvertPlayer(Project project)
    {
        string id = project.Settings.Player.Sprite;
        var sprite = project.Sprites[id];
        var known = new Dictionary<Cell, int>();
        var bytes = new List<byte>();
        var frames = new List<int>();
        foreach (string name in Validator.PlayerAnimations)
            for (int i = 0; i < 2; i++)
            {
                var steps = sprite.Animations[name];
                var cell = steps[i % steps.Length];
                if (!known.TryGetValue(cell, out int index))
                {
                    known[cell] = index = known.Count;
                    var pixels = TileConverter.Flip(sprite.Frames[cell.Index], sprite.FrameWidth, cell.FlipX, cell.FlipY);
                    // Tall sprites use pairs of tiles, one above the other, so store column by column.
                    for (int column = 0; column < sprite.FrameWidth; column += 8)
                        for (int row = 0; row < sprite.FrameHeight; row += 8)
                        {
                            var tile = new byte[64];
                            for (int p = 0; p < 64; p++) tile[p] = pixels[(row + p / 8) * sprite.FrameWidth + column + p % 8];
                            bytes.AddRange(TileConverter.ToPlanar(tile));
                        }
                }
                frames.Add(index);
            }
        return ([.. bytes], [.. frames]);
    }

    /// <summary>Identifiers only hold a-z, 0-9 and hyphens, so this cannot make two names collide.</summary>
    public static string C(string id) => id.Replace('-', '_');
}

/// <summary>Writes the game data as C that a person can read.</summary>
public static class CodeGenerator
{
    private const string Banner = "/* Generated by GGS. Changes here are lost on the next build. */\n";

    public static SortedDictionary<string, string> Generate(GameData data)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["ggs_data.h"] = Header(data), ["ggs_data.c"] = Tables(data) };
        foreach (var (number, blocks) in data.Banks.Banks) files[$"ggs_bank{number}.c"] = Bank(number, blocks);
        return files;
    }

    private static string Header(GameData d)
    {
        var s = new StringBuilder(Banner);
        s.Append("#ifndef GGS_DATA_H\n#define GGS_DATA_H\n#include \"ggs_engine.h\"\n\n");
        for (int i = 0; i < d.RoomIds.Count; i++) s.Append($"#define ROOM_{GameData.C(d.RoomIds[i]).ToUpperInvariant()} {i}\n");
        var start = d.Project.Settings.Player;
        s.Append($"\n#define ggs_start_room ROOM_{GameData.C(start.Room).ToUpperInvariant()}\n#define ggs_start_x {start.X}\n#define ggs_start_y {start.Y}\n");
        s.Append($"#define ggs_player_bank {d.Banks.BankOf["player"]}\n#define ggs_player_tile_bytes {d.PlayerTiles * HardwareProfile.BytesPerTile}\n\n");
        s.Append("extern const ggs_room ggs_rooms[];\nextern const ggs_tileset ggs_tilesets[];\n");
        s.Append("extern const unsigned char ggs_player_tiles[];\nextern const unsigned char ggs_player_frames[8];\nextern const unsigned char ggs_player_palette[];\n\n#endif\n");
        return s.ToString();
    }

    private static string Tables(GameData d)
    {
        var s = new StringBuilder(Banner);
        s.Append("#include \"ggs_data.h\"\n\n");
        var settings = d.Project.Settings;
        s.Append($"const char ggs_meta_name[] = {Text(settings.Name)};\nconst char ggs_meta_author[] = {Text(settings.Author)};\n\n");
        var hw = HardwareProfile.For(d.Target);

        void PaletteTable(string name, IEnumerable<Rgb> colours) =>
            s.Append($"const unsigned char {name}[] = {{ {string.Join(", ", colours.SelectMany(c => hw.Encode(c)).Select(b => $"0x{b:X2}"))} }};\n");

        foreach (string id in d.TilesetIds)
        {
            PaletteTable($"palette_{GameData.C(id)}", d.Project.Palettes[d.Project.Tilesets[id].Palette].For(d.Target));
            s.Append($"extern const unsigned char tiles_{GameData.C(id)}[];\n");
        }
        // Sprites never show their entry 0, but the area outside the picture does, so match the first room.
        var backdrop = d.Project.Palettes[d.Project.Tilesets[d.Project.Rooms[settings.Player.Room].Tileset].Palette].For(d.Target)[0];
        var sprite = d.Project.Palettes[d.Project.Sprites[settings.Player.Sprite].Palette].For(d.Target);
        PaletteTable("ggs_player_palette", sprite.SetItem(0, backdrop));
        s.Append($"\n/* Two frames each: down, up, left, right. */\nconst unsigned char ggs_player_frames[8] = {{ {string.Join(", ", d.PlayerFrames)} }};\n");

        s.Append("\nconst ggs_tileset ggs_tilesets[] = {\n");
        foreach (string id in d.TilesetIds)
            s.Append($"  {{ {d.Banks.BankOf[$"tiles_{GameData.C(id)}"]}, tiles_{GameData.C(id)}, {d.TilesetBytes[id]}, palette_{GameData.C(id)} }}, /* {id} */\n");
        s.Append("};\n");

        foreach (string id in d.RoomIds)
        {
            string c = GameData.C(id);
            var room = d.Project.Rooms[id];
            s.Append($"\n/* Room \"{id}\" */\nextern const unsigned int map_{c}[];\nextern const unsigned char solid_{c}[];\n");
            if (room.Exits.IsEmpty) continue;
            s.Append($"static const ggs_exit exits_{c}[] = {{\n");
            foreach (var e in room.Exits) s.Append($"  {{ {e.X}, {e.Y}, {e.Width}, {e.Height}, ROOM_{GameData.C(e.To).ToUpperInvariant()}, {e.ToX}, {e.ToY} }},\n");
            s.Append("};\n");
        }
        s.Append("\nconst ggs_room ggs_rooms[] = {\n");
        foreach (string id in d.RoomIds)
        {
            string c = GameData.C(id);
            var room = d.Project.Rooms[id];
            s.Append($"  {{ {room.Width}, {room.Height}, {((List<string>)d.TilesetIds).IndexOf(room.Tileset)}, {d.Banks.BankOf[$"room_{c}"]}, map_{c}, solid_{c}, {room.Exits.Length}, {(room.Exits.IsEmpty ? "0" : $"exits_{c}")} }}, /* {id} */\n");
        }
        return s.Append("};\n").ToString();
    }

    private static string Bank(int number, IReadOnlyList<DataBlock> blocks)
    {
        var s = new StringBuilder(Banner);
        s.Append($"/* Bank {number}: {blocks.Sum(b => b.Bytes.Length):N0} of 16,384 bytes. */\n");
        foreach (var block in blocks)
        {
            s.Append($"\n/* {block.Comment} */\n");
            for (int i = 0; i < block.Symbols.Count; i++)
            {
                var (symbol, type, offset) = block.Symbols[i];
                int end = i + 1 < block.Symbols.Count ? block.Symbols[i + 1].Offset : block.Bytes.Length;
                s.Append($"const {type} {symbol}[] = {{");
                int unit = type == "unsigned int" ? 2 : 1;
                for (int at = offset, n = 0; at < end; at += unit, n++)
                    s.Append(n % 16 == 0 ? "\n  " : " ").Append(unit == 2 ? $"0x{block.Bytes[at + 1]:X2}{block.Bytes[at]:X2}," : $"0x{block.Bytes[at]:X2},");
                s.Append("\n};\n");
            }
        }
        return s.ToString();
    }

    /// <summary>A C string that is safe for any text: everything unusual becomes a three-digit octal escape of its UTF-8 bytes.</summary>
    internal static string Text(string text)
    {
        var s = new StringBuilder("\"");
        foreach (byte b in Encoding.UTF8.GetBytes(text))
            if (b is < 0x20 or > 0x7E or (byte)'"' or (byte)'\\' or (byte)'?') s.Append('\\').Append(System.Convert.ToString(b, 8).PadLeft(3, '0'));
            else s.Append((char)b);
        return s.Append('"').ToString();
    }
}
