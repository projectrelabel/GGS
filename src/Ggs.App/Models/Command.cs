using System.Windows.Input;
using Avalonia.Input;

namespace Ggs.App.Models;

/// <summary>One thing the user can do. Buttons, keys and search all use the same object.</summary>
public sealed class Command(string title, string icon, Func<Task> run, Func<bool>? can = null, KeyGesture? key = null) : ICommand
{
    public Command(string title, string icon, Action run, Func<bool>? can = null, KeyGesture? key = null)
        : this(title, icon, () => { run(); return Task.CompletedTask; }, can, key) { }

    public string Title => title;
    public string Icon => icon;
    public KeyGesture? Key => key;
    public string KeyText => key?.ToString("p", null) ?? "";
    public string Tip => key is null ? title : $"{title} ({KeyText})";

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter = null) => can?.Invoke() ?? true;
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    public async void Execute(object? parameter = null) => await RunAsync();
    public Task RunAsync() => CanExecute() ? run() : Task.CompletedTask;
}
