using System.Runtime.CompilerServices;

namespace Ggs.Tests;

internal static class Shots
{
    /// <summary>Any test may be the first to keep a picture, so the folder for them is made before all of them.</summary>
    [ModuleInitializer]
    internal static void MakeFolder()
    {
        if (Environment.GetEnvironmentVariable("GGS_SHOTS") is { Length: > 0 } folder) Directory.CreateDirectory(folder);
    }
}
