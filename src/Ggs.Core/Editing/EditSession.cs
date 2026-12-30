namespace Ggs.Core.Editing;

/// <summary>
/// The open project and its past. Projects never change once made, so undo steps back to an
/// earlier one, and no editing tool needs undo code of its own.
/// </summary>
public sealed class EditSession(Project project)
{
    private const int MostSteps = 500;
    private readonly record struct Step(Project Before, string Label);
    private readonly LinkedList<Step> _past = [];
    private readonly Stack<Step> _future = [];
    private Project _saved = project;
    private Project? _groupStart;
    private string _groupLabel = "";
    private string? _mergeKey;

    public Project Project { get; private set; } = project;
    /// <summary>Raised after every change with the project as it was before.</summary>
    public event Action<Project>? Changed;

    public bool CanUndo => _past.Count > 0 || _groupStart is not null;
    public bool CanRedo => _future.Count > 0;
    public string? UndoLabel => _past.Last?.Value.Label;
    public string? RedoLabel => _future.TryPeek(out var next) ? next.Label : null;
    public bool IsChanged => !ReferenceEquals(Project, _saved);
    public Project LastSaved => _saved;

    /// <param name="mergeKey">Edits in a row with the same key, such as one slider being dragged, become one undo step.</param>
    public void Apply(string label, Func<Project, Project> edit, string? mergeKey = null)
    {
        var before = Project;
        var after = edit(before);
        if (ReferenceEquals(before, after)) return;
        if (_groupStart is null && (mergeKey is null || mergeKey != _mergeKey)) Push(before, label);
        _mergeKey = mergeKey;
        _future.Clear();
        Project = after;
        Changed?.Invoke(before);
    }

    /// <summary>Everything until EndGroup becomes one undo step: one brush stroke, for example.</summary>
    public void BeginGroup(string label)
    {
        EndGroup();
        (_groupStart, _groupLabel) = (Project, label);
    }

    public void EndGroup()
    {
        if (_groupStart is { } start && !ReferenceEquals(start, Project)) Push(start, _groupLabel);
        _groupStart = null;
        _mergeKey = null;
    }

    public void Undo()
    {
        EndGroup();
        if (_past.Last is not { } last) return;
        _past.RemoveLast();
        _future.Push(new(Project, last.Value.Label));
        Go(last.Value.Before);
    }

    public void Redo()
    {
        EndGroup();
        if (!_future.TryPop(out var next)) return;
        _past.AddLast(new Step(Project, next.Label));
        Go(next.Before);
    }

    /// <param name="saved">The project that was written, which may be older than the current one by the time the write ends.</param>
    public void MarkSaved(Project saved)
    {
        _saved = saved;
        _mergeKey = null;
    }

    private void Push(Project before, string label)
    {
        _past.AddLast(new Step(before, label));
        if (_past.Count > MostSteps) _past.RemoveFirst();
    }

    private void Go(Project target)
    {
        var before = Project;
        Project = target;
        Changed?.Invoke(before);
    }
}
