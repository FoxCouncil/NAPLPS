// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// After any edit that goes through the undo manager, what the editor holds in memory must be
/// what a save followed by a load gives back: same geometry, same picture, same live state.
/// </summary>
[TestClass]
public class UndoStateTests
{
    private static void AssertSameAsSaved(NaplpsFormat format, string what)
    {
        using var editor = Render(format);
        using var saved = Render(SaveAndReload(format));

        Assert.AreEqual(0, Differences(editor, saved), $"{what}: the editor's picture differs from the saved file's");
    }

    [TestMethod]
    public void MovingAShapesStartPoint_MovesTheShape()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();

        undo.Execute(Uncommitted(format, Drag(new RectangleTool { IsFilled = false }.For(format), 0.2f, 0.2f, 0.4f, 0.4f)), format);
        int pointSet = format.Commands.Count - 2;
        undo.Execute(Uncommitted(format, Drag(new LineTool().For(format), 0.1f, 0.6f, 0.9f, 0.6f)), format);

        // What a handle drag, an arrow nudge and the inspector's Apply all do.
        undo.Execute(new ReplaceCommandAction(format, pointSet, NaplpsCommandBuilder.OpPointSetAbsolute, NaplpsEncoder.EncodeVertex2D(0.5f, 0.2f)), format);

        var rectangle = (RectangleCommand)format.Commands[pointSet + 1].Command;
        Assert.AreEqual(0.5f, rectangle.Points[0].X, Step, "the rectangle did not follow its start point");
        AssertSameAsSaved(format, "after moving a start point");

        undo.Undo(format);

        rectangle = (RectangleCommand)format.Commands[pointSet + 1].Command;
        Assert.AreEqual(0.2f, rectangle.Points[0].X, Step, "undo did not move the rectangle back");
        AssertSameAsSaved(format, "after undoing the move");
    }

    [TestMethod]
    public void UndoOfDomain_RestoresTheCoordinateWidth()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();

        undo.Execute(new AddCommandsAction([NaplpsCommandBuilder.BuildDomain(1, 4, 2)]), format);
        Assert.AreEqual(4, format.State.MultiByteValue);

        undo.Undo(format);
        Assert.AreEqual(3, format.State.MultiByteValue, "the removed DOMAIN command still sets the coordinate width");

        undo.Redo(format);
        Assert.AreEqual(4, format.State.MultiByteValue);
    }

    [TestMethod]
    public void UndoOfSizedText_RestoresTheCharacterSize()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();

        var big = new TextTool { CharWidth = 0.08f, CharHeight = 0.12f }.For(format);
        big.OnPointerPressed(0.1f, 0.5f, false);
        big.OnKeyDown('A');
        undo.Execute(Uncommitted(format, big.CommitText()), format);
        undo.Undo(format);

        var normal = new TextTool().For(format);
        normal.OnPointerPressed(0.1f, 0.2f, false);
        normal.OnKeyDown('C');
        normal.OnKeyDown('D');
        undo.Execute(Uncommitted(format, normal.CommitText()), format);

        AssertSameAsSaved(format, "default text typed after undoing big text");
    }

    [TestMethod]
    public void DeletingAColourCommand_RecoloursWhatFollows()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();

        undo.Execute(Uncommitted(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.1f, 0.1f, 0.3f, 0.3f), filled: true, foreground: 7), format);
        undo.Execute(Uncommitted(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.5f, 0.1f, 0.7f, 0.3f), filled: true, foreground: 2), format);

        int selectColour = format.Commands.FindLastIndex(sequence => sequence.Command is SelectColorCommand);
        undo.Execute(new RemoveCommandsAction(format, selectColour), format);
        AssertSameAsSaved(format, "after deleting a SELECT COLOR");

        undo.Undo(format);
        AssertSameAsSaved(format, "after undoing the delete");
    }

    [TestMethod]
    public void UndoAndRedo_RestoreTheExactBytes()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        var empty = format.ToBytes();

        undo.Execute(Uncommitted(format, Drag(new LineTool().For(format), 0.2f, 0.2f, 0.6f, 0.5f)), format);
        undo.Execute(Uncommitted(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.2f, 0.2f, 0.4f, 0.4f), filled: true), format);
        undo.Execute(Uncommitted(format, Drag(new IncrementalLineTool().For(format), 0.2f, 0.3f, 0.6f, 0.35f, 60)), format);
        var drawn = format.ToBytes();

        undo.Undo(format);
        undo.Undo(format);
        undo.Undo(format);
        CollectionAssert.AreEqual(empty, format.ToBytes(), "undo of everything");
        AssertSameAsSaved(format, "after undoing everything");

        undo.Redo(format);
        undo.Redo(format);
        undo.Redo(format);
        CollectionAssert.AreEqual(drawn, format.ToBytes(), "redo of everything");
        AssertSameAsSaved(format, "after redoing everything");
    }

    [TestMethod]
    public void Edits_KeepTheSequenceObjects()
    {
        // Layer membership is keyed on the sequence objects, so a rebuild must not swap them.
        var undo = new UndoManager();
        var format = NaplpsFormat.New();

        undo.Execute(Uncommitted(format, Drag(new RectangleTool { IsFilled = false }.For(format), 0.2f, 0.2f, 0.4f, 0.4f)), format);
        undo.Execute(Uncommitted(format, Drag(new LineTool().For(format), 0.1f, 0.6f, 0.9f, 0.6f)), format);

        var before = format.Commands.ToList();
        int pointSet = before.FindIndex(sequence => sequence.Command is PointSetAbsoluteCommand);

        undo.Execute(new ReplaceCommandAction(format, pointSet, NaplpsCommandBuilder.OpPointSetAbsolute, NaplpsEncoder.EncodeVertex2D(0.5f, 0.2f)), format);

        Assert.HasCount(before.Count, format.Commands);

        for (int i = 0; i < before.Count; i++)
        {
            if (i != pointSet)
            {
                Assert.AreSame(before[i], format.Commands[i], $"sequence {i} was replaced");
            }
        }
    }

    /// <summary>The view model's commit decoration, as an action that has not run yet.</summary>
    private static AddCommandsAction Uncommitted(NaplpsFormat format, List<(byte opcode, NaplpsOperands operands)> commands, bool filled = false, byte foreground = 7)
    {
        var all = new List<(byte opcode, NaplpsOperands operands)>(commands);
        all.Insert(0, NaplpsCommandBuilder.BuildSelectColor(foreground, 0));

        if (filled)
        {
            all.Insert(0, NaplpsCommandBuilder.BuildTexture(0, false, 0, new System.Numerics.Vector3(1 / 40f, 1 / 40f, 0), format.State.MultiByteValue));
        }

        return new AddCommandsAction(all);
    }
}
