namespace SnapMark.src.Annotations;

/// <summary>A reversible editing step.</summary>
public interface IUndoableAction
{
    void Undo();
    void Redo();
}

/// <summary>An action defined by a pair of delegates.</summary>
public sealed class DelegateAction(Action undo, Action redo) : IUndoableAction
{
    public void Undo() => undo();
    public void Redo() => redo();
}

/// <summary>Several actions treated as one step (e.g. one eraser drag that removes many items).</summary>
public sealed class CompositeAction(IReadOnlyList<IUndoableAction> actions) : IUndoableAction
{
    public void Undo()
    {
        for (var i = actions.Count - 1; i >= 0; i--)
            actions[i].Undo();
    }

    public void Redo()
    {
        foreach (var action in actions)
            action.Redo();
    }
}

/// <summary>
/// Command-based undo/redo history. Every edit records an action describing how to reverse it,
/// so any kind of annotation (ink, shapes, text, moves, erasures) can be undone.
/// </summary>
public sealed class UndoManager
{
    private readonly Stack<IUndoableAction> _undo = new();
    private readonly Stack<IUndoableAction> _redo = new();

    /// <summary>True while an undo/redo is being applied; edits made then must not be recorded.</summary>
    public bool IsApplying { get; private set; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public event EventHandler? StateChanged;

    public void Record(IUndoableAction action)
    {
        if (IsApplying) return;
        _undo.Push(action);
        _redo.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Record(Action undo, Action redo) => Record(new DelegateAction(undo, redo));

    public void Undo()
    {
        if (!CanUndo) return;
        var action = _undo.Pop();
        Apply(action.Undo);
        _redo.Push(action);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        var action = _redo.Pop();
        Apply(action.Redo);
        _undo.Push(action);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Apply(Action apply)
    {
        IsApplying = true;
        try
        {
            apply();
        }
        finally
        {
            IsApplying = false;
        }
    }
}
