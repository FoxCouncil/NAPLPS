// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Undo / redo history. Also keeps the format's state chain true: a command's geometry and
/// state snapshot are fixed when it is decoded, so any edit other than an append leaves the
/// later commands (and, after a removal from the end, the live state) describing a stream
/// that no longer exists. Such edits are followed by <see cref="NaplpsFormat.Reparse"/>, so
/// what the editor draws is always what a save would write.
/// </summary>
public class UndoManager
{
    private readonly Stack<IEditorAction> _undoStack = new();
    private readonly Stack<IEditorAction> _redoStack = new();

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public void Execute(IEditorAction action, NaplpsFormat format)
    {
        action.Execute(format);
        RestoreStateChain(action, format);
        _undoStack.Push(action);
        _redoStack.Clear(); // New action invalidates redo history
    }

    /// <summary>Undo the latest action. Returns it, or null when there was nothing to undo.</summary>
    public IEditorAction? Undo(NaplpsFormat format)
    {
        if (!CanUndo)
        {
            return null;
        }

        var action = _undoStack.Pop();
        action.Undo(format);

        // Undo never appends: it removes, re-inserts or replaces.
        format.Reparse();
        _redoStack.Push(action);

        return action;
    }

    /// <summary>Redo the latest undone action. Returns it, or null when there was nothing to redo.</summary>
    public IEditorAction? Redo(NaplpsFormat format)
    {
        if (!CanRedo)
        {
            return null;
        }

        var action = _redoStack.Pop();
        action.Execute(format);
        RestoreStateChain(action, format);
        _undoStack.Push(action);

        return action;
    }

    /// <summary>An append decodes each new command against the live state, which is already
    /// correct; every other kind of edit needs the stream decoded again. So does an append
    /// that had to close a definition the stream ended in.</summary>
    private static void RestoreStateChain(IEditorAction action, NaplpsFormat format)
    {
        if (action is not AddCommandsAction { ClosedDefinition: false })
        {
            format.Reparse();
        }
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }
}
