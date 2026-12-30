namespace Ggs.App.Models;

/// <summary>
/// Hands back the same list object until its contents change. A drop-down that is given a new
/// list drops its selection, and can loop if choosing something refreshes the list.
/// </summary>
internal struct Kept
{
    private IReadOnlyList<string>? _list;
    public IReadOnlyList<string> Of(IEnumerable<string> now)
    {
        string[] next = [.. now];
        return _list is not null && _list.SequenceEqual(next) ? _list : _list = next;
    }
}
