using Avalonia;
using Velopack;

namespace Ggs.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Answers the installer when it starts GGS to add or remove shortcuts, and otherwise does nothing.
        // Updates are not installed at the start: another open GGS could be stopped, with unsaved work in it.
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        if (args is ["--update"]) return Services.Updates.Run();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
