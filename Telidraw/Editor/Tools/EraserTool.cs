// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor.Tools;

/// <summary>
/// Eraser. Press or drag across shapes to mark them; lifting removes every marked shape as
/// one undo step. NAPLPS has no pixels to rub out: what is erased is the command that drew
/// the shape, together with the drawing-point and color commands that served only it.
/// </summary>
public class EraserTool : EditorToolBase
{
    public override string Name => "Eraser";

    /// <summary>The NaplpsFormat to hit-test against. Set by the ViewModel before every gesture.</summary>
    public NaplpsFormat? Format { get; set; }

    /// <summary>Leaves commands out: those on hidden or locked layers. Null = everything.</summary>
    public Func<NaplpsSequence, bool>? Selectable { get; set; }

    private readonly List<int> _marked = [];

    private IEditorAction? _pendingEditAction;
    public override IEditorAction? PendingEditAction => _pendingEditAction;

    public override string? ToolHint => IsDragging
        ? $"Eraser: {_marked.Count} command(s) marked. Lift to erase."
        : "Eraser: tap a shape, or drag across several, to erase.";

    public override void OnPointerPressed(float normX, float normY, bool isRightButton)
    {
        _marked.Clear();
        _pendingEditAction = null;

        if (Format == null || isRightButton)
        {
            return;
        }

        IsDragging = true;
        Mark(normX, normY);
    }

    public override void OnPointerMoved(float normX, float normY)
    {
        CurrentX = normX;
        CurrentY = normY;

        if (IsDragging)
        {
            Mark(normX, normY);
        }
    }

    private void Mark(float normX, float normY)
    {
        if (Format == null)
        {
            return;
        }

        int hit = CommandHitTester.HitTest(Format, normX, normY, include: sequence => SelectionEditor.IsDrawn(sequence.Command) && (Selectable == null || Selectable(sequence)));

        if (hit < 0 || !SelectionEditor.IsDrawn(Format.Commands[hit].Command))
        {
            return;
        }

        foreach (int index in SelectionEditor.GroupOf(Format, hit))
        {
            if (!_marked.Contains(index))
            {
                _marked.Add(index);
            }
        }
    }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY)
    {
        IsDragging = false;

        if (Format != null && _marked.Count > 0)
        {
            _pendingEditAction = SelectionEditor.PlanDelete(Format, _marked)?.Action
                // Macro expansions and the like: no careful plan possible, remove the commands as they are.
                ?? new CompositeAction(_marked.OrderByDescending(i => i).Select(i => (IEditorAction)new RemoveCommandsAction(Format, i)));
        }

        _marked.Clear();
        return [];
    }

    public override void Reset()
    {
        _marked.Clear();
        base.Reset();
    }

    public override void AbortGesture()
    {
        _marked.Clear();
        base.AbortGesture();
    }

    public override ToolPreview? GetPreview()
    {
        if (Format == null || _marked.Count == 0)
        {
            return null;
        }

        var bbox = CommandHitTester.GetBoundingBox(Format, _marked);

        if (bbox == null)
        {
            return null;
        }

        var (x, y, w, h) = bbox.Value;

        return new ToolPreview
        {
            Shape = PreviewShape.Rectangle,
            X1 = x,
            Y1 = y,
            X2 = x + w,
            Y2 = y + h,
            IsSelection = true,
        };
    }
}
