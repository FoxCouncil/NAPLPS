// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Numerics;
using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// Moving or deleting selected commands: the selection changes, and nothing else in the
/// picture does. Checked on the decoded geometry, after the edit has run through the undo
/// manager, and again after a save and a load.
/// </summary>
[TestClass]
public class SelectionEditTests
{
    private const float D = 16 * Step;   // 0.0625

    private static void AssertPoint(float expectedX, float expectedY, Vector3 actual, string what)
    {
        Assert.IsTrue(MathF.Abs(actual.X - expectedX) <= 0.51f * Step && MathF.Abs(actual.Y - expectedY) <= 0.51f * Step, $"{what}: expected ({expectedX:F4},{expectedY:F4}), got ({actual.X:F4},{actual.Y:F4})");
    }

    private static Vector3[] ShapeOf(NaplpsFormat format, int index) => SelectionEditor.Shape(format.Commands[index]);

    private static IReadOnlyList<int> Run(NaplpsFormat format, UndoManager undo, SelectionEdit? edit)
    {
        Assert.IsNotNull(edit, "the edit could not be planned");
        undo.Execute(edit.Action, format);

        using var editor = Render(format);
        using var saved = Render(SaveAndReload(format));
        Assert.AreEqual(0, Differences(editor, saved), "the editor's picture differs from the saved file's");

        return edit.Selection;
    }

    private static void TypeText(NaplpsFormat format, float x, float y, string text)
    {
        var tool = new TextTool().For(format);
        tool.OnPointerPressed(x, y, false);
        foreach (char c in text) { tool.OnKeyDown(c); }
        Commit(format, tool.CommitText());
    }

    [TestMethod]
    public void Move_ToolDrawnRectangle_MovesItAndNothingElse()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new RectangleTool { IsFilled = false }.For(format), 0.25f, 0.25f, 0.5f, 0.5f));
        int rectangle = format.Commands.Count - 1;
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.625f, 0.875f, 0.625f));
        int line = format.Commands.Count - 1;
        int count = format.Commands.Count;
        var before = format.ToBytes();

        var selection = Run(format, undo, SelectionEditor.PlanMove(format, [rectangle], D, -D));

        // The rectangle's own POINT SET is re-used: no command is added.
        Assert.HasCount(count, format.Commands);
        CollectionAssert.AreEqual(new List<int> { rectangle }, selection.ToList());

        var moved = ShapeOf(format, rectangle);
        AssertPoint(0.25f + D, 0.25f - D, moved[0], "rectangle corner");
        AssertPoint(0.5f + D, 0.5f - D, moved[1], "rectangle far corner");

        var untouched = ShapeOf(format, line);
        AssertPoint(0.125f, 0.625f, untouched[0], "line start");
        AssertPoint(0.875f, 0.625f, untouched[1], "line end");

        undo.Undo(format);
        CollectionAssert.AreEqual(before, format.ToBytes(), "undo restores the exact bytes");
    }

    [TestMethod]
    public void Move_Line_ShiftsBothEnds()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new LineTool().For(format), 0.25f, 0.25f, 0.5f, 0.375f));
        int line = format.Commands.Count - 1;

        Run(format, undo, SelectionEditor.PlanMove(format, [line], D, D));

        var moved = ShapeOf(format, line);
        AssertPoint(0.25f + D, 0.25f + D, moved[0], "line start");
        AssertPoint(0.5f + D, 0.375f + D, moved[1], "line end");
    }

    [TestMethod]
    public void Move_FirstOfTwoChainedLines_LeavesTheSecondInPlace()
    {
        // POINT SET, then two relative lines: the second starts where the first ends.
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.25f, 0.25f),
            NaplpsCommandBuilder.BuildLineRelative(0.125f, 0f),
            NaplpsCommandBuilder.BuildLineRelative(0f, 0.125f),
        ]).Execute(format);

        int first = format.Commands.Count - 2;
        int count = format.Commands.Count;

        var selection = Run(format, undo, SelectionEditor.PlanMove(format, [first], 0f, -D));

        // One POINT SET is added, to bring the drawing point back for the second line.
        Assert.HasCount(count + 1, format.Commands);

        int movedIndex = selection.Single();
        var moved = ShapeOf(format, movedIndex);
        AssertPoint(0.25f, 0.25f - D, moved[0], "first line start");
        AssertPoint(0.375f, 0.25f - D, moved[1], "first line end");

        var second = ShapeOf(format, format.Commands.Count - 1);
        AssertPoint(0.375f, 0.25f, second[0], "second line start");
        AssertPoint(0.375f, 0.375f, second[1], "second line end");
    }

    [TestMethod]
    public void Move_AbsoluteShape_ShiftsItsOwnCoordinates()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildPolygonSetFilled(new Vector3(0.25f, 0.25f, 0), [new Vector3(0.25f, 0, 0), new Vector3(-0.125f, 0.25f, 0)]),
            NaplpsCommandBuilder.BuildRectangleSetOutlined(0.625f, 0.125f, 0.125f, 0.125f),
            NaplpsCommandBuilder.BuildArcSetOutlined(0.125f, 0.5f, 0.0625f, 0.0625f, 0.0625f, -0.0625f),
        ]).Execute(format);

        int polygon = format.Commands.Count - 3;
        int count = format.Commands.Count;

        Run(format, undo, SelectionEditor.PlanMove(format, [polygon, polygon + 2], D, D));

        Assert.HasCount(count, format.Commands, "absolute shapes move without any added command");

        var moved = ShapeOf(format, polygon);
        AssertPoint(0.25f + D, 0.25f + D, moved[0], "polygon vertex 0");
        AssertPoint(0.5f + D, 0.25f + D, moved[1], "polygon vertex 1");
        AssertPoint(0.375f + D, 0.5f + D, moved[2], "polygon vertex 2");

        AssertPoint(0.625f, 0.125f, ShapeOf(format, polygon + 1)[0], "the unselected rectangle");

        var arc = ShapeOf(format, polygon + 2);
        AssertPoint(0.125f + D, 0.5f + D, arc[0], "arc start");
        AssertPoint(0.25f + D, 0.5f + D, arc[2], "arc end");
    }

    [TestMethod]
    public void Move_Text_MovesTheWholeRun()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        TypeText(format, 0.125f, 0.5f, "HELLO");
        int firstLetter = format.Commands.Count - 5;
        int count = format.Commands.Count;

        var group = SelectionEditor.GroupOf(format, firstLetter + 2);
        Run(format, undo, SelectionEditor.PlanMove(format, group, D, -D));

        Assert.HasCount(count, format.Commands);

        for (int letter = 0; letter < 5; letter++)
        {
            AssertPoint(0.125f + D + letter / 40f, 0.5f - D, ShapeOf(format, firstLetter + letter)[0], $"letter {letter}");
        }
    }

    [TestMethod]
    public void Move_Scribble_MovesTheStroke()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new IncrementalLineTool().For(format), 0.25f, 0.25f, 0.5f, 0.25f, 80));
        int scribble = format.Commands.Count - 1;

        Run(format, undo, SelectionEditor.PlanMove(format, [scribble], 0f, D));

        var moved = ShapeOf(format, scribble);
        AssertPoint(0.25f, 0.25f + D, moved[0], "stroke start");
        AssertPoint(0.5f, 0.25f + D, moved[^1], "stroke end");
    }

    [TestMethod]
    public void Move_SmallerThanOneStep_IsNoEdit()
    {
        var format = NaplpsFormat.New();
        Commit(format, Drag(new LineTool().For(format), 0.25f, 0.25f, 0.5f, 0.375f));

        Assert.IsNull(SelectionEditor.PlanMove(format, [format.Commands.Count - 1], Step / 4, 0f));
    }

    [TestMethod]
    public void Move_OneStep_Nudges()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.25f, 0.25f, 0.5f, 0.5f), filled: true);
        int rectangle = format.Commands.Count - 1;

        Run(format, undo, SelectionEditor.PlanMove(format, [rectangle], Step, 0f));

        AssertPoint(0.25f + Step, 0.25f, ShapeOf(format, rectangle)[0], "rectangle corner after a one-step nudge");
    }

    [TestMethod]
    public void Delete_ToolDrawnShape_TakesItsSetupCommandsWithIt()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        int empty = format.Commands.Count;
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.25f, 0.25f, 0.5f, 0.5f), filled: true);
        int rectangle = format.Commands.Count - 1;
        Commit(format, Drag(new LineTool().For(format), 0.125f, 0.625f, 0.875f, 0.625f));
        var before = format.ToBytes();

        // What remains must be exactly a file with only the line drawn.
        var onlyLine = NaplpsFormat.New();
        Commit(onlyLine, Drag(new LineTool().For(onlyLine), 0.125f, 0.625f, 0.875f, 0.625f));

        Run(format, undo, SelectionEditor.PlanDelete(format, [rectangle]));

        Assert.HasCount(empty + 3, format.Commands, "TEXTURE, SELECT COLOR, POINT SET and RECTANGLE are gone; the line's three commands remain");

        using var actual = Render(format);
        using var expected = Render(onlyLine);
        Assert.AreEqual(0, Differences(actual, expected));

        undo.Undo(format);
        CollectionAssert.AreEqual(before, format.ToBytes(), "undo restores the exact bytes");
    }

    [TestMethod]
    public void Delete_KeepsAColourTheNextShapeStillNeeds()
    {
        // One SELECT COLOR serves both rectangles.
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildSelectColor(2, 0),
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.125f, 0.125f),
            NaplpsCommandBuilder.BuildRectangleFilled(0.125f, 0.125f),
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.5f, 0.125f),
            NaplpsCommandBuilder.BuildRectangleFilled(0.125f, 0.125f),
        ]).Execute(format);

        int first = format.Commands.Count - 3;
        byte colourBefore = format.Commands[^1].State.ColorMapForeground;

        Run(format, undo, SelectionEditor.PlanDelete(format, [first]));

        var remaining = format.Commands[^1];
        Assert.IsInstanceOfType<RectangleFilledCommand>(remaining.Command);
        Assert.AreEqual(colourBefore, remaining.State.ColorMapForeground, "the second rectangle lost its color");
        AssertPoint(0.5f, 0.125f, ShapeOf(format, format.Commands.Count - 1)[0], "second rectangle");
        Assert.IsTrue(format.Commands.Any(sequence => sequence.Command is SelectColorCommand), "the shared SELECT COLOR was removed");
    }

    [TestMethod]
    public void Delete_FirstOfTwoChainedLines_LeavesTheSecondInPlace()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.25f, 0.25f),
            NaplpsCommandBuilder.BuildLineRelative(0.125f, 0f),
            NaplpsCommandBuilder.BuildLineRelative(0f, 0.125f),
        ]).Execute(format);

        Run(format, undo, SelectionEditor.PlanDelete(format, [format.Commands.Count - 2]));

        var second = ShapeOf(format, format.Commands.Count - 1);
        AssertPoint(0.375f, 0.25f, second[0], "second line start");
        AssertPoint(0.375f, 0.375f, second[1], "second line end");
    }

    [TestMethod]
    public void SelectTool_DragOnAShape_MovesIt_AndATapSelectsIt()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.25f, 0.25f, 0.5f, 0.5f), filled: true);
        int rectangle = format.Commands.Count - 1;

        var select = new SelectTool { Format = format }.For(format);

        // Tap: selects, moves nothing.
        var commands = Drag(select, 0.375f, 0.375f, 0.376f, 0.375f, 1);
        Assert.IsEmpty(commands);
        Assert.IsNull(select.PendingEditAction);
        Assert.AreEqual(rectangle, select.SelectedIndex);

        // Drag: moves the selection by the drag distance.
        Drag(select, 0.375f, 0.375f, 0.375f + D, 0.375f, 10);
        Assert.IsNotNull(select.PendingEditAction);
        undo.Execute(select.PendingEditAction, format);

        AssertPoint(0.25f + D, 0.25f, ShapeOf(format, select.SelectedIndex)[0], "rectangle after the drag");

        // A press on empty canvas clears the selection.
        Drag(select, 0.9f, 0.7f, 0.9f, 0.7f, 0);
        Assert.AreEqual(-1, select.SelectedIndex);
    }

    [TestMethod]
    public void Eraser_DraggedAcrossShapes_RemovesThem()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        int empty = format.Commands.Count;
        Commit(format, Drag(new LineTool().For(format), 0.25f, 0.125f, 0.25f, 0.625f));
        Commit(format, Drag(new LineTool().For(format), 0.5f, 0.125f, 0.5f, 0.625f));
        Commit(format, Drag(new LineTool().For(format), 0.75f, 0.125f, 0.75f, 0.625f));

        var eraser = new EraserTool { Format = format }.For(format);
        Drag(eraser, 0.2f, 0.375f, 0.55f, 0.375f, 40);

        Assert.IsNotNull(eraser.PendingEditAction);
        undo.Execute(eraser.PendingEditAction, format);

        Assert.HasCount(empty + 3, format.Commands, "two of the three lines are erased, with their setup commands");
        AssertPoint(0.75f, 0.125f, ShapeOf(format, format.Commands.Count - 1)[0], "the line that was not touched");
    }

    [TestMethod]
    public void CopyPaste_DrawsTheSameShapesAgain_Displaced()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new RectangleTool { IsFilled = true }.For(format), 0.25f, 0.25f, 0.5f, 0.5f), filled: true, foreground: 2);
        int rectangle = format.Commands.Count - 1;
        Commit(format, Drag(new IncrementalLineTool().For(format), 0.125f, 0.625f, 0.375f, 0.625f, 80), foreground: 5);
        int scribble = format.Commands.Count - 1;
        TypeText(format, 0.5f, 0.625f, "HI");
        int firstLetter = format.Commands.Count - 2;

        // Leave the stream in another color, so the paste has to select the right ones itself.
        Commit(format, Drag(new LineTool().For(format), 0.75f, 0.125f, 0.875f, 0.125f), foreground: 7);

        var clipping = SelectionEditor.Copy(format, [rectangle, scribble, firstLetter, firstLetter + 1]);
        Assert.IsNotNull(clipping);
        Assert.AreEqual(4, clipping.Count);

        var pasted = Run(format, undo, SelectionEditor.PlanPaste(format, clipping, D, -D));
        Assert.HasCount(4, pasted);

        var copy = format.Commands[pasted[0]];
        Assert.IsInstanceOfType<RectangleFilledCommand>(copy.Command);
        AssertPoint(0.25f + D, 0.25f - D, ShapeOf(format, pasted[0])[0], "pasted rectangle");
        Assert.AreEqual(format.Commands[rectangle].State.ColorMapForeground, copy.State.ColorMapForeground, "pasted rectangle color");

        Assert.IsInstanceOfType<IncrementalLineCommand>(format.Commands[pasted[1]].Command);
        AssertPoint(0.125f + D, 0.625f - D, ShapeOf(format, pasted[1])[0], "pasted scribble start");
        AssertPoint(0.375f + D, 0.625f - D, ShapeOf(format, pasted[1])[^1], "pasted scribble end");
        Assert.AreEqual(format.Commands[scribble].State.ColorMapForeground, format.Commands[pasted[1]].State.ColorMapForeground, "pasted scribble color");

        AssertPoint(0.5f + D, 0.625f - D, ShapeOf(format, pasted[2])[0], "pasted first letter");
        AssertPoint(0.5f + D + 1 / 40f, 0.625f - D, ShapeOf(format, pasted[3])[0], "pasted second letter");

        // The originals are untouched.
        AssertPoint(0.25f, 0.25f, ShapeOf(format, rectangle)[0], "original rectangle");
    }

    [TestMethod]
    public void Paste_IntoAnotherCoordinateWidth_RecodesTheShapes()
    {
        var undo = new UndoManager();
        var format = NaplpsFormat.New();
        Commit(format, Drag(new IncrementalLineTool().For(format), 0.125f, 0.5f, 0.375f, 0.5f, 80));
        int scribble = format.Commands.Count - 1;
        new AddCommandsAction([NaplpsCommandBuilder.BuildPolygonSetFilled(new Vector3(0.25f, 0.125f, 0), [new Vector3(0.25f, 0, 0), new Vector3(-0.125f, 0.25f, 0)])]).Execute(format);
        int polygon = format.Commands.Count - 1;

        var clipping = SelectionEditor.Copy(format, [scribble, polygon]);
        Assert.IsNotNull(clipping);

        // The file switches to 4-byte coordinates after the copy.
        new AddCommandsAction([NaplpsCommandBuilder.BuildDomain(1, 4, 2)]).Execute(format);

        var pasted = Run(format, undo, SelectionEditor.PlanPaste(format, clipping, D, D));

        AssertPoint(0.125f + D, 0.5f + D, ShapeOf(format, pasted[0])[0], "pasted scribble start");
        AssertPoint(0.375f + D, 0.5f + D, ShapeOf(format, pasted[0])[^1], "pasted scribble end");
        AssertPoint(0.25f + D, 0.125f + D, ShapeOf(format, pasted[1])[0], "pasted polygon vertex 0");
        AssertPoint(0.375f + D, 0.375f + D, ShapeOf(format, pasted[1])[2], "pasted polygon vertex 2");
        Assert.HasCount(3 * 4, format.Commands[pasted[1]].Command.Operands, "the polygon is coded at the new width: 3 coordinates of 4 bytes");
    }
}
