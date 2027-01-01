using System.Collections.Immutable;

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

    /// <summary>Raised when a group of edits, such as a brush stroke, is finished.</summary>
    public event Action? GroupEnded;
    public bool IsGrouping => _groupStart is not null;

    public bool CanUndo => _past.Count > 0 || _groupStart is not null;
    public bool CanRedo => _future.Count > 0;
    public string? UndoLabel => _past.Last?.Value.Label;
    public string? RedoLabel => _future.TryPeek(out var next) ? next.Label : null;
    public bool IsChanged => !ReferenceEquals(Project, _saved);
    public Project LastSaved => _saved;

    /// <summary>One change in the history: what it was called, and the project before and after it.</summary>
    public readonly record struct Change(string Label, Project Before, Project After);

    /// <summary>Every change that can be taken back or done again, oldest first. The first <see cref="Done"/> of them are in the project now.</summary>
    public ImmutableArray<Change> History
    {
        get
        {
            Step[] steps = [.. _past, .. _groupStart is { } start && !ReferenceEquals(start, Project) ? [new Step(start, _groupLabel)] : Array.Empty<Step>()];
            var all = ImmutableArray.CreateBuilder<Change>(steps.Length + _future.Count);
            for (int i = 0; i < steps.Length; i++) all.Add(new(steps[i].Label, steps[i].Before, i + 1 < steps.Length ? steps[i + 1].Before : Project));
            // A step to do again holds the project as it is after it.
            var before = Project;
            foreach (var next in _future) { all.Add(new(next.Label, before, next.Before)); before = next.Before; }
            return all.ToImmutable();
        }
    }
    /// <summary>How many changes of <see cref="History"/> are in the project now.</summary>
    public int Done => _past.Count + (_groupStart is { } start && !ReferenceEquals(start, Project) ? 1 : 0);

    /// <summary>Takes changes back, or does them again, until so many of <see cref="History"/> are in the project. The window hears of it once.</summary>
    public void GoTo(int done)
    {
        EndGroup();
        done = Math.Clamp(done, 0, _past.Count + _future.Count);
        var target = Project;
        while (_past.Count > done)
        {
            var step = _past.Last!.Value;
            _past.RemoveLast();
            _future.Push(new(target, step.Label));
            target = step.Before;
        }
        while (_past.Count < done)
        {
            var next = _future.Pop();
            _past.AddLast(new Step(target, next.Label));
            target = next.Before;
        }
        if (!ReferenceEquals(target, Project)) Go(target);
    }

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
        bool was = _groupStart is not null;
        _groupStart = null;
        _mergeKey = null;
        if (was) GroupEnded?.Invoke();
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

    /// <summary>Takes in the scripts as they are on disk. They are the user's own files, not part of undo or of unsaved changes.</summary>
    public void SetScripts(IReadOnlyDictionary<string, string> scripts)
    {
        if (scripts.Count == Project.Scripts.Count && scripts.All(s => Project.Scripts.GetValueOrDefault(s.Key) == s.Value)) return;
        Replace(Project with { Scripts = scripts.ToImmutableSortedDictionary(StringComparer.Ordinal) });
    }

    private void Replace(Project same)
    {
        if (!IsChanged) _saved = same;
        Project = same;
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
        if (!ReferenceEquals(target.Scripts, before.Scripts)) Replace(target with { Scripts = before.Scripts });
        Changed?.Invoke(before);
    }
}
