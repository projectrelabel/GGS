using System.Globalization;
using System.Text;
using Ggs.Core;

namespace Ggs.Compiler;

/// <summary>Writes finished ROMs with a report about each and a list of things to check on a real console.</summary>
public static class GameExport
{
    /// <summary>The game's name as a file name that any computer or flash cartridge can read.</summary>
    public static string FileName(ProjectSettings settings)
    {
        var name = new StringBuilder();
        foreach (char c in settings.Name.ToLowerInvariant())
            if (char.IsAsciiLetterOrDigit(c)) name.Append(c);
            else if (name.Length > 0 && name[^1] != '-') name.Append('-');
        string made = name.ToString().Trim('-');
        return made.Length == 0 ? "game" : made;
    }

    /// <returns>The files written, ROMs first.</returns>
    public static IReadOnlyList<string> Write(Project project, IReadOnlyList<BuildResult> builds, string folder)
    {
        builds = [.. builds.OrderBy(b => b.Target)];
        string name = FileName(project.Settings);
        var files = new List<string>();
        void Put(string file, byte[] bytes) { string path = Path.Combine(folder, file); ProjectStore.WriteAtomic(path, bytes); files.Add(path); }
        foreach (var b in builds) Put(name + HardwareProfile.For(b.Target).Extension, b.Rom!);
        Put(name + "-report.md", Encoding.UTF8.GetBytes(Report(project, builds)));
        Put(name + "-hardware-checklist.md", Encoding.UTF8.GetBytes(Checklist(project, builds)));
        return files;
    }

    public static string Report(Project project, IReadOnlyList<BuildResult> builds)
    {
        var (s, g) = (new StringBuilder(), project.Settings);
        s.Append($"# {g.Name}: cartridge build report\n\n");
        s.Append($"Version {g.Version}, {g.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}{(g.Author.Length > 0 ? $", by {g.Author}" : "")}. Built with GGS and SDCC {Toolchain.SdccVersion}.\n");
        foreach (var b in builds)
        {
            var (r, hw) = (b.Report!, HardwareProfile.For(b.Target));
            s.Append($"\n## {hw.DisplayName}\n\n| | |\n|---|---|\n");
            void Row(string what, string value) => s.Append($"| {what} | {value} |\n");
            Row("File", $"`{FileName(g)}{hw.Extension}`");
            Row("ROM size", $"{r.RomSize / 1024} KB ({r.RomSize:N0} bytes), padded with 0xFF");
            Row("Mapper", r.Mapper);
            Row("Save type", r.SaveType);
            Row("Header", "`TMR SEGA` at 0x7FF0");
            Row("Checksum", $"0x{r.Checksum:X4}");
            Row("SHA-256", $"`{r.Sha256}`");
            Row("Code", $"{r.CodeUsed:N0} of {r.CodeLimit:N0} bytes");
            foreach (var (bank, used) in r.DataBanks) Row($"Data bank {bank}", $"{used:N0} of {HardwareProfile.BankSize:N0} bytes");
            Row("Work RAM", $"{r.RamUsed:N0} of {HardwareProfile.UsableRam:N0} bytes, plus the stack");
            Row("Tiles", $"{r.BackgroundTiles} of {HardwareProfile.BackgroundTiles} background, {r.SpriteTiles} of {HardwareProfile.SpriteTiles} sprite");
            if (b.Target == Target.MasterSystem) Row("Speed", "Designed for 60 Hz. About 17% slower on 50 Hz consoles");
        }
        s.Append("\nThis ROM has been run in an emulator only. Nothing here is a promise about real consoles; the hardware checklist is for finding that out.\n");
        return s.ToString();
    }

    public static string Checklist(Project project, IReadOnlyList<BuildResult> builds)
    {
        var (s, g) = (new StringBuilder(), project.Settings);
        void Do(string what) => s.Append($"- [ ] {what}\n");
        s.Append($"# {g.Name}: things to check on a real console\n\nGGS cannot do these for you. Write down the console's model, the cartridge you used and what you saw.\n\n## Before you start\n\n");
        Do($"The cartridge takes ROMs of {builds.Max(b => b.Report!.RomSize) / 1024} KB with the Sega mapper.");
        if (project.Saves) Do("The cartridge has 8 KB of save memory that is kept while the power is off, and it is turned on for this game.");
        foreach (var b in builds) Do($"The file on the {HardwareProfile.For(b.Target).DisplayName} cartridge has the SHA-256 `{b.Report!.Sha256}`.");
        foreach (var b in builds)
        {
            bool gear = b.Target == Target.GameGear;
            s.Append($"\n## {HardwareProfile.For(b.Target).DisplayName}\n\n");
            Do(gear ? "It starts from power on, ten times out of ten." : "It starts from power on, ten times out of ten, on a console with a BIOS that checks the header if you have one.");
            Do("The first room appears without rubbish on the screen, and nothing flickers while the player stands still.");
            Do("Up, down, left, right and both buttons work. Hold two directions at once: the player keeps moving.");
            Do(gear ? "Start pauses the game and continues it." : "The Pause button on the console pauses the game and continues it.");
            Do("Walk through every exit. Each room appears whole, with nothing left over from the last one.");
            if (project.Rooms.Values.Any(r => r.Width * 8 > HardwareProfile.For(b.Target).ViewWidth || r.Height * 8 > HardwareProfile.For(b.Target).ViewHeight)) Do("Walk to every edge of the largest room. It scrolls smoothly, with no wrong tiles at the edges.");
            if (!project.Songs.IsEmpty) Do("Music plays at the right speed, does not stumble when a room changes, and stops while the game is paused.");
            if (!project.Sounds.IsEmpty) Do("Sound effects are heard over the music, and the music comes back after each.");
            if (project.Saves)
            {
                Do("Save, switch off, wait a minute, switch on: the saved game is there.");
                Do("Switch off in the middle of saving a few times. The game before it, or the new one, is there afterwards, never a broken one.");
            }
            if (gear) Do("Colours can be told apart on the console's own screen, not only on a modern replacement.");
            else { Do("Nothing that matters is hidden at the edges of a television."); Do("On a 50 Hz console: it runs, about 17% slower."); }
            Do("Leave it running for half an hour. It still answers.");
        }
        return s.ToString();
    }
}
