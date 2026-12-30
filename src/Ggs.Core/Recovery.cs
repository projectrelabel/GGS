namespace Ggs.Core;

/// <summary>
/// Keeps a copy of unsaved work under .ggs/recovery. The marker file is written last and
/// removed first, so a copy that was cut short by a crash is never offered.
/// </summary>
public static class Recovery
{
    private static string Folder(string project) => Path.Combine(project, ProjectStore.WorkFolder, "recovery");
    private static string Marker(string project) => Path.Combine(Folder(project), "complete");

    public static void Write(string projectFolder, Project project)
    {
        File.Delete(Path.Combine(Directory.CreateDirectory(Folder(projectFolder)).FullName, "complete"));
        // Save over the old copy, then remove what no longer belongs, so that a rewrite only touches changed files.
        ProjectStore.Save(Folder(projectFolder), project);
        var keep = ProjectStore.ToFiles(project).Keys.Select(k => Path.GetFullPath(Path.Combine(Folder(projectFolder), k))).ToHashSet();
        foreach (string file in Directory.GetFiles(Folder(projectFolder), "*", SearchOption.AllDirectories))
            if (!keep.Contains(Path.GetFullPath(file))) File.Delete(file);
        File.WriteAllText(Marker(projectFolder), "");
    }

    public static Project? Read(string projectFolder) => File.Exists(Marker(projectFolder)) ? ProjectStore.Load(Folder(projectFolder)).Project : null;

    public static void Clear(string projectFolder)
    {
        if (!Directory.Exists(Folder(projectFolder))) return;
        File.Delete(Marker(projectFolder));
        Directory.Delete(Folder(projectFolder), recursive: true);
    }
}
