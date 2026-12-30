using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Ggs.App.Theme;
using Ggs.App.Views;

namespace Ggs.App;

public sealed class App : Application
{
    public ThemeBridge Look { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Look = new ThemeBridge(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];
            if (args.Contains("--gallery")) desktop.MainWindow = new GalleryWindow();
            else
            {
                var window = new MainWindow();
                desktop.MainWindow = window;
                window.Opened += async (_, _) => await window.Studio.Updates.StartAsync();
                window.Opened += async (_, _) => await window.Studio.ShowNewsAsync();
                if (args.FirstOrDefault(a => !a.StartsWith('-')) is { } folder)
                    window.Opened += async (_, _) => { if (await window.Studio.OpenAsync(folder) is { } error) window.Notify(error, isError: true); };
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
