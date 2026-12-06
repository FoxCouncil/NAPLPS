// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Abstract base class for visual editor tools.
/// Each tool handles pointer events and commits NAPLPS commands.
/// </summary>
public abstract class EditorToolBase
{
    public abstract string Name { get; }

    /// <summary>Called when the pointer is pressed on the canvas.</summary>
    /// <param name="normX">NAPLPS normalized X [0,1]</param>
    /// <param name="normY">NAPLPS normalized Y [0,0.75]</param>
    /// <param name="isRightButton">True if right mouse button was pressed</param>
    public abstract void OnPointerPressed(float normX, float normY, bool isRightButton);

    /// <summary>Called when the pointer moves on the canvas.</summary>
    public abstract void OnPointerMoved(float normX, float normY);

    /// <summary>Called when the pointer is released on the canvas.</summary>
    /// <returns>List of (opcode, operands) tuples to commit as commands, or empty if nothing to commit.</returns>
    public abstract List<(byte opcode, NaplpsOperands operands)> OnPointerReleased(float normX, float normY);

    /// <summary>Returns a preview shape for rubber-band display, or null if nothing to preview.</summary>
    public virtual ToolPreview? GetPreview() => null;

    /// <summary>Optional one-line status-bar hint telling the user what the next click/drag does
    /// (buffered tools can include a live count). Null = no hint. Surfaced via
    /// <see cref="ViewModels.MainWindowViewModel.ToolHint"/>.</summary>
    public virtual string? ToolHint => null;

    /// <summary>
    /// Cancel any in-progress operation (e.g. mid-polygon click sequence) and reset state.
    /// Default implementation just clears the drag flag; tools with per-stroke buffers
    /// (PolygonTool, IncrementalLineTool) should override to drop accumulated points.
    /// </summary>
    public virtual void Reset()
    {
        IsDragging = false;
    }

    /// <summary>
    /// Width, in bytes, of a coordinate operand in the file being edited: the DOMAIN command's
    /// multi-value length, 3 unless the file says otherwise. The view model sets it from the
    /// file's live state before each gesture. Every coordinate a tool emits must be coded at
    /// this width, because the decoder cuts the operand bytes into coordinates of exactly this
    /// many bytes: a 3-byte polygon in a 4-byte file decodes as garbage.
    /// </summary>
    public int MultiByteValue { get; set; } = 3;

    /// <summary>Smallest coordinate step an operand of <see cref="MultiByteValue"/> bytes can
    /// carry: one sign bit plus 3 x width - 1 fraction bits per axis (1/256 at width 3).</summary>
    public float Resolution => 1f / (1 << (Math.Clamp(MultiByteValue, 1, 8) * 3 - 1));

    /// <summary>
    /// Round a coordinate or a displacement to the nearest value the operand can carry. The
    /// encoder truncates, so an unrounded value lands up to a whole step low, and a chain of
    /// relative displacements drifts further with every link. A snapped value is coded exactly,
    /// so a tool can track where the decoder will really be.
    /// </summary>
    protected float Snap(float value)
    {
        float resolution = Resolution;
        return MathF.Floor(value / resolution + 0.5f) * resolution;
    }

    /// <summary>
    /// Give up the pointer gesture in progress (a second finger came down to pan or zoom, or
    /// the system took the pointer away) without committing it, and without dropping what the
    /// tool had already built: a polygon keeps the vertices placed so far.
    /// </summary>
    public virtual void AbortGesture()
    {
        IsDragging = false;
    }

    /// <summary>Whether the tool is currently in a drag operation.</summary>
    public bool IsDragging { get; protected set; }

    /// <summary>Start position of the current drag in NAPLPS coords.</summary>
    public float StartX { get; protected set; }
    public float StartY { get; protected set; }

    /// <summary>Current position during drag.</summary>
    public float CurrentX { get; protected set; }
    public float CurrentY { get; protected set; }

    /// <summary>
    /// Optional replacement action produced by the tool after a pointer release — used
    /// by SelectTool's drag-to-edit vertex handles, which MUTATE an existing command
    /// instead of APPENDING a new one. The ViewModel's commit path inspects this after
    /// <see cref="OnPointerReleased"/> returns and, if non-null, executes it through the
    /// undo manager before falling through to the add-commands path. Tools that don't
    /// edit-in-place leave this as null (the default).
    /// </summary>
    public virtual IEditorAction? PendingEditAction => null;

    /// <summary>True when this tool's next commit will produce filled geometry. The commit
    /// path uses this to prepend a TEXTURE command that carries the UI's current fill-pattern
    /// selection, so patterns actually take effect on blank files (which have no prior
    /// TEXTURE in the stream). Shape tools override this based on their IsFilled toggle.</summary>
    public virtual bool EmitsFilledGeometry => false;

    /// <summary>True when this tool's next commit will produce lines or outlines: LINE,
    /// INCREMENTAL LINE, and outlined RECTANGLE, POLYGON and ARC. Those are drawn in the
    /// line texture of the last TEXTURE command (X3.110 5.3.2.4.2), so the commit path
    /// prepends one when the stream is not at the line pattern picked in the side panel.</summary>
    public virtual bool EmitsLineGeometry => false;
}
