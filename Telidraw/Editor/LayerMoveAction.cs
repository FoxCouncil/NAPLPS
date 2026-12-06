// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Move a layer one or more places in the drawing order: regroup the command stream (the
/// part that changes the picture) and move the layer's row in the list, as one undo step.
/// </summary>
public class LayerMoveAction : IEditorAction
{
    private readonly LayerManager _manager;
    private readonly int _from;
    private readonly int _to;

    /// <summary>The regrouping of the stream, or null when the stream was already in the new order.</summary>
    public IEditorAction? StreamAction { get; }

    public LayerMoveAction(LayerManager manager, int from, int to, IEditorAction? streamAction)
    {
        _manager = manager;
        _from = from;
        _to = to;
        StreamAction = streamAction;
    }

    public void Execute(NaplpsFormat format)
    {
        StreamAction?.Execute(format);
        _manager.Layers.Move(_from, _to);
    }

    public void Undo(NaplpsFormat format)
    {
        StreamAction?.Undo(format);
        _manager.Layers.Move(_to, _from);
    }
}
