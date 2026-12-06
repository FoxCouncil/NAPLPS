// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Editor action that adds one or more commands to the format.
/// Undo removes them; redo re-adds them.
/// </summary>
public class AddCommandsAction : IEditorAction
{
    private readonly List<(byte opcode, NaplpsOperands operands)> _commands;
    private int _insertIndex;

    public AddCommandsAction(List<(byte opcode, NaplpsOperands operands)> commands)
    {
        _commands = commands;
    }

    /// <summary>
    /// True when the last <see cref="Execute"/> had to close a definition first. The stream
    /// ended inside a macro, DRCS or texture definition with no END (a trailer byte, a
    /// truncated file), and anything appended would have become part of it. END is written
    /// in front of the commands. The bytes before it are then a finished definition, so the
    /// stream has to be decoded again: <see cref="UndoManager"/> does that.
    /// </summary>
    public bool ClosedDefinition { get; private set; }

    public void Execute(NaplpsFormat format)
    {
        _insertIndex = format.Commands.Count;
        ClosedDefinition = format.EndsInsideDefinition;

        if (ClosedDefinition)
        {
            var end = StreamCoding.EndOfDefinition(format);
            format.AddCommand(end.opcode, end.operands);
        }

        foreach (var (opcode, operands) in _commands)
        {
            format.AddCommand(opcode, operands);
        }
    }

    public void Undo(NaplpsFormat format)
    {
        // Everything from where this action started appending is its own: actions are undone
        // newest first. Counting from there, not by the number of commands given, also takes
        // the END with it and whatever a decode made of a closed definition.
        for (int i = format.Commands.Count - 1; i >= _insertIndex; i--)
        {
            format.RemoveCommand(i);
        }
    }
}
