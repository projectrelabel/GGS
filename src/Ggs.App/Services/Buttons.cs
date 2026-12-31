using Avalonia.Input;
using Ggs.Emulation;

namespace Ggs.App.Services;

/// <summary>Which keys, and which buttons of a controller, are the console's. Saved with the preferences.</summary>
public sealed class Buttons
{
    /// <summary>In the order they are listed.</summary>
    public static readonly IReadOnlyList<(Keys Button, string Name, Key Usual)> All =
    [
        (Keys.Up, "Up", Key.Up), (Keys.Down, "Down", Key.Down), (Keys.Left, "Left", Key.Left), (Keys.Right, "Right", Key.Right),
        (Keys.One, "Button 1", Key.Z), (Keys.Two, "Button 2", Key.X), (Keys.Start, "Start or Pause", Key.Enter),
    ];
    /// <summary>The play window uses these itself.</summary>
    private static readonly Key[] Taken = [Key.Escape, Key.F2, Key.F3, Key.F7, Key.F8, Key.F9, Key.LWin, Key.RWin, Key.None];

    /// <summary>The keys that were changed, by the console's button.</summary>
    public Dictionary<Keys, Key> Keyboard { get; set; } = [];
    /// <summary>The controller's buttons that were chosen, by the console's button. One that is not here has its usual buttons.</summary>
    public Dictionary<Keys, string> Controller { get; set; } = [];

    public Key KeyFor(Keys button) => Keyboard.TryGetValue(button, out var key) ? key : All.First(b => b.Button == button).Usual;
    public Keys ButtonOf(Key key) => All.Where(b => KeyFor(b.Button) == key).Aggregate(Keys.None, (all, b) => all | b.Button);

    /// <summary>Gives a button another key. A button that had it gets the old key in return, so that none is ever without one.</summary>
    /// <returns>False if the play window needs that key itself.</returns>
    public bool Choose(Keys button, Key key)
    {
        if (Taken.Contains(key)) return false;
        var before = KeyFor(button);
        var other = ButtonOf(key);
        if (other == button) return true;
        if (other != Keys.None) Put(other, before);
        Put(button, key);
        return true;

        void Put(Keys b, Key k) { if (All.First(x => x.Button == b).Usual == k) Keyboard.Remove(b); else Keyboard[b] = k; }
    }

    /// <summary>Gives a button of the controller to one of the console's. It then no longer does what it did.</summary>
    public void Choose(Keys button, string pressed)
    {
        // A new list each time, because the thread that reads controllers may be going through the old one.
        Controller = Controller.Where(c => c.Value != pressed && c.Key != button).Append(new(button, pressed)).ToDictionary();
    }

    /// <summary>What is held, from the names of the controller's buttons that are down.</summary>
    /// <param name="usual">What a button does if nobody chose otherwise.</param>
    /// <param name="names">All of this controller's buttons. Choices made with another kind of controller do not count here.</param>
    public Keys Held(IEnumerable<string> down, Func<string, Keys> usual, IReadOnlyCollection<string> names)
    {
        var chosen = Controller.Where(c => names.Contains(c.Value)).ToList();
        var held = Keys.None;
        foreach (string name in down)
        {
            var mine = chosen.Where(c => c.Value == name).Aggregate(Keys.None, (all, c) => all | c.Key);
            // A button of the console that was given another no longer has its usual ones.
            held |= mine != Keys.None ? mine : usual(name) & ~chosen.Aggregate(Keys.None, (all, c) => all | c.Key);
        }
        return held;
    }

    public static string NameOf(Key key) => key switch
    {
        Key.Enter => "Enter", Key.Space => "Space", Key.Back => "Backspace", Key.OemComma => "Comma", Key.OemPeriod => "Full stop", Key.OemMinus => "Minus", Key.OemPlus => "Plus",
        Key.LeftShift => "Left Shift", Key.RightShift => "Right Shift", Key.LeftCtrl => "Left Ctrl", Key.RightCtrl => "Right Ctrl", Key.LeftAlt => "Left Alt", Key.RightAlt => "Right Alt",
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        >= Key.NumPad0 and <= Key.NumPad9 => "Number pad " + (int)(key - Key.NumPad0),
        _ => key.ToString(),
    };

    /// <summary>One line for under the picture.</summary>
    public string Line(string start)
    {
        bool arrows = All.Take(4).All(b => KeyFor(b.Button) == b.Usual);
        string move = arrows ? "Arrows move" : string.Join(", ", All.Take(4).Select(b => NameOf(KeyFor(b.Button)))) + " move";
        return $"{move}, {NameOf(KeyFor(Keys.One))} is 1, {NameOf(KeyFor(Keys.Two))} is 2, {NameOf(KeyFor(Keys.Start))} is {start}";
    }
}
