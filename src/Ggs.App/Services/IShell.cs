namespace Ggs.App.Services;

public enum Answer { Cancel, Yes, No }

/// <summary>What the models need from the window, kept small so that tests can stand in for it.</summary>
public interface IShell
{
    Task<string?> PickFolderAsync(string title);
    Task<(string Name, byte[] Bytes)?> PickPictureAsync(string title);
    Task<byte[]?> ReadClipboardPictureAsync();
    Task<Answer> AskAsync(string title, string message, string yes, string? no = null, bool danger = false);
    Task ShowDialogAsync(object model);
    void Notify(string message, bool isError = false);
    void ShowPlayWindow(Models.PlaySession session);
}
