// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Tracks which NaplpsSequence belongs to which layer, plus which layer is active for
/// new commits. Assignments are keyed by object identity (NaplpsSequence reference) so
/// index shifts from inserts/removes don't matter. Unassigned commands report as being
/// in the first layer (kept as the perpetual "Background" fallback).
///
/// A layer is an editor idea; the NAPLPS stream has none. What a layer does:
///   hidden  its commands are not drawn (they are still in the file) and cannot be picked;
///   locked  its commands are drawn but cannot be picked, moved or erased;
///   order   the list order is a drawing order the user can ask for: moving a layer asks the
///           owner to regroup the stream (<see cref="MoveRequested"/>).
/// </summary>
public partial class LayerManager : ObservableObject
{
    [ObservableProperty]
    private ObservableCollection<LayerInfo> layers = [];

    /// <summary>Layer that receives newly-committed commands. Also the highlighted row
    /// in the Layers window.</summary>
    [ObservableProperty]
    private LayerInfo? activeLayer;

    private readonly Dictionary<NaplpsSequence, int> _assignment = new();
    private int _nextId = 1;

    /// <summary>Raised when a layer is shown, hidden, locked or unlocked: the picture, or
    /// what can be picked, has changed.</summary>
    public event Action? LayerStateChanged;

    /// <summary>
    /// Raised when the user asks to move a layer one place in the drawing order: -1 earlier
    /// (further back), +1 later (further forward). The owner regroups the command stream to
    /// match and moves the row; with no owner listening the row alone moves.
    /// </summary>
    public event Action<LayerInfo, int>? MoveRequested;

    /// <summary>Drop all layers + assignments — called on file close / new / load so each
    /// session starts from a known state.</summary>
    public void Reset()
    {
        foreach (var layer in Layers)
        {
            layer.PropertyChanged -= OnLayerPropertyChanged;
        }

        Layers.Clear();
        _assignment.Clear();
        _memo.Clear();
        ActiveLayer = null;
        _nextId = 1;
    }

    /// <summary>Create a fresh layer and make it active.</summary>
    public LayerInfo AddLayer(string name)
    {
        var layer = new LayerInfo { Id = _nextId++, Name = name, IsVisible = true };
        layer.PropertyChanged += OnLayerPropertyChanged;
        Layers.Add(layer);
        ActiveLayer = layer;
        return layer;
    }

    private void OnLayerPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LayerInfo.IsVisible) or nameof(LayerInfo.IsLocked))
        {
            LayerStateChanged?.Invoke();
        }
    }

    public void RemoveLayer(LayerInfo layer)
    {
        // Reassign the layer's commands back to the first remaining layer so the command
        // stream never has dangling ids — otherwise decompile would lose their membership.
        int? target = Layers.FirstOrDefault(l => l != layer)?.Id;
        if (target != null)
        {
            foreach (var key in _assignment.Where(kvp => kvp.Value == layer.Id).Select(kvp => kvp.Key).ToList())
            {
                _assignment[key] = target.Value;
            }
        }

        layer.PropertyChanged -= OnLayerPropertyChanged;
        Layers.Remove(layer);

        if (ActiveLayer == layer)
        {
            ActiveLayer = Layers.FirstOrDefault();
        }

        // The commands that were on a hidden layer are now on a visible one, or the reverse.
        LayerStateChanged?.Invoke();
    }

    /// <summary>Ask for <paramref name="layer"/> to move one place in the drawing order.</summary>
    public void RequestMove(LayerInfo layer, int delta)
    {
        if (MoveRequested != null)
        {
            MoveRequested(layer, delta);
            return;
        }

        int index = Layers.IndexOf(layer);
        int target = index + delta;

        if (index >= 0 && target >= 0 && target < Layers.Count)
        {
            Layers.Move(index, target);
        }
    }

    public void AssignCommand(NaplpsSequence seq, int layerId)
    {
        _assignment[seq] = layerId;
    }

    public void AssignCommand(NaplpsSequence seq)
    {
        if (ActiveLayer != null)
        {
            _assignment[seq] = ActiveLayer.Id;
        }
    }

    public bool HasAssignment(NaplpsSequence seq) => _assignment.ContainsKey(seq);

    /// <summary>Assignment for a command, falling back to the first layer's id when the
    /// command predates the layer system (e.g. opened an older file).</summary>
    public int GetLayerId(NaplpsSequence seq)
    {
        if (_assignment.TryGetValue(seq, out var id)) { return id; }
        return Layers.Count > 0 ? Layers[0].Id : 0;
    }

    public LayerInfo? GetLayer(int id) => Layers.FirstOrDefault(l => l.Id == id);

    /// <summary>Place of a command's layer in the list: its turn in the drawing order.</summary>
    public int RankOf(NaplpsSequence seq)
    {
        int id = GetLayerId(seq);

        for (int i = 0; i < Layers.Count; i++)
        {
            if (Layers[i].Id == id)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>False for a command on a hidden layer: it is not drawn.</summary>
    public bool IsVisible(NaplpsSequence seq) => GetLayer(GetLayerId(seq))?.IsVisible ?? true;

    /// <summary>False for a command on a hidden or locked layer: it cannot be picked.</summary>
    public bool IsEditable(NaplpsSequence seq)
    {
        var layer = GetLayer(GetLayerId(seq));
        return layer == null || (layer.IsVisible && !layer.IsLocked);
    }

    /// <summary>Walk the format's command list and assign anything that doesn't yet have
    /// a layer to the currently-active layer. Cheap self-healing so every AddCommandsAction
    /// path doesn't need explicit assignment plumbing.</summary>
    public void SyncAssignments(NaplpsFormat? format)
    {
        if (format == null || ActiveLayer == null) { return; }

        foreach (var seq in format.Commands)
        {
            if (!_assignment.ContainsKey(seq))
            {
                _assignment[seq] = ActiveLayer.Id;
            }
        }

        // Edits replace sequence objects; forget the ones that are gone.
        if (_assignment.Count > format.Commands.Count * 2 + 64)
        {
            var live = format.Commands.ToHashSet();

            foreach (var dead in _assignment.Keys.Where(key => !live.Contains(key)).ToList())
            {
                _assignment.Remove(dead);
            }
        }
    }

    // ---- Membership across edits -----------------------------------------------------------
    //
    // An edit that is not a plain append replaces sequence objects: the commands it re-codes,
    // moves or restores are new objects with no layer. Left alone they would all land on the
    // active layer. The view model brackets every such edit with these calls.

    private sealed class Memo
    {
        public int[]? Before;
        public int[]? After;
    }

    private readonly Dictionary<IEditorAction, Memo> _memo = new(ReferenceEqualityComparer.Instance);

    /// <summary>The layer of every command, by index. Take it before an edit runs.</summary>
    public int[] Capture(NaplpsFormat format) => [.. format.Commands.Select(GetLayerId)];

    private void Apply(int[] layerIds, NaplpsFormat format)
    {
        for (int i = 0; i < layerIds.Length && i < format.Commands.Count; i++)
        {
            _assignment[format.Commands[i]] = layerIds[i];
        }
    }

    /// <summary>
    /// After an action has run for the first time. <paramref name="before"/> is
    /// <see cref="Capture"/> from just before it. Commands the action re-coded or moved keep
    /// their layer; commands it added to set something up take the layer of the command they
    /// serve. (Appended commands are left for <see cref="SyncAssignments"/>: they belong on
    /// the active layer.)
    /// </summary>
    public void AfterExecute(IEditorAction action, int[] before, NaplpsFormat format)
    {
        // A layer move carries the regrouping of the stream inside it.
        var stream = action is LayerMoveAction move ? move.StreamAction : action;

        if (stream != null && stream is not AddCommandsAction)
        {
            if (stream is ReplaceRangeAction { Origin: { } origin } range)
            {
                for (int k = 0; k < origin.Count; k++)
                {
                    int now = range.Start + k;
                    int was = range.Start + origin[k];

                    if (origin[k] >= 0 && now < format.Commands.Count && was < before.Length)
                    {
                        _assignment[format.Commands[now]] = before[was];
                    }
                }
            }
            else if (before.Length == format.Commands.Count)
            {
                // Same commands in the same places, some re-coded.
                Apply(before, format);
            }

            // Whatever is still unassigned was added by the edit: it sets up the command after it.
            for (int i = format.Commands.Count - 2; i >= 0; i--)
            {
                if (!_assignment.ContainsKey(format.Commands[i]) && _assignment.TryGetValue(format.Commands[i + 1], out int next))
                {
                    _assignment[format.Commands[i]] = next;
                }
            }
        }

        _memo[action] = new Memo { Before = before, After = Capture(format) };
    }

    /// <summary>After an action has been undone. <paramref name="beforeUndo"/> is
    /// <see cref="Capture"/> from just before the undo.</summary>
    public void AfterUndo(IEditorAction action, int[] beforeUndo, NaplpsFormat format)
    {
        if (!_memo.TryGetValue(action, out var memo))
        {
            _memo[action] = memo = new Memo();
        }

        memo.After = beforeUndo;

        if (memo.Before != null && memo.Before.Length == format.Commands.Count)
        {
            Apply(memo.Before, format);
        }
    }

    /// <summary>After an action has been redone.</summary>
    public void AfterRedo(IEditorAction action, NaplpsFormat format)
    {
        if (_memo.TryGetValue(action, out var memo) && memo.After != null && memo.After.Length == format.Commands.Count)
        {
            Apply(memo.After, format);
        }
    }
}
