using System.Collections.Generic;

public interface IUndoableAction
{
    public void Undo();
    public void Redo();
}

public class ActionHistory
{
    private readonly Stack<IUndoableAction> _undoStack = new();
    private readonly Stack<IUndoableAction> _redoStack = new();

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public void Add(IUndoableAction action)
    {
        _undoStack.Push(action);

        // Новое действие делает ранее отменённые действия недоступными для повтора.
        _redoStack.Clear();
    }

    public void Undo()
    {
        if (!CanUndo) return;
        IUndoableAction action = _undoStack.Pop();
        action.Undo();
        _redoStack.Push(action);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        IUndoableAction action = _redoStack.Pop();
        action.Redo();
        _undoStack.Push(action);
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }
}