using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

[assembly: AvaloniaTestApplication(typeof(Ggs.App.Tests.TestApp))]

namespace Ggs.App.Tests;

public static class TestApp
{
    /// <summary>The real app and the real renderer, without a screen.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHarfBuzz()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

internal static class Shots
{
    /// <summary>Set GGS_SHOTS to a folder to keep pictures for review.</summary>
    public static void Save(TopLevel window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("GGS_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
