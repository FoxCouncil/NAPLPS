// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Replace a run of commands with another run, of any length. The one action that can carry
/// an edit which rewrites some commands and inserts or removes others around them (moving or
/// deleting a selection), as a single undo step. Undo puts the original run back byte for byte.
/// </summary>
public class ReplaceRangeAction : IEditorAction
{
    private readonly int _start;
    private readonly List<(byte opcode, NaplpsOperands operands)> _before;
    private readonly List<(byte opcode, NaplpsOperands operands)> _after;

    /// <summary>Index of the first command of the run.</summary>
    public int Start => _start;

    /// <summary>How many commands the run had before the edit, and has after it.</summary>
    public int BeforeCount => _before.Count;

    public int AfterCount => _after.Count;

    /// <summary>
    /// For each command of the new run, the position in the old run of the command it is
    /// (possibly re-coded, possibly moved), or -1 for a command the edit added. Lets whoever
    /// keeps per-command data outside the stream (layer membership) carry it across. Null
    /// when the edit did not record it.
    /// </summary>
    public IReadOnlyList<int>? Origin { get; init; }

    public ReplaceRangeAction(int start, IEnumerable<(byte opcode, NaplpsOperands operands)> before, IEnumerable<(byte opcode, NaplpsOperands operands)> after)
    {
        _start = start;
        _before = [.. before.Select(c => (c.opcode, new NaplpsOperands(c.operands)))];
        _after = [.. after.Select(c => (c.opcode, new NaplpsOperands(c.operands)))];
    }

    public void Execute(NaplpsFormat format)
    {
        Swap(format, _before.Count, _after);
    }

    public void Undo(NaplpsFormat format)
    {
        Swap(format, _after.Count, _before);
    }

    private void Swap(NaplpsFormat format, int removeCount, List<(byte opcode, NaplpsOperands operands)> insert)
    {
        for (int i = Math.Min(_start + removeCount, format.Commands.Count) - 1; i >= _start; i--)
        {
            format.RemoveCommand(i);
        }

        for (int i = 0; i < insert.Count; i++)
        {
            format.InsertCoded(_start + i, insert[i].opcode, new NaplpsOperands(insert[i].operands));
        }
    }
}
