namespace Ggs.App.Services;

public enum Answer { Cancel, Yes, No }

/// <summary>Something that a message lets the user do straight away.</summary>
public sealed record Offer(string Words, Action Run);

/// <summary>What the models need from the window, kept small so that tests can stand in for it.</summary>
public interface IShell
{
    Task<string?> PickFolderAsync(string title);
    Task<(string Name, byte[] Bytes)?> PickPictureAsync(string title);
    Task<(string Name, byte[] Bytes)?> PickFileAsync(string title, string kind, IReadOnlyList<string> patterns);
    Task<byte[]?> ReadClipboardPictureAsync();
    /// <summary>Puts words on the clipboard. Whatever was there goes, so a picture found later is newer than what was copied here.</summary>
    Task CopyWordsAsync(string words);
    Task<Answer> AskAsync(string title, string message, string yes, string? no = null, bool danger = false);
    Task ShowDialogAsync(object model);
    void ShowGuide();
    void ShowPortWindow();
    /// <summary>Closes the main window, which first asks about unsaved work.</summary>
    void Close();
    void Notify(string message, bool isError = false, Offer? offer = null);
    /// <summary>One game, or the same one on both consoles.</summary>
    void ShowPlayWindow(IReadOnlyList<Models.PlaySession> sessions);
}
