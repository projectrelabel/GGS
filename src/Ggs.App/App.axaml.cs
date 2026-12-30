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
            desktop.MainWindow = new GalleryWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
