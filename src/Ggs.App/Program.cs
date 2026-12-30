using Avalonia;
using Velopack;

namespace Ggs.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Answers the installer when it starts GGS to add or remove shortcuts, and otherwise does nothing.
        VelopackApp.Build().Run();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
