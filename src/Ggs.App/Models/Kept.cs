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

/// <summary>The last answer to a question that takes a while and is asked again and again, with what it depended on.</summary>
internal struct Last<TAsked, TAnswer>
{
    private bool _known;
    private TAsked? _asked;
    private TAnswer? _answer;
    public TAnswer Of(TAsked asked, Func<TAnswer> work)
    {
        if (!_known || !EqualityComparer<TAsked>.Default.Equals(_asked, asked)) (_answer, _asked, _known) = (work(), asked, true);
        return _answer!;
    }
}
