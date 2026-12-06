// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor.Tools;

/// <summary>
/// Selection tool. A press on a shape selects it (Shift/Ctrl adds to or removes from the
/// selection); dragging from a selected shape moves the whole selection; a press on empty
/// canvas rubber-bands a rectangle and selects every shape it touches. A single selected
/// one-point command also shows a handle that can be dragged to a new position.
///
/// The tool appends nothing. A move or a handle drag is handed to the view model as
/// <see cref="PendingEditAction"/>, to run through the undo manager.
/// </summary>
public class SelectTool : EditorToolBase
{
    public override string Name => "Select";

    /// <summary>The NaplpsFormat to hit-test against. Set by the ViewModel before every gesture.</summary>
    public NaplpsFormat? Format { get; set; }

    /// <summary>Leaves commands out of selection: those on hidden or locked layers. Null = everything.</summary>
    public Func<NaplpsSequence, bool>? Selectable { get; set; }

    /// <summary>Index of the primary selected command, or -1 for no selection. Backwards-compat with the single-select path.</summary>
    public int SelectedIndex
    {
        get => SelectedIndices.Count > 0 ? SelectedIndices[^1] : -1;
        set
        {
            SelectedIndices.Clear();

            if (value >= 0)
            {
                SelectedIndices.Add(value);
            }
        }
    }

    /// <summary>All currently selected command indices in selection order. Last entry is the primary selection.</summary>
    public List<int> SelectedIndices { get; } = [];

    /// <summary>Whether to add to the existing selection on the next pointer press (Shift / Ctrl).</summary>
    public bool AdditiveModifier { get; set; }

    private enum Gesture
    {
        None,
        RubberBand,
        Handle,
        Move,
    }

    private Gesture _gesture;

    /// <summary>Index of the handle currently being dragged (0 = first vertex).</summary>
    private int _handleDragIndex = -1;

    /// <summary>The command under the press that started a Move gesture.</summary>
    private int _pressedIndex = -1;

    /// <summary>Hit-test radius for vertex handles, in NAPLPS-normalized coords. 0.015 ≈ 10 screen
    /// pixels on a default 640×480 canvas — large enough to grab without being fussy.</summary>
    private const float HandleHitRadius = 0.015f;

    /// <summary>How far the pointer must travel before a press on a selected shape becomes a
    /// move. Below it the gesture is a click; a finger or a stylus never lifts exactly where
    /// it landed.</summary>
    private const float MoveThreshold = 0.008f;

    private IEditorAction? _pendingEditAction;
    public override IEditorAction? PendingEditAction => _pendingEditAction;

    public override string? ToolHint => SelectedIndices.Count switch
    {
        0 => "Select: tap a shape, or drag over several. Shift adds to the selection.",
        1 => "Select: drag to move. Arrow keys nudge. Delete removes.",
        _ => $"Select: {SelectedIndices.Count} commands selected. Drag to move them together.",
    };

    /// <summary>Decode the current primary-selection command's editable vertex handles.
    /// Returns an empty list unless exactly one one-point command is selected.</summary>
    public List<(float X, float Y)> GetSelectedHandles()
    {
        var result = new List<(float X, float Y)>();
        if (Format == null || SelectedIndices.Count != 1 || SelectedIndex < 0 || SelectedIndex >= Format.Commands.Count) { return result; }
        var seq = Format.Commands[SelectedIndex];
        int mv = Math.Max(1, (int)seq.State.MultiByteValue);
        if (seq.Command.Operands.Count < mv) { return result; }
        if (seq.Command is NAPLPS.Commands.PointSetAbsoluteCommand
            or NAPLPS.Commands.PointAbsoluteCommand
            or NAPLPS.Commands.LineAbsoluteCommand)
        {
            var (x, y) = NAPLPS.NaplpsEncoder.DecodeVertex2D(new NAPLPS.NaplpsOperands(seq.Command.Operands.GetRange(0, mv)), multiByteValue: mv);
            result.Add((x, y));
        }
        return result;
    }

    private int HitTestHandle(float normX, float normY)
    {
        var handles = GetSelectedHandles();
        for (int i = 0; i < handles.Count; i++)
        {
            if (MathF.Abs(handles[i].X - normX) <= HandleHitRadius && MathF.Abs(handles[i].Y - normY) <= HandleHitRadius)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Drop indices that no longer exist (the file changed under the selection).</summary>
    private void DropStaleIndices()
    {
        if (Format == null)
        {
            SelectedIndices.Clear();
            return;
        }

        SelectedIndices.RemoveAll(i => i < 0 || i >= Format.Commands.Count);
    }

    public override void OnPointerPressed(float normX, float normY, bool isRightButton)
    {
        _gesture = Gesture.None;
        _pendingEditAction = null;
        _handleDragIndex = -1;
        _pressedIndex = -1;

        if (Format == null)
        {
            SelectedIndices.Clear();
            return;
        }

        DropStaleIndices();

        StartX = normX;
        StartY = normY;
        CurrentX = normX;
        CurrentY = normY;

        // Check vertex-handle hits FIRST so the user can grab a handle that lies over
        // another command without deselecting.
        int handle = HitTestHandle(normX, normY);

        if (handle >= 0)
        {
            _handleDragIndex = handle;
            _gesture = Gesture.Handle;
            IsDragging = true;
            return;
        }

        var hit = CommandHitTester.HitTest(Format, normX, normY, include: Selectable);

        if (hit < 0)
        {
            // Empty space: start a rubber-band drag.
            _gesture = Gesture.RubberBand;
            IsDragging = true;

            if (!AdditiveModifier)
            {
                SelectedIndices.Clear();
            }

            return;
        }

        var group = SelectionEditor.GroupOf(Format, hit);

        if (AdditiveModifier)
        {
            // Toggle: remove if already selected, otherwise add.
            if (SelectedIndices.Contains(hit))
            {
                SelectedIndices.RemoveAll(group.Contains);
                return;
            }

            SelectedIndices.RemoveAll(group.Contains);
            SelectedIndices.AddRange(group.Where(i => i != hit));
            SelectedIndices.Add(hit);
        }
        else if (!SelectedIndices.Contains(hit))
        {
            SelectedIndices.Clear();
            SelectedIndices.AddRange(group.Where(i => i != hit));
            SelectedIndices.Add(hit);
        }

        // On something selected: this press can become a move of the whole selection.
        _pressedIndex = hit;
        _gesture = Gesture.Move;
        IsDragging = true;
    }

    public override void OnPointerMoved(float normX, float normY)
    {
        CurrentX = normX;
        CurrentY = normY;
    }

    private bool HasMovedEnough(float normX, float normY)
    {
        return MathF.Abs(normX - StartX) > MoveThreshold || MathF.Abs(normY - StartY) > MoveThreshold;
    }

    public override List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY)
    {
        var gesture = _gesture;
        _gesture = Gesture.None;
        IsDragging = false;

        if (Format == null)
        {
            return [];
        }

        switch (gesture)
        {
            case Gesture.Handle:
            {
                // Handle-drag commit: build a ReplaceCommandAction for the new vertex position.
                // The ViewModel reads PendingEditAction after this return and executes it
                // via the undo manager.
                if (_handleDragIndex >= 0 && SelectedIndex >= 0 && SelectedIndex < Format.Commands.Count)
                {
                    var seq = Format.Commands[SelectedIndex];
                    int mv = Math.Max(1, (int)seq.State.MultiByteValue);
                    var newOps = NAPLPS.NaplpsEncoder.EncodeVertex2D(normX, normY, mv);
                    _pendingEditAction = new ReplaceCommandAction(Format, SelectedIndex, seq.Command.OpCode, newOps);
                }

                _handleDragIndex = -1;
            }
            break;

            case Gesture.Move:
            {
                if (HasMovedEnough(normX, normY))
                {
                    var edit = SelectionEditor.PlanMove(Format, SelectedIndices, normX - StartX, normY - StartY);

                    if (edit != null)
                    {
                        _pendingEditAction = edit.Action;

                        // Where the selected commands sit once the view model has run the edit.
                        SelectedIndices.Clear();
                        SelectedIndices.AddRange(edit.Selection);
                    }
                }
                else if (!AdditiveModifier && _pressedIndex >= 0 && SelectedIndices.Count > 1)
                {
                    // A click, not a drag, on one of several selected shapes: select just that one.
                    var group = SelectionEditor.GroupOf(Format, _pressedIndex);

                    if (!group.All(SelectedIndices.Contains) || SelectedIndices.Count != group.Count)
                    {
                        SelectedIndices.Clear();
                        SelectedIndices.AddRange(group.Where(i => i != _pressedIndex));
                        SelectedIndices.Add(_pressedIndex);
                    }
                }
            }
            break;

            case Gesture.RubberBand:
            {
                // Only consider it a real rubber-band if the drag distance crosses a small threshold;
                // otherwise treat it as a click-on-empty (which already cleared selection).
                if (MathF.Abs(normX - StartX) > 0.005f || MathF.Abs(normY - StartY) > 0.005f)
                {
                    foreach (var i in CommandHitTester.HitTestRect(Format, StartX, StartY, normX, normY, Selectable))
                    {
                        if (!SelectedIndices.Contains(i))
                        {
                            SelectedIndices.Add(i);
                        }
                    }
                }
            }
            break;
        }

        return [];
    }

    /// <summary>Select every drawn command in the format. Bound to Ctrl/Cmd+A.</summary>
    public void SelectAll()
    {
        if (Format == null)
        {
            return;
        }

        SelectedIndices.Clear();

        for (int i = 0; i < Format.Commands.Count; i++)
        {
            if (SelectionEditor.IsDrawn(Format.Commands[i].Command) && (Selectable == null || Selectable(Format.Commands[i])))
            {
                SelectedIndices.Add(i);
            }
        }
    }

    public override void Reset()
    {
        _gesture = Gesture.None;
        _handleDragIndex = -1;
        _pressedIndex = -1;
        base.Reset();
    }

    public override void AbortGesture()
    {
        _gesture = Gesture.None;
        _handleDragIndex = -1;
        _pressedIndex = -1;
        base.AbortGesture();
    }

    public override ToolPreview? GetPreview()
    {
        // Live rubber-band rectangle while dragging.
        if (_gesture == Gesture.RubberBand && IsDragging)
        {
            return new ToolPreview
            {
                Shape = PreviewShape.Rectangle,
                X1 = StartX,
                Y1 = StartY,
                X2 = CurrentX,
                Y2 = CurrentY,
                IsSelection = true,
            };
        }

        if (SelectedIndices.Count == 0 || Format == null)
        {
            return null;
        }

        // The box around everything selected.
        var bbox = CommandHitTester.GetBoundingBox(Format, SelectedIndices.Where(i => i >= 0 && i < Format.Commands.Count));

        if (bbox == null)
        {
            return null;
        }

        var (x, y, w, h) = bbox.Value;

        // While a move is in progress the box travels with the pointer.
        if (_gesture == Gesture.Move && IsDragging && HasMovedEnough(CurrentX, CurrentY))
        {
            x += CurrentX - StartX;
            y += CurrentY - StartY;
        }

        // Expose the draggable vertex handle of a lone one-point command. During an active
        // handle drag we override the handle's position with the current pointer so
        // the user sees live feedback.
        var handles = GetSelectedHandles();
        if (_gesture == Gesture.Handle && _handleDragIndex >= 0 && _handleDragIndex < handles.Count)
        {
            handles[_handleDragIndex] = (CurrentX, CurrentY);
        }

        return new ToolPreview
        {
            Shape = PreviewShape.Rectangle,
            X1 = x,
            Y1 = y,
            X2 = x + w,
            Y2 = y + h,
            IsSelection = true,
            Handles = handles,
        };
    }
}
