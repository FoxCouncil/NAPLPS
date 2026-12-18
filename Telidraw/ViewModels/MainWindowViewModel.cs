// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Avalonia.Platform.Storage;

using Telidraw.Editor;
using Telidraw.Editor.Tools;
using Telidraw.Services;
using Telidraw.Views;

namespace Telidraw.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private const string DEFAULT_APP_NAME = "Telidraw";

    private const string DEFAULT_NEW_FILE_NAME = "[Untitled]";

    private const string DEFAULT_NO_FILE_NAME = "Idle";

    [ObservableProperty]
    private Stretch imageStretch = Stretch.Uniform;

    /// <summary>Min/max canvas zoom (1.0 = fit-to-window baseline under Stretch.Uniform).</summary>
    public const double MinZoom = 0.1;
    public const double MaxZoom = 16.0;

    /// <summary>Independent zoom applied on top of the Stretch fit, via a RenderTransform on
    /// the canvas viewport. Because the transform is purely visual (layout bounds are
    /// unchanged), the coordinate mapper, grid, preview and reference overlay all keep
    /// working in unscaled space and scale along for free. Driven by Ctrl+scroll.</summary>
    [ObservableProperty]
    private double zoomFactor = 1.0;

    /// <summary>Pan offset (cell-space px) paired with <see cref="ZoomFactor"/> so Ctrl+scroll
    /// can zoom toward the cursor rather than the centre.</summary>
    [ObservableProperty]
    private double panX;

    [ObservableProperty]
    private double panY;

    [ObservableProperty]
    private Bitmap? canvasImage;

    /// <summary>
    /// Frees the canvas bitmap that a new one replaces. A bitmap holds the whole canvas in native
    /// memory (50 MB for 4096x3072), and one is made for every picture shown. Without this they
    /// are freed only when the garbage collector runs their finalizers, and during an animated
    /// draw the native memory can grow faster than that. The image control keeps its own
    /// reference to the bitmap it shows, so that bitmap stays valid until the control has drawn
    /// the new one.
    /// </summary>
    partial void OnCanvasImageChanged(Bitmap? oldValue, Bitmap? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue))
        {
            oldValue?.Dispose();
        }
    }

    /// <summary>
    /// The Animate setting. On from the start. It says that a page plays at the line speed when
    /// it is opened or drawn again on request (see <see cref="UpdateCanvas"/>). A change to the
    /// page never starts the play: the picture after an edit shows at once.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnimatedStatusVisible))]
    [NotifyPropertyChangedFor(nameof(IsStaticStatusVisible))]
    private bool isAnimated = true;

    /// <summary>
    /// The Palette Animation setting. On from the start. It is not in effect while the toolbox
    /// is open (see <see cref="IsPaletteAnimationActive"/>).
    /// </summary>
    [ObservableProperty]
    private bool isPaletteAnimationMode = true;

    /// <summary>
    /// True when the renderer draws with the live palette: the setting is on and the page is not
    /// being edited. An edit must show each command in the colours it was drawn with.
    /// </summary>
    private bool IsPaletteAnimationActive => IsPaletteAnimationMode && !IsEditorMode;

    /// <summary>
    /// The View > Toolbar setting: the top toolbar (frame buttons) also shows while the page is
    /// not being edited. Off from the start. In edit mode the toolbar shows whatever this
    /// setting is (see <see cref="IsTopToolbarVisible"/>), and the setting cannot be changed.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTopToolbarVisible))]
    private bool showTopToolbarOutsideEditMode;

    /// <summary>
    /// True when the top toolbar shows: always in edit mode (the toolbox is open), and outside
    /// edit mode when View > Toolbar is on.
    /// </summary>
    public bool IsTopToolbarVisible => IsEditorMode || ShowTopToolbarOutsideEditMode;

    /// <summary>
    /// True while the app fills the screen: the window is in full screen mode on a desktop, and
    /// the system bars are hidden where the app has no window (tablet, browser).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMenuVisible))]
    [NotifyPropertyChangedFor(nameof(IsStatusBarVisible))]
    private bool isFullscreen;

    /// <summary>
    /// True when the in-window menu shows. Full screen hides it outside edit mode: the picture
    /// gets the screen, and Escape or a double tap on the picture leaves full screen. In edit
    /// mode the menu stays, because a tap on the picture is a tool action there.
    /// </summary>
    public bool IsMenuVisible => !IsFullscreen || IsEditorMode;

    /// <summary>True when the status bar at the bottom shows. Full screen hides it.</summary>
    public bool IsStatusBarVisible => !IsFullscreen;

    /// <summary>
    /// Smooths shape edges in the preview. Off by default to match the device (and the renderer's
    /// own default): no videotex hardware anti-aliased, and ImageSharp's anti-aliased concave fill
    /// is not reproducible across CPU architectures, so anything exported or compared should stay
    /// hard-edged. See issue #45.
    /// </summary>
    [ObservableProperty]
    private bool isAntialiasEnabled;

    [ObservableProperty]
    private bool isLooping;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BaudRateDisplay))]
    private uint baudRate = NAPLPS.NaplpsBaud.Default;

    public string BaudRateDisplay => NAPLPS.NaplpsBaud.Describe((int)BaudRate);

    [ObservableProperty]
    private int totalFrames;

    [ObservableProperty]
    private int currentFrame;

    [ObservableProperty]
    private string canvasSize = "1024x768";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TitleBarDisplay))]
    private string titleBar = DEFAULT_APP_NAME + " [" + Program.Version + "]";

    [ObservableProperty]
    private string fileName = DEFAULT_NO_FILE_NAME;

    [ObservableProperty]
    private string bitWidth = "7-Bit";

    [ObservableProperty]
    private string fileSystemType = nameof(NaplpsSystemType.NAPLPS);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPageWorkAvailable))]
    private bool isFileLoaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TitleBarDisplay))]
    private bool isFileDirty;

    [ObservableProperty]
    private bool debugTextDrawing = Drawable.Options.DebugTextDrawing;

    private string loadedFilePath = string.Empty;

    private NaplpsFormat? loadedFile;

    private DrawContext? drawContext;

    private CancellationTokenSource? renderCancellationToken;

    private readonly SemaphoreSlim renderLock = new(1, 1);

    private IChildShell? sequenceWindow;
    private IChildShell? layersWindow;

    /// <summary>Editor-side layer management. Layers are a .td-only concept; the NAPLPS
    /// binary format has no layer semantics, so saves to .nap flatten them.</summary>
    public LayerManager LayerManager { get; } = new();

    // Blink animation timer
    private Avalonia.Threading.DispatcherTimer? blinkTimer;

    // Editor state
    private readonly UndoManager undoManager = new();

    private readonly SelectTool selectTool = new();
    private readonly MovePenTool movePenTool = new();
    private readonly LineTool lineTool = new();
    private readonly RectangleTool rectangleTool = new();
    private readonly PolygonTool polygonTool = new();
    private readonly ArcTool arcTool = new();
    private readonly TextTool textTool = new();
    private readonly FillTool fillTool = new();
    private readonly IncrementalLineTool incrementalLineTool = new();
    private readonly IncrementalPolygonTool incrementalPolygonTool = new();
    private readonly IncrementalPointTool incrementalPointTool = new();
    private readonly ReferenceTool referenceTool = new();
    private readonly EraserTool eraserTool = new();
    private readonly HandTool handTool = new();
    private readonly ZoomTool zoomTool = new();

    /// <summary>
    /// Give every tool what it needs to know about the file before it acts: the coordinate
    /// width in force at the end of the stream (where tool output is appended), and, for the
    /// tools that hit-test, the file itself. Called at the start of every gesture and commit,
    /// so a tool never works from a file that has since been closed, replaced or re-coded.
    /// </summary>
    private void SyncToolContext()
    {
        if (loadedFile == null)
        {
            return;
        }

        var editState = EditState;
        int coordinateWidth = Math.Max(1, (int)editState.MultiByteValue);

        EditorToolBase[] tools =
        [
            selectTool, movePenTool, lineTool, rectangleTool, polygonTool, arcTool, textTool,
            fillTool, incrementalLineTool, incrementalPolygonTool, incrementalPointTool, referenceTool, eraserTool,
        ];

        foreach (var tool in tools)
        {
            tool.MultiByteValue = coordinateWidth;
        }

        selectTool.Format = loadedFile;
        fillTool.Format = loadedFile;
        eraserTool.Format = loadedFile;

        // A raster sets the logical pel and the active field for itself, then puts back
        // what the file had.
        incrementalPointTool.SingleByteValue = editState.SingleByteValue;
        incrementalPointTool.Dimensionality = editState.Dimensionality;
        incrementalPointTool.RestoreLogicalPel = editState.LogicalPel;

        // Nothing on a hidden or locked layer can be picked.
        selectTool.Selectable = LayerManager.IsEditable;
        fillTool.Selectable = LayerManager.IsEditable;
        eraserTool.Selectable = LayerManager.IsEditable;
    }

    /// <summary>
    /// Exposes the TextTool instance to XAML so the Attributes panel can bind directly
    /// to its properties (CharWidth, CharHeight, Rotation, Path, Spacing, Interrow).
    /// </summary>
    public TextTool TextToolInstance => textTool;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectToolActive))]
    [NotifyPropertyChangedFor(nameof(IsMovePenToolActive))]
    [NotifyPropertyChangedFor(nameof(IsLineToolActive))]
    [NotifyPropertyChangedFor(nameof(IsRectangleToolActive))]
    [NotifyPropertyChangedFor(nameof(IsPolygonToolActive))]
    [NotifyPropertyChangedFor(nameof(IsArcToolActive))]
    [NotifyPropertyChangedFor(nameof(IsTextToolActive))]
    [NotifyPropertyChangedFor(nameof(IsFillToolActive))]
    [NotifyPropertyChangedFor(nameof(IsIncrementalLineToolActive))]
    [NotifyPropertyChangedFor(nameof(IsIncrementalPolygonToolActive))]
    [NotifyPropertyChangedFor(nameof(IsIncrementalPointToolActive))]
    [NotifyPropertyChangedFor(nameof(IsReferenceToolActive))]
    [NotifyPropertyChangedFor(nameof(IsEraserToolActive))]
    [NotifyPropertyChangedFor(nameof(IsHandToolActive))]
    [NotifyPropertyChangedFor(nameof(IsZoomToolActive))]
    [NotifyPropertyChangedFor(nameof(ActiveToolName))]
    private EditorToolBase activeTool;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTopToolbarVisible))]
    [NotifyPropertyChangedFor(nameof(IsMenuVisible))]
    private bool isEditorMode;

    /// <summary>Optional reference image shown behind the NAPLPS canvas so the user can
    /// draw on top of a photo / sketch. Persisted to .td as a `// ref-image: ...` comment.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReferenceImageLoaded))]
    private ReferenceImage? referenceImage;

    public bool IsReferenceImageLoaded => ReferenceImage != null;

    [ObservableProperty]
    private bool isFilledMode = true;

    [ObservableProperty]
    private byte editorForegroundIndex = 7; // White

    [ObservableProperty]
    private byte editorBackgroundIndex = 0; // Black

    [ObservableProperty]
    private ToolPreview? editorPreview;

    [ObservableProperty]
    private GridSettings gridSettings = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCommandSelected))]
    [NotifyPropertyChangedFor(nameof(SelectedCommandName))]
    [NotifyPropertyChangedFor(nameof(SelectedCommandOpcodeHex))]
    [NotifyPropertyChangedFor(nameof(SelectedCommandOperandsHex))]
    [NotifyPropertyChangedFor(nameof(SelectedCommandSummary))]
    private int selectedCommandIndex = -1;

    /// <summary>Count of parse errors in the currently-loaded file. Surfaced in the status
    /// bar; when > 0 the user can click the indicator to jump to the first offending command.
    /// Refreshes on file load via <see cref="NotifyFileDiagnostics"/>.</summary>
    public int LoadedFileErrorCount => loadedFile?.Errors.Count(e => e.Severity == NAPLPS.NaplpsErrorSeverity.Error) ?? 0;

    /// <summary>Tooltip-friendly multi-line summary of every parse error in the file.</summary>
    public string LoadedFileErrorSummary
    {
        get
        {
            if (loadedFile == null || loadedFile.Errors.Count == 0) { return "No parse errors"; }
            return string.Join("\n", loadedFile.Errors.Take(20).Select(e => $"[{e.Severity}] {e.Message}"))
                + (loadedFile.Errors.Count > 20 ? $"\n... and {loadedFile.Errors.Count - 20} more" : "");
        }
    }

    public bool HasFileErrors => LoadedFileErrorCount > 0;

    /// <summary>Call after any reassignment of <see cref="loadedFile"/> so the status-bar
    /// diagnostics indicator and any other file-derived bindings refresh.</summary>
    private void NotifyFileDiagnostics()
    {
        OnPropertyChanged(nameof(LoadedFileErrorCount));
        OnPropertyChanged(nameof(LoadedFileErrorSummary));
        OnPropertyChanged(nameof(HasFileErrors));
    }

    /// <summary>
    /// Nudge the selection one coordinate step in the requested direction. Param is "Left" /
    /// "Right" / "Up" / "Down". One undo step; see <see cref="NudgeSelection"/>.
    /// </summary>
    [RelayCommand]
    private Task NudgeSelected(string direction)
    {
        return NudgeSelection(direction, far: false);
    }

    [RelayCommand]
    private void JumpToFirstError()
    {
        if (loadedFile == null || loadedFile.Errors.Count == 0) { return; }
        var first = loadedFile.Errors[0];
        if (first.StreamPosition.HasValue)
        {
            // Walk the command list until cumulative byte offset reaches the error position.
            long pos = 0;
            for (int i = 0; i < loadedFile.Commands.Count; i++)
            {
                long len = 1 + loadedFile.Commands[i].Command.Operands.Count;
                if (pos + len > first.StreamPosition.Value)
                {
                    SelectedCommandIndex = i;
                    return;
                }
                pos += len;
            }
        }
    }

    /// <summary>True when the user has clicked a command in the canvas/sequence pane and
    /// the index points at a real command in the loaded file. Drives visibility of the
    /// "Selection" inspector section in the Properties panel.</summary>
    public bool IsCommandSelected => GetSelectedCommandSafe() != null;

    public string SelectedCommandName
    {
        get
        {
            var cmd = GetSelectedCommandSafe();
            if (cmd == null) { return "—"; }
            var d = NAPLPS.CommandRegistry.GetByType(cmd.GetType());
            return d?.Name ?? cmd.GetType().Name;
        }
    }

    public string SelectedCommandOpcodeHex
    {
        get
        {
            var cmd = GetSelectedCommandSafe();
            return cmd != null ? $"0x{cmd.OpCode:X2} ({cmd.OpCode})" : "—";
        }
    }

    public string SelectedCommandOperandsHex
    {
        get
        {
            var cmd = GetSelectedCommandSafe();
            if (cmd == null || cmd.Operands.Count == 0) { return "(none)"; }
            return string.Join(' ', cmd.Operands.Select(b => b.ToString("X2")));
        }
    }

    /// <summary>Type-specific decoded summary of the selected command — domain sv/mv/dim,
    /// field origin/dims, color index, etc. Falls back to empty string for commands without
    /// a useful inline summary (the operand-byte listing covers those).</summary>
    public string SelectedCommandSummary => BuildSelectedCommandSummary();

    // ---- Editable selection-inspector fields ------------------------------------------
    // Populated by OnSelectedCommandIndexChanged based on the selected command's type.
    // The XAML binds per-type panels to these; the user hits Apply to fire a
    // ReplaceCommandAction that re-emits the command with the edited values at the same
    // stream index — byte-exact undo/redo preserved.

    [ObservableProperty] private double editSelectedX;
    [ObservableProperty] private double editSelectedY;
    [ObservableProperty] private int editSelectedColorFg;
    [ObservableProperty] private int editSelectedColorBg;
    [ObservableProperty] private int editSelectedDomainSv = 1;
    [ObservableProperty] private int editSelectedDomainMv = 3;
    [ObservableProperty] private int editSelectedDomainDim = 2;

    /// <summary>Selected command is a single-vertex geometric op (PointSet/Point/Line absolute)
    /// whose X/Y operands can be edited in the inspector.</summary>
    public bool IsSelectedSingleVertex
    {
        get
        {
            var cmd = GetSelectedCommandSafe();
            return cmd is NAPLPS.Commands.PointSetAbsoluteCommand
                or NAPLPS.Commands.PointAbsoluteCommand
                or NAPLPS.Commands.LineAbsoluteCommand;
        }
    }

    public bool IsSelectedSelectColor => GetSelectedCommandSafe() is NAPLPS.Commands.SelectColorCommand;
    public bool IsSelectedDomain => GetSelectedCommandSafe() is NAPLPS.Commands.DomainCommand;

    /// <summary>Re-populate the editable fields whenever the selection changes.</summary>
    partial void OnSelectedCommandIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsSelectedSingleVertex));
        OnPropertyChanged(nameof(IsSelectedSelectColor));
        OnPropertyChanged(nameof(IsSelectedDomain));

        // Keep the SelectTool's own selection list in step with the VM's single-index state
        // and refresh the canvas outline. This way a selection change from any source —
        // sequence panel click, error-jump, keyboard nav — shows the blue outline on the canvas.
        if (selectTool.SelectedIndex != value)
        {
            selectTool.SelectedIndex = value;
        }
        if (ActiveTool is SelectTool stActive)
        {
            EditorPreview = stActive.GetPreview();
        }

        var cmd = GetSelectedCommandSafe();
        if (cmd == null || loadedFile == null) { return; }

        var seq = loadedFile.Commands[SelectedCommandIndex];
        int mv = Math.Max(1, (int)seq.State.MultiByteValue);

        switch (cmd)
        {
            case NAPLPS.Commands.PointSetAbsoluteCommand:
            case NAPLPS.Commands.PointAbsoluteCommand:
            case NAPLPS.Commands.LineAbsoluteCommand when cmd.Operands.Count >= mv:
            {
                var (x, y) = NAPLPS.NaplpsEncoder.DecodeVertex2D(new NAPLPS.NaplpsOperands(cmd.Operands.GetRange(0, mv)), multiByteValue: mv);
                EditSelectedX = x;
                EditSelectedY = y;
                break;
            }
            case NAPLPS.Commands.SelectColorCommand sc when sc.Operands.Count >= 1:
            {
                EditSelectedColorFg = NAPLPS.NaplpsUtils.ConvertBitsToByte([sc.Operands[0, 3], sc.Operands[0, 4], sc.Operands[0, 5], sc.Operands[0, 6]]);
                if (sc.Operands.Count >= 2)
                {
                    EditSelectedColorBg = NAPLPS.NaplpsUtils.ConvertBitsToByte([sc.Operands[1, 3], sc.Operands[1, 4], sc.Operands[1, 5], sc.Operands[1, 6]]);
                }
                break;
            }
            case NAPLPS.Commands.DomainCommand dc when dc.Operands.Count >= 1:
            {
                var (sv, mvByte, dim) = NAPLPS.Commands.DomainCommand.ProcessFixedByte(dc.Operands);
                EditSelectedDomainSv = sv;
                EditSelectedDomainMv = mvByte;
                EditSelectedDomainDim = dim;
                break;
            }
        }
    }

    /// <summary>Apply the inspector's edits to the selected command by building new operands
    /// and replacing it in place. Undo restores the prior byte-exact state.</summary>
    [RelayCommand]
    private async Task ApplySelectedEdit()
    {
        if (loadedFile == null || SelectedCommandIndex < 0 || SelectedCommandIndex >= loadedFile.Commands.Count) { return; }
        var seq = loadedFile.Commands[SelectedCommandIndex];
        var cmd = seq.Command;
        int mv = Math.Max(1, (int)seq.State.MultiByteValue);

        NAPLPS.NaplpsOperands? newOps = null;

        switch (cmd)
        {
            case NAPLPS.Commands.PointSetAbsoluteCommand:
            case NAPLPS.Commands.PointAbsoluteCommand:
            case NAPLPS.Commands.LineAbsoluteCommand:
            {
                newOps = NAPLPS.NaplpsEncoder.EncodeVertex2D((float)EditSelectedX, (float)EditSelectedY, mv);
                break;
            }
            case NAPLPS.Commands.SelectColorCommand sc:
            {
                newOps = sc.Operands.Count >= 2
                    ? NAPLPS.NaplpsEncoder.EncodeSelectColorForegroundBackground((byte)EditSelectedColorFg, (byte)EditSelectedColorBg)
                    : NAPLPS.NaplpsEncoder.EncodeSelectColorForeground((byte)EditSelectedColorFg);
                break;
            }
            case NAPLPS.Commands.DomainCommand:
            {
                newOps = new NAPLPS.NaplpsOperands { NAPLPS.NaplpsEncoder.EncodeDomainFixedByte((byte)EditSelectedDomainSv, (byte)EditSelectedDomainMv, (byte)EditSelectedDomainDim) };
                break;
            }
        }

        if (newOps == null) { return; }

        var action = new Editor.ReplaceCommandAction(loadedFile, SelectedCommandIndex, cmd.OpCode, newOps);
        ExecuteEdit(action);
        IsFileDirty = true;
        BuildDrawContext();
        await UpdateCanvas();

        // Refresh the read-only inspector display so the hex/summary lines reflect the edit.
        OnPropertyChanged(nameof(SelectedCommandOperandsHex));
        OnPropertyChanged(nameof(SelectedCommandSummary));
    }

    private NAPLPS.Commands.NaplpsCommand? GetSelectedCommandSafe()
    {
        if (loadedFile == null || SelectedCommandIndex < 0 || SelectedCommandIndex >= loadedFile.Commands.Count)
        {
            return null;
        }
        return loadedFile.Commands[SelectedCommandIndex].Command;
    }

    private string BuildSelectedCommandSummary()
    {
        var cmd = GetSelectedCommandSafe();
        if (cmd == null) { return string.Empty; }

        switch (cmd)
        {
            case NAPLPS.Commands.AsciiCharCommand ac:
                return $"char '{ac.AsciiCharacter}'" + (ac.IsNonSpacing ? " (non-spacing accent)" : "");
            case NAPLPS.Commands.DomainCommand dc when dc.Operands.Count >= 1:
            {
                var (sv, mv, dim) = NAPLPS.Commands.DomainCommand.ProcessFixedByte(dc.Operands);
                return $"sv={sv} mv={mv} dim={dim}";
            }
            case NAPLPS.Commands.SelectColorCommand sc when sc.Operands.Count >= 1:
            {
                byte fg = NAPLPS.NaplpsUtils.ConvertBitsToByte([sc.Operands[0, 3], sc.Operands[0, 4], sc.Operands[0, 5], sc.Operands[0, 6]]);
                return $"fg={fg}" + (sc.Operands.Count >= 2 ? $" bg={NAPLPS.NaplpsUtils.ConvertBitsToByte([sc.Operands[1, 3], sc.Operands[1, 4], sc.Operands[1, 5], sc.Operands[1, 6]])}" : "");
            }
            case NAPLPS.Commands.WaitCommand wc when wc.IsValid:
                return $"wait {wc.WaitTime}";
            case NAPLPS.Commands.IncrementalFieldCommand fc when fc.Operands.Count == 0:
                return "(reset to full screen)";
            default:
                return string.Empty;
        }
    }

    /// <summary>
    /// NAPLPS-normalized cursor coordinates updated on canvas pointer-move.
    /// Bind to a status-bar TextBlock to surface the user's current pointer position.
    /// </summary>
    [ObservableProperty]
    private string coordReadout = string.Empty;

    /// <summary>Status-bar guidance for the active tool (arc click stages, incremental sample
    /// counts, etc.). Empty = nothing to show. Driven from the active tool's ToolHint.</summary>
    [ObservableProperty]
    private string toolHint = string.Empty;

    /// <summary>True while the macro recorder is actively capturing tool commits into the macro buffer.</summary>
    [ObservableProperty]
    private bool isMacroRecording;

    /// <summary>
    /// The character slot the current recording will be saved into when StopMacroRecording
    /// fires. Defaults to 'A'; user can change it before starting a new recording.
    /// </summary>
    [ObservableProperty]
    private char macroRecordingSlot = 'A';

    /// <summary>Buffered raw bytes of the in-progress macro recording. Flushed on StopMacroRecording.</summary>
    private readonly List<byte> _macroRecordingBuffer = [];

    /// <summary>
    /// The Telidraw source text for the currently loaded file. Decompiled automatically
    /// from .nap on load; editable in the text pane. Changes trigger a debounced recompile
    /// that updates the canvas. For .td files, this is the source-of-truth.
    /// </summary>
    [ObservableProperty]
    private string telidrawSource = string.Empty;

    /// <summary>Set by the text-pane edit handler; cleared after recompile fires.</summary>
    private bool _telidrawSourceDirty;

    /// <summary>
    /// Set true while programmatically updating <see cref="TelidrawSource"/> (FileLoad,
    /// SyncTelidrawFromFormat, decompile-after-tool). Prevents <see cref="OnTelidrawSourceChanged"/>
    /// from interpreting our own write as a user keystroke and triggering a recompile/feedback loop.
    /// </summary>
    private bool _suppressTelidrawRecompile;

    /// <summary>Whether the Telidraw text pane is visible (toggle via View menu or button).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TelidrawColumnWidth))]
    [NotifyPropertyChangedFor(nameof(TelidrawSplitterWidth))]
    private bool isTelidrawPaneVisible;

    /// <summary>GridLength for the Telidraw column: 400px when visible, 0 when hidden.
    /// Bound by the main layout so the column doesn't reserve space when the pane is off
    /// (otherwise the canvas leaves blackspace between itself and the right edge).</summary>
    public Avalonia.Controls.GridLength TelidrawColumnWidth =>
        IsTelidrawPaneVisible ? new Avalonia.Controls.GridLength(400) : new Avalonia.Controls.GridLength(0);

    /// <summary>GridLength for the splitter column: 4px when Telidraw pane visible, 0 otherwise.</summary>
    public Avalonia.Controls.GridLength TelidrawSplitterWidth =>
        IsTelidrawPaneVisible ? new Avalonia.Controls.GridLength(4) : new Avalonia.Controls.GridLength(0);

    [ObservableProperty]
    private IBrush foregroundColorBrush = new SolidColorBrush(Avalonia.Media.Colors.White);

    [ObservableProperty]
    private IBrush backgroundColorBrush = new SolidColorBrush(Avalonia.Media.Colors.Black);

    [ObservableProperty]
    private ObservableCollection<PaletteColor> paletteColors = [];

    [ObservableProperty]
    private ObservableCollection<DiagnosticItem> diagnosticItems = [];

    [ObservableProperty]
    private bool hasDiagnostics;

    [ObservableProperty]
    private int errorCount;

    [ObservableProperty]
    private int warningCount;

    [ObservableProperty]
    private bool isDiagnosticsPanelVisible;

    public string TitleBarDisplay => IsFileDirty ? $"*{TitleBar}" : TitleBar;

    public bool IsSelectToolActive => ActiveTool is SelectTool;
    public bool IsMovePenToolActive => ActiveTool is MovePenTool;
    public bool IsLineToolActive => ActiveTool is LineTool;
    public bool IsRectangleToolActive => ActiveTool is RectangleTool;
    public bool IsPolygonToolActive => ActiveTool is PolygonTool;
    public bool IsArcToolActive => ActiveTool is ArcTool;
    public bool IsTextToolActive => ActiveTool is TextTool;
    public bool IsFillToolActive => ActiveTool is FillTool;
    public bool IsIncrementalLineToolActive => ActiveTool is IncrementalLineTool;
    public bool IsIncrementalPolygonToolActive => ActiveTool is IncrementalPolygonTool;
    public bool IsIncrementalPointToolActive => ActiveTool is IncrementalPointTool;
    public bool IsReferenceToolActive => ActiveTool is ReferenceTool;
    public bool IsEraserToolActive => ActiveTool is EraserTool;
    public bool IsHandToolActive => ActiveTool is HandTool;
    public bool IsZoomToolActive => ActiveTool is ZoomTool;
    public string ActiveToolName => ActiveTool?.Name ?? "Select";

    public MainWindowViewModel()
    {
        activeTool = selectTool;
        InitializePalette();

        LayerManager.LayerStateChanged += OnLayerStateChanged;
        LayerManager.MoveRequested += OnLayerMoveRequested;
    }

    // ---- Layers ---------------------------------------------------------------------------

    /// <summary>A layer was shown, hidden, locked or unlocked: redraw, and let go of a
    /// selection that may now be on a layer that cannot be picked.</summary>
    private void OnLayerStateChanged()
    {
        if (loadedFile == null || !IsFileLoaded)
        {
            return;
        }

        ClearSelection();
        BuildDrawContext();
        _ = UpdateCanvas();
    }

    /// <summary>
    /// The user moved a layer in the list. In a stream with no layers that means drawing its
    /// shapes earlier or later: regroup the commands to match, as one undo step. Refused,
    /// with the row left where it was, when that cannot be done without changing a shape.
    /// </summary>
    private async void OnLayerMoveRequested(LayerInfo layer, int delta)
    {
        int index = LayerManager.Layers.IndexOf(layer);
        int target = index + delta;

        if (index < 0 || target < 0 || target >= LayerManager.Layers.Count)
        {
            return;
        }

        if (loadedFile == null)
        {
            LayerManager.Layers.Move(index, target);
            return;
        }

        var order = LayerManager.Layers.ToList();
        order.RemoveAt(index);
        order.Insert(target, layer);

        int Rank(NaplpsSequence sequence)
        {
            int id = LayerManager.GetLayerId(sequence);
            int rank = order.FindIndex(candidate => candidate.Id == id);
            return rank < 0 ? 0 : rank;
        }

        var edit = SelectionEditor.PlanLayerOrder(loadedFile, Rank, out bool alreadyInOrder);

        if (edit == null && !alreadyInOrder)
        {
            ToolHint = "Layers: this order cannot be drawn without changing the picture.";
            return;
        }

        ClearSelection();
        ExecuteEdit(new LayerMoveAction(LayerManager, index, target, edit?.Action));
        IsFileDirty = true;
        BuildDrawContext();
        await UpdateCanvas();
        SyncTelidrawFromFormat();
    }

    /// <summary>
    /// Run an edit that is more than a plain append, carrying layer membership across it:
    /// such an edit replaces command objects, and membership is keyed on them.
    /// </summary>
    /// <summary>
    /// How many commands of the stream the canvas shows while the user has stepped back to
    /// an earlier frame; null when it shows the whole stream. A stroke drawn then goes into
    /// the stream at that place (see <see cref="SelectionEditor.PlanInsert"/>), and the
    /// frame moves on past it, so the next stroke follows it.
    /// </summary>
    private int? editFrame;

    /// <summary>For each insertion made at an earlier frame: the frame it was made at and
    /// the frame after it, so that undo and redo put the canvas back where it was.</summary>
    private readonly Dictionary<IEditorAction, (int Before, int After)> insertFrames = [];

    /// <summary>Index at which the next stroke goes into the stream, or null to append.</summary>
    private int? InsertAt => loadedFile != null && editFrame is int frame && frame >= 1 && frame < loadedFile.Commands.Count ? frame : null;

    /// <summary>The decoder state the next stroke meets: that of the insertion point, or
    /// the end of the stream.</summary>
    private NaplpsState EditState => InsertAt is int at ? loadedFile!.Commands[at].State : loadedFile!.State;

    /// <summary>Note that the canvas now shows the first <paramref name="shown"/> commands.</summary>
    private void SetEditFrame(int shown)
    {
        editFrame = loadedFile != null && shown >= 1 && shown < loadedFile.Commands.Count ? shown : null;
    }

    private void ExecuteEdit(IEditorAction action)
    {
        if (loadedFile == null)
        {
            return;
        }

        var layers = LayerManager.Capture(loadedFile);
        undoManager.Execute(action, loadedFile);
        LayerManager.AfterExecute(action, layers, loadedFile);
    }

    #region File Menu Handlers

    [RelayCommand]
    private async Task New()
    {
        if (!await PromptSaveIfDirty())
        {
            return;
        }

        await FileNew();

        // Auto-open the editor toolbox on a fresh document so the user lands directly in
        // authoring mode without having to enable it from the View menu.
        IsEditorMode = true;

        await UpdateCanvas();
    }

    // The command runs until the play of the page ends. It stays available in that time:
    // without this the menu item and the toolbar button are off while a page plays.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Open()
    {
        if (!await PromptSaveIfDirty())
        {
            return;
        }

        var storageProvider = Shell.StorageProvider;

        if (storageProvider == null)
        {
            return;
        }

        var fileTypes = new FilePickerFileType[]
        {
            new("NAPLPS Files") { Patterns = ["*.nap", "*.naplps"] },
            new("Telidraw Source") { Patterns = ["*.td"] },
            new("All Files") { Patterns = ["*.*"] }
        };

        var options = new FilePickerOpenOptions
        {
            Title = "Open NAPLPS File",
            FileTypeFilter = fileTypes,
            AllowMultiple = false // TODO: Billboards
        };

        var result = await storageProvider.OpenFilePickerAsync(options);

        if (result.Count > 0)
        {
            await FileLoad(await StorageIo.GetReadablePathAsync(result[0]));
        }
    }

    /// <summary>
    /// Pick a .nap from the repo's example corpus and load it like any file. The corpus is
    /// either served next to the WASM bundle (browser) or bundled in the app (iOS).
    /// </summary>
    // The command runs until the play of the page ends. It stays available in that time:
    // without this the menu item and the toolbar button are off while a page plays.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task OpenExample()
    {
        if (!Shell.HasExampleCorpus)
        {
            return;
        }

        if (!await PromptSaveIfDirty())
        {
            return;
        }

        var relativePath = await Views.ExamplesView.PromptAsync();

        if (relativePath == null)
        {
            return;
        }

        await LoadFromSiteAsync(relativePath);
    }

    /// <summary>
    /// Fetch a corpus file served next to the WASM bundle and load it. Backs both the
    /// example picker and the gallery's "Open in editor" deep link (?open=Examples/...).
    /// Same-origin corpus paths only - this is a document loader, not a URL fetcher.
    /// With a bundled corpus the file is loaded straight from the app bundle instead.
    /// </summary>
    public async Task LoadFromSiteAsync(string relativePath)
    {
        if (relativePath.Contains("://") || relativePath.StartsWith("//") || relativePath.Contains(".."))
        {
            return;
        }

        if (Shell.BundledExamplesDirectory is { } bundleRoot)
        {
            var bundled = IOPath.Combine(bundleRoot, relativePath);

            if (!System.IO.File.Exists(bundled))
            {
                await Shell.ShowMessageAsync("Error", $"Example not found: {relativePath}");
                return;
            }

            // The bundle is read-only, but that is fine: under a single-view lifetime every
            // save goes through a picker, never back to the loaded path.
            await FileLoad(bundled);
            return;
        }

        if (Shell.BaseUri is not { } baseUri)
        {
            return;
        }

        try
        {
            using var http = new System.Net.Http.HttpClient();
            var bytes = await http.GetByteArrayAsync(new Uri(baseUri, relativePath));

            var staged = IOPath.Combine(IOPath.GetTempPath(), IOPath.GetFileName(relativePath));
            await System.IO.File.WriteAllBytesAsync(staged, bytes);

            await FileLoad(staged);
        }
        catch (Exception ex)
        {
            await Shell.ShowMessageAsync("Error", $"Failed to fetch example: {ex.Message}");
        }
    }

    /// <summary>
    /// Opens a file handed to the app from outside the picker (Finder open, drag onto the Dock
    /// icon, "Open With"). Same dirty-check-then-load path as the in-app File > Open.
    /// </summary>
    public async Task OpenExternalFile(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !System.IO.File.Exists(filePath))
        {
            return;
        }

        if (!await PromptSaveIfDirty())
        {
            return;
        }

        await FileLoad(filePath);
    }

    [RelayCommand]
    private async Task Save()
    {
        if (loadedFile == null || Shell.StorageProvider == null)
        {
            return;
        }

        // A picker is needed for a never-saved document, and always under a single-view
        // lifetime: the browser has no in-place file to overwrite, so every save streams
        // through a picked storage item (a download or File System Access write).
        if (loadedFilePath == DEFAULT_NEW_FILE_NAME || Shell.IsSingleView)
        {
            var fileTypes = new FilePickerFileType[]
            {
            new("NAPLPS Files")
            {
                Patterns = ["*.nap"]
            }
            };

            var options = new FilePickerSaveOptions
            {
                Title = "Save NAPLPS File",
                FileTypeChoices = fileTypes,
                DefaultExtension = "nap",
                SuggestedFileName = IOPath.GetFileName(loadedFilePath)
            };

            var result = await Shell.StorageProvider.SaveFilePickerAsync(options);

            if (result == null)
            {
                return;
            }

            await StorageIo.WriteBytesAsync(result, loadedFile.ToBytes());

            if (result.TryGetLocalPath() is { } localPath)
            {
                loadedFilePath = localPath;
            }

            FileName = result.Name;
            TitleBar = $"{FileName} - {DEFAULT_APP_NAME} [{Program.Version}]";
            IsFileDirty = false;

            return;
        }

        loadedFile.Save(loadedFilePath);

        IsFileDirty = false;
    }

    [RelayCommand]
    private async Task SaveAs()
    {
        if (loadedFile == null || Shell.StorageProvider == null)
        {
            return;
        }

        var fileTypes = new FilePickerFileType[]
        {
            new("NAPLPS Files") { Patterns = ["*.nap"] },
            new("Telidraw Source") { Patterns = ["*.td"] }
        };

        var options = new FilePickerSaveOptions
        {
            Title = "Save NAPLPS File As",
            FileTypeChoices = fileTypes,
            DefaultExtension = "nap",
            SuggestedFileName = IOPath.GetFileName(loadedFilePath)
        };

        var result = await Shell.StorageProvider.SaveFilePickerAsync(options);

        if (result != null)
        {
            if (result.Name.EndsWith(".td", StringComparison.OrdinalIgnoreCase))
            {
                // Save as Telidraw source — decompile the current format to text.
                var tdSource = NAPLPS.Telidraw.Decompiler.Decompile(loadedFile);
                // Layer membership is a .td-only concept; inject structured comments so
                // reloading this file restores the layer table + per-command assignment.
                // Binary .nap has no comment facility, so layers collapse on .nap save.
                tdSource = LayerSerializer.InjectLayerMarkers(tdSource, loadedFile, LayerManager);
                // Preserve the reference-image overlay across reloads by stamping a
                // structured comment at the top of the source. The compiler's lexer
                // already skips // comments, so this doesn't affect parsing.
                tdSource = ReferenceImageSerializer.Prepend(tdSource, ReferenceImage);
                await StorageIo.WriteTextAsync(result, tdSource);
            }
            else
            {
                await StorageIo.WriteBytesAsync(result, loadedFile.ToBytes());
            }

            if (result.TryGetLocalPath() is { } localPath)
            {
                loadedFilePath = localPath;
            }

            FileName = result.Name;
            TitleBar = $"{FileName} - {DEFAULT_APP_NAME} [{Program.Version}]";
            IsFileDirty = false;
        }
    }

    /// <summary>
    /// Returns true if it's safe to proceed (user saved or chose Don't Save).
    /// Returns false if user cancelled.
    /// </summary>
    private async Task<bool> PromptSaveIfDirty()
    {
        if (!IsFileDirty || Shell.TopLevel == null)
        {
            return true;
        }

        var result = await Program.ShowQuestionDialogBox(
            "Unsaved Changes",
            "You have unsaved changes. Do you want to save before continuing?");

        if (result)
        {
            await Save();
        }

        // Always proceed (Yes=saved, No=discard)
        return true;
    }

    [RelayCommand]
    private async Task Close()
    {
        if (!await PromptSaveIfDirty())
        {
            return;
        }

        // Without this the next bytes of an open stream load the page again.
        await DisconnectFromStreamAsync();

        FileClose();
    }

    /// <summary>Pick a raster image and install it as the reference overlay. The image
    /// sits behind the NAPLPS canvas at user-adjustable position/size; switch to the
    /// Reference tool to drag it around or resize via the bottom-right corner handle.</summary>
    [RelayCommand]
    private async Task LoadReferenceImageFile()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (Shell.StorageProvider == null) { return; }

        var picker = await Shell.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Load Reference Image",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new Avalonia.Platform.Storage.FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif"] }
            ]
        });
        if (picker.Count == 0) { return; }

        var path = await StorageIo.GetReadablePathAsync(picker[0]);
        SetReferenceImage(path, x: 0f, y: 0f, width: 1f, height: 0.75f, opacity: 0.5, visible: true);
    }

    [RelayCommand]
    private void ClearReferenceImage()
    {
        ReferenceImage = null;
        referenceTool.Image = null;
    }

    /// <summary>Build a ReferenceImage from disk + the given layout state, and install it.
    /// Shared by the file-picker flow and the .td comment restore path.</summary>
    private void SetReferenceImage(string path, float x, float y, float width, float height, double opacity, bool visible)
    {
        try
        {
            var bmp = new Bitmap(path);
            ReferenceImage = new ReferenceImage
            {
                SourcePath = path,
                Bitmap     = bmp,
                X          = x,
                Y          = y,
                Width      = width,
                Height     = height,
                Opacity    = opacity,
                IsVisible  = visible,
            };
            referenceTool.Image = ReferenceImage;
        }
        catch
        {
            // Silent on malformed / missing files — the user sees no overlay, which is the
            // sensible outcome. A toast would be nicer but we don't have one yet.
            ReferenceImage = null;
            referenceTool.Image = null;
        }
    }

    /// <summary>
    /// Import an SVG file as Telidraw source. Parses the SVG path commands into a `.td`
    /// string, then compiles that into a new NaplpsFormat so the canvas renders it.
    /// Subset support (M/L/H/V/Z) — beziers approximate as line-to-endpoint.
    /// </summary>
    [RelayCommand]
    private async Task ImportSvg()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (Shell.StorageProvider == null) { return; }

        var picker = await Shell.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import SVG",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("SVG") { Patterns = ["*.svg"] }]
        });
        if (picker.Count == 0) { return; }

        var svgXml = await System.IO.File.ReadAllTextAsync(await StorageIo.GetReadablePathAsync(picker[0]));
        var td = NAPLPS.Import.SvgImporter.ToTelidraw(svgXml);

        await ImportTelidraw(td);
    }

    /// <summary>
    /// Import a bitmap (PNG/JPG/BMP/GIF) as a quantized 40x30 cell-grid Telidraw scene.
    /// Resizes and nearest-color-matches against the current palette defaults.
    /// </summary>
    [RelayCommand]
    private async Task ImportBitmap()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (Shell.StorageProvider == null) { return; }

        var picker = await Shell.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import Bitmap",
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif"] }]
        });
        if (picker.Count == 0) { return; }

        var td = NAPLPS.Import.BitmapImporter.ToTelidraw(await StorageIo.GetReadablePathAsync(picker[0]));
        await ImportTelidraw(td);
    }

    /// <summary>
    /// Put imported Telidraw source into the document at the frame the canvas shows: into
    /// the stream at that place when it is an earlier frame, at the end when it is the last
    /// one. Nothing that is drawn after that place changes. With no document open the
    /// import becomes the document.
    /// </summary>
    public async Task ImportTelidraw(string td)
    {
        if (loadedFile == null || !IsFileLoaded)
        {
            await LoadTelidrawSource(td);
            return;
        }

        if (LayerManager.ActiveLayer is { } target && (!target.IsVisible || target.IsLocked))
        {
            ToolHint = target.IsVisible
                ? $"Layer \"{target.Name}\" is locked: nothing was imported. Unlock it, or pick another layer."
                : $"Layer \"{target.Name}\" is hidden: nothing was imported. Show it, or pick another layer.";
            return;
        }

        List<(byte opcode, NaplpsOperands operands)> commands;

        try
        {
            commands = DocumentImport.Fragment(td, EditState);
        }
        catch (System.Exception ex)
        {
            NetworkStatus = $"Import failed: {ex.Message}";
            return;
        }

        if (commands.Count == 0)
        {
            return;
        }

        IsEditorMode = true;

        if (InsertAt is int at)
        {
            var insertion = SelectionEditor.PlanInsert(loadedFile, at, commands);

            if (insertion == null)
            {
                ToolHint = "Nothing was imported: the file cannot go in at this frame without changing what is drawn after it. Step to another frame, or to the last one.";
                return;
            }

            ExecuteEdit(insertion.Action);
            insertFrames[insertion.Action] = (at, insertion.After);
            IsFileDirty = true;

            BuildDrawContext();
            await ShowEditFrame(insertion.After);
            SyncTelidrawFromFormat();
            return;
        }

        ExecuteEdit(new AddCommandsAction(StreamCoding.ForAppend(loadedFile, commands)));
        IsFileDirty = true;

        BuildDrawContext();
        await UpdateCanvas();
        SyncTelidrawFromFormat();
    }

    /// <summary>
    /// Shared helper: compile the given Telidraw source and install it as the loaded
    /// document, entering editor mode so the user can refine the imported scene.
    /// </summary>
    private async Task LoadTelidrawSource(string td)
    {
        try
        {
            var tokens = new NAPLPS.Telidraw.Lexer(td).Tokenize();
            var ast = new NAPLPS.Telidraw.Parser(tokens).Parse();
            var compiler = new NAPLPS.Telidraw.Compiler(ast);
            loadedFile = compiler.Compile();

            _suppressTelidrawRecompile = true;
            try { TelidrawSource = td; } finally { _suppressTelidrawRecompile = false; }

            IsFileLoaded = true;
            IsEditorMode = true;
            IsFileDirty = true;

            BuildDrawContext();
            await UpdateCanvas();
        }
        catch (System.Exception ex)
        {
            NetworkStatus = $"Import failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task Export()
    {
        if (Shell.StorageProvider == null || drawContext == null)
        {
            return;
        }

        // Ask the user for format/scale/quality options BEFORE the file picker so the
        // file-type filter can match the chosen format.
        // Estimate APNG frame count = number of WAIT commands (each yields a captured frame
        // in DrawContext.RenderToApng) + 1 for the final state. Surfaces the count in the
        // export dialog so the user knows what they're getting before committing.
        int waitCount = loadedFile?.Commands.Count(s => s.Command is NAPLPS.Commands.WaitCommand wc && wc.IsValid) ?? 0;
        int estimatedFrames = waitCount + 1;

        var vm = await ExportDialogView.PromptAsync(drawContext.Image.Width, drawContext.Image.Height, estimatedFrames);
        if (vm == null) { return; }

        var (ext, patterns, label) = vm.Format switch
        {
            ExportFormat.Png  => ("png",  new[] { "*.png"  }, "PNG Image"),
            ExportFormat.Jpeg => ("jpg",  new[] { "*.jpg", "*.jpeg" }, "JPEG Image"),
            ExportFormat.Bmp  => ("bmp",  new[] { "*.bmp"  }, "Bitmap Image"),
            ExportFormat.Gif  => ("gif",  new[] { "*.gif"  }, "GIF Image"),
            ExportFormat.Apng => ("png",  new[] { "*.png"  }, "Animated PNG"),
            _                 => ("png",  new[] { "*.png"  }, "PNG Image"),
        };

        var options = new FilePickerSaveOptions
        {
            Title = $"Export to {label}",
            DefaultExtension = ext,
            FileTypeChoices = new[] { new FilePickerFileType(label) { Patterns = patterns } },
            SuggestedFileName = IOPath.GetFileNameWithoutExtension(loadedFilePath)
        };

        var result = await Shell.StorageProvider.SaveFilePickerAsync(options);
        if (result == null) { return; }

        // Render into a local (or WASM-staged) file first, then stream that into the picked
        // storage item - a plain write on desktop, a download in the browser.
        var path = result.TryGetLocalPath() ?? IOPath.Combine(IOPath.GetTempPath(), result.Name);

        // APNG path is fundamentally different: it walks the command sequence and emits a frame per
        // step with WAIT-driven inter-frame timing baked in. Single-frame formats just snapshot the
        // live canvas.
        if (vm.Format == ExportFormat.Apng)
        {
            drawContext.BaudRate = vm.ApngBaudRate;

            // Only consulted when the dialog's draw speed is Fastest.
            const int delayHundredths = 5;

            // Streams straight to the file: frame range and scale are applied as each frame is
            // produced, so a multi-thousand-frame export no longer has to fit in memory first.
            var outputSize = System.Math.Abs(vm.Scale - 1.0) > 0.001
                ? new SixLabors.ImageSharp.Size(vm.OutputWidth, vm.OutputHeight)
                : (SixLabors.ImageSharp.Size?)null;

            drawContext.RenderApngToFile(path, delayHundredths, vm.ApngLoop, vm.ApngBlinkCycles, vm.ApngStartFrame, vm.ApngEndFrame, outputSize);

            if (result.TryGetLocalPath() == null)
            {
                await StorageIo.WriteFromPathAsync(result, path);
            }

            return;
        }

        // Single-frame formats: clone the live canvas image so our transforms don't mutate
        // what the editor renders. Resize when the user picked a non-1x scale.
        using var image = drawContext.Image.Clone(ctx =>
        {
            if (System.Math.Abs(vm.Scale - 1.0) > 0.001)
            {
                ctx.Resize(vm.OutputWidth, vm.OutputHeight);
            }
        });

        switch (vm.Format)
        {
            case ExportFormat.Png:
                await image.SaveAsPngAsync(path);
                break;
            case ExportFormat.Jpeg:
                var jpegEncoder = new SixLabors.ImageSharp.Formats.Jpeg.JpegEncoder { Quality = vm.JpegQuality };
                await image.SaveAsJpegAsync(path, jpegEncoder);
                break;
            case ExportFormat.Bmp:
                await image.SaveAsBmpAsync(path);
                break;
            case ExportFormat.Gif:
                await image.SaveAsGifAsync(path);
                break;
        }

        if (result.TryGetLocalPath() == null)
        {
            await StorageIo.WriteFromPathAsync(result, path);
        }
    }

    [RelayCommand]
    private async Task Quit()
    {
        if (!await PromptSaveIfDirty())
        {
            return;
        }

        FileClose();

        // Desktop: close the app window. Single-view (browser): there is nothing to close.
        (Shell.TopLevel as Window)?.Close();
    }

    #endregion

    #region Render Menu Handlers

    // The command runs until the play of the page ends. It stays available in that time:
    // without this the menu item and the toolbar button are off while a page plays.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Rerender()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        await UpdateCanvas(play: true);
    }

    // The command runs until the play of the page ends. It stays available in that time:
    // without this the menu item and the toolbar button are off while a page plays.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleAnimate()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        IsAnimated = !IsAnimated;

        // On: the page plays from its start. Off: a play that runs stops and the whole page shows.
        await UpdateCanvas(play: true);
    }

    // The command runs until the play of the page ends. It stays available in that time:
    // without this the menu item and the toolbar button are off while a page plays.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SetBaudRate(string rate)
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (uint.TryParse(rate, out uint newRate))
        {
            BaudRate = newRate;

            // Only restart rendering if animation is active
            if (IsAnimated)
            {
                await UpdateCanvas(play: true);
            }
        }
    }

    [RelayCommand]
    private async Task TogglePaletteAnimation()
    {
        IsPaletteAnimationMode = !IsPaletteAnimationMode;

        if (liveSession is { } session)
        {
            // The live picture: the session takes the setting and shows the picture with it.
            session.PaletteAnimation = IsPaletteAnimationActive;
            session.Paint();

            if (session.Format != null)
            {
                PresentLiveFrame(session);
            }

            return;
        }

        if (drawContext != null)
        {
            drawContext.PaletteAnimationMode = IsPaletteAnimationActive;
        }

        await UpdateCanvas();
    }

    /// <summary>
    /// Driven by the toolbar checkbox's two-way binding rather than a command, so the checkbox
    /// state and the render option cannot disagree.
    /// </summary>
    partial void OnIsAntialiasEnabledChanged(bool value)
    {
        if (drawContext != null)
        {
            drawContext.Antialias = value;
        }

        _ = UpdateCanvas();
    }

    [RelayCommand]
    private async Task ToggleLoop()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        IsLooping = !IsLooping;

        if (!IsLooping)
        {
            // Stop current loop by cancelling render
            renderCancellationToken?.Cancel();
        }
    }

    [RelayCommand]
    private async Task ToggleDebugTextDrawing()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        DebugTextDrawing = !DebugTextDrawing;
        Drawable.Options.DebugTextDrawing = DebugTextDrawing;

        await RenderToFrame(CurrentFrame - 1);
    }

    #endregion

    #region View Menu Handlers

    [RelayCommand]
    private void ToggleSequence()
    {
        if (loadedFile == null || drawContext == null || IsNetworkStreamActive)
        {
            return;
        }

        if (sequenceWindow == null)
        {
            var view = new SequenceView(drawContext, undoManager);

            if (view.DataContext is not SequenceWindowViewModel sequenceVm)
            {
                return;
            }

            sequenceVm.FrameChanged += async (sender, index) =>
            {
                await RenderToFrame(index);
            };

            sequenceWindow = Shell.Show(view, new ChildShellOptions("Sequence View") { Width = 800, Height = 450 });
            sequenceWindow.Closed += (s, e) => sequenceWindow = null;
        }
        else
        {
            sequenceWindow.Close();
            sequenceWindow = null;
        }
    }

    [RelayCommand]
    private void ToggleLayers()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (layersWindow == null)
        {
            layersWindow = Shell.Show(new LayersView(LayerManager), new ChildShellOptions("Layers") { Width = 360, Height = 420 });
            layersWindow.Closed += (_, _) => layersWindow = null;
        }
        else
        {
            layersWindow.Close();
            layersWindow = null;
        }
    }

    [RelayCommand]
    private async Task SetCanvasSize(string size)
    {
        // A live picture cannot be drawn again at another size: its bytes are not kept.
        if (IsNetworkStreamActive)
        {
            return;
        }

        CanvasSize = size;

        if (loadedFile != null)
        {

            BuildDrawContext();

            await UpdateCanvas();
        }
    }

    [ObservableProperty]
    private string displayRatio = "0.80";

    [RelayCommand]
    private async Task SetDisplayRatio(string ratio)
    {
        // As the canvas size: a live picture cannot be drawn again from its first byte.
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (float.TryParse(ratio, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value))
        {
            DisplayRatio = ratio;
            NaplpsUtils.DisplayRatio = value;

            if (drawContext != null)
            {
                await UpdateCanvas();
            }
        }
    }

    [RelayCommand]
    private void SetStretchMode(string mode)
    {
        // Parse the string to Stretch enum
        if (Enum.TryParse<Stretch>(mode, out var stretch))
        {
            ImageStretch = stretch;
        }
    }

    /// <summary>Reset the canvas to fit the viewport: Uniform stretch, zoom 1.0, no pan.
    /// Bound to the View menu and Ctrl+0.</summary>
    [RelayCommand]
    private void FitToWindow()
    {
        ImageStretch = Stretch.Uniform;
        ZoomFactor = 1.0;
        PanX = 0;
        PanY = 0;
    }

    /// <summary>Size of the canvas viewport on screen. The view keeps it current; zooming
    /// from the keyboard or a menu keeps the middle of it in place.</summary>
    public Avalonia.Size ViewportSize { get; set; }

    /// <summary>
    /// Zoom to <paramref name="zoom"/> keeping the content under the viewport point
    /// (<paramref name="anchorX"/>, <paramref name="anchorY"/>) where it is. The view's
    /// transform is screen = content * zoom + pan.
    /// </summary>
    public void ZoomAt(double anchorX, double anchorY, double zoom)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);

        double contentX = (anchorX - PanX) / ZoomFactor;
        double contentY = (anchorY - PanY) / ZoomFactor;

        ZoomFactor = zoom;
        PanX = anchorX - contentX * zoom;
        PanY = anchorY - contentY * zoom;
    }

    [RelayCommand]
    private void ZoomIn()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        ZoomAt(ViewportSize.Width / 2, ViewportSize.Height / 2, ZoomFactor * 1.25);
    }

    [RelayCommand]
    private void ZoomOut()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        ZoomAt(ViewportSize.Width / 2, ViewportSize.Height / 2, ZoomFactor / 1.25);
    }

    #endregion

    #region Help Menu Handlers

    /// <summary>
    /// The page on the history of NAPLPS (Examples/telidraw/naplps_history.nap), carried in the
    /// app as a resource so that the Help menu can show it on every platform.
    /// </summary>
    private const string HistoryResourceName = "Telidraw.naplps_history.nap";

    /// <summary>Turns Animate on and plays the history page.</summary>
    // The command runs until the play of the page ends. It stays available in that time:
    // without this the menu item and the toolbar button are off while a page plays.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task HistoryOfNaplps()
    {
        if (!await PromptSaveIfDirty())
        {
            return;
        }

        using var resource = typeof(MainWindowViewModel).Assembly.GetManifestResourceStream(HistoryResourceName);

        if (resource == null)
        {
            await Shell.ShowMessageAsync("Error", "The history page is not in this build.");
            return;
        }

        // A page is loaded from a path. The resource goes to the temporary folder first, as an
        // example fetched from the site does.
        var staged = IOPath.Combine(IOPath.GetTempPath(), "naplps_history.nap");

        await using (var file = System.IO.File.Create(staged))
        {
            await resource.CopyToAsync(file);
        }

        IsAnimated = true;

        // The page came from the app, not from a file of the user: Save asks for a place.
        await FileLoad(staged, untitled: true);
    }

    [RelayCommand]
    private async Task Help()
    {
        if (Shell.Launcher == null)
        {
            return;
        }

        await Shell.Launcher.LaunchUriAsync(new Uri("https://github.com/FoxCouncil/NAPLPS/issues"));
    }

    [RelayCommand]
    private async Task GitHub()
    {
        if (Shell.Launcher == null)
        {
            return;
        }

        await Shell.Launcher.LaunchUriAsync(new Uri("https://github.com/FoxCouncil/NAPLPS"));
    }

    [RelayCommand]
    private async Task About()
    {
        await Program.ShowAboutBox();
    }

    #endregion

    #region Editor Handlers

    [RelayCommand]
    private async Task ToggleToolbox()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        IsEditorMode = !IsEditorMode;

        if (IsEditorMode)
        {
            ActiveTool = selectTool;
        }

        // Editing works on the whole page: a play that runs stops and the page shows complete.
        // The live palette goes off with the toolbox open and comes back when it closes.
        if (drawContext != null && loadedFile != null)
        {
            drawContext.PaletteAnimationMode = IsPaletteAnimationActive;

            await UpdateCanvas();
        }
    }

    /// <summary>
    /// Shows or hides the top toolbar outside edit mode. In edit mode the toolbar always shows:
    /// the command does nothing there.
    /// </summary>
    [RelayCommand]
    private void ToggleTopToolbar()
    {
        if (IsEditorMode)
        {
            return;
        }

        ShowTopToolbarOutsideEditMode = !ShowTopToolbarOutsideEditMode;
    }

    private WindowState windowStateBeforeFullscreen = WindowState.Normal;

    /// <summary>The edge-to-edge setting of a platform with no window, as it was when full screen began.</summary>
    private bool? edgeToEdgeBeforeFullscreen;

    /// <summary>
    /// Enters or leaves full screen. On a desktop the main window goes to full screen mode and
    /// comes back to the state it had. Where the app has no window, the platform hides its system
    /// bars and gives the app the whole screen.
    /// </summary>
    [RelayCommand]
    private void ToggleFullscreen()
    {
        bool fullscreen = !IsFullscreen;

        if (Shell.TopLevel is Window window)
        {
            if (fullscreen)
            {
                windowStateBeforeFullscreen = window.WindowState == WindowState.FullScreen ? WindowState.Normal : window.WindowState;
                window.WindowState = WindowState.FullScreen;
            }
            else
            {
                window.WindowState = windowStateBeforeFullscreen;
            }
        }
        else if (Shell.TopLevel?.InsetsManager is { } insets)
        {
            if (fullscreen)
            {
                edgeToEdgeBeforeFullscreen = insets.DisplayEdgeToEdgePreference;
                insets.DisplayEdgeToEdgePreference = true;
                insets.IsSystemBarVisible = false;
            }
            else
            {
                // The platform gets the setting it had: an iPad draws edge to edge from the start.
                insets.IsSystemBarVisible = true;
                insets.DisplayEdgeToEdgePreference = edgeToEdgeBeforeFullscreen ?? insets.DisplayEdgeToEdgePreference;
            }
        }

        IsFullscreen = fullscreen;
    }

    /// <summary>
    /// Leaves full screen when the page is not being edited: the action of Escape and of a
    /// double tap on the picture, which stand in for the hidden menu. Returns true when full
    /// screen was left.
    /// </summary>
    public bool LeaveFullscreenOutsideEditMode()
    {
        if (!IsFullscreen || IsEditorMode)
        {
            return false;
        }

        ToggleFullscreen();

        return true;
    }

    [RelayCommand]
    private void SetActiveTool(string toolName)
    {
        SyncToolContext();

        // Commit any pending text before switching tools
        if (ActiveTool is TextTool tt && tt.HasPendingCommit)
        {
            CommitToolCommands(tt.CommitText());
            EditorPreview = null;
        }

        // Leaving a tool abandons whatever it had in progress (a half-clicked polygon or arc).
        var previousTool = ActiveTool;

        ActiveTool = toolName switch
        {
            "Eraser" => eraserTool,
            "Hand" => handTool,
            "Zoom" => zoomTool,
            "MovePen" => movePenTool,
            "Line" => lineTool,
            "Rectangle" => rectangleTool,
            "Polygon" => polygonTool,
            "Arc" => arcTool,
            "Text" => textTool,
            "Fill" => fillTool,
            "IncrementalLine" => incrementalLineTool,
            "IncrementalPolygon" => incrementalPolygonTool,
            "IncrementalPoint" => incrementalPointTool,
            "Reference" => referenceTool,
            _ => selectTool
        };

        if (!ReferenceEquals(previousTool, ActiveTool))
        {
            previousTool.Reset();
            EditorPreview = null;

            if (previousTool is not EraserTool && ActiveTool is EraserTool)
            {
                toolBeforeEraser = previousTool.Name;
            }
        }

        // Reference tool needs the live image handle so drag-to-move mutates the right instance.
        if (ActiveTool is ReferenceTool rt)
        {
            rt.Image = ReferenceImage;
        }

        // Keep FillTool's format reference current so hit-tests are against the active file.
        if (ActiveTool is FillTool ft)
        {
            ft.Format = loadedFile;
        }

        // Pass format to SelectTool for hit testing
        if (ActiveTool is SelectTool st)
        {
            st.Format = loadedFile;
            st.SelectedIndex = -1;
            SelectedCommandIndex = -1;
        }

        ToolHint = ActiveTool.ToolHint ?? string.Empty;
        RefreshPolygonState();
        HookTextToolAttributes();
    }

    /// <summary>True while the Polygon tool holds placed vertices. Shows the on-canvas
    /// Finish button, which is the dependable way to close a polygon on a touch device
    /// (no right-click, no Ctrl, and double-tap is unreliable with a stylus).</summary>
    [ObservableProperty]
    private bool isPolygonInProgress;

    /// <summary>True while a multi-point shape (polygon or arc) has points placed. Shows the
    /// on-canvas Cancel button: on a touch device there is no right-click or Esc to abandon it.</summary>
    [ObservableProperty]
    private bool isShapeInProgress;

    private void RefreshPolygonState()
    {
        IsPolygonInProgress = ActiveTool is PolygonTool pt && pt.VertexCount > 0;
        IsShapeInProgress = IsPolygonInProgress || (ActiveTool is ArcTool at && at.PointCount > 0);
    }

    /// <summary>
    /// The editor opens or closes: on the toolbox toggle, and around every New, Open and Close.
    /// A half-drawn polygon or arc goes with it. Its tool can no longer be reached to finish
    /// or cancel it, and the next document must not inherit its points.
    /// </summary>
    partial void OnIsEditorModeChanged(bool value)
    {
        // Edit mode is other work: an open stream would draw over the page and leave edit mode.
        if (value && IsNetworkStreamActive)
        {
            _ = DisconnectFromStreamAsync();
        }

        if (ActiveTool is PolygonTool or ArcTool)
        {
            ActiveTool.Reset();
            EditorPreview = null;
            ToolHint = ActiveTool.ToolHint ?? string.Empty;
        }

        RefreshPolygonState();
    }

    /// <summary>Called from code-behind before each canvas press with whether the input is
    /// touch or pen (true) or mouse (false). Tools that need different gestures per input
    /// kind read it from here.</summary>
    public void SetDirectInput(bool isDirect)
    {
        polygonTool.PlaceOnRelease = isDirect;
        arcTool.PlaceOnRelease = isDirect;
    }

    [RelayCommand]
    private void FinishPolygon()
    {
        if (ActiveTool is not PolygonTool pt)
        {
            return;
        }

        SyncToolContext();

        var commands = pt.FinishNow();
        EditorPreview = null;
        RefreshPolygonState();

        if (commands.Count > 0)
        {
            CommitToolCommands(commands);
        }
    }

    [RelayCommand]
    private void CancelPolygon()
    {
        if (ActiveTool is not (PolygonTool or ArcTool))
        {
            return;
        }

        ActiveTool.Reset();
        EditorPreview = null;
        ToolHint = ActiveTool.ToolHint ?? string.Empty;
        RefreshPolygonState();
    }

    [RelayCommand]
    private async Task Undo()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (loadedFile == null || !undoManager.CanUndo)
        {
            return;
        }

        var layersBeforeUndo = LayerManager.Capture(loadedFile);
        var undone = undoManager.Undo(loadedFile);

        if (undone != null)
        {
            LayerManager.AfterUndo(undone, layersBeforeUndo, loadedFile);
        }

        IsFileDirty = true;
        ClearSelection();
        BuildDrawContext();
        await RedrawAfterHistory(undone, undo: true);
        SyncTelidrawFromFormat();
    }

    /// <summary>
    /// Redraw after an undo or a redo. At an earlier frame the canvas stays at one: the frame
    /// an insertion was made at when it is undone, the frame after it when it is redone.
    /// </summary>
    private async Task RedrawAfterHistory(IEditorAction? action, bool undo)
    {
        int? frame = editFrame;

        if (action != null && insertFrames.TryGetValue(action, out var frames))
        {
            frame = undo ? frames.Before : frames.After;
        }

        if (frame is int shown && loadedFile != null && shown >= 1 && shown < loadedFile.Commands.Count)
        {
            await ShowEditFrame(shown);
        }
        else
        {
            await UpdateCanvas();
        }
    }

    /// <summary>Draw the first <paramref name="shown"/> commands and make that the frame the
    /// editor draws at.</summary>
    private async Task ShowEditFrame(int shown)
    {
        SetEditFrame(shown);
        await RenderToFrame(shown - 1);
    }

    [RelayCommand]
    private async Task Redo()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (loadedFile == null || !undoManager.CanRedo)
        {
            return;
        }

        var redone = undoManager.Redo(loadedFile);

        if (redone != null)
        {
            LayerManager.AfterRedo(redone, loadedFile);
        }

        IsFileDirty = true;
        ClearSelection();
        BuildDrawContext();
        await RedrawAfterHistory(redone, undo: false);
        SyncTelidrawFromFormat();
    }

    /// <summary>The name of the tool that was active before the Eraser, to switch back to.</summary>
    private string toolBeforeEraser = "Select";

    /// <summary>Flip between the Eraser and the tool used before it (Apple Pencil double-tap).</summary>
    [RelayCommand]
    private void ToggleEraser()
    {
        if (!IsEditorMode)
        {
            return;
        }

        SetActiveTool(ActiveTool is EraserTool ? ToolKey(toolBeforeEraser) : "Eraser");
    }

    /// <summary>The <see cref="SetActiveTool"/> key for a tool's display name.</summary>
    private static string ToolKey(string toolName) => toolName switch
    {
        "Move Pen" => "MovePen",
        _ => toolName
    };

    // ---- Selection --------------------------------------------------------------------

    /// <summary>The commands the user has selected: everything the Select tool holds, or the
    /// one command picked elsewhere (command list, error jump).</summary>
    private List<int> SelectedIndices()
    {
        if (loadedFile == null)
        {
            return [];
        }

        var indices = selectTool.SelectedIndices.Where(i => i >= 0 && i < loadedFile.Commands.Count).ToList();

        if (indices.Count == 0 && SelectedCommandIndex >= 0 && SelectedCommandIndex < loadedFile.Commands.Count)
        {
            indices.Add(SelectedCommandIndex);
        }

        return indices;
    }

    /// <summary>True when something is selected in the editor (arrow keys then move it).</summary>
    public bool HasSelection => IsEditorMode && SelectedIndices().Count > 0;

    private void ClearSelection()
    {
        selectTool.SelectedIndices.Clear();
        SelectedCommandIndex = -1;

        if (ActiveTool is SelectTool)
        {
            EditorPreview = null;
        }
    }

    private void SetSelection(IReadOnlyList<int> indices)
    {
        selectTool.SelectedIndices.Clear();
        selectTool.SelectedIndices.AddRange(indices);
        SelectedCommandIndex = selectTool.SelectedIndex;

        // The index may be unchanged while what it points at has moved: refresh regardless.
        OnSelectedCommandIndexChanged(SelectedCommandIndex);
        OnPropertyChanged(nameof(SelectedCommandOperandsHex));
        OnPropertyChanged(nameof(SelectedCommandSummary));
    }

    [RelayCommand]
    private void SelectAll()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (!IsEditorMode || loadedFile == null)
        {
            return;
        }

        SetActiveTool("Select");
        SyncToolContext();
        selectTool.SelectAll();
        SetSelection([.. selectTool.SelectedIndices]);
    }

    [RelayCommand]
    private void Deselect()
    {
        ClearSelection();
    }

    // ---- Copy, cut, paste, duplicate ------------------------------------------------------

    /// <summary>The shapes last copied or cut, with the place and attributes they had.</summary>
    private SelectionEditor.Clipping? clipping;

    /// <summary>How many times the current clipping has been pasted: each copy lands a little
    /// further from the original, so repeated pastes do not pile up on one spot.</summary>
    private int pasteCount;

    /// <summary>Offset of a pasted or duplicated copy from its original, in unit-screen coordinates.</summary>
    private const float PasteOffset = 8f / 256f;

    [RelayCommand]
    private void CopySelection()
    {
        if (loadedFile == null)
        {
            return;
        }

        var copied = SelectionEditor.Copy(loadedFile, SelectedIndices());

        if (copied != null)
        {
            clipping = copied;
            pasteCount = 0;
            ToolHint = $"Copied {copied.Count} command(s).";
        }
    }

    [RelayCommand]
    private async Task CutSelection()
    {
        CopySelection();
        await DeleteSelected();
    }

    [RelayCommand]
    private async Task Paste()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (loadedFile == null || clipping == null || !IsEditorMode)
        {
            return;
        }

        pasteCount++;
        await PasteClipping(clipping, PasteOffset * pasteCount);
    }

    /// <summary>Copy the selection and paste it straight away, leaving the clipboard alone.</summary>
    [RelayCommand]
    private async Task DuplicateSelection()
    {
        if (loadedFile == null || !IsEditorMode)
        {
            return;
        }

        var copied = SelectionEditor.Copy(loadedFile, SelectedIndices());

        if (copied != null)
        {
            await PasteClipping(copied, PasteOffset);
        }
    }

    private async Task PasteClipping(SelectionEditor.Clipping shapes, float offset)
    {
        if (loadedFile == null)
        {
            return;
        }

        // Down and to the right of the original; Y grows upward in NAPLPS.
        var edit = SelectionEditor.PlanPaste(loadedFile, shapes, offset, -offset);

        if (edit == null)
        {
            ToolHint = "Paste: these shapes cannot be drawn the same way in this file.";
            return;
        }

        // The copies come in selected, ready to be dragged into place.
        SetActiveTool("Select");
        await ApplySelectionEdit(edit);
    }

    // ---- Pen size ---------------------------------------------------------------------------

    public const int MaxPenSize = 16;

    /// <summary>
    /// Thickness of what the stroke tools draw, in coordinate steps of 1/256 of the screen
    /// width. In NAPLPS this is the logical pel: the rectangle swept along every line. 0 is the
    /// device pel, a hairline. The editor writes it with a DOMAIN command when it changes.
    /// </summary>
    [ObservableProperty]
    private int penSize;

    /// <summary>When set, how hard an Apple Pencil (or any stylus) presses scales the pen size
    /// of the stroke being drawn, from half to double. One size per stroke: a NAPLPS command
    /// draws at one logical pel.</summary>
    [ObservableProperty]
    private bool isPenPressureEnabled = true;

    /// <summary>The stylus pressure, 0..1, at which a stroke is drawn at exactly the chosen pen
    /// size: that of an average touch, as far as the platform says what that is.</summary>
    private static double NominalPenPressure => Shell.NominalStylusPressure;

    [RelayCommand]
    private void PenLarger()
    {
        PenSize = Math.Min(MaxPenSize, PenSize + 1);
    }

    [RelayCommand]
    private void PenSmaller()
    {
        PenSize = Math.Max(0, PenSize - 1);
    }

    private bool strokeIsPen;
    private double strokePressureSum;
    private int strokePressureCount;

    /// <summary>Called by the view when a pointer goes down on the canvas.</summary>
    public void BeginPenStroke(bool isPen, float pressure)
    {
        strokeIsPen = isPen;
        strokePressureSum = 0;
        strokePressureCount = 0;
        TrackPenPressure(pressure);
    }

    /// <summary>Called by the view for every sample of the stroke in progress.</summary>
    public void TrackPenPressure(float pressure)
    {
        if (strokeIsPen && pressure > 0)
        {
            strokePressureSum += pressure;
            strokePressureCount++;
        }
    }

    /// <summary>The pen size for the stroke being committed: the chosen size, scaled by the
    /// mean stylus pressure of the stroke when that is enabled.</summary>
    private int StrokePenSize()
    {
        if (PenSize == 0 || !IsPenPressureEnabled || !strokeIsPen || strokePressureCount == 0)
        {
            return PenSize;
        }

        double factor = Math.Clamp(strokePressureSum / strokePressureCount / NominalPenPressure, 0.5, 2.0);

        return Math.Clamp((int)Math.Round(PenSize * factor), 1, MaxPenSize * 2);
    }

    /// <summary>
    /// The DOMAIN command that sets the logical pel the active tool draws with, or null when
    /// the stream already has it. Stroke tools draw at the pen size; everything else at the
    /// device pel, so a thick pen does not leak into text typed afterwards.
    /// </summary>
    private (byte opcode, NaplpsOperands operands)? LogicalPelCommand()
    {
        if (loadedFile == null || ActiveTool is MovePenTool or IncrementalPointTool)
        {
            return null;
        }

        // With no pen size chosen the editor leaves the logical pel alone, as it always did:
        // it is then whatever the file or the Domain panel set. Once a stroke has been drawn
        // with a pen size, the pel is the editor's to put back.
        if (PenSize == 0 && !penSizeInStream)
        {
            return null;
        }

        bool stroke = ActiveTool is LineTool or RectangleTool or PolygonTool or ArcTool or IncrementalLineTool or IncrementalPolygonTool;
        float size = stroke ? StrokePenSize() / 256f : 0f;

        var state = EditState;
        int width = Math.Max(1, (int)state.MultiByteValue);

        // Compare what the decoder will read back, not what was asked for.
        var (pelX, pelY) = NaplpsEncoder.DecodeVertex2D(NaplpsEncoder.EncodeVertex2D(size, size, width), 0, width);

        if (MathF.Abs(state.LogicalPel.X - pelX) < 1e-6f && MathF.Abs(state.LogicalPel.Y - pelY) < 1e-6f)
        {
            return null;
        }

        penSizeInStream = pelX > 0 || pelY > 0;

        return NaplpsCommandBuilder.BuildDomain(state.SingleByteValue, state.MultiByteValue, state.Dimensionality, new Vector3(pelX, pelY, 0));
    }

    /// <summary>True while the logical pel in the stream is one this editor wrote for a pen
    /// size. See <see cref="LogicalPelCommand"/>.</summary>
    private bool penSizeInStream;

    /// <summary>Run a planned edit to the selection as one undo step and redraw.</summary>
    private async Task ApplySelectionEdit(SelectionEdit edit)
    {
        if (loadedFile == null)
        {
            return;
        }

        ExecuteEdit(edit.Action);
        IsFileDirty = true;
        BuildDrawContext();
        SetSelection(edit.Selection);
        await UpdateCanvas();
        SyncTelidrawFromFormat();
    }

    /// <summary>
    /// Move the selection by (dx, dy) in unit-screen coordinates. Everything not selected
    /// stays where it is; see <see cref="SelectionEditor"/>.
    /// </summary>
    public async Task MoveSelectionBy(float dx, float dy)
    {
        if (loadedFile == null)
        {
            return;
        }

        var edit = SelectionEditor.PlanMove(loadedFile, SelectedIndices(), dx, dy);

        if (edit != null)
        {
            await ApplySelectionEdit(edit);
        }
    }

    /// <summary>
    /// Nudge the selection one coordinate step (or ten, with <paramref name="far"/>) in the
    /// given direction: "Left", "Right", "Up" or "Down".
    /// </summary>
    public Task NudgeSelection(string direction, bool far)
    {
        if (loadedFile == null)
        {
            return Task.CompletedTask;
        }

        var indices = SelectedIndices();

        if (indices.Count == 0)
        {
            return Task.CompletedTask;
        }

        // One step at the coarsest coordinate width in the selection, so it is coded exactly.
        int width = indices.Min(i => Math.Max(1, (int)loadedFile.Commands[i].State.MultiByteValue));
        float step = MathF.Max(1f / 256f, 1f / (1 << (Math.Clamp(width, 1, 8) * 3 - 1))) * (far ? 10 : 1);

        return direction switch
        {
            "Left" => MoveSelectionBy(-step, 0),
            "Right" => MoveSelectionBy(step, 0),
            "Up" => MoveSelectionBy(0, step),
            "Down" => MoveSelectionBy(0, -step),
            _ => Task.CompletedTask
        };
    }

    [RelayCommand]
    private void SelectPaletteColor(byte index)
    {
        EditorForegroundIndex = index;
        UpdateColorBrushes();
    }

    /// <summary>
    /// Set the current drawing background color by palette index. Mirrors the
    /// foreground-selection flow; used by the BG swatch flyout and shift-click on
    /// the palette grid.
    /// </summary>
    [RelayCommand]
    private void SelectBackgroundPaletteColor(byte index)
    {
        EditorBackgroundIndex = index;
        UpdateColorBrushes();
    }

    /// <summary>
    /// Replace the current palette with Prodigy's canonical CLUT. Emits SELECT COLOR +
    /// SET COLOR pairs for each palette slot so the load goes through UndoManager and
    /// becomes part of the drawing's own command history (undoable, visible in .nap).
    /// </summary>
    [RelayCommand]
    private void LoadProdigyPalette()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        ApplyPalettePreset(NaplpsState.ColorMapProdigyDefaults);
    }

    /// <summary>
    /// Replace the current palette with NAPLPS spec defaults (3-bit GRB ramp).
    /// </summary>
    [RelayCommand]
    private void LoadDefaultPalette()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        ApplyPalettePreset(NaplpsState.ColorMapDefaults);
    }

    /// <summary>
    /// Activate the Rectangle tool and set its fill variant. Called from the rectangle
    /// tool's chevron flyout. Also flips the global IsFilledMode so other shape tools
    /// stay consistent with the user's most-recent intent.
    /// </summary>
    /// <summary>
    /// Cancel the in-progress editor draw (e.g. mid-polygon click sequence). Hooked to Esc.
    /// Resets the active tool's accumulated state and clears the preview overlay.
    /// </summary>
    [RelayCommand]
    private void CancelDraw()
    {
        // Outside edit mode there is nothing to cancel: Escape leaves full screen.
        if (LeaveFullscreenOutsideEditMode())
        {
            return;
        }

        if (ActiveTool != null)
        {
            ActiveTool.Reset();
        }

        // With nothing in progress to cancel, Esc lets go of the selection.
        if (ActiveTool is SelectTool)
        {
            ClearSelection();
        }

        EditorPreview = null;
        ToolHint = ActiveTool?.ToolHint ?? string.Empty;
        RefreshPolygonState();
    }

    /// <summary>Finish what the active tool has in progress: close the polygon, commit the
    /// typed text. Bound to Enter.</summary>
    [RelayCommand]
    private void FinishDraw()
    {
        if (ActiveTool is PolygonTool)
        {
            FinishPolygon();
        }
        else if (ActiveTool is TextTool)
        {
            OnEditorTextCommit();
        }
    }

    /// <summary>
    /// The pointer gesture in progress will not complete (a second finger came down to pan
    /// or zoom, or the system took the pointer). The tool keeps what it had built before it.
    /// </summary>
    public void AbortToolGesture()
    {
        if (ActiveTool == null)
        {
            return;
        }

        ActiveTool.AbortGesture();
        EditorPreview = ActiveTool.GetPreview();
        ToolHint = ActiveTool.ToolHint ?? string.Empty;
        RefreshPolygonState();
    }

    /// <summary>Exchange the foreground and background drawing colors.</summary>
    [RelayCommand]
    private void SwapColors()
    {
        (EditorForegroundIndex, EditorBackgroundIndex) = (EditorBackgroundIndex, EditorForegroundIndex);
        UpdateColorBrushes();
    }

    /// <summary>Back to the default drawing colors: white on black.</summary>
    [RelayCommand]
    private void DefaultColors()
    {
        EditorForegroundIndex = 7;
        EditorBackgroundIndex = 0;
        UpdateColorBrushes();
    }

    /// <summary>
    /// Force a re-decompile of the current loadedFile into the Telidraw text pane.
    /// Hooked to F5. Useful when the user wants to discard local edits and reset to source.
    /// </summary>
    [RelayCommand]
    private void RecompileTelidraw()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (loadedFile == null)
        {
            return;
        }

        SyncTelidrawFromFormat();
    }

    [RelayCommand]
    private void SetRectangleVariant(string variant)
    {
        IsFilledMode = variant == "Filled";
        SetActiveTool("Rectangle");
    }

    [RelayCommand]
    private void SetPolygonVariant(string variant)
    {
        IsFilledMode = variant == "Filled";
        SetActiveTool("Polygon");
    }

    [RelayCommand]
    private void SetArcVariant(string variant)
    {
        IsFilledMode = variant == "Filled";
        SetActiveTool("Arc");
    }

    /// <summary>
    /// Emit a TEXTURE command for the currently-selected fill pattern + pel size.
    /// Per ANSI X3.110 §5.3.2.7, TEXTURE has operands (linePattern, highlight, fillPattern, maskSize).
    /// We map the 4 UI choices to fillPattern bytes 0..3 (solid / vertical / horizontal / mesh).
    /// </summary>
    [RelayCommand]
    private void ApplyFillPattern()
    {
        if (loadedFile == null)
        {
            return;
        }

        byte fillPattern = (byte)Math.Clamp(FillPatternIndex, 0, 3);
        var maskSize = new Vector3((float)FillPelWidth / 40.0f, (float)FillPelHeight / 40.0f, 0);
        var tx = NaplpsCommandBuilder.BuildTexture(
            linePattern: 0,
            highlight: false,
            fillPattern: fillPattern,
            maskSize: maskSize,
            multiByteValue: loadedFile.State.MultiByteValue);

        undoManager.Execute(new AddCommandsAction([tx]), loadedFile);
        IsFileDirty = true;
        BuildDrawContext();
    }

    /// <summary>Current fill pattern index (0=Solid, 1=Vertical, 2=Horizontal, 3=Mesh).</summary>
    [ObservableProperty]
    private int fillPatternIndex = 0;

    /// <summary>Pel-width for custom texture masks (in 1/40ths of screen width).</summary>
    [ObservableProperty]
    private double fillPelWidth = 1;

    /// <summary>Pel-height for custom texture masks (in 1/40ths of screen height).</summary>
    [ObservableProperty]
    private double fillPelHeight = 1;

    // ---- Domain attribute editor state ----------------------------------------------------
    [ObservableProperty] private byte domainSingleByteValue = 1;
    [ObservableProperty] private byte domainMultiByteValue = 3;
    [ObservableProperty] private byte domainDimensionality = 2;
    [ObservableProperty] private double domainLogicalPelX;
    [ObservableProperty] private double domainLogicalPelY;

    /// <summary>Emit a DOMAIN command from the current editor inputs (single/multi/dim + pel).</summary>
    [RelayCommand]
    private void ApplyDomain()
    {
        if (loadedFile == null) { return; }

        var pel = (DomainLogicalPelX > 0 || DomainLogicalPelY > 0)
            ? new Vector3((float)DomainLogicalPelX, (float)DomainLogicalPelY, 0)
            : (Vector3?)null;

        var cmd = NaplpsCommandBuilder.BuildDomain(DomainSingleByteValue, DomainMultiByteValue, DomainDimensionality, pel);
        undoManager.Execute(new AddCommandsAction([cmd]), loadedFile);
        IsFileDirty = true;
        BuildDrawContext();
    }

    // ---- Field attribute editor state -----------------------------------------------------
    [ObservableProperty] private double fieldOriginX;
    [ObservableProperty] private double fieldOriginY;
    [ObservableProperty] private double fieldDimWidth = 1.0;
    [ObservableProperty] private double fieldDimHeight = 0.75;

    [RelayCommand]
    private void ApplyField()
    {
        if (loadedFile == null) { return; }

        var origin = new Vector3((float)FieldOriginX, (float)FieldOriginY, 0);
        var dims = new Vector3((float)FieldDimWidth, (float)FieldDimHeight, 0);
        var cmd = NaplpsCommandBuilder.BuildField(origin, dims, loadedFile.State.MultiByteValue);
        undoManager.Execute(new AddCommandsAction([cmd]), loadedFile);
        IsFileDirty = true;
        BuildDrawContext();
    }

    // ---- Blink attribute editor state ---------------------------------------------------
    // BLINK swaps the foreground color to <BlinkToIndex> on the on-interval and back to the
    // original on the off-interval, optionally delayed by start-delay 1/10 second units.
    // Stop-blink emits BLINK with no operands which terminates all active blink processes.
    [ObservableProperty] private int blinkToIndex = 8;
    [ObservableProperty] private int blinkOnInterval = 5;
    [ObservableProperty] private int blinkOffInterval = 5;
    [ObservableProperty] private int blinkStartDelay;

    [RelayCommand]
    private void ApplyBlink()
    {
        if (loadedFile == null) { return; }

        var cmd = NaplpsCommandBuilder.BuildBlink(
            (byte)Math.Clamp(BlinkToIndex, 0, 15),
            ((byte)Math.Clamp(BlinkOnInterval, 0, 63),
             (byte)Math.Clamp(BlinkOffInterval, 0, 63),
             (byte)Math.Clamp(BlinkStartDelay, 0, 63)));
        undoManager.Execute(new AddCommandsAction([cmd]), loadedFile);
        IsFileDirty = true;
        BuildDrawContext();
    }

    [RelayCommand]
    private void StopBlink()
    {
        if (loadedFile == null) { return; }
        var cmd = NaplpsCommandBuilder.BuildBlinkStop();
        undoManager.Execute(new AddCommandsAction([cmd]), loadedFile);
        IsFileDirty = true;
        BuildDrawContext();
    }

    // ---- Line/Texture attribute editor state ---------------------------------------------
    [ObservableProperty] private int lineTextureIndex;       // 0-3: solid, dotted, dashed, dot-dash (X3.110 Table 12)
    [ObservableProperty] private bool lineHighlight;

    [RelayCommand]
    private void ApplyLineAttributes()
    {
        if (loadedFile == null) { return; }

        // TEXTURE command carries (linePattern, highlight, fillPattern). We reuse the current
        // Fill section's pattern index so the commit is a single combined attribute write.
        var cmd = NaplpsCommandBuilder.BuildTexture(
            (byte)Math.Clamp(LineTextureIndex, 0, 3),
            LineHighlight,
            (byte)Math.Clamp(FillPatternIndex, 0, 3));
        undoManager.Execute(new AddCommandsAction([cmd]), loadedFile);
        IsFileDirty = true;
        BuildDrawContext();
    }

    // ---- Color mode editor state ----------------------------------------------------------
    [ObservableProperty] private int colorModeIndex;  // 0 = direct RGB, 1 = palette mode 1, 2 = palette mode 2
    [ObservableProperty] private bool colorTransparent;

    // ---- Networking (TCP send/receive) ---------------------------------------------------
    private readonly NAPLPS.Networking.NaplpsNetworkService _network = new();

    private readonly NAPLPS.Networking.NaplpsWebSocketClient _webSocket = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionStatus))]
    [NotifyPropertyChangedFor(nameof(HasConnectionStatus))]
    [NotifyPropertyChangedFor(nameof(NetworkListenerActionText))]
    private bool isNetworkListening;

    /// <summary>True while a byte stream opened by Connect is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNetworkStreamActive))]
    [NotifyPropertyChangedFor(nameof(IsPageWorkAvailable))]
    [NotifyPropertyChangedFor(nameof(IsAnimatedStatusVisible))]
    [NotifyPropertyChangedFor(nameof(IsStaticStatusVisible))]
    private bool isNetworkConnected;

    /// <summary>True while the app tries to open again a byte stream that was lost.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNetworkStreamActive))]
    [NotifyPropertyChangedFor(nameof(IsPageWorkAvailable))]
    [NotifyPropertyChangedFor(nameof(IsAnimatedStatusVisible))]
    [NotifyPropertyChangedFor(nameof(IsStaticStatusVisible))]
    private bool isNetworkReconnecting;

    /// <summary>True while a byte stream is open or is being opened again: the Network menu item is then Disconnect.</summary>
    public bool IsNetworkStreamActive => IsNetworkConnected || IsNetworkReconnecting;

    /// <summary>
    /// True when the page is a document the user can work on: step through, play, edit, inspect.
    /// False while a byte stream is open. The app is then a live viewer: the picture follows the
    /// stream, so everything that reads or changes the page as a document is off (the frame buttons
    /// and keys, the frame counter, Animate, Loop, Speed, Re-render, the Toolbox, Layers, Properties,
    /// the Sequence view, the Telidraw source, undo, imports, the designers and the macro recorder).
    /// File, zoom, the view settings, Save and Export stay: they do not fight the stream.
    /// </summary>
    public bool IsPageWorkAvailable => IsFileLoaded && !IsNetworkStreamActive;

    /// <summary>The status bar text "Animated". Not shown while a byte stream is open.</summary>
    public bool IsAnimatedStatusVisible => IsAnimated && !IsNetworkStreamActive;

    /// <summary>The status bar text "Static". Not shown while a byte stream is open.</summary>
    public bool IsStaticStatusVisible => !IsAnimated && !IsNetworkStreamActive;

    partial void OnIsNetworkConnectedChanged(bool value)
    {
        EnterLiveView();
        UpdateStreamBytesTimer();
        LeaveLiveView();
    }

    partial void OnIsNetworkReconnectingChanged(bool value)
    {
        EnterLiveView();
        LeaveLiveView();
    }

    /// <summary>No stream is open and none is being opened again: the live picture becomes a document.</summary>
    private void LeaveLiveView()
    {
        if (!IsNetworkStreamActive)
        {
            EndLiveStream();
        }
    }

    /// <summary>
    /// A stream opened: the app leaves edit mode and closes the panes and windows that work on
    /// the page as a document. Their commands are off until the stream closes.
    /// </summary>
    private void EnterLiveView()
    {
        if (!IsNetworkStreamActive)
        {
            return;
        }

        IsEditorMode = false;
        IsTelidrawPaneVisible = false;

        // The live page is shown whole: zoom and pan are off until the stream closes.
        FitToWindow();

        if (IsMacroRecording)
        {
            _macroRecordingBuffer.Clear();
            IsMacroRecording = false;
        }

        sequenceWindow?.Close();
        sequenceWindow = null;

        layersWindow?.Close();
        layersWindow = null;

        propertiesWindow?.Close();
        propertiesWindow = null;
    }

    /// <summary>
    /// The state of the byte stream in a few words ("Connected: host", "Reconnecting to host (3 of
    /// 10)", "Connection lost: host", "Disconnected"). Empty until Connect is used.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionStatus))]
    [NotifyPropertyChangedFor(nameof(HasConnectionStatus))]
    private string networkStreamStatus = string.Empty;

    /// <summary>The connection segment of the status bar: the listener, then the byte stream.</summary>
    public string ConnectionStatus
    {
        get
        {
            string listener = IsNetworkListening ? $"Listening on {NetworkListenPort}" : string.Empty;

            // The count of bytes received goes next to the host while the stream is open.
            string stream = NetworkStreamBytes.Length > 0 && NetworkStreamStatus.Length > 0 ? $"{NetworkStreamStatus} \u00b7 {NetworkStreamBytes}" : NetworkStreamStatus;

            if (listener.Length > 0 && stream.Length > 0)
            {
                return $"{listener}, {stream}";
            }

            return listener.Length > 0 ? listener : stream;
        }
    }

    /// <summary>True when the status bar has a connection segment to show.</summary>
    public bool HasConnectionStatus => ConnectionStatus.Length > 0;

    /// <summary>The text of the one listener button of the Network panel.</summary>
    public string NetworkListenerActionText => IsNetworkListening ? "Stop" : "Start";

    /// <summary>How many times a lost byte stream is opened again before the app gives up.</summary>
    public const int ReconnectAttempts = 10;

    /// <summary>
    /// The wait before the first attempt to open a lost stream again. Attempt n waits n times
    /// this, and no more than 5 times this: 1, 2, 3, 4 and then 5 seconds, 40 seconds for all ten.
    /// </summary>
    public TimeSpan ReconnectDelayUnit { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>The stream that the user asked for and has not closed: it is opened again when it is lost.</summary>
    private (string Host, int Port, string Name)? wantedStream;

    private CancellationTokenSource? reconnectCancel;
    private Task reconnectTask = Task.CompletedTask;
    [ObservableProperty] private int networkListenPort = 5510;
    [ObservableProperty] private string networkRemoteHost = "127.0.0.1";
    [ObservableProperty] private int networkRemotePort = 5510;
    [ObservableProperty] private string networkStatus = "Network: idle";

    /// <summary>
    /// The address that the Connect dialog shows: the public Telidraw stream from the start, then
    /// the last address that was entered. Kept apart from the remote host and port of Send, which
    /// is a TCP address only.
    /// </summary>
    [ObservableProperty] private string networkConnectHost = "wss://serve.telidraw.com/ws/nap";
    [ObservableProperty] private int networkConnectPort = 5510;

    [RelayCommand]
    private void StartNetworkListener()
    {
        // The browser sandbox has no TCP: StartListening would throw PlatformNotSupported
        // deep in the socket stack, so surface a status message instead.
        if (OperatingSystem.IsBrowser())
        {
            NetworkStatus = "Network: unavailable in the browser";
            return;
        }

        HookNetworkEvents();

        _network.ClearReceivedBuffer();
        _network.StartListening(NetworkListenPort);
        IsNetworkListening = true;
    }

    /// <summary>Hooks the events of the two transports. Safe to call more than once.</summary>
    private void HookNetworkEvents()
    {
        _network.StatusChanged -= HandleNetworkStatus;
        _network.StatusChanged += HandleNetworkStatus;
        _network.BytesReceived -= OnNetworkBytesReceived;
        _network.BytesReceived += OnNetworkBytesReceived;
        _network.ConnectionClosed -= HandleConnectionClosed;
        _network.ConnectionClosed += HandleConnectionClosed;

        _webSocket.StatusChanged -= HandleNetworkStatus;
        _webSocket.StatusChanged += HandleNetworkStatus;
        _webSocket.BytesReceived -= OnWebSocketBytesReceived;
        _webSocket.BytesReceived += OnWebSocketBytesReceived;
        _webSocket.ConnectionClosed -= HandleConnectionClosed;
        _webSocket.ConnectionClosed += HandleConnectionClosed;
    }

    /// <summary>
    /// Asks for the address of a byte stream and connects to it. The bytes are drawn as they
    /// arrive, as with the listener.
    /// </summary>
    [RelayCommand]
    private async Task ConnectToRemote()
    {
        var address = await ConnectDialogView.PromptAsync(NetworkConnectHost, NetworkConnectPort);

        if (address == null)
        {
            return;
        }

        NetworkConnectHost = address.Value.Host;
        NetworkConnectPort = address.Value.Port;

        await ConnectToStreamAsync(NetworkConnectHost, NetworkConnectPort);
    }

    /// <summary>
    /// Connects to a byte stream: a TCP connection to <paramref name="host"/> and
    /// <paramref name="port"/>, or a WebSocket when the host is a ws:// or wss:// address (the
    /// port is then part of that address). A browser has WebSockets only. A stream that is open
    /// is closed first. Returns true when the connection is open.
    /// </summary>
    public async Task<bool> ConnectToStreamAsync(string host, int port)
    {
        await DisconnectFromStreamAsync();

        host = host.Trim();

        bool isWebSocket = Uri.TryCreate(host, UriKind.Absolute, out var uri) && uri.Scheme is "ws" or "wss";

        if (!isWebSocket && OperatingSystem.IsBrowser())
        {
            NetworkStatus = "Network: a browser can connect to a ws:// or wss:// address only";
            NetworkStreamStatus = "Connect failed: TCP is not available in a browser";
            return false;
        }

        HookNetworkEvents();

        string name = isWebSocket ? uri!.Host : $"{host}:{port}";

        NetworkStatus = $"Network: connecting to {(isWebSocket ? host : name)}...";
        NetworkStreamStatus = $"Connecting to {name}";

        string? error = await OpenStreamAsync(host, port, CancellationToken.None);

        if (error == null)
        {
            wantedStream = (host, port, name);
            IsNetworkConnected = true;
            NetworkStreamStatus = $"Connected: {name}";
        }
        else
        {
            NetworkStatus = $"Network: connect failed — {error}";
            NetworkStreamStatus = $"Connect failed: {name}";
            IsNetworkConnected = false;
        }

        return IsNetworkConnected;
    }

    /// <summary>
    /// Opens the TCP connection or the WebSocket of a byte stream. Returns null when it is open,
    /// and the text of the error when it is not.
    /// </summary>
    private async Task<string?> OpenStreamAsync(string host, int port, CancellationToken cancel)
    {
        try
        {
            if (Uri.TryCreate(host, UriKind.Absolute, out var uri) && uri.Scheme is "ws" or "wss")
            {
                _webSocket.ClearReceivedBuffer();
                BeginLiveStream();
                await _webSocket.ConnectAsync(uri, cancel);
            }
            else
            {
                _network.ClearReceivedBuffer();
                BeginLiveStream();
                await _network.ConnectAsync(host, port, cancel);
            }

            return null;
        }
        catch (System.Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Opens again a stream that was lost: up to <see cref="ReconnectAttempts"/> attempts, each
    /// after a wait (see <see cref="ReconnectDelayUnit"/>). Disconnect stops it. When no attempt
    /// connects, the stream is given up and the status says that the connection is lost.
    /// </summary>
    private async Task ReconnectAsync((string Host, int Port, string Name) stream, CancellationToken cancel)
    {
        for (int attempt = 1; attempt <= ReconnectAttempts; attempt++)
        {
            NetworkStreamStatus = $"Reconnecting to {stream.Name} ({attempt} of {ReconnectAttempts})";

            try
            {
                await Task.Delay(ReconnectDelayUnit * Math.Min(attempt, 5), cancel);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            string? error = await OpenStreamAsync(stream.Host, stream.Port, cancel);

            if (cancel.IsCancellationRequested)
            {
                // Disconnect came during the attempt: it closes whatever the attempt opened.
                return;
            }

            if (error == null)
            {
                IsNetworkConnected = true;
                IsNetworkReconnecting = false;
                NetworkStreamStatus = $"Connected: {stream.Name}";

                return;
            }
        }

        wantedStream = null;
        IsNetworkReconnecting = false;
        NetworkStatus = $"Network: connection lost, {ReconnectAttempts} attempts to connect again failed";
        NetworkStreamStatus = $"Connection lost: {stream.Name}";
    }

    /// <summary>Closes the byte stream that Connect opened.</summary>
    [RelayCommand]
    private async Task DisconnectFromRemote()
    {
        await DisconnectFromStreamAsync();
    }

    /// <summary>
    /// The one Network menu item for a byte stream: it closes the stream when one is open or is being
    /// opened again, and asks for an address and connects when none is.
    /// </summary>
    [RelayCommand]
    private async Task ToggleRemoteConnection()
    {
        if (IsNetworkStreamActive)
        {
            await DisconnectFromStreamAsync();
        }
        else
        {
            await ConnectToRemote();
        }
    }

    /// <summary>
    /// Closes the byte stream that <see cref="ConnectToStreamAsync"/> opened, if one is open, and
    /// stops the attempts to open a lost one again.
    /// </summary>
    public async Task DisconnectFromStreamAsync()
    {
        bool hadStream = wantedStream != null;

        wantedStream = null;

        reconnectCancel?.Cancel();
        reconnectCancel = null;

        // An attempt that is in progress ends first: it uses the same transports.
        await reconnectTask;

        _network.Disconnect();

        if (_webSocket.IsConnected)
        {
            await _webSocket.DisconnectAsync();
        }

        IsNetworkConnected = false;
        IsNetworkReconnecting = false;

        if (hadStream)
        {
            NetworkStreamStatus = "Disconnected";
        }
    }

    private void HandleConnectionClosed()
    {
        // The event comes from a worker thread, and also for a stream that this side closed
        // to open the next one: the state is read when the UI thread gets to it.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsNetworkConnected = _network.IsConnected || _webSocket.IsConnected;

            // The stream ended and the user did not close it: open it again.
            if (!IsNetworkConnected && !IsNetworkReconnecting && wantedStream is { } stream)
            {
                IsNetworkReconnecting = true;
                reconnectCancel = new CancellationTokenSource();
                reconnectTask = ReconnectAsync(stream, reconnectCancel.Token);
            }
        });
    }

    [RelayCommand]
    private void StopNetworkListener()
    {
        _network.StopListening();
        IsNetworkListening = false;
    }

    /// <summary>The one listener item of the Network menu and of the Network panel: starts the listener, or stops it when it runs.</summary>
    [RelayCommand]
    private void ToggleNetworkListener()
    {
        if (IsNetworkListening)
        {
            StopNetworkListener();
        }
        else
        {
            StartNetworkListener();
        }
    }

    [RelayCommand]
    private async Task SendDocumentToRemote()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (loadedFile == null)
        {
            NetworkStatus = "Network: no document loaded";
            return;
        }

        try
        {
            NetworkStatus = $"Network: sending to {NetworkRemoteHost}:{NetworkRemotePort}...";
            var bytes = loadedFile.ToBytes();
            await NAPLPS.Networking.NaplpsNetworkService.SendAsync(NetworkRemoteHost, NetworkRemotePort, bytes);
            NetworkStatus = $"Network: sent {bytes.Length} bytes to {NetworkRemoteHost}:{NetworkRemotePort}";
        }
        catch (System.Exception ex)
        {
            NetworkStatus = $"Network: send failed — {ex.Message}";
        }
    }

    private void HandleNetworkStatus(string status)
    {
        // Network events fire on worker threads; marshal back to UI thread for VM updates.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            NetworkStatus = $"Network: {status}";
        });
    }

    private void OnNetworkBytesReceived(byte[] chunk)
    {
        // The TCP endpoint is the listener and the client of Connect. Bytes of the client are a
        // live stream; bytes that the listener took are a document that was sent to the app.
        if (_network.IsConnected)
        {
            ReceiveLiveChunk(chunk);
        }
        else
        {
            RenderReceivedBytes(_network);
        }
    }

    private void OnWebSocketBytesReceived(byte[] chunk)
    {
        ReceiveLiveChunk(chunk);
    }

    /// <summary>Bytes that came in from the open stream since it was opened. Written on worker threads.</summary>
    private long streamBytesTotal;

    private Avalonia.Threading.DispatcherTimer? streamBytesTimer;

    /// <summary>
    /// How many bytes came in from the open stream since it was opened, as the status bar shows it
    /// next to the host ("512 B", "12.4 KB", "3.1 MB"). Empty when no stream is open.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionStatus))]
    [NotifyPropertyChangedFor(nameof(HasConnectionStatus))]
    private string networkStreamBytes = string.Empty;

    /// <summary>
    /// Starts the count of the bytes of a stream when one opens, and ends it when none is open. The
    /// text is brought up to date once a second and not with each chunk: a stream gives many chunks.
    /// </summary>
    private void UpdateStreamBytesTimer()
    {
        if (IsNetworkConnected)
        {
            if (streamBytesTimer != null)
            {
                return;
            }

            // The count starts when the connection is opened (BeginLiveStream): bytes can come in
            // before this runs.
            NetworkStreamBytes = DescribeBytes(Interlocked.Read(ref streamBytesTotal));

            streamBytesTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            streamBytesTimer.Tick += (_, _) => NetworkStreamBytes = DescribeBytes(Interlocked.Read(ref streamBytesTotal));
            streamBytesTimer.Start();
        }
        else
        {
            streamBytesTimer?.Stop();
            streamBytesTimer = null;
            NetworkStreamBytes = string.Empty;
        }
    }

    private static string DescribeBytes(long count)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;

        if (count >= 1048576)
        {
            return string.Format(culture, "{0:0.0} MB", count / 1048576.0);
        }

        if (count >= 1024)
        {
            return string.Format(culture, "{0:0.0} KB", count / 1024.0);
        }

        return string.Format(culture, "{0} B", count);
    }

    #region Live stream drawing

    // A stream of Connect is drawn by the library's stream session: each chunk goes to the decoder
    // once, and only the commands it completed are painted onto the picture that is there. A draw
    // costs the size of the chunk, not the size of everything received since Connect, and the
    // bytes are not kept. (A document that the listener receives is small and whole: it is still
    // parsed and drawn from its first byte, see RenderReceivedBytes.)
    //
    // With Palette Animation on, the session draws the whole picture again when a SET COLOR
    // defines a colour map entry again and when a BLINK process changes a colour: the picture
    // then behaves as on a terminal with a colour look-up table. Those draws cost the size of the
    // stream so far. With Palette Animation off, pixels never change after they are drawn.

    /// <summary>Chunks that came in on worker threads and are not yet in the session.</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<byte[]> liveChunks = new();

    /// <summary>True from the moment a stream is opened until it is given up: chunks are taken only then.</summary>
    private volatile bool liveAccepting;

    private NAPLPS.NaplpsStreamSession? liveSession;

    /// <summary>The pixels of the session, copied out for the bitmap of the canvas. Kept between draws.</summary>
    private byte[]? liveFrame;

    private bool liveDrawBusy;

    private Avalonia.Threading.DispatcherTimer? liveBlinkTimer;

    /// <summary>The unit of a blink interval in X3.110 is a tenth of a second.</summary>
    private const int LiveBlinkMilliseconds = 100;

    private void ReceiveLiveChunk(byte[] chunk)
    {
        if (!liveAccepting || chunk.Length == 0)
        {
            return;
        }

        Interlocked.Add(ref streamBytesTotal, chunk.Length);
        liveChunks.Enqueue(chunk);

        // One draw that waits takes every chunk that arrives until it runs: no second one is queued.
        if (Interlocked.Exchange(ref receivedDrawQueued, 1) == 1)
        {
            return;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            Interlocked.Exchange(ref receivedDrawQueued, 0);
            await DrawLiveChunksAsync();
        });
    }

    /// <summary>A new stream starts with an empty picture: called before a connection is opened.</summary>
    private void BeginLiveStream()
    {
        DisposeLiveSession();
        liveChunks.Clear();
        Interlocked.Exchange(ref streamBytesTotal, 0);
        liveAccepting = true;
    }

    private async Task DrawLiveChunksAsync()
    {
        // The first draw of a stream waits for a render of the document to end (see below). A
        // draw that is posted in that time leaves its chunks to the one that runs.
        if (liveDrawBusy)
        {
            return;
        }

        liveDrawBusy = true;

        try
        {
            while (liveAccepting && !liveChunks.IsEmpty)
            {
                var session = liveSession ??= CreateLiveSession();

                while (liveChunks.TryDequeue(out var chunk))
                {
                    session.Append(chunk);
                }

                // The decoder has the bytes: the copy that the endpoint keeps is not needed.
                _network.ClearReceivedBuffer();
                _webSocket.ClearReceivedBuffer();

                session.Paint();

                if (session.Format == null)
                {
                    // Too few bytes to tell the system type (NAPLPS, Telidon or Prodigy): nothing to show yet.
                    continue;
                }

                if (!ReferenceEquals(loadedFile, session.Format))
                {
                    await AdoptLiveFormatAsync(session);
                }

                if (ReferenceEquals(liveSession, session))
                {
                    PresentLiveFrame(session);
                }
            }
        }
        catch (System.Exception ex)
        {
            // The session cannot go on after a fault: the next chunk starts a new picture.
            NetworkStatus = $"Network: draw error — {ex.Message}";
            DisposeLiveSession();
        }
        finally
        {
            liveDrawBusy = false;
        }
    }

    private NAPLPS.NaplpsStreamSession CreateLiveSession()
    {
        var (width, height) = GetSize();

        var session = new NAPLPS.NaplpsStreamSession(width, height, prodigy: false)
        {
            PaletteAnimation = IsPaletteAnimationActive
        };

        liveBlinkTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(LiveBlinkMilliseconds) };
        liveBlinkTimer.Tick += (_, _) => TickLiveBlink();
        liveBlinkTimer.Start();

        return session;
    }

    /// <summary>
    /// The page of the session becomes the page of the app, so that Save and Export work on the
    /// live picture. The draw context of the document that was open goes: the session draws now.
    /// </summary>
    private async Task AdoptLiveFormatAsync(NAPLPS.NaplpsStreamSession session)
    {
        StopBlinkTimer();
        renderCancellationToken?.Cancel();

        // A play of the document that was open ends before its draw context is disposed.
        await renderLock.WaitAsync();

        try
        {
            drawContext?.Dispose();
            drawContext = null;
        }
        finally
        {
            renderLock.Release();
        }

        if (!ReferenceEquals(liveSession, session) || session.Format == null)
        {
            return;
        }

        loadedFile = session.Format;
        IsFileLoaded = true;
        IsEditorMode = false;
        NotifyFileDiagnostics();
    }

    private void PresentLiveFrame(NAPLPS.NaplpsStreamSession session)
    {
        int size = session.Width * session.Height * 4;

        if (liveFrame == null || liveFrame.Length != size)
        {
            liveFrame = new byte[size];
        }

        session.CopyFramebufferTo(liveFrame);
        CanvasImage = Extensions.ToBitmap(liveFrame, session.Width, session.Height);
    }

    private void TickLiveBlink()
    {
        if (liveSession is not { } session || liveDrawBusy)
        {
            return;
        }

        try
        {
            if (session.HasBlink && session.TickBlink(LiveBlinkMilliseconds))
            {
                PresentLiveFrame(session);
            }
        }
        catch (System.Exception ex)
        {
            NetworkStatus = $"Network: draw error — {ex.Message}";
            DisposeLiveSession();
        }
    }

    private void DisposeLiveSession()
    {
        liveBlinkTimer?.Stop();
        liveBlinkTimer = null;

        liveSession?.Dispose();
        liveSession = null;
        liveFrame = null;
    }

    /// <summary>
    /// The stream closed. The picture that it drew stays as a document: the commands of the session
    /// are written to bytes and read again as a page, once, so that the frame buttons, the editor
    /// and the other document features work on it as on a file.
    /// </summary>
    private void EndLiveStream()
    {
        liveAccepting = false;

        var session = liveSession;

        if (session == null)
        {
            liveChunks.Clear();
            return;
        }

        byte[]? page = null;

        try
        {
            while (liveChunks.TryDequeue(out var chunk))
            {
                session.Append(chunk);
            }

            // The stream is over: a command that ran to the last byte is complete.
            session.Flush();

            if (session.Format != null && ReferenceEquals(loadedFile, session.Format))
            {
                page = session.Format.ToBytes();
            }
        }
        catch (System.Exception ex)
        {
            NetworkStatus = $"Network: draw error — {ex.Message}";
        }

        DisposeLiveSession();

        if (page is { Length: > 0 })
        {
            loadedFile = NaplpsFormat.FromBytes(page);
            BuildDrawContext();
            _ = UpdateCanvas();
        }
    }

    #endregion

    /// <summary>1 while a draw of received bytes waits for the UI thread.</summary>
    private int receivedDrawQueued;

    private void RenderReceivedBytes(NAPLPS.Networking.NaplpsEndpoint endpoint)
    {
        // A document that the listener receives. Each draw takes the whole buffer, so one draw
        // that waits covers every chunk that arrives until it runs: no second one is queued.
        if (Interlocked.Exchange(ref receivedDrawQueued, 1) == 1)
        {
            return;
        }

        // Re-parse the entire received buffer and replace the loaded document. Cheap for
        // small streams, would need incremental rendering for large ones — defer that.
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            Interlocked.Exchange(ref receivedDrawQueued, 0);

            try
            {
                var bytes = endpoint.SnapshotReceivedBuffer();
                if (bytes.Length == 0) { return; }

                loadedFile = NaplpsFormat.FromBytes(bytes);
                IsFileLoaded = true;
                IsEditorMode = false;  // network-received content is view-mode by default
                BuildDrawContext();
                await UpdateCanvas();
                NetworkStatus = $"Network: rendered {bytes.Length} received bytes";
            }
            catch (System.Exception ex)
            {
                NetworkStatus = $"Network: parse error — {ex.Message}";
            }
        });
    }

    [RelayCommand]
    private void ApplyColorMode()
    {
        // SELECT COLOR with transparent flag is the cleanest way to commit a transparent
        // background. Mode toggling itself is done via SELECT COLOR with the operand bytes
        // structured for the chosen mode — handled by BuildSelectColor.
        if (loadedFile == null) { return; }

        if (ColorTransparent)
        {
            var cmd = NaplpsCommandBuilder.BuildSetColorTransparent();
            undoManager.Execute(new AddCommandsAction([cmd]), loadedFile);
            IsFileDirty = true;
            BuildDrawContext();
        }
    }

    /// <summary>
    /// Apply a palette preset by updating every PaletteColor's R/G/B. The RgbChanged
    /// event fires per entry, which emits SELECT COLOR + SET COLOR + SELECT COLOR
    /// triples through UndoManager — baking the palette change into the .nap so it
    /// survives save/reload.
    /// </summary>
    private void ApplyPalettePreset(Dictionary<byte, NaplpsColor> preset)
    {
        if (loadedFile == null || PaletteColors == null)
        {
            return;
        }

        foreach (var entry in PaletteColors)
        {
            if (preset.TryGetValue(entry.Index, out var color))
            {
                // Assigning triggers RgbChanged → OnPaletteEntryEdited which emits the
                // SELECT+SET+SELECT command triple for this slot. Do NOT use LoadFromNaplpsColor
                // here (that path bypasses the event, which is only right for initial load).
                entry.Red = color.Red;
                entry.Green = color.Green;
                entry.Blue = color.Blue;
            }
        }

        UpdateColorBrushes();
    }

    [RelayCommand]
    private void ToggleGrid()
    {
        GridSettings.IsVisible = !GridSettings.IsVisible;
    }

    [RelayCommand]
    private void ToggleSnap()
    {
        GridSettings.IsSnapEnabled = !GridSettings.IsSnapEnabled;
    }

    [RelayCommand]
    private void SetGridSpacing(string spacing)
    {
        float value = spacing switch
        {
            "1/10" => 1.0f / 10.0f,
            "1/20" => 1.0f / 20.0f,
            "1/40" => 1.0f / 40.0f,
            "1/80" => 1.0f / 80.0f,
            _ => 1.0f / 40.0f
        };
        GridSettings.SpacingX = value;
        GridSettings.SpacingY = value * 0.75f; // Maintain 4:3 aspect ratio
    }

    partial void OnIsFilledModeChanged(bool value)
    {
        rectangleTool.IsFilled = value;
        polygonTool.IsFilled = value;
        arcTool.IsFilled = value;
    }

    private void InitializePalette()
    {
        var colors = new ObservableCollection<PaletteColor>();

        foreach (var kvp in NaplpsState.ColorMapDefaults)
        {
            var entry = new PaletteColor { Index = kvp.Key };

            // Seed R/G/B from the 0-255 NaplpsColor, which triggers RefreshBrush internally.
            // LoadFromNaplpsColor bypasses the RgbChanged event so bulk init doesn't emit
            // N SetColor commands.
            entry.LoadFromNaplpsColor(kvp.Value);
            entry.RgbChanged += OnPaletteEntryEdited;

            colors.Add(entry);
        }

        PaletteColors = colors;
    }

    /// <summary>
    /// Handler invoked when the user mutates R/G/B on a palette entry from the Palette
    /// Editor. Emits SELECT COLOR (target entry) + SET COLOR (new RGB) + SELECT COLOR
    /// (restore) so the edited slot is updated without disturbing the user's current
    /// foreground selection. Routes through the shared UndoManager.
    /// </summary>
    private void OnPaletteEntryEdited(object? sender, EventArgs e)
    {
        if (loadedFile == null || sender is not PaletteColor entry)
        {
            return;
        }

        var prevForeground = EditorForegroundIndex;

        var selectEdited = NaplpsCommandBuilder.BuildSelectColor(entry.Index);
        var setColor = NaplpsCommandBuilder.BuildSetColorRgb(entry.Green, entry.Red, entry.Blue);
        var selectRestore = NaplpsCommandBuilder.BuildSelectColor(prevForeground);

        var action = new AddCommandsAction([selectEdited, setColor, selectRestore]);
        undoManager.Execute(action, loadedFile);
    }

    private void UpdateColorBrushes()
    {
        var fg = PaletteColors?.FirstOrDefault(p => p.Index == EditorForegroundIndex);
        if (fg != null)
        {
            ForegroundColorBrush = new SolidColorBrush(Avalonia.Media.Color.FromRgb(fg.Red, fg.Green, fg.Blue));
        }

        var bg = PaletteColors?.FirstOrDefault(p => p.Index == EditorBackgroundIndex);
        if (bg != null)
        {
            BackgroundColorBrush = new SolidColorBrush(Avalonia.Media.Color.FromRgb(bg.Red, bg.Green, bg.Blue));
        }
    }

    /// <summary>
    /// Delete everything selected, as one undo step. The drawing-point and color commands
    /// that served only the deleted shapes go with them; what is left is not disturbed.
    /// </summary>
    [RelayCommand]
    private async Task DeleteSelected()
    {
        if (loadedFile == null)
        {
            return;
        }

        var indices = SelectedIndices();

        if (indices.Count == 0)
        {
            return;
        }

        var edit = SelectionEditor.PlanDelete(loadedFile, indices)
            // No careful plan possible (the selection is itself an attribute command, or the
            // file holds macro expansions): remove exactly the selected commands.
            ?? new SelectionEdit(new CompositeAction(indices.OrderByDescending(i => i).Select(i => (IEditorAction)new RemoveCommandsAction(loadedFile, i))), []);

        await ApplySelectionEdit(edit);
    }

    // Called from MainWindow code-behind
    public void OnEditorPointerPressed(Avalonia.Point pos, Avalonia.Size controlSize, bool isRightButton, bool additive = false, bool ctrlHeld = false, bool shiftHeld = false)
    {
        if (!IsEditorMode || loadedFile == null)
        {
            return;
        }

        if (isRightButton)
        {
            // Right-click on palette sets background color (handled by SelectPaletteColor)
            return;
        }

        SyncToolContext();

        var canvasSizeObj = GetSizeObj();
        var (normX, normY) = CoordinateMapper.ScreenToNaplps(pos, controlSize, canvasSizeObj, ImageStretch);
        normX = GridSettings.SnapX(normX);
        normY = GridSettings.SnapY(normY);

        // Feed Shift/Ctrl state into SelectTool BEFORE the press so hit-tests honor
        // additive-selection semantics (toggle instead of replace).
        if (ActiveTool is SelectTool stPre)
        {
            stPre.AdditiveModifier = additive;
        }

        // A tap away from the live text insertion point commits the typed run first;
        // TextTool's press would otherwise drop the buffer for the new insertion point.
        // A tap on the insertion point keeps the buffer so typing resumes there.
        if (ActiveTool is TextTool ttPre && ttPre.HasPendingCommit && !ttPre.IsNearInsertionPoint(normX, normY))
        {
            CommitToolCommands(ttPre.CommitText());
        }

        // Ctrl-click while drawing a polygon forces a real vertex on top of the origin
        // instead of closing the shape via the auto-snap.
        polygonTool.ForceAddVertex = ctrlHeld;
        // Shift constrains the arc's final end onto the implied start+through-point circle.
        arcTool.ConstrainToCircle = shiftHeld;

        ActiveTool.OnPointerPressed(normX, normY, isRightButton);

        // Update selection state from SelectTool
        if (ActiveTool is SelectTool st)
        {
            SelectedCommandIndex = st.SelectedIndex;
            EditorPreview = st.GetPreview();
        }
        else if (ActiveTool is TextTool tt)
        {
            // Show the caret at the new insertion point right away.
            EditorPreview = tt.GetPreview();
        }

        ToolHint = ActiveTool.ToolHint ?? string.Empty;
        RefreshPolygonState();
    }

    public void OnEditorPointerMoved(Avalonia.Point pos, Avalonia.Size controlSize)
    {
        if (!IsEditorMode || loadedFile == null)
        {
            return;
        }

        var canvasSizeObj = GetSizeObj();
        var (normX, normY) = CoordinateMapper.ScreenToNaplps(pos, controlSize, canvasSizeObj, ImageStretch);
        normX = GridSettings.SnapX(normX);
        normY = GridSettings.SnapY(normY);
        ActiveTool.OnPointerMoved(normX, normY);

        // Status-bar coord readout in NAPLPS-normalized coords (X: 0..1, Y: 0..0.75).
        CoordReadout = $"X={normX:F4}  Y={normY:F4}";

        // Update rubber-band preview
        EditorPreview = ActiveTool.GetPreview();
        ToolHint = ActiveTool.ToolHint ?? string.Empty;
    }

    /// <summary>
    /// Several pointer positions that arrived together, oldest first. A stylus reports more
    /// samples than the screen has frames; the tool gets every one of them, and the preview is
    /// rebuilt once for the lot.
    /// </summary>
    public void OnEditorPointerMoved(IReadOnlyList<Avalonia.Point> positions, Avalonia.Size controlSize)
    {
        if (!IsEditorMode || loadedFile == null || positions.Count == 0)
        {
            return;
        }

        var canvasSizeObj = GetSizeObj();
        float normX = 0, normY = 0;

        foreach (var pos in positions)
        {
            (normX, normY) = CoordinateMapper.ScreenToNaplps(pos, controlSize, canvasSizeObj, ImageStretch);
            normX = GridSettings.SnapX(normX);
            normY = GridSettings.SnapY(normY);
            ActiveTool.OnPointerMoved(normX, normY);
        }

        CoordReadout = $"X={normX:F4}  Y={normY:F4}";
        EditorPreview = ActiveTool.GetPreview();
        ToolHint = ActiveTool.ToolHint ?? string.Empty;
    }

    public async void OnEditorPointerReleased(Avalonia.Point pos, Avalonia.Size controlSize, bool shiftHeld = false)
    {
        if (!IsEditorMode || loadedFile == null)
        {
            return;
        }

        SyncToolContext();

        var canvasSizeObj = GetSizeObj();
        var (normX, normY) = CoordinateMapper.ScreenToNaplps(pos, controlSize, canvasSizeObj, ImageStretch);
        normX = GridSettings.SnapX(normX);
        normY = GridSettings.SnapY(normY);

        arcTool.ConstrainToCircle = shiftHeld;
        var commands = ActiveTool.OnPointerReleased(normX, normY);
        ToolHint = ActiveTool.ToolHint ?? string.Empty;
        RefreshPolygonState();

        // Keep the selection outline up after release: SelectTool's GetPreview() returns
        // the bbox + vertex handles of the primary selection even when idle. Every other
        // tool returns null once the stroke is committed, so nulling still works for them.
        if (ActiveTool is SelectTool stRel)
        {
            SelectedCommandIndex = stRel.SelectedIndex;
            EditorPreview = stRel.GetPreview();
        }
        else if (ActiveTool is TextTool ttRel)
        {
            // The insertion point outlives the release; keep its caret / typed text up.
            EditorPreview = ttRel.GetPreview();
        }
        else if (ActiveTool is PolygonTool ptRel && ptRel.VertexCount > 0)
        {
            // Touch/pen place-on-release leaves an open polygon after every lift; keep
            // its outline visible between strokes.
            EditorPreview = ptRel.GetPreview();
        }
        else if (ActiveTool is ArcTool atRel && atRel.PointCount > 0)
        {
            // The same for an open arc: a finger does not hover, so without this the placed
            // points vanish on the lift and nothing on the canvas shows an arc is open.
            EditorPreview = atRel.GetPreview();
        }
        else
        {
            EditorPreview = null;
        }

        // Edits in place (a moved selection, a dragged handle, erased shapes) come back as an
        // action instead of a list of new commands.
        var editAction = ActiveTool.PendingEditAction;
        if (editAction != null)
        {
            IReadOnlyList<int> selection = ActiveTool is SelectTool selecting ? [.. selecting.SelectedIndices] : [];
            await ApplySelectionEdit(new SelectionEdit(editAction, selection));
            return;
        }

        CommitToolCommands(commands);
    }

    /// <summary>Build a TEXTURE command from the UI's texture state: the line pattern and
    /// the highlight of the side panel, the fill pattern and its pel size of the fill-pattern
    /// picker. Used to make strokes honor them even when the file has no pre-existing TEXTURE
    /// in its stream.</summary>
    private (byte opcode, NaplpsOperands operands) BuildCurrentTextureCommand()
    {
        byte linePattern = (byte)Math.Clamp(LineTextureIndex, 0, 3);
        byte fillPattern = (byte)Math.Clamp(FillPatternIndex, 0, 3);
        var maskSize = new Vector3((float)FillPelWidth / 40.0f, (float)FillPelHeight / 40.0f, 0);
        return NaplpsCommandBuilder.BuildTexture(linePattern, LineHighlight, fillPattern, maskSize: maskSize, multiByteValue: loadedFile?.State.MultiByteValue ?? 3);
    }

    /// <summary>
    /// The TEXTURE command a stroke of this tool needs in front of it, or null when the stream
    /// is already where the UI is. A filled stroke takes the fill pattern and the highlight
    /// from TEXTURE; a line or an outline takes the line pattern.
    /// </summary>
    private (byte opcode, NaplpsOperands operands)? TextureCommandFor(EditorToolBase tool)
    {
        if (loadedFile == null)
        {
            return null;
        }

        var tx = BuildCurrentTextureCommand();

        if (tool.EmitsFilledGeometry)
        {
            return IsTextureRedundant(tx) ? null : tx;
        }

        if (tool.EmitsLineGeometry)
        {
            // A stream with no TEXTURE in it draws solid lines. Nothing is written for a line
            // until the pattern picked differs from the one in force where the stroke goes.
            var wanted = (NaplpsTexture.LineTextures)Math.Clamp(LineTextureIndex, 0, 3);

            return EditState.Texture.LineTexture == wanted ? null : tx;
        }

        return null;
    }

    /// <summary>Scan backwards through the committed stream to find the effective texture
    /// state, and return true when the proposed TEXTURE would just re-establish what's
    /// already in force. Skipping redundant emissions keeps the stream tidy without
    /// forcing a separate post-processing pass. NSR resets the state, so any TEXTURE
    /// before an NSR doesn't count.</summary>
    private bool IsTextureRedundant((byte opcode, NaplpsOperands operands) tx)
    {
        if (loadedFile == null) { return false; }

        for (int i = (InsertAt ?? loadedFile.Commands.Count) - 1; i >= 0; i--)
        {
            var cmd = loadedFile.Commands[i].Command;

            if (cmd is NAPLPS.Commands.TextureCommand)
            {
                var prev = cmd.Operands;
                if (prev.Count != tx.operands.Count) { return false; }
                for (int j = 0; j < prev.Count; j++)
                {
                    if (prev[j] != tx.operands[j]) { return false; }
                }
                return true;
            }

            if (cmd is NAPLPS.Commands.NonSelectiveResetCommand)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Commits a list of NAPLPS commands with optional color prefix and undo support.
    /// Shared by OnEditorPointerReleased and tool-switch text commit.
    /// </summary>
    private async void CommitToolCommands(List<(byte opcode, NaplpsOperands operands)> commands)
    {
        if (loadedFile == null || commands.Count == 0)
        {
            return;
        }

        // New commands go on the active layer. Drawn onto a hidden one they would vanish as
        // they are drawn; a locked one is not to be changed.
        if (LayerManager.ActiveLayer is { } target && (!target.IsVisible || target.IsLocked))
        {
            ToolHint = target.IsVisible
                ? $"Layer \"{target.Name}\" is locked: nothing was drawn. Unlock it, or pick another layer."
                : $"Layer \"{target.Name}\" is hidden: nothing was drawn. Show it, or pick another layer.";
            return;
        }

        // Prepend a SELECT COLOR (mode 2) so the stroke honors both user-chosen FG and BG.
        // Mode 2 sets both in one command; fill patterns / text cells use the BG byte.
        {
            var (colorOp, colorOps) = NaplpsCommandBuilder.BuildSelectColor(EditorForegroundIndex, EditorBackgroundIndex);
            commands.Insert(0, (colorOp, colorOps));
        }

        // Prepend TEXTURE so the stroke is drawn with what the UI shows: the fill pattern
        // for a filled stroke (on blank files too), the line pattern for a line or an outline.
        if (TextureCommandFor(ActiveTool) is { } tx)
        {
            commands.Insert(1, tx);
        }

        // The pen size, when the stream is not already at it. It goes behind the SELECT COLOR,
        // never to the front: a file whose first command is DOMAIN with the default operand
        // widths starts with the bytes A1 C8, and that is how a Prodigy file is recognised.
        var pel = LogicalPelCommand();

        if (pel != null)
        {
            commands.Insert(1, pel.Value);
        }

        // X3.110 5.3.2.4.2, Note: with a logical pel of no size every line is solid, whatever
        // the line texture. The pattern is still written; say why it does not show.
        bool noPel = pel != null ? PenSize == 0 : EditState.LogicalPel == Vector2.Zero;
        string? patternNote = ActiveTool.EmitsLineGeometry && LineTextureIndex != 0 && noPel
            ? "The line pattern needs a pen size above 0: with none, the standard draws every line solid. Raise Pen size in Line / Texture."
            : null;

        // The canvas shows an earlier frame: the stroke goes into the stream there, and what
        // is drawn after it stays as it is.
        if (InsertAt is int at)
        {
            var insertion = SelectionEditor.PlanInsert(loadedFile, at, commands);

            if (insertion == null)
            {
                ToolHint = "Nothing was drawn: a stroke cannot go in at this frame without changing what is drawn after it. Step to another frame, or to the last one.";
                return;
            }

            ExecuteEdit(insertion.Action);
            insertFrames[insertion.Action] = (at, insertion.After);
            IsFileDirty = true;

            BuildDrawContext();
            await ShowEditFrame(insertion.After);
            SyncTelidrawFromFormat();
            ToolHint = patternNote ?? ToolHint;
            return;
        }

        // Code the commands for this stream: a 7-bit file stays 7-bit, and text is written
        // where the text set is in force.
        commands = StreamCoding.ForAppend(loadedFile, commands);

        // If the macro recorder is running, also copy each command's raw bytes into the
        // recording buffer. The buffer gets wrapped with DefMacro + End when the user
        // clicks Stop, producing a single macro-definition sequence.
        if (IsMacroRecording)
        {
            foreach (var (opcode, operands) in commands)
            {
                _macroRecordingBuffer.Add(opcode);
                _macroRecordingBuffer.AddRange(operands);
            }
        }

        var action = new AddCommandsAction(commands);
        undoManager.Execute(action, loadedFile);
        IsFileDirty = true;

        BuildDrawContext();
        await UpdateCanvas();
        SyncTelidrawFromFormat();
        ToolHint = patternNote ?? ToolHint;
    }

    /// <summary>
    /// Open the DRCS character designer as a modal. When the user commits, emit a
    /// DEF DRCS control command with the slot char + simplified 8×10 bitmap bytes,
    /// followed by END.
    /// </summary>
    [RelayCommand]
    private async Task OpenDrcsDesigner()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (loadedFile == null)
        {
            return;
        }

        var result = await DrcsDesignerView.PromptAsync();

        if (result is not var (slot, bitmap))
        {
            return;
        }

        var operands = new NaplpsOperands { (byte)slot };
        operands.AddRange(bitmap);

        var defDrcs = (NaplpsCommandBuilder.OpDefDrcs, operands);
        var end = (NaplpsCommandBuilder.OpEnd, new NaplpsOperands());

        undoManager.Execute(new AddCommandsAction([defDrcs, end]), loadedFile);
        IsFileDirty = true;

        BuildDrawContext();
        await UpdateCanvas();
    }

    /// <summary>
    /// Open the texture mask designer as a modal. When committed, emit DEF TEXTURE with
    /// the mask id (4/1-4/4) + pattern bytes + mask bytes, followed by END.
    /// </summary>
    [RelayCommand]
    private async Task OpenTextureDesigner()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        if (loadedFile == null)
        {
            return;
        }

        var result = await TextureDesignerView.PromptAsync();

        if (result is not var (maskId, pattern, mask))
        {
            return;
        }

        // DefTexture operand layout per spec: first byte is 4/1..4/4 selecting mask A..D.
        var operands = new NaplpsOperands { (byte)(0x41 + maskId) };
        operands.AddRange(pattern);
        operands.AddRange(mask);

        var defTexture = (NaplpsCommandBuilder.OpDefTexture, operands);
        var end = (NaplpsCommandBuilder.OpEnd, new NaplpsOperands());

        undoManager.Execute(new AddCommandsAction([defTexture, end]), loadedFile);
        IsFileDirty = true;

        BuildDrawContext();
        await UpdateCanvas();
    }

    /// <summary>
    /// Called by the generated OnTelidrawSourceChanged partial when the text pane content
    /// changes. Recompiles the source and updates the canvas. Uses BareFormat so the
    /// raw commands round-trip byte-identically.
    /// </summary>
    partial void OnTelidrawSourceChanged(string value)
    {
        // Suppress recompile when WE wrote the source (FileLoad, SyncTelidrawFromFormat).
        // Only user keystrokes in the text pane should trigger the lex/parse/compile cycle.
        if (_suppressTelidrawRecompile)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(value) || loadedFile == null)
        {
            return;
        }

        _telidrawSourceDirty = true;

        try
        {
            var tokens = new NAPLPS.Telidraw.Lexer(value).Tokenize();
            var parser = new NAPLPS.Telidraw.Parser(tokens);
            var ast = parser.Parse();

            if (parser.Diagnostics.Count > 0)
            {
                return; // Don't recompile on parse errors — user is mid-edit
            }

            var compiler = new NAPLPS.Telidraw.Compiler(ast) { BareFormat = true };
            var newFormat = compiler.Compile();

            if (compiler.Diagnostics.Count > 0)
            {
                return;
            }

            loadedFile = newFormat;
            _telidrawSourceDirty = false;
            IsFileDirty = true;

            // The history and the selection index into the command list this one replaces.
            undoManager.Clear();
            ClearSelection();

            BuildDrawContext();
            _ = UpdateCanvas();
        }
        catch
        {
            // Swallow — user is typing and the source is temporarily invalid.
        }
    }

    /// <summary>
    /// After any tool action that mutates Commands, refresh the Telidraw text pane with the
    /// newly decompiled source. Skipped if the text pane triggered this recompile cycle
    /// (to avoid infinite loops).
    /// </summary>
    private void SyncTelidrawFromFormat()
    {
        if (_telidrawSourceDirty || loadedFile == null || !IsTelidrawPaneVisible)
        {
            return;
        }

        try
        {
            _suppressTelidrawRecompile = true;
            TelidrawSource = NAPLPS.Telidraw.Decompiler.Decompile(loadedFile);
        }
        catch
        {
            // Decompile failure shouldn't crash the editor.
        }
        finally
        {
            _suppressTelidrawRecompile = false;
        }
    }

    [RelayCommand]
    private void ToggleTelidrawPane()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        IsTelidrawPaneVisible = !IsTelidrawPaneVisible;

        if (IsTelidrawPaneVisible && loadedFile != null)
        {
            SyncTelidrawFromFormat();
        }
    }

    /// <summary>Begin capturing subsequent tool commits into the macro recorder buffer.</summary>
    [RelayCommand]
    private void StartMacroRecording()
    {
        if (IsNetworkStreamActive)
        {
            return;
        }

        _macroRecordingBuffer.Clear();
        IsMacroRecording = true;
    }

    /// <summary>
    /// Finalize the macro recording: emit DEF MACRO (with the slot char) followed by the
    /// buffered body bytes, then END. The parser's buffered mode handles the body bytes on
    /// next load and populates <c>state.Macros[slot]</c>. Routes through UndoManager so the
    /// whole insertion is one undo step.
    /// </summary>
    [RelayCommand]
    private async Task StopMacroRecording()
    {
        if (!IsMacroRecording || loadedFile == null)
        {
            IsMacroRecording = false;
            return;
        }

        IsMacroRecording = false;

        var bodyBytes = _macroRecordingBuffer.ToArray();
        _macroRecordingBuffer.Clear();

        if (bodyBytes.Length == 0)
        {
            return;
        }

        // DEF MACRO C1 code (0x80) with the slot character as the first operand byte,
        // followed by the buffered body. The End sentinel is emitted as a sibling
        // ControlCommand so the stream reads:  DEF MACRO  <body>  END.
        var defOperands = new NaplpsOperands { (byte)MacroRecordingSlot };
        defOperands.AddRange(bodyBytes);

        var defMacroCmd = (NaplpsCommandBuilder.OpDefMacro, defOperands);
        var endCmd = (NaplpsCommandBuilder.OpEnd, new NaplpsOperands());

        var action = new AddCommandsAction([defMacroCmd, endCmd]);
        undoManager.Execute(action, loadedFile);
        IsFileDirty = true;

        BuildDrawContext();
        await UpdateCanvas();
    }

    /// <summary>Cancel the current recording without emitting DefMacro. Useful for rethinking a take.</summary>
    [RelayCommand]
    private void CancelMacroRecording()
    {
        _macroRecordingBuffer.Clear();
        IsMacroRecording = false;
    }

    /// <summary>Called from code-behind when a key is pressed while TextTool is active.</summary>
    public void OnEditorTextInput(char c)
    {
        if (ActiveTool is TextTool tt)
        {
            tt.OnKeyDown(c);
            EditorPreview = tt.GetPreview();
        }
    }

    private bool _textToolAttributesHooked;

    /// <summary>Redraw the pending-text preview when a Text Attributes control changes, so
    /// size / rotation / path / spacing edits show before Enter commits the run.</summary>
    private void HookTextToolAttributes()
    {
        if (_textToolAttributesHooked)
        {
            return;
        }

        _textToolAttributesHooked = true;
        textTool.PropertyChanged += (_, _) =>
        {
            if (ActiveTool is TextTool tt && tt.HasInsertionPoint)
            {
                EditorPreview = tt.GetPreview();
            }
        };
    }

    /// <summary>Called from code-behind on Backspace while TextTool has an insertion point.</summary>
    public void OnEditorTextBackspace()
    {
        if (ActiveTool is TextTool tt)
        {
            tt.Backspace();
            EditorPreview = tt.GetPreview();
        }
    }

    /// <summary>Called from code-behind when Enter is pressed while TextTool is active.</summary>
    public void OnEditorTextCommit()
    {
        SyncToolContext();

        if (ActiveTool is TextTool tt && tt.HasPendingCommit)
        {
            CommitToolCommands(tt.CommitText());
            EditorPreview = null;
        }
    }

    /// <summary>Called from code-behind when click count > 1 for PolygonTool.</summary>
    public void SetClickCount(int clickCount)
    {
        if (ActiveTool is PolygonTool pt)
        {
            pt.ClickCount = clickCount;
        }
    }

    public SixLabors.ImageSharp.Size GetSizeObj()
    {
        var (w, h) = GetSize();
        return new SixLabors.ImageSharp.Size(w, h);
    }

    #endregion

    #region Frame Navigation Handlers

    [RelayCommand]
    private async Task NextFrame()
    {
        if (drawContext == null || !IsPageWorkAvailable)
        {
            return;
        }

        if (CurrentFrame < TotalFrames)
        {
            int shown = CurrentFrame + 1;
            SetEditFrame(shown);
            await RenderToFrame(shown - 1);
        }
    }

    [RelayCommand]
    private async Task PreviousFrame()
    {
        if (drawContext == null || !IsPageWorkAvailable)
        {
            return;
        }

        if (CurrentFrame > 1)
        {
            int shown = CurrentFrame - 1;
            SetEditFrame(shown);
            await RenderToFrame(shown - 1);
        }
    }

    [RelayCommand]
    private async Task FirstFrame()
    {
        if (drawContext == null || !IsPageWorkAvailable)
        {
            return;
        }

        SetEditFrame(1);
        await RenderToFrame(0);
    }

    [RelayCommand]
    private async Task LastFrame()
    {
        if (drawContext == null || !IsPageWorkAvailable)
        {
            return;
        }

        editFrame = null;
        await RenderToFrame((int)drawContext.TotalFrames);

        // Restart blink timer when returning to the final frame
        if (drawContext.BlinkAnimator?.HasActiveProcesses == true)
        {
            StartBlinkTimer();
        }
    }

    private async Task RenderToFrame(int frameIndex)
    {
        if (drawContext == null)
        {
            return;
        }

        // Stop blink timer — it calls Render() which would overwrite the navigated frame.
        // Blink restarts when the user returns to the last frame via LastFrame().
        StopBlinkTimer();

        // Cancel any ongoing render
        renderCancellationToken?.Cancel();

        // Wait for the lock to ensure previous render is complete
        await renderLock.WaitAsync();

        try
        {
            renderCancellationToken = new CancellationTokenSource();
            await Task.Run(() => drawContext.Render((uint)frameIndex), renderCancellationToken.Token);
        }
        catch (OperationCanceledException)
        {
            // Rendering was cancelled, ignore
        }
        catch (Exception ex)
        {
            if (Shell.TopLevel != null)
            {
                await Shell.ShowMessageAsync("Error", $"Failed to render frame: {ex.Message}");
            }
        }
        finally
        {
            renderLock.Release();
        }
    }

    #endregion

    /// <summary>Guarantee a Background layer exists and is active — called after every
    /// file open/new so the user always has something to draw into.</summary>
    private void EnsureDefaultLayer()
    {
        if (LayerManager.Layers.Count == 0)
        {
            LayerManager.AddLayer("Background");
        }
        else
        {
            LayerManager.ActiveLayer ??= LayerManager.Layers[0];
        }
    }

    private async Task FileNew()
    {
        // A new page is other work: an open stream would draw over it.
        await DisconnectFromStreamAsync();

        FileClose();

        loadedFile = NaplpsFormat.New();

        loadedFilePath = DEFAULT_NEW_FILE_NAME;

        BuildDrawContext();

        IsFileLoaded = true;

        FileName = DEFAULT_NEW_FILE_NAME;

        TitleBar = $"{FileName} - {DEFAULT_APP_NAME} [{Program.Version}]";

        BitWidth = Telidraw.Editor.StreamCoding.IsSevenBit(loadedFile) ? "7-Bit" : "8-Bit";
        FileSystemType = loadedFile.SystemType.ToString();

        await UpdateCanvas();
    }

    private void StartBlinkTimer()
    {
        StopBlinkTimer();

        if (drawContext?.BlinkAnimator == null || !drawContext.BlinkAnimator.HasActiveProcesses)
        {
            return;
        }

        blinkTimer = new Avalonia.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16) // ~60Hz
        };

        // The animator advances in ticks of 16 ms, and a colour change redraws the whole page on
        // this thread. On a slow device or a large canvas one redraw takes longer than a tick.
        // A redraw for every tick then left this thread no time for input: measured on an iPad,
        // a third of all its time went to blink redraws. So the animator gets the ticks that
        // passed by the clock, with one redraw for all of them, and after a redraw the thread
        // rests for as long as the redraw took before the next one starts.
        var blinkClock = System.Diagnostics.Stopwatch.StartNew();
        long tickedTo = 0;
        long restUntil = 0;

        blinkTimer.Tick += (_, _) =>
        {
            if (drawContext == null)
            {
                return;
            }

            long now = blinkClock.ElapsedMilliseconds;

            if (now < restUntil)
            {
                return;
            }

            // At most half a second of ticks is made up after a long stop.
            tickedTo = Math.Max(tickedTo, now - 30 * 16);

            int steps = (int)((now - tickedTo) / 16);

            if (steps < 1)
            {
                return;
            }

            tickedTo += steps * 16;

            // The redraw puts its own picture on the canvas (OnImageUpdated).
            if (drawContext.TickBlink(16, steps))
            {
                long took = blinkClock.ElapsedMilliseconds - now;

                restUntil = blinkClock.ElapsedMilliseconds + took;
            }
        };

        blinkTimer.Start();
    }

    private void StopBlinkTimer()
    {
        blinkTimer?.Stop();
        blinkTimer = null;
    }

    public void CloseChildWindows()
    {
        StopBlinkTimer();

        sequenceWindow?.Close();
        sequenceWindow = null;

        propertiesWindow?.Close();
        propertiesWindow = null;
    }

    private void FileClose()
    {
        StopBlinkTimer();

        drawContext?.Dispose();
        drawContext = null;

        CanvasImage = null;

        IsFileLoaded = false;
        IsEditorMode = false;
        IsFileDirty = false;

        sequenceWindow?.Close();
        sequenceWindow = null;

        layersWindow?.Close();
        layersWindow = null;

        propertiesWindow?.Close();
        propertiesWindow = null;

        LayerManager.Reset();
        undoManager.Clear();

        loadedFile = null;
        loadedFilePath = string.Empty;

        // Clear the source pane so a closed/new file never shows the previous document's text.
        // Safe: OnTelidrawSourceChanged early-returns on empty/null loadedFile, so no recompile.
        TelidrawSource = string.Empty;

        ClearDiagnostics();

        FileName = DEFAULT_NO_FILE_NAME;

        TitleBar = $"{DEFAULT_APP_NAME} [{Program.Version}]";
    }

    /// <summary>
    /// Loads a page from a file and draws it. With <paramref name="untitled"/> the page has no
    /// file of the user behind it (the app supplied it): Save asks for a place.
    /// </summary>
    private async Task FileLoad(string filePath, bool untitled = false)
    {
        // A page from a file is other work: an open stream would draw over it.
        await DisconnectFromStreamAsync();

        FileClose();

        try
        {
            // Suppress recompile while we initialize TelidrawSource — these writes are NOT
            // user keystrokes and must not trigger the recompile-and-replace-loadedFile path.
            _suppressTelidrawRecompile = true;
            try
            {
                if (filePath.EndsWith(".td", StringComparison.OrdinalIgnoreCase))
                {
                    // Compile Telidraw source → NaplpsFormat
                    var source = await System.IO.File.ReadAllTextAsync(filePath);
                    var tokens = new NAPLPS.Telidraw.Lexer(source).Tokenize();
                    var parser = new NAPLPS.Telidraw.Parser(tokens);
                    var ast = parser.Parse();
                    var compiler = new NAPLPS.Telidraw.Compiler(ast);
                    loadedFile = compiler.Compile();
                    TelidrawSource = source;

                    // Pull any `// ref-image: ...` directive out of the source so the overlay
                    // restores across sessions. Only applies to .td — binary .nap has no comments.
                    var refSpec = ReferenceImageSerializer.Extract(source);
                    if (refSpec != null)
                    {
                        SetReferenceImage(refSpec.Value.Path, refSpec.Value.X, refSpec.Value.Y,
                            refSpec.Value.Width, refSpec.Value.Height, refSpec.Value.Opacity, refSpec.Value.Visible);
                    }

                    // Pull layer table + per-command membership. When present, rebuild the
                    // layer set exactly; when absent, EnsureDefaultLayer + SyncAssignments
                    // below will collapse everything into a single Background layer.
                    var layerSpec = LayerSerializer.Extract(source);
                    if (layerSpec != null)
                    {
                        LayerManager.Reset();
                        foreach (var def in layerSpec.Defs)
                        {
                            var layer = LayerManager.AddLayer(def.Name);
                            layer.IsVisible = def.Visible;
                        }
                        if (LayerManager.Layers.Count == 0) { LayerManager.AddLayer("Background"); }
                        LayerManager.ActiveLayer = LayerManager.Layers[0];

                        // Walk the compiled commands in parallel with the per-line name list
                        // we captured. Commands whose line had no marker stay on the default
                        // (first) layer.
                        int maxIdx = Math.Min(loadedFile.Commands.Count, layerSpec.CommandLayerNames.Count);
                        for (int i = 0; i < maxIdx; i++)
                        {
                            var name = layerSpec.CommandLayerNames[i];
                            if (name == null) { continue; }
                            var layer = LayerManager.Layers.FirstOrDefault(l => l.Name == name);
                            if (layer != null)
                            {
                                LayerManager.AssignCommand(loadedFile.Commands[i], layer.Id);
                            }
                        }
                    }
                }
                else
                {
                    loadedFile = NaplpsFormat.FromFile(filePath);
                    TelidrawSource = NAPLPS.Telidraw.Decompiler.Decompile(loadedFile);
                }
            }
            finally
            {
                _suppressTelidrawRecompile = false;
            }

            loadedFilePath = untitled ? DEFAULT_NEW_FILE_NAME : filePath;

            BuildDrawContext();

            IsFileLoaded = true;

            FileName = IOPath.GetFileName(filePath);

            TitleBar = $"{FileName} - {DEFAULT_APP_NAME} [{Program.Version}]";

            BitWidth = Telidraw.Editor.StreamCoding.IsSevenBit(loadedFile) ? "7-Bit" : "8-Bit";
            FileSystemType = loadedFile.SystemType.ToString();

            UpdateDiagnostics(loadedFile);

            // A page that is opened plays, when Animate is on. (The toolbox closed with the
            // page that was open before.)
            await UpdateCanvas(play: true);
        }
        catch (Exception ex)
        {
            if (Shell.TopLevel != null)
            {
                await Shell.ShowMessageAsync("Error", $"Failed to load file: {ex.Message}");
            }
        }
    }

    private void UpdateDiagnostics(NaplpsFormat naplps)
    {
        var items = new ObservableCollection<DiagnosticItem>();

        foreach (var error in naplps.Errors)
        {
            var details = "";

            if (error.Opcode.HasValue)
            {
                details += $"Opcode: 0x{error.Opcode.Value:X2}";
            }

            if (error.StreamPosition.HasValue)
            {
                if (details.Length > 0)
                {
                    details += " | ";
                }

                details += $"Position: {error.StreamPosition.Value}";
            }

            items.Add(new DiagnosticItem
            {
                IsError = error.Severity == NaplpsErrorSeverity.Error,
                Severity = error.Severity.ToString(),
                Type = error.Type.ToString(),
                Message = error.Message,
                Details = details
            });
        }

        DiagnosticItems = items;
        ErrorCount = items.Count(i => i.IsError);
        WarningCount = items.Count(i => !i.IsError);
        HasDiagnostics = items.Count > 0;
        IsDiagnosticsPanelVisible = HasDiagnostics;
    }

    private void ClearDiagnostics()
    {
        DiagnosticItems = [];
        ErrorCount = 0;
        WarningCount = 0;
        HasDiagnostics = false;
        IsDiagnosticsPanelVisible = false;
    }

    private IChildShell? propertiesWindow;

    [RelayCommand]
    private void Properties()
    {
        ShowPropertiesWindow(0);
    }

    [RelayCommand]
    private void ShowDiagnostics()
    {
        ShowPropertiesWindow(1);
    }

    private void ShowPropertiesWindow(int startTab)
    {
        if (loadedFile == null || Shell.TopLevel == null || IsNetworkStreamActive)
        {
            return;
        }

        if (propertiesWindow != null)
        {
            if (propertiesWindow.View.DataContext is PropertiesWindowViewModel existingVm)
            {
                existingVm.SelectedTabIndex = startTab;
            }

            propertiesWindow.Activate();
            return;
        }

        var vm = PropertiesWindowViewModel.FromFile(loadedFile, loadedFilePath, DiagnosticItems, startTab);

        propertiesWindow = Shell.Show(new PropertiesView { DataContext = vm }, new ChildShellOptions("File Properties") { Width = 580, Height = 560 });
        propertiesWindow.Closed += (_, _) => propertiesWindow = null;
    }

    private void BuildDrawContext()
    {
        // Refresh status-bar diagnostics on every redraw — covers every loadedFile reassignment
        // and every command edit, so the parse-error count stays current without threading
        // notify calls through every assignment site.
        NotifyFileDiagnostics();

        if (loadedFile == null)
        {
            return;
        }

        // Any freshly-added commands get assigned to whatever layer is active so the
        // membership map stays complete. Self-healing so we don't need to touch every
        // AddCommandsAction caller.
        EnsureDefaultLayer();
        LayerManager.SyncAssignments(loadedFile);
        SyncToolContext();

        var (width, height) = GetSize();

        drawContext?.Dispose();

        drawContext = new DrawContext(loadedFile, new SixLabors.ImageSharp.Size(width, height));
        drawContext.PaletteAnimationMode = IsPaletteAnimationActive;
        drawContext.Antialias = IsAntialiasEnabled;
        drawContext.CommandFilter = LayerManager.IsVisible;

        // Frame stepping (RenderToFrame) renders on a worker thread, so this callback can run
        // there. Bound properties must change on the UI thread: besides the bindings, the menu
        // refreshers hooked to PropertyChanged set control properties directly, and Avalonia
        // rejects that from any other thread ("The calling thread cannot access this object").
        // Build the bitmap where the render ran, then hand the result to the UI thread.
        var context = drawContext;

        context.OnImageUpdated += () =>
        {
            int frame = (int)context.CurrentIndex + 1;
            var bitmap = context.ToBitmap();

            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                CurrentFrame = frame;
                CanvasImage = bitmap;
                return;
            }

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                // A newer context (file change, edit) replaced this one before the hand-over ran.
                if (!ReferenceEquals(drawContext, context))
                {
                    bitmap.Dispose();
                    return;
                }

                CurrentFrame = frame;
                CanvasImage = bitmap;
            });
        };

        TotalFrames = (int)drawContext.TotalFrames + 1;

        CurrentFrame = (int)drawContext.CurrentIndex + 1;
    }

    /// <summary>
    /// Draws the whole page. With <paramref name="play"/> and the Animate setting on, the page is
    /// drawn command by command at the line speed: that is for a page that was opened and for a
    /// draw the user asked for (Re-render, Animate, Speed). Every other draw (an edit, undo, a
    /// change of the view, bytes from the network) shows the finished picture at once, so that
    /// work on a page is not held up by its animation.
    /// </summary>
    private async Task UpdateCanvas(bool play = false)
    {
        // A full render shows the whole stream: strokes are appended again.
        editFrame = null;

        if (loadedFile == null)
        {
            return;
        }

        if (drawContext == null)
        {
            return;
        }

        // Stop blink timer before starting a new render to prevent
        // concurrent Render calls during RenderAsync's Task.Delay gaps
        StopBlinkTimer();

        // Cancel any ongoing render
        renderCancellationToken?.Cancel();

        // Wait for the lock to ensure previous render is complete
        await renderLock.WaitAsync();

        try
        {
            renderCancellationToken = new CancellationTokenSource();

            if (play && IsAnimated)
            {
                // The renderer paces itself from each command's byte length; this only supplies
                // the flat fallback used when the Speed menu is set to Fastest.
                drawContext.BaudRate = (int)BaudRate;

                // "Fastest" still needs a beat between commands so the canvas can repaint.
                uint delayInMilliseconds = 16;

                do
                {
                    await drawContext.RenderAsync(renderCancellationToken.Token, delayInMilliseconds);

                    if (IsLooping && !renderCancellationToken.Token.IsCancellationRequested)
                    {
                        await Task.Delay(500, renderCancellationToken.Token);
                    }
                } while (IsLooping && !renderCancellationToken.Token.IsCancellationRequested);
            }
            else
            {
                drawContext.Render();
            }

            // Initialize blink animation after render completes
            drawContext.InitializeBlinkAnimator();
            if (drawContext.BlinkAnimator?.HasActiveProcesses == true)
            {
                StartBlinkTimer();
            }
        }
        catch (OperationCanceledException)
        {
            // Rendering was cancelled, ignore
        }
        catch (Exception ex)
        {
            if (Shell.TopLevel != null)
            {
                await Shell.ShowMessageAsync("Error", $"Failed to update canvas: {ex.Message}");
            }
        }
        finally
        {
            renderLock.Release();
        }
    }

    private (int, int) GetSize()
    {
        if (!Program.ParseSize(CanvasSize, out var width, out var height))
        {
            throw new InvalidOperationException("Malformed CanvasSize!");
        }

        return (width, height);
    }

    public void Dispose()
    {
        drawContext?.Dispose();
        renderLock.Dispose();
        blinkTimer?.Stop();
        GC.SuppressFinalize(this);
    }
}
