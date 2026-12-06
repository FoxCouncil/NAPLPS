// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using SixLabors.ImageSharp.PixelFormats;
using Telidraw.Editor;
using Telidraw.Editor.Tools;
using static NAPLPSTests.Editor.EditorTestKit;

namespace NAPLPSTests.Editor;

/// <summary>
/// Layers are an editor idea laid over a stream that has none. Hiding one must take its
/// shapes out of the picture (not out of the file); moving one must change what is drawn in
/// front; and a command must stay on its layer through every edit and undo.
/// </summary>
[TestClass]
public class LayerTests
{
    private sealed class Session
    {
        public NaplpsFormat Format { get; } = NaplpsFormat.New();
        public LayerManager Layers { get; } = new();
        public UndoManager Undo { get; } = new();

        /// <summary>What the view model does around an edit that is more than an append.</summary>
        public void Execute(IEditorAction action)
        {
            var before = Layers.Capture(Format);
            Undo.Execute(action, Format);
            Layers.AfterExecute(action, before, Format);
            Layers.SyncAssignments(Format);
        }

        public void UndoLast()
        {
            var before = Layers.Capture(Format);
            var action = Undo.Undo(Format);
            Assert.IsNotNull(action);
            Layers.AfterUndo(action, before, Format);
            Layers.SyncAssignments(Format);
        }

        /// <summary>Draw a filled rectangle on the active layer. Returns its sequence.</summary>
        public NaplpsSequence Rectangle(float x0, float y0, float x1, float y1, byte color)
        {
            Commit(Format, Drag(new RectangleTool { IsFilled = true }.For(Format), x0, y0, x1, y1), filled: true, foreground: color);
            Layers.SyncAssignments(Format);
            return Format.Commands[^1];
        }
    }

    private static Rgba32 PaletteColor(NaplpsFormat format, byte index)
    {
        var color = format.State.ColorMap[index];
        return new Rgba32(color.Red, color.Green, color.Blue, 255);
    }

    [TestMethod]
    public void HiddenLayer_IsNotDrawn_AndIsStillInTheFile()
    {
        var session = new Session();
        var back = session.Layers.AddLayer("Back");
        var square = session.Rectangle(0.25f, 0.25f, 0.5f, 0.5f, 2);
        session.Layers.AddLayer("Front");
        session.Rectangle(0.625f, 0.25f, 0.75f, 0.375f, 5);

        var bytes = session.Format.ToBytes();

        using (var shown = Render(session.Format, session.Layers.IsVisible))
        {
            Assert.IsTrue(LitNear(shown, 0.375f, 0.375f, 1), "the back layer's square is missing");
        }

        back.IsVisible = false;

        using (var hidden = Render(session.Format, session.Layers.IsVisible))
        {
            Assert.IsFalse(LitNear(hidden, 0.375f, 0.375f, 1), "a hidden layer was drawn");
            Assert.IsTrue(LitNear(hidden, 0.6875f, 0.3125f, 1), "hiding one layer hid another");
        }

        CollectionAssert.AreEqual(bytes, session.Format.ToBytes(), "hiding a layer changed the file");
        Assert.IsFalse(session.Layers.IsEditable(square), "a shape on a hidden layer can be picked");
        Assert.AreEqual(-1, CommandHitTester.HitTest(session.Format, 0.375f, 0.375f, include: session.Layers.IsEditable));

        back.IsVisible = true;
        back.IsLocked = true;
        Assert.IsTrue(session.Layers.IsVisible(square));
        Assert.IsFalse(session.Layers.IsEditable(square), "a shape on a locked layer can be picked");
    }

    [TestMethod]
    public void MovingALayer_ChangesWhatIsDrawnInFront_AndUndoPutsItBack()
    {
        var session = new Session();
        var back = session.Layers.AddLayer("Back");
        var first = session.Rectangle(0.25f, 0.25f, 0.5f, 0.5f, 2);
        var front = session.Layers.AddLayer("Front");
        var second = session.Rectangle(0.375f, 0.375f, 0.625f, 0.625f, 5);

        var bytes = session.Format.ToBytes();
        var firstShape = SelectionEditor.Shape(first);
        var colorOfFirst = PaletteColor(session.Format, 2);
        var colorOfSecond = PaletteColor(session.Format, 5);

        using (var image = Render(session.Format))
        {
            Assert.AreEqual(colorOfSecond, ColorAt(image, 0.4375f, 0.4375f), "before: the later layer is in front where they overlap");
        }

        // "Back" moves below "Front" in the list: it is drawn later.
        int Rank(NaplpsSequence sequence) => session.Layers.GetLayerId(sequence) == back.Id ? 1 : 0;

        var edit = SelectionEditor.PlanLayerOrder(session.Format, Rank, out bool alreadyInOrder);
        Assert.IsFalse(alreadyInOrder);
        Assert.IsNotNull(edit, "the reorder could not be planned");

        session.Execute(new LayerMoveAction(session.Layers, 0, 1, edit.Action));

        Assert.AreSame(front, session.Layers.Layers[0], "the row did not move");

        using (var image = Render(session.Format))
        using (var saved = Render(SaveAndReload(session.Format)))
        {
            Assert.AreEqual(colorOfFirst, ColorAt(image, 0.4375f, 0.4375f), "after: the moved layer is in front");
            Assert.AreEqual(colorOfFirst, ColorAt(image, 0.3125f, 0.3125f), "the moved shape keeps its place and color");
            Assert.AreEqual(colorOfSecond, ColorAt(image, 0.5625f, 0.5625f), "the other shape keeps its place and color");
            Assert.AreEqual(0, Differences(image, saved), "the editor's picture differs from the saved file's");
        }

        // Every command is still on the layer it was on.
        var squares = session.Format.Commands.Where(sequence => sequence.Command is RectangleFilledCommand).ToList();
        Assert.HasCount(2, squares);
        Assert.AreEqual(front.Id, session.Layers.GetLayerId(squares[0]), "the shape now drawn first is the Front layer's");
        Assert.AreEqual(back.Id, session.Layers.GetLayerId(squares[1]), "the shape now drawn last is the Back layer's");
        Assert.AreEqual(firstShape[0], SelectionEditor.Shape(squares[1])[0]);

        session.UndoLast();

        CollectionAssert.AreEqual(bytes, session.Format.ToBytes(), "undo restores the exact bytes");
        Assert.AreSame(back, session.Layers.Layers[0], "undo did not move the row back");

        squares = [.. session.Format.Commands.Where(sequence => sequence.Command is RectangleFilledCommand)];
        Assert.AreEqual(back.Id, session.Layers.GetLayerId(squares[0]), "undo lost the first shape's layer");
        Assert.AreEqual(front.Id, session.Layers.GetLayerId(squares[1]), "undo lost the second shape's layer");
    }

    [TestMethod]
    public void MovingALayer_SetsAgainWhatAShapeReliedOn()
    {
        // One SELECT COLOR serves both rectangles; they are on different layers.
        var session = new Session();
        var back = session.Layers.AddLayer("Back");
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildSelectColor(2, 0),
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.125f, 0.125f),
            NaplpsCommandBuilder.BuildRectangleFilled(0.25f, 0.25f),
        ]).Execute(session.Format);
        session.Layers.SyncAssignments(session.Format);

        var front = session.Layers.AddLayer("Front");
        new AddCommandsAction(
        [
            NaplpsCommandBuilder.BuildPointSetAbsolute(0.25f, 0.25f),
            NaplpsCommandBuilder.BuildRectangleFilled(0.25f, 0.25f),
        ]).Execute(session.Format);
        session.Layers.SyncAssignments(session.Format);

        using var before = Render(session.Format);

        int Rank(NaplpsSequence sequence) => session.Layers.GetLayerId(sequence) == back.Id ? 1 : 0;
        var edit = SelectionEditor.PlanLayerOrder(session.Format, Rank, out _);
        Assert.IsNotNull(edit, "the reorder could not be planned");
        session.Execute(new LayerMoveAction(session.Layers, 0, 1, edit.Action));

        // Same color everywhere, so the picture is the same: only the order changed.
        using var after = Render(session.Format);
        Assert.AreEqual(0, Differences(before, after), "a shape lost the color it relied on");

        var squares = session.Format.Commands.Where(sequence => sequence.Command is RectangleFilledCommand).ToList();
        Assert.AreEqual(front.Id, session.Layers.GetLayerId(squares[0]));
        Assert.AreEqual((byte)2, squares[0].State.ColorMapForeground, "the shape now drawn first has no color selected for it");
    }

    [TestMethod]
    public void LayersAlreadyInOrder_NeedNoEdit()
    {
        var session = new Session();
        var back = session.Layers.AddLayer("Back");
        session.Rectangle(0.25f, 0.25f, 0.5f, 0.5f, 2);
        session.Layers.AddLayer("Front");
        session.Rectangle(0.375f, 0.375f, 0.625f, 0.625f, 5);

        var edit = SelectionEditor.PlanLayerOrder(session.Format, sequence => session.Layers.GetLayerId(sequence) == back.Id ? 0 : 1, out bool alreadyInOrder);

        Assert.IsNull(edit);
        Assert.IsTrue(alreadyInOrder);
    }

    [TestMethod]
    public void AShape_StaysOnItsLayer_WhenMoved_AndWhenTheMoveIsUndone()
    {
        var session = new Session();
        var back = session.Layers.AddLayer("Back");
        session.Rectangle(0.25f, 0.25f, 0.5f, 0.5f, 2);
        int square = session.Format.Commands.Count - 1;

        // Another layer is active while the shape on "Back" is moved.
        var front = session.Layers.AddLayer("Front");
        session.Rectangle(0.625f, 0.125f, 0.75f, 0.25f, 5);

        var edit = SelectionEditor.PlanMove(session.Format, [square], 16 * Step, 0f);
        Assert.IsNotNull(edit);
        session.Execute(edit.Action);

        int moved = edit.Selection.Single();
        Assert.AreEqual(back.Id, session.Layers.GetLayerId(session.Format.Commands[moved]), "the moved shape jumped to the active layer");
        Assert.AreEqual(back.Id, session.Layers.GetLayerId(session.Format.Commands[moved - 1]), "the drawing-point command that places it jumped to the active layer");
        Assert.AreEqual(front.Id, session.Layers.GetLayerId(session.Format.Commands[^1]));

        session.UndoLast();

        Assert.AreEqual(back.Id, session.Layers.GetLayerId(session.Format.Commands[square]), "undo put the shape on the active layer");
    }
}
