namespace Ggs.Core;

public enum Severity { Info, Warning, Error }

/// <summary>A problem the user can act on. File is relative to the project folder.</summary>
public sealed record Diagnostic(Severity Severity, string Code, string Message, string? File = null, int? Line = null, string? Fix = null)
{
    public override string ToString()
    {
        string where = File is null ? "" : Line is null ? $"{File}: " : $"{File}:{Line}: ";
        return $"{where}{Severity.ToString().ToLowerInvariant()} {Code}: {Message}{(Fix is null ? "" : $" {Fix}")}";
    }
}

public sealed class ProjectException(Diagnostic diagnostic) : Exception(diagnostic.ToString())
{
    public Diagnostic Diagnostic { get; } = diagnostic;
}

public static class DiagnosticExtensions
{
    public static bool HasErrors(this IEnumerable<Diagnostic> items) => items.Any(d => d.Severity == Severity.Error);
}
