// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using Telidraw.Editor;
using Telidraw.Editor.Tools;
using Telidraw.Resources;
using Telidraw.Services;
using Telidraw.ViewModels.Menus;
using Telidraw.Views.Menus;
using Point = Avalonia.Point;

namespace Telidraw.Views;

/// <summary>
/// The whole editor as a lifetime-agnostic view: on desktop MainWindow wraps it, under a
/// single-view lifetime (browser, mobile) it IS the application. Keyboard dispatch attaches
/// to whatever TopLevel it lands in, and child windows go through <see cref="Shell"/>.
/// </summary>
public partial class MainView : UserControl
{
    private TextEditor? _telidrawEditor;
    private bool _suppressEditorTextSync;
    private bool _menusBuilt;
    private TopLevel? _attachedTopLevel;

    // Canvas pointer arbitration for touch screens. Only the pointer that started a stroke
    // drives the tool until it lifts, so a second finger or a resting palm cannot inject
    // vertices mid-stroke. Pen and finger both draw.
    private IPointer? _activeCanvasPointer;

    // The on-screen keyboard only appears for a focused text control, and the canvas is
    // not one. While the Text tool has an insertion point on a touch device, focus moves to
    // the invisible SoftKeyboardProxy TextBox; its edits are forwarded to the tool and its
    // text is reset to this sentinel after every edit, so deleting the sentinel reads as
    // Backspace.
    private const string SoftKeyboardSentinel = "#";
    private bool _resettingSoftKeyboardProxy;
    private bool _lastPressWasDirect;

    // Pan and zoom, handled on the canvas cell before any tool sees the pointer.
    //   Two fingers: pan and pinch-zoom. A quick two-finger tap is Undo, three fingers Redo.
    //   Space held, the Hand tool, the middle mouse button, or any drag outside editor
    //   mode: pan with one pointer.
    private Grid? _canvasCell;
    private readonly Dictionary<int, Point> _touches = [];
    private bool _pinching;
    private int _pinchMaxTouches;
    private long _pinchStartedAt;
    private double _pinchTravel;
    private (double Zoom, double PanX, double PanY, Point Centre, double Spread) _pinchStart;
    private IPointer? _panPointer;
    private Point _panStart;
    private (double X, double Y) _panOrigin;
    private bool _spaceHeld;

    /// <summary>A two- or three-finger touch shorter than this, that barely moved, is a tap.</summary>
    private static readonly TimeSpan TapTime = TimeSpan.FromMilliseconds(350);
    private const double TapTravel = 14;

    public MainView()
    {
        InitializeComponent();
        InitializeTelidrawEditor();

        Focusable = true;

        DataContextChanged += (_, _) => BuildMenusFromViewModel();
        BuildMenusFromViewModel();
    }

    /// <summary>
    /// Populates the in-window <see cref="Menu"/> from the <see cref="MenuTreeBuilder"/>
    /// tree. On macOS the in-window menu hides instead - MainWindow builds the
    /// <see cref="NativeMenu"/> from the same tree. Re-runs on DataContext assignment;
    /// idempotent thereafter.
    /// </summary>
    private void BuildMenusFromViewModel()
    {
        if (_menusBuilt || DataContext is not MainWindowViewModel vm) { return; }

        if (OperatingSystem.IsMacOS())
        {
            if (InWindowMenu is not null)
            {
                InWindowMenu.IsVisible = false;
            }
        }
        else if (InWindowMenu is not null)
        {
            var tree = MenuTreeBuilder.Build(vm, PlatformGestureSet.Current);
            MenuRenderer.PopulateInWindowMenu(InWindowMenu, vm, tree);

            // Full screen hides the menu outside edit mode. Set from code and not through a
            // reflection binding: the trimmed builds keep only what code refers to.
            var menu = InWindowMenu;
            menu.IsVisible = vm.IsMenuVisible;

            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainWindowViewModel.IsMenuVisible))
                {
                    menu.IsVisible = vm.IsMenuVisible;
                }
            };
        }

        _menusBuilt = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Register this view as the app's shell surface: pickers, launcher, clipboard and
        // message boxes resolve against this TopLevel; single-view child windows go into
        // the overlay layer.
        _attachedTopLevel = TopLevel.GetTopLevel(this);
        Shell.TopLevel = _attachedTopLevel;
        Shell.Overlay = WindowOverlay;

        // Keyboard dispatch lives on the TopLevel so it works whether this view sits in a
        // desktop Window or is itself the application root, and regardless of what has
        // focus. KeyBindings on the UserControl only see routes through focused children.
        if (_attachedTopLevel is not null)
        {
            _attachedTopLevel.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Bubble);
            _attachedTopLevel.AddHandler(KeyDownEvent, OnTopLevelKeyTunnel, RoutingStrategies.Tunnel);
            _attachedTopLevel.AddHandler(KeyUpEvent, OnTopLevelKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
            _attachedTopLevel.AddHandler(TextInputEvent, OnTopLevelTextInput, RoutingStrategies.Bubble);
        }

        Shell.StylusHover += OnStylusHover;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        Shell.StylusHover -= OnStylusHover;

        if (_attachedTopLevel is not null)
        {
            _attachedTopLevel.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
            _attachedTopLevel.RemoveHandler(KeyDownEvent, OnTopLevelKeyTunnel);
            _attachedTopLevel.RemoveHandler(KeyUpEvent, OnTopLevelKeyUp);
            _attachedTopLevel.RemoveHandler(TextInputEvent, OnTopLevelTextInput);
            _attachedTopLevel = null;
        }
    }

    /// <summary>
    /// Wire up AvaloniaEdit for the Telidraw text pane: load the syntax-highlighting
    /// definition from embedded XSHD, hook two-way text binding to ViewModel.TelidrawSource
    /// (with reentrancy guard), and register an F5 recompile keybind.
    /// </summary>
    private void InitializeTelidrawEditor()
    {
        _telidrawEditor = this.FindControl<TextEditor>("TelidrawEditor");
        if (_telidrawEditor == null) { return; }

        // Load Telidraw syntax highlighting from the embedded XSHD resource.
        var asm = typeof(MainView).Assembly;
        using (var stream = asm.GetManifestResourceStream("Telidraw.Assets.TelidrawHighlighting.xshd"))
        {
            if (stream != null)
            {
                using var reader = new System.Xml.XmlTextReader(stream);
                _telidrawEditor.SyntaxHighlighting = HighlightingLoader.Load(reader, HighlightingManager.Instance);
            }
        }

        // Two-way bridge between editor.Text and VM.TelidrawSource. AvaloniaEdit's
        // TextEditor.Text isn't a normal AvaloniaProperty, so we wire it manually.
        _telidrawEditor.TextChanged += (_, _) =>
        {
            if (_suppressEditorTextSync) { return; }
            if (DataContext is MainWindowViewModel vm)
            {
                vm.TelidrawSource = _telidrawEditor.Text;
            }
        };

        DataContextChanged += (_, _) => HookViewModelForEditor();
        HookViewModelForEditor();
    }

    private void HookViewModelForEditor()
    {
        if (DataContext is not MainWindowViewModel vm || _telidrawEditor == null) { return; }

        // Seed editor with current source.
        _suppressEditorTextSync = true;
        _telidrawEditor.Text = vm.TelidrawSource ?? string.Empty;
        _suppressEditorTextSync = false;

        // Push VM-side changes (e.g. file load → decompile) back into the editor.
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainWindowViewModel.TelidrawSource) && _telidrawEditor != null)
            {
                if (_telidrawEditor.Text != vm.TelidrawSource)
                {
                    _suppressEditorTextSync = true;
                    _telidrawEditor.Text = vm.TelidrawSource ?? string.Empty;
                    _suppressEditorTextSync = false;
                }
            }
        };
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        // Give the view initial focus so plain-key shortcuts route through it before the
        // user has clicked anything - matters most in the browser where nothing else grabs
        // focus at startup.
        Focus();

        var overlay = this.FindControl<Canvas>("EditorOverlay");

        if (overlay != null)
        {
            overlay.PointerPressed += OnEditorPointerPressed;
            overlay.PointerMoved += OnEditorPointerMoved;
            overlay.PointerReleased += OnEditorPointerReleased;
            overlay.PointerCaptureLost += (_, lost) =>
            {
                // Released normally: the release handler has already run and cleared this.
                if (_activeCanvasPointer == null || !ReferenceEquals(_activeCanvasPointer, lost.Pointer))
                {
                    return;
                }

                // The system took the pointer mid-stroke: the stroke will not be finished.
                _activeCanvasPointer = null;

                if (DataContext is MainWindowViewModel interrupted)
                {
                    interrupted.AbortToolGesture();
                    RefreshPreviewOverlay(interrupted);
                }
            };
        }

        var proxy = this.FindControl<TextBox>("SoftKeyboardProxy");
        if (proxy != null)
        {
            proxy.TextChanged += OnSoftKeyboardProxyTextChanged;
        }

        // Ctrl+scroll zooms the canvas toward the cursor. Attached to the clipping cell so it
        // fires anywhere over the canvas area regardless of which layer is hit-tested.
        var canvasCell = this.FindControl<Grid>("CanvasCell");
        if (canvasCell != null)
        {
            _canvasCell = canvasCell;
            canvasCell.PointerWheelChanged += OnCanvasWheel;

            // Pan and zoom gestures are decided here, on the way down to the tools: a tool
            // must never see the pointers of a pinch.
            canvasCell.AddHandler(PointerPressedEvent, OnCellPointerPressed, RoutingStrategies.Tunnel);

            // Full screen hides the menu outside edit mode: a double tap on the picture leaves it.
            canvasCell.DoubleTapped += (_, _) => (DataContext as MainWindowViewModel)?.LeaveFullscreenOutsideEditMode();

            canvasCell.AddHandler(PointerMovedEvent, OnCellPointerMoved, RoutingStrategies.Tunnel);
            canvasCell.AddHandler(PointerReleasedEvent, OnCellPointerReleased, RoutingStrategies.Tunnel);
            canvasCell.AddHandler(PointerCaptureLostEvent, OnCellPointerCaptureLost, RoutingStrategies.Tunnel | RoutingStrategies.Bubble | RoutingStrategies.Direct, handledEventsToo: true);

            // Keyboard and menu zoom keep the middle of the viewport in place.
            canvasCell.SizeChanged += (_, _) =>
            {
                if (DataContext is MainWindowViewModel sized)
                {
                    sized.ViewportSize = canvasCell.Bounds.Size;
                }
            };

            if (DataContext is MainWindowViewModel initial)
            {
                initial.ViewportSize = canvasCell.Bounds.Size;
            }
        }

        // Listen for grid visibility changes
        if (DataContext is MainWindowViewModel vm)
        {
            vm.GridSettings.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(Editor.GridSettings.IsVisible) or nameof(Editor.GridSettings.SpacingX) or nameof(Editor.GridSettings.SpacingY))
                {
                    var ov = this.FindControl<Canvas>("EditorOverlay");

                    if (ov != null)
                    {
                        RenderGrid(vm, ov);
                    }
                }
            };

            // Re-render grid when the canvas is resized so lines track the layout.
            if (overlay != null)
            {
                overlay.SizeChanged += (_, _) => RenderGrid(vm, overlay);
                // Initial paint.
                RenderGrid(vm, overlay);
            }

            // Re-render the selection outline whenever EditorPreview changes — including
            // programmatic changes (e.g. sequence-panel click → SelectedCommandIndex change).
            // Without this, the outline only updates on the pointer-event path.
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MainWindowViewModel.EditorPreview))
                {
                    // Text committed, tool switched, or insertion point gone: drop the keyboard.
                    if (vm.ActiveTool is not TextTool { HasInsertionPoint: true })
                    {
                        ReleaseSoftKeyboard();
                    }

                    var ov = this.FindControl<Canvas>("EditorOverlay");
                    if (ov == null) { return; }
                    if (vm.EditorPreview == null)
                    {
                        ClearPreviewOverlay();
                    }
                    else
                    {
                        UpdatePreviewOverlay(vm, ov);
                    }
                }

                if (args.PropertyName == nameof(MainWindowViewModel.ReferenceImage))
                {
                    HookReferenceImageChanges(vm);
                    UpdateReferenceImagePlacement(vm);
                }

                if (args.PropertyName == nameof(MainWindowViewModel.ActiveTool))
                {
                    ArrangeSidePanel(vm.ActiveTool);
                }

                // Finish and Cancel sit at the top of the side panel. If the panel is scrolled
                // down when a polygon or an arc is started, scroll them into view: on a touch
                // device they are the only way to finish or cancel the shape.
                if (args.PropertyName == nameof(MainWindowViewModel.IsShapeInProgress) && vm.IsShapeInProgress)
                {
                    var section = this.FindControl<Expander>("ShapeInProgressSection");
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => section?.BringIntoView(), Avalonia.Threading.DispatcherPriority.Loaded);
                }
            };

            ArrangeSidePanel(vm.ActiveTool);

            // Initial reference-image hookup + placement.
            HookReferenceImageChanges(vm);

            // The reference image lives in coordinates relative to the NAPLPS canvas's
            // actual rendered rect; when that rect changes (resize, stretch change, source
            // swap), reposition the overlay.
            var canvasCtrl = this.FindControl<Avalonia.Controls.Image>("CanvasImageControl");
            if (canvasCtrl != null)
            {
                canvasCtrl.LayoutUpdated += (_, _) => UpdateReferenceImagePlacement(vm);
            }
        }
    }

    private void OnTopLevelTextInput(object? sender, TextInputEventArgs e)
    {
        // Only forward typing to the canvas TextTool when the user ISN'T currently typing
        // into a text control (Telidraw pane, TextBox fields, etc.). Otherwise the same
        // character goes to both places and tool-switching shortcuts can steal keys.
        if (IsFocusOnTextInputControl())
        {
            return;
        }

        if (DataContext is MainWindowViewModel vm && vm.IsEditorMode && e.Text?.Length > 0)
        {
            foreach (var c in e.Text)
            {
                vm.OnEditorTextInput(c);
            }
            e.Handled = true;
        }
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        var vm = DataContext as MainWindowViewModel;

        // Are we typing? Two cases:
        //   1. The canvas Text tool has a live insertion point (chars feed its buffer).
        //   2. Focus is inside a text-input control (Telidraw AvaloniaEdit, plain TextBox).
        bool textEntry =
            (vm != null && vm.IsEditorMode && vm.ActiveTool is TextTool tt && tt.HasInsertionPoint)
            || IsFocusOnTextInputControl();

        if (textEntry)
        {
            // Enter commits the canvas Text tool's buffer; everything else is left for the
            // focused control to handle. The plain-key app shortcuts are dispatched below,
            // which we skip entirely while typing — that's the whole point of moving them
            // out of Window.KeyBindings.
            if (e.Key == Key.Enter && vm?.ActiveTool is TextTool tte && tte.HasInsertionPoint)
            {
                vm.OnEditorTextCommit();
                ReleaseSoftKeyboard();
                e.Handled = true;
            }
            else if (e.Key == Key.Back && vm?.ActiveTool is TextTool ttb && ttb.HasInsertionPoint && !IsFocusOnTextInputControl())
            {
                // Hardware keyboard with focus on the canvas. With focus on the proxy, the
                // proxy's own text change reports the deletion instead.
                vm.OnEditorTextBackspace();
                e.Handled = true;
            }

            return;
        }

        if (vm == null)
        {
            return;
        }

        bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        bool alt = (e.KeyModifiers & KeyModifiers.Alt) != 0;

        // The command key: Command on a Mac or an iPad keyboard, Control elsewhere. Both are
        // accepted everywhere, so Control also works on Apple hardware.
        bool command = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;

        if (alt)
        {
            return;
        }

        if (command)
        {
            System.Windows.Input.ICommand? action = e.Key switch
            {
                Key.OemPlus or Key.Add => vm.ZoomInCommand,
                Key.OemMinus or Key.Subtract => vm.ZoomOutCommand,
                Key.D0 or Key.NumPad0 => vm.FitToWindowCommand,
                Key.Z => shift ? vm.RedoCommand : vm.UndoCommand,
                Key.Y => vm.RedoCommand,
                Key.A when vm.IsEditorMode => vm.SelectAllCommand,
                Key.D when vm.IsEditorMode => vm.DeselectCommand,
                Key.C when vm.IsEditorMode => vm.CopySelectionCommand,
                Key.X when vm.IsEditorMode => vm.CutSelectionCommand,
                Key.V when vm.IsEditorMode => vm.PasteCommand,
                Key.J when vm.IsEditorMode => vm.DuplicateSelectionCommand,
                _ => null
            };

            if (action != null && action.CanExecute(null))
            {
                action.Execute(null);
                e.Handled = true;
            }

            return;
        }

        if (!vm.IsEditorMode)
        {
            return;
        }

        // Tool keys. Photoshop's letters where a tool matches; the editor's older letters
        // (M, L, R, A, F) keep working.
        string? tool = shift ? null : e.Key switch
        {
            Key.V => "Select",
            Key.M => "MovePen",
            Key.L => "Line",
            Key.R or Key.U => "Rectangle",
            Key.P => "Polygon",
            Key.A => "Arc",
            Key.T => "Text",
            Key.F or Key.G => "Fill",
            Key.B => "IncrementalLine",
            Key.N => "IncrementalPolygon",
            Key.E => "Eraser",
            Key.H => "Hand",
            Key.Z => "Zoom",
            _ => null
        };

        if (tool != null)
        {
            vm.SetActiveToolCommand.Execute(tool);
            e.Handled = true;
            return;
        }

        System.Windows.Input.ICommand? plain = e.Key switch
        {
            Key.X => vm.SwapColorsCommand,
            Key.D => vm.DefaultColorsCommand,
            Key.Delete or Key.Back => vm.DeleteSelectedCommand,
            Key.Enter => vm.FinishDrawCommand,
            Key.OemOpenBrackets => vm.PenSmallerCommand,
            Key.OemCloseBrackets => vm.PenLargerCommand,
            _ => null
        };

        if (plain != null && plain.CanExecute(null))
        {
            plain.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Keys that must reach the editor before whatever control has focus: a focused toolbar
    /// button would otherwise take the arrows for focus movement and Space for a click.
    ///   Arrows   move the selection one step (Shift: ten) when something is selected,
    ///            otherwise Left / Right step through frames.
    ///   Home/End first / last frame.
    ///   Space    held: drag pans the canvas.
    /// Skipped while the user is really editing text: a focused text control other than the
    /// keyboard proxy, or a Text tool run with typed characters.
    /// </summary>
    private void OnTopLevelKeyTunnel(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        bool shiftOnly = e.KeyModifiers == KeyModifiers.Shift;

        if (e.KeyModifiers != KeyModifiers.None && !shiftOnly)
        {
            return;
        }

        if (vm.ActiveTool is TextTool { HasPendingCommit: true })
        {
            return;
        }

        var proxyFocused = this.FindControl<TextBox>("SoftKeyboardProxy")?.IsFocused == true;
        if (IsFocusOnTextInputControl() && !proxyFocused)
        {
            return;
        }

        string? direction = e.Key switch
        {
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Up => "Up",
            Key.Down => "Down",
            _ => null
        };

        if (direction != null && vm.HasSelection)
        {
            _ = vm.NudgeSelection(direction, far: shiftOnly);
            e.Handled = true;
            return;
        }

        if (shiftOnly)
        {
            return;
        }

        // Space pans, except where it is a character: at a Text tool insertion point.
        if (e.Key == Key.Space && vm.IsFileLoaded && vm.ActiveTool is not TextTool { HasInsertionPoint: true })
        {
            _spaceHeld = true;
            e.Handled = true;
            return;
        }

        System.Windows.Input.ICommand? command = e.Key switch
        {
            Key.Left => vm.PreviousFrameCommand,
            Key.Right => vm.NextFrameCommand,
            Key.Home => vm.FirstFrameCommand,
            Key.End => vm.LastFrameCommand,
            _ => null
        };

        if (command != null && command.CanExecute(null))
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnTopLevelKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            _spaceHeld = false;
        }
    }

    /// <summary>Move focus to the invisible proxy TextBox so the on-screen keyboard opens.</summary>
    private void SummonSoftKeyboard()
    {
        var proxy = this.FindControl<TextBox>("SoftKeyboardProxy");
        if (proxy == null)
        {
            return;
        }

        ResetSoftKeyboardProxy(proxy);
        proxy.Focus();
    }

    /// <summary>Return focus to the view, which closes the on-screen keyboard.</summary>
    private void ReleaseSoftKeyboard()
    {
        var proxy = this.FindControl<TextBox>("SoftKeyboardProxy");
        if (proxy != null && proxy.IsFocused)
        {
            Focus();
        }
    }

    private void ResetSoftKeyboardProxy(TextBox proxy)
    {
        _resettingSoftKeyboardProxy = true;
        proxy.Text = SoftKeyboardSentinel;
        proxy.CaretIndex = SoftKeyboardSentinel.Length;
        _resettingSoftKeyboardProxy = false;
    }

    private void OnSoftKeyboardProxyTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_resettingSoftKeyboardProxy || sender is not TextBox proxy || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var text = proxy.Text ?? string.Empty;
        var committed = false;

        if (text.Length < SoftKeyboardSentinel.Length)
        {
            vm.OnEditorTextBackspace();
        }
        else
        {
            var typed = text.StartsWith(SoftKeyboardSentinel, StringComparison.Ordinal) ? text[SoftKeyboardSentinel.Length..] : text;

            foreach (var c in typed)
            {
                if (c is '\n' or '\r')
                {
                    vm.OnEditorTextCommit();
                    committed = true;
                    break;
                }

                vm.OnEditorTextInput(c);
            }
        }

        ResetSoftKeyboardProxy(proxy);

        if (committed)
        {
            ReleaseSoftKeyboard();
        }
    }

    /// <summary>True when the currently-focused element is a text-input control
    /// (TextBox, AvaloniaEdit TextEditor/TextArea, AutoCompleteBox, etc.). Used to
    /// suppress top-level tool-shortcut dispatch while the user is typing.</summary>
    private bool IsFocusOnTextInputControl()
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused == null) { return false; }

        // Walk up so that focus on a TextBox's inner TextPresenter still counts.
        object? current = focused;
        while (current != null)
        {
            if (current is TextBox) { return true; }
            if (current is AvaloniaEdit.TextEditor) { return true; }
            if (current is AvaloniaEdit.Editing.TextArea) { return true; }
            if (current is AutoCompleteBox) { return true; }

            current = current is Visual v ? Avalonia.VisualTree.VisualExtensions.GetVisualParent(v) : null;
        }
        return false;
    }

    /// <summary>Ctrl+scroll zoom, anchored at the cursor so the content point under the pointer
    /// stays put (screen = content*zoom + pan). Plain scroll is left untouched.</summary>
    private void OnCanvasWheel(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) { return; }
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) { return; }

        // A live stream shows the page fitted to the window: no zoom.
        if (vm.IsNetworkStreamActive) { return; }

        var cell = this.FindControl<Grid>("CanvasCell");
        if (cell == null) { return; }

        var cursor = e.GetPosition(cell);
        vm.ZoomAt(cursor.X, cursor.Y, vm.ZoomFactor * Math.Pow(1.15, e.Delta.Y));
        e.Handled = true;
    }

    // ---- Pan and zoom gestures on the canvas cell ---------------------------------------

    private Point TouchCentre()
    {
        double x = 0, y = 0;

        foreach (var touch in _touches.Values)
        {
            x += touch.X;
            y += touch.Y;
        }

        return new Point(x / _touches.Count, y / _touches.Count);
    }

    /// <summary>Mean distance of the touches from their centre: grows as fingers spread.</summary>
    private double TouchSpread(Point centre)
    {
        double sum = 0;

        foreach (var touch in _touches.Values)
        {
            sum += Math.Sqrt((touch.X - centre.X) * (touch.X - centre.X) + (touch.Y - centre.Y) * (touch.Y - centre.Y));
        }

        return sum / _touches.Count;
    }

    private void RebasePinch(MainWindowViewModel vm)
    {
        var centre = TouchCentre();
        _pinchStart = (vm.ZoomFactor, vm.PanX, vm.PanY, centre, TouchSpread(centre));
    }

    private void BeginPinch(MainWindowViewModel vm)
    {
        // The first finger may have started a stroke with a tool: it will not finish it.
        if (_activeCanvasPointer != null)
        {
            _activeCanvasPointer = null;
            vm.AbortToolGesture();
            RefreshPreviewOverlay(vm);
        }

        _panPointer = null;
        _pinching = true;
        _pinchMaxTouches = _touches.Count;
        _pinchStartedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        _pinchTravel = 0;
        RebasePinch(vm);
    }

    private void UpdatePinch(MainWindowViewModel vm)
    {
        if (_touches.Count < 2)
        {
            return;
        }

        var centre = TouchCentre();
        double spread = TouchSpread(centre);
        double zoom = Math.Clamp(_pinchStart.Spread > 1 ? _pinchStart.Zoom * spread / _pinchStart.Spread : _pinchStart.Zoom, MainWindowViewModel.MinZoom, MainWindowViewModel.MaxZoom);

        // The content point that was under the fingers stays under them.
        double contentX = (_pinchStart.Centre.X - _pinchStart.PanX) / _pinchStart.Zoom;
        double contentY = (_pinchStart.Centre.Y - _pinchStart.PanY) / _pinchStart.Zoom;

        vm.ZoomFactor = zoom;
        vm.PanX = centre.X - contentX * zoom;
        vm.PanY = centre.Y - contentY * zoom;

        double moved = Math.Sqrt((centre.X - _pinchStart.Centre.X) * (centre.X - _pinchStart.Centre.X) + (centre.Y - _pinchStart.Centre.Y) * (centre.Y - _pinchStart.Centre.Y));
        _pinchTravel = Math.Max(_pinchTravel, Math.Max(moved, Math.Abs(spread - _pinchStart.Spread)));
    }

    private void EndPinch(MainWindowViewModel vm)
    {
        _pinching = false;

        bool tap = System.Diagnostics.Stopwatch.GetElapsedTime(_pinchStartedAt) < TapTime && _pinchTravel < TapTravel;

        if (!tap)
        {
            return;
        }

        // The tap may have nudged the view by a pixel or two: put it back.
        vm.ZoomFactor = _pinchStart.Zoom;
        vm.PanX = _pinchStart.PanX;
        vm.PanY = _pinchStart.PanY;

        var command = _pinchMaxTouches switch
        {
            2 => vm.UndoCommand,
            3 => vm.RedoCommand,
            _ => null
        };

        if (command != null && vm.IsEditorMode && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private void OnCellPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || _canvasCell == null || !vm.IsFileLoaded)
        {
            return;
        }

        // A live stream shows the page fitted to the window: a finger or the mouse on the canvas
        // does not pan and does not pinch. The event is not marked handled, so the double tap
        // that leaves fullscreen still works.
        if (vm.IsNetworkStreamActive)
        {
            return;
        }

        var position = e.GetPosition(_canvasCell);

        if (e.Pointer.Type == PointerType.Touch)
        {
            _touches[e.Pointer.Id] = position;

            // Fingers next to a working pen are a resting hand, not a gesture.
            if (_touches.Count >= 2 && _activeCanvasPointer?.Type != PointerType.Pen)
            {
                if (_pinching)
                {
                    RebasePinch(vm);
                    _pinchMaxTouches = Math.Max(_pinchMaxTouches, _touches.Count);
                }
                else
                {
                    BeginPinch(vm);
                }

                e.Handled = true;
                return;
            }
        }

        if (_pinching)
        {
            // A pen that comes down between the fingers of a pinch: those fingers are a resting
            // hand. The pinch ends here and the pen works; the hand is ignored until it lifts.
            if (e.Pointer.Type != PointerType.Pen)
            {
                e.Handled = true;
                return;
            }

            _pinching = false;
        }

        var properties = e.GetCurrentPoint(_canvasCell).Properties;
        bool primary = e.Pointer.Type != PointerType.Mouse || properties.IsLeftButtonPressed;
        bool middle = e.Pointer.Type == PointerType.Mouse && properties.IsMiddleButtonPressed;

        if (middle || (primary && (_spaceHeld || !vm.IsEditorMode || vm.ActiveTool is HandTool)))
        {
            _panPointer = e.Pointer;
            _panStart = position;
            _panOrigin = (vm.PanX, vm.PanY);
            e.Pointer.Capture(_canvasCell);
            e.Handled = true;
            return;
        }

        if (primary && vm.ActiveTool is ZoomTool)
        {
            bool zoomOut = (e.KeyModifiers & (KeyModifiers.Alt | KeyModifiers.Shift)) != 0;
            vm.ZoomAt(position.X, position.Y, vm.ZoomFactor * (zoomOut ? 1 / 1.5 : 1.5));
            e.Handled = true;
        }
    }

    private void OnCellPointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || _canvasCell == null)
        {
            return;
        }

        var position = e.GetPosition(_canvasCell);

        if (e.Pointer.Type == PointerType.Touch && _touches.ContainsKey(e.Pointer.Id))
        {
            _touches[e.Pointer.Id] = position;
        }

        if (_pinching)
        {
            UpdatePinch(vm);
            e.Handled = true;
            return;
        }

        if (_panPointer != null && ReferenceEquals(_panPointer, e.Pointer))
        {
            vm.PanX = _panOrigin.X + position.X - _panStart.X;
            vm.PanY = _panOrigin.Y + position.Y - _panStart.Y;
            e.Handled = true;
        }
    }

    private void OnCellPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.Pointer.Type == PointerType.Touch)
        {
            _touches.Remove(e.Pointer.Id);
        }

        if (_pinching)
        {
            if (_touches.Count == 0)
            {
                EndPinch(vm);
            }

            e.Handled = true;
            return;
        }

        if (_panPointer != null && ReferenceEquals(_panPointer, e.Pointer))
        {
            _panPointer = null;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void OnCellPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch)
        {
            _touches.Remove(e.Pointer.Id);
        }

        if (_pinching && _touches.Count == 0)
        {
            _pinching = false;
        }

        if (_panPointer != null && ReferenceEquals(_panPointer, e.Pointer))
        {
            _panPointer = null;
        }
    }

    // ---- Tool input on the editor overlay -----------------------------------------------

    /// <summary>True when this canvas event should be dropped: any pointer other than the
    /// one that owns the current stroke.</summary>
    private bool IsRejectedCanvasPointer(PointerEventArgs e)
    {
        return _activeCanvasPointer != null && !ReferenceEquals(_activeCanvasPointer, e.Pointer);
    }

    /// <summary>Redraw the tool preview from the view model's current state.</summary>
    private void RefreshPreviewOverlay(MainWindowViewModel vm)
    {
        var overlay = this.FindControl<Canvas>("EditorOverlay");

        if (overlay == null)
        {
            return;
        }

        if (vm.EditorPreview == null)
        {
            ClearPreviewOverlay();
        }
        else
        {
            UpdatePreviewOverlay(vm, overlay);
        }
    }

    private void OnEditorPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsRejectedCanvasPointer(e))
        {
            // A pen that comes down while a finger holds the stroke: that finger was a resting
            // hand. Its stroke is given up and the pen works. Every other second pointer is dropped.
            if (e.Pointer.Type != PointerType.Pen || _activeCanvasPointer?.Type != PointerType.Touch || DataContext is not MainWindowViewModel takenOver)
            {
                e.Handled = true;
                return;
            }

            _activeCanvasPointer = null;
            takenOver.AbortToolGesture();
        }

        _activeCanvasPointer = e.Pointer;

        if (sender is Canvas pressedOn)
        {
            HideHoverRing(pressedOn);
        }

        // Take keyboard focus back from side-panel controls (attribute spinners, combo
        // boxes, layer names) so plain-key shortcuts such as frame arrows work again.
        // Leave the keyboard proxy alone: it holds focus while the Text tool is typing.
        var proxyFocused = this.FindControl<TextBox>("SoftKeyboardProxy")?.IsFocused == true;
        if (!proxyFocused)
        {
            Focus();
        }

        if (DataContext is MainWindowViewModel vm && sender is Canvas canvas)
        {
            _lastPressWasDirect = e.Pointer.Type != PointerType.Mouse;
            vm.SetDirectInput(_lastPressWasDirect);

            var point = e.GetCurrentPoint(canvas);
            var pos = point.Position;
            var controlSize = canvas.Bounds.Size;
            var additive = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            var ctrlHeld = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            var shiftHeld = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            vm.SetClickCount(e.ClickCount);
            vm.BeginPenStroke(e.Pointer.Type == PointerType.Pen, point.Properties.Pressure);
            vm.OnEditorPointerPressed(pos, controlSize, point.Properties.IsRightButtonPressed, additive, ctrlHeld, shiftHeld);
            UpdatePreviewOverlay(vm, canvas);
        }
    }

    private void OnEditorPointerMoved(object? sender, PointerEventArgs e)
    {
        if (IsRejectedCanvasPointer(e))
        {
            return;
        }

        // A finger moves only while it is down. One that does not own the stroke is a resting
        // hand or a finger whose press was given up: it is not a hover, and no tool follows it.
        if (e.Pointer.Type == PointerType.Touch && _activeCanvasPointer == null)
        {
            return;
        }

        if (DataContext is MainWindowViewModel vm && sender is Canvas canvas)
        {
            var controlSize = canvas.Bounds.Size;

            // A stylus reports more positions than there are frames. While a stroke is in
            // progress the tool gets all of them; one pointer event otherwise carries one.
            var samples = _activeCanvasPointer != null ? e.GetIntermediatePoints(canvas) : null;

            if (samples is { Count: > 1 })
            {
                var positions = new List<Point>(samples.Count);

                foreach (var sample in samples)
                {
                    positions.Add(sample.Position);
                    vm.TrackPenPressure(sample.Properties.Pressure);
                }

                vm.OnEditorPointerMoved(positions, controlSize);
            }
            else
            {
                vm.TrackPenPressure(e.GetCurrentPoint(canvas).Properties.Pressure);
                vm.OnEditorPointerMoved(e.GetPosition(canvas), controlSize);
            }

            UpdatePreviewOverlay(vm, canvas);
        }
    }

    private void OnEditorPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (IsRejectedCanvasPointer(e))
        {
            e.Handled = true;
            return;
        }

        // A release with no press of ours behind it: the press went to a pan or zoom gesture.
        if (_activeCanvasPointer == null)
        {
            return;
        }

        _activeCanvasPointer = null;

        if (DataContext is MainWindowViewModel vm && sender is Canvas canvas)
        {
            var pos = e.GetPosition(canvas);
            var controlSize = canvas.Bounds.Size;
            var shiftHeld = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            vm.OnEditorPointerReleased(pos, controlSize, shiftHeld);

            if (vm.ActiveTool is TextTool ttUp && ttUp.HasInsertionPoint && _lastPressWasDirect)
            {
                SummonSoftKeyboard();
            }

            // SelectTool keeps a preview (selection outline) after release, and multi-click
            // tools like Polygon keep one during the click sequence. Only clear when the VM
            // has confirmed nothing's to show.
            RefreshPreviewOverlay(vm);
        }
    }

    private void UpdatePreviewOverlay(MainWindowViewModel vm, Canvas canvas)
    {
        var overlay = this.FindControl<Canvas>("EditorOverlay");

        if (overlay == null)
        {
            return;
        }

        var preview = vm.EditorPreview;
        if (preview == null || preview.Shape == PreviewShape.None)
        {
            ClearPreviewOverlay();
            return;
        }

        // Clear previous preview shapes. The grid lines share this canvas and stay.
        ClearPreviewOverlay();

        var controlSize = canvas.Bounds.Size;
        var canvasSize = vm.GetSizeObj();
        var stretch = vm.ImageStretch;

        // Faint full-circle ghost (the circle the arc lies on) — added first so the dashed arc
        // and cyan handles paint on top. The mapper is non-square (Y is 0..0.75), so probe the
        // X and Y radii separately rather than assuming a circle stays circular on screen.
        if (preview.GhostCenter is { } ghostC && preview.GhostRadius > 0)
        {
            var gcp = CoordinateMapper.NaplpsToScreen(ghostC.X, ghostC.Y, controlSize, canvasSize, stretch);
            var gex = CoordinateMapper.NaplpsToScreen(ghostC.X + preview.GhostRadius, ghostC.Y, controlSize, canvasSize, stretch);
            var gey = CoordinateMapper.NaplpsToScreen(ghostC.X, ghostC.Y + preview.GhostRadius, controlSize, canvasSize, stretch);
            double grx = Math.Abs(gex.X - gcp.X), gry = Math.Abs(gey.Y - gcp.Y);
            if (grx > 0 && gry > 0)
            {
                var ghost = new Avalonia.Controls.Shapes.Ellipse
                {
                    Width = grx * 2,
                    Height = gry * 2,
                    Stroke = new SolidColorBrush(Avalonia.Media.Colors.White),
                    StrokeThickness = 1,
                    StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 2, 4 },
                    Opacity = 0.25,
                    IsHitTestVisible = false,
                };
                Canvas.SetLeft(ghost, gcp.X - grx);
                Canvas.SetTop(ghost, gcp.Y - gry);
                overlay.Children.Add(ghost);
            }
        }

        // Filled cells (Raster Paint), under the outline. One control for all of them: the
        // preview is rebuilt on every pointer move.
        if (preview.Cells.Count > 0)
        {
            var cells = new Avalonia.Media.GeometryGroup { FillRule = Avalonia.Media.FillRule.NonZero };

            foreach (var (cellX, cellY, cellWidth, cellHeight) in preview.Cells)
            {
                var topLeft = CoordinateMapper.NaplpsToScreen(cellX, cellY + cellHeight, controlSize, canvasSize, stretch);
                var bottomRight = CoordinateMapper.NaplpsToScreen(cellX + cellWidth, cellY, controlSize, canvasSize, stretch);
                cells.Children.Add(new Avalonia.Media.RectangleGeometry(new Avalonia.Rect(topLeft, bottomRight)));
            }

            overlay.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Data = cells,
                Fill = new SolidColorBrush(Avalonia.Media.Colors.White) { Opacity = 0.7 },
                IsHitTestVisible = false,
            });
        }

        var dashStyle = new Avalonia.Media.DashStyle([4, 4], 0);
        var strokeBrush = preview.IsSelection
            ? new SolidColorBrush(Avalonia.Media.Colors.Cyan)
            : new SolidColorBrush(Avalonia.Media.Colors.White);

        switch (preview.Shape)
        {
            case PreviewShape.Line:
            {
                var p1 = CoordinateMapper.NaplpsToScreen(preview.X1, preview.Y1, controlSize, canvasSize, stretch);
                var p2 = CoordinateMapper.NaplpsToScreen(preview.X2, preview.Y2, controlSize, canvasSize, stretch);

                var line = new Avalonia.Controls.Shapes.Line
                {
                    StartPoint = p1,
                    EndPoint = p2,
                    Stroke = strokeBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 4 },
                    Opacity = 0.8
                };
                overlay.Children.Add(line);
                break;
            }

            case PreviewShape.Rectangle:
            {
                var p1 = CoordinateMapper.NaplpsToScreen(preview.X1, preview.Y1, controlSize, canvasSize, stretch);
                var p2 = CoordinateMapper.NaplpsToScreen(preview.X2, preview.Y2, controlSize, canvasSize, stretch);

                var x = Math.Min(p1.X, p2.X);
                var y = Math.Min(p1.Y, p2.Y);
                var w = Math.Abs(p2.X - p1.X);
                var h = Math.Abs(p2.Y - p1.Y);

                var rect = new Avalonia.Controls.Shapes.Rectangle
                {
                    Width = w,
                    Height = h,
                    Stroke = strokeBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 4 },
                    Opacity = 0.8,
                    Fill = preview.IsFilled
                        ? new SolidColorBrush(Avalonia.Media.Colors.White) { Opacity = 0.1 }
                        : null
                };
                Canvas.SetLeft(rect, x);
                Canvas.SetTop(rect, y);
                overlay.Children.Add(rect);
                break;
            }

            case PreviewShape.Polygon:
            {
                if (preview.Points.Count < 2) goto paint_handles;

                // One control for the whole path. A scribble preview has hundreds of points
                // and is rebuilt on every pointer move; a control per segment made that the
                // slowest part of drawing.
                var path = new List<Point>(preview.Points.Count);

                foreach (var (px, py) in preview.Points)
                {
                    path.Add(CoordinateMapper.NaplpsToScreen(px, py, controlSize, canvasSize, stretch));
                }

                overlay.Children.Add(new Avalonia.Controls.Shapes.Polyline
                {
                    Points = path,
                    Stroke = strokeBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 4 },
                    Opacity = 0.8,
                    IsHitTestVisible = false,
                });
                break;
            }

            case PreviewShape.Text:
            {
                // Approximate the committed glyphs one cell at a time: each character is
                // stretched to the CharWidth x CharHeight cell, rotated about the cell's
                // baseline-left corner, and stepped along the text path by cell size times
                // the spacing factor. NAPLPS Y grows upward and rotation is counter-clockwise.
                var origin = CoordinateMapper.NaplpsToScreen(0, 0, controlSize, canvasSize, stretch);
                var unitX = CoordinateMapper.NaplpsToScreen(1, 0, controlSize, canvasSize, stretch);
                var unitY = CoordinateMapper.NaplpsToScreen(0, 0.75f, controlSize, canvasSize, stretch);
                double pxPerX = Math.Abs(unitX.X - origin.X);
                double pxPerY = Math.Abs(unitY.Y - origin.Y) / 0.75;
                double cellW = Math.Max(4, preview.TextWidth * pxPerX);
                double cellH = Math.Max(4, preview.TextHeight * pxPerY);

                var brush = new SolidColorBrush(Avalonia.Media.Colors.White);
                var font = new Avalonia.Media.FontFamily("Consolas,Courier New,monospace");

                for (int i = 0; i < preview.Text.Length; i++)
                {
                    float cx = preview.X1 + preview.TextStep.X * preview.TextWidth * preview.TextSpacing * i;
                    float cy = preview.Y1 + preview.TextStep.Y * preview.TextHeight * preview.TextSpacing * i;
                    var baseLeft = CoordinateMapper.NaplpsToScreen(cx, cy, controlSize, canvasSize, stretch);

                    var cell = new Viewbox
                    {
                        Width = cellW,
                        Height = cellH,
                        Stretch = Avalonia.Media.Stretch.Fill,
                        Opacity = 0.85,
                        IsHitTestVisible = false,
                        RenderTransformOrigin = new RelativePoint(0, 1, RelativeUnit.Relative),
                        RenderTransform = new Avalonia.Media.RotateTransform(-90 * preview.TextQuarterTurns),
                        Child = new TextBlock { Text = preview.Text[i].ToString(), FontFamily = font, Foreground = brush },
                    };
                    Canvas.SetLeft(cell, baseLeft.X);
                    Canvas.SetTop(cell, baseLeft.Y - cellH);
                    overlay.Children.Add(cell);
                }
                break;
            }
        }

        paint_handles:
        // Vertex handles — small filled cyan squares on top of the selection outline.
        // Draw LAST so they sit on top of the bbox stroke and any preview dashes.
        if (preview.Handles.Count > 0)
        {
            var handleBrush = new SolidColorBrush(Avalonia.Media.Colors.Cyan);
            var handleStroke = new SolidColorBrush(Avalonia.Media.Colors.Black);
            const double handleSize = 8;
            foreach (var (hx, hy) in preview.Handles)
            {
                var hp = CoordinateMapper.NaplpsToScreen(hx, hy, controlSize, canvasSize, stretch);
                var square = new Avalonia.Controls.Shapes.Rectangle
                {
                    Width = handleSize,
                    Height = handleSize,
                    Fill = handleBrush,
                    Stroke = handleStroke,
                    StrokeThickness = 1,
                };
                Canvas.SetLeft(square, hp.X - handleSize / 2);
                Canvas.SetTop(square, hp.Y - handleSize / 2);
                overlay.Children.Add(square);
            }
        }
    }

    private ReferenceImage? _hookedReferenceImage;

    private void HookReferenceImageChanges(MainWindowViewModel vm)
    {
        // Detach from the previous instance so we don't leak handlers on every swap.
        if (_hookedReferenceImage != null)
        {
            _hookedReferenceImage.PropertyChanged -= OnReferenceImagePropertyChanged;
        }

        _hookedReferenceImage = vm.ReferenceImage;

        if (_hookedReferenceImage != null)
        {
            _hookedReferenceImage.PropertyChanged += OnReferenceImagePropertyChanged;
        }
    }

    private void OnReferenceImagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            UpdateReferenceImagePlacement(vm);
        }
    }

    /// <summary>Translate ReferenceImage.X/Y/W/H (normalized NAPLPS coords — X: 0..1,
    /// Y: 0..0.75) into pixel Margin + Width/Height on ReferenceImageControl, keyed to
    /// the actual rendered bounds of CanvasImageControl. Called on any change to either.</summary>
    private void UpdateReferenceImagePlacement(MainWindowViewModel vm)
    {
        var refCtrl = this.FindControl<Avalonia.Controls.Image>("ReferenceImageControl");
        var overlay = this.FindControl<Canvas>("EditorOverlay");

        if (refCtrl == null || overlay == null) { return; }

        var ri = vm.ReferenceImage;
        if (ri == null)
        {
            refCtrl.IsVisible = false;
            return;
        }

        var size = overlay.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) { return; }

        // Place against the exact rendered rect the pointer mapper uses (same control size,
        // same Stretch), so the overlay stays aligned with the canvas under any stretch mode —
        // not just None. The zoom/pan RenderTransform on the shared parent scales this along.
        var (offsetX, offsetY, renderW, renderH) = CoordinateMapper.GetImageRect(size, vm.GetSizeObj(), vm.ImageStretch);
        if (renderW <= 0 || renderH <= 0) { return; }

        // Y normalized range is 0..0.75 (4:3 aspect). So one unit of Y spans renderH/0.75 px.
        double yScale = renderH / 0.75;

        refCtrl.Margin = new Thickness(
            offsetX + ri.X * renderW,
            offsetY + ri.Y * yScale,
            0, 0);
        refCtrl.Width  = ri.Width  * renderW;
        refCtrl.Height = ri.Height * yScale;
    }

    private void ClearPreviewOverlay()
    {
        var overlay = this.FindControl<Canvas>("EditorOverlay");

        if (overlay == null)
        {
            return;
        }

        // Remove the preview shapes only. The grid lines (Tag="grid") and the stylus hover
        // ring (Tag="hover") share this canvas and stay.
        for (int i = overlay.Children.Count - 1; i >= 0; i--)
        {
            if (overlay.Children[i] is not Avalonia.Controls.Control ctrl || ctrl.Tag as string is not ("grid" or "hover"))
            {
                overlay.Children.RemoveAt(i);
            }
        }
    }

    // ---- Side panel follows the tool ------------------------------------------------------

    /// <summary>The side-panel sections that hold settings of one tool or another. Every other
    /// section holds document commands and is left as the user set it.</summary>
    private static readonly string[] ToolSections = ["PaletteSection", "TextAttributesSection", "LineTextureSection"];

    /// <summary>The sections the panel is arranged for now: those of the tool last selected.</summary>
    private string[]? _arrangedSections;

    /// <summary>The sections in the order the markup gives them.</summary>
    private List<Control>? _markupOrder;

    /// <summary>The sections that hold settings of a tool, the tool's own section first.</summary>
    private static string[] SectionsFor(EditorToolBase? tool) => tool switch
    {
        TextTool => ["TextAttributesSection", "PaletteSection"],
        LineTool or RectangleTool or PolygonTool or ArcTool or IncrementalLineTool or IncrementalPolygonTool => ["LineTextureSection", "PaletteSection"],
        FillTool or IncrementalPointTool => ["PaletteSection"],
        _ => []
    };

    /// <summary>
    /// Arrange the side panel for a tool. The sections that hold the tool's settings open and
    /// go to the top, below the Finish/Cancel and Selection sections. The tool sections that
    /// do not apply collapse and go back to their place. A section that applies to the tool
    /// before and to the tool now keeps the state the user gave it.
    /// </summary>
    private void ArrangeSidePanel(EditorToolBase? tool)
    {
        var panel = this.FindControl<StackPanel>("SidePanelSections");

        if (panel == null)
        {
            return;
        }

        _markupOrder ??= [.. panel.Children];

        var applies = SectionsFor(tool);

        foreach (var name in ToolSections)
        {
            if (_markupOrder.FirstOrDefault(c => c.Name == name) is not Expander section)
            {
                continue;
            }

            bool now = applies.Contains(name);

            if (_arrangedSections == null || now != _arrangedSections.Contains(name))
            {
                section.IsExpanded = now;
            }
        }

        _arrangedSections = applies;

        // The context sections (Finish/Cancel, Selection) stay first. Then the tool's
        // sections, then everything else in markup order.
        var first = applies.Select(name => _markupOrder.FirstOrDefault(c => c.Name == name)).OfType<Control>().ToList();

        var order = new List<Control>();
        order.AddRange(_markupOrder.Where(c => c.Name is "ShapeInProgressSection" or "SelectionSection"));
        order.AddRange(first);
        order.AddRange(_markupOrder.Where(c => !order.Contains(c)));

        for (int i = 0; i < order.Count; i++)
        {
            int at = panel.Children.IndexOf(order[i]);

            if (at != i && at >= 0)
            {
                panel.Children.Move(at, i);
            }
        }

        // The tool's own section is at the top of the panel: show the top if it is scrolled away.
        if (first.Count > 0)
        {
            var top = first[0];
            Avalonia.Threading.Dispatcher.UIThread.Post(() => top.BringIntoView(), Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }

    // ---- Stylus hover -------------------------------------------------------------------

    private const string HoverTag = "hover";

    /// <summary>
    /// A stylus above the screen. It does what a mouse moved with no button down does (the
    /// coordinate readout, the rubber band of a polygon or an arc in progress) and shows a
    /// ring where the stylus will land, as wide as the pen.
    /// </summary>
    private void OnStylusHover(Point position, bool hovering)
    {
        var overlay = this.FindControl<Canvas>("EditorOverlay");

        if (overlay == null)
        {
            return;
        }

        // Contact has its own events; outside editor mode there is nothing to aim at.
        if (!hovering || _attachedTopLevel == null || _activeCanvasPointer != null || _pinching
            || DataContext is not MainWindowViewModel { IsEditorMode: true } vm
            || _attachedTopLevel.TranslatePoint(position, overlay) is not { } point
            || !new Rect(overlay.Bounds.Size).Contains(point))
        {
            HideHoverRing(overlay);
            return;
        }

        vm.OnEditorPointerMoved(point, overlay.Bounds.Size);
        UpdatePreviewOverlay(vm, overlay);
        ShowHoverRing(overlay, point, vm);
    }

    private static void HideHoverRing(Canvas overlay)
    {
        for (int i = overlay.Children.Count - 1; i >= 0; i--)
        {
            if (overlay.Children[i] is Avalonia.Controls.Control { Tag: HoverTag })
            {
                overlay.Children.RemoveAt(i);
            }
        }
    }

    private void ShowHoverRing(Canvas overlay, Point point, MainWindowViewModel vm)
    {
        HideHoverRing(overlay);

        // As wide as the pen: PenSize counts steps of 1/256 of the screen width.
        var controlSize = overlay.Bounds.Size;
        var canvasSize = vm.GetSizeObj();
        var left = CoordinateMapper.NaplpsToScreen(0f, 0f, controlSize, canvasSize, vm.ImageStretch);
        var right = CoordinateMapper.NaplpsToScreen(vm.PenSize / 256f, 0f, controlSize, canvasSize, vm.ImageStretch);
        double diameter = Math.Max(10, Math.Abs(right.X - left.X));

        // Dark under light, so the ring shows on any color.
        foreach (var (brush, thickness) in new[] { (Avalonia.Media.Brushes.Black, 3.0), (Avalonia.Media.Brushes.White, 1.0) })
        {
            var ring = new Avalonia.Controls.Shapes.Ellipse
            {
                Tag = HoverTag,
                Width = diameter,
                Height = diameter,
                Stroke = brush,
                StrokeThickness = thickness,
                IsHitTestVisible = false,
            };

            Canvas.SetLeft(ring, point.X - diameter / 2);
            Canvas.SetTop(ring, point.Y - diameter / 2);
            overlay.Children.Add(ring);
        }
    }

    private void RenderGrid(MainWindowViewModel vm, Canvas overlay)
    {
        // Remove existing grid lines
        for (int i = overlay.Children.Count - 1; i >= 0; i--)
        {
            if (overlay.Children[i] is Avalonia.Controls.Control ctrl && ctrl.Tag as string == "grid")
            {
                overlay.Children.RemoveAt(i);
            }
        }

        if (!vm.GridSettings.IsVisible || overlay.Bounds.Width <= 0 || overlay.Bounds.Height <= 0)
        {
            return;
        }

        var controlSize = overlay.Bounds.Size;
        var canvasSize = vm.GetSizeObj();
        var stretch = vm.ImageStretch;
        var minorBrush = new SolidColorBrush(Avalonia.Media.Colors.Gray) { Opacity = 0.20 };
        var majorBrush = new SolidColorBrush(Avalonia.Media.Colors.Cyan) { Opacity = 0.35 };

        const int MajorEvery = 8;
        int xCount = 0;

        // Vertical lines (every SpacingX), with cyan major every Nth
        for (float x = 0; x <= 1.0f + 1e-5f; x += vm.GridSettings.SpacingX, xCount++)
        {
            var top = CoordinateMapper.NaplpsToScreen(x, 0.75f, controlSize, canvasSize, stretch);
            var bottom = CoordinateMapper.NaplpsToScreen(x, 0f, controlSize, canvasSize, stretch);
            bool isMajor = xCount % MajorEvery == 0;
            var line = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = top,
                EndPoint = bottom,
                Stroke = isMajor ? majorBrush : minorBrush,
                StrokeThickness = isMajor ? 1.0 : 0.5,
                Tag = "grid",
                IsHitTestVisible = false
            };
            overlay.Children.Insert(0, line); // Insert behind preview shapes
        }

        int yCount = 0;

        // Horizontal lines
        for (float y = 0; y <= 0.75f + 1e-5f; y += vm.GridSettings.SpacingY, yCount++)
        {
            var left = CoordinateMapper.NaplpsToScreen(0f, y, controlSize, canvasSize, stretch);
            var right = CoordinateMapper.NaplpsToScreen(1.0f, y, controlSize, canvasSize, stretch);
            bool isMajor = yCount % MajorEvery == 0;
            var line = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = left,
                EndPoint = right,
                Stroke = isMajor ? majorBrush : minorBrush,
                StrokeThickness = isMajor ? 1.0 : 0.5,
                Tag = "grid",
                IsHitTestVisible = false
            };
            overlay.Children.Insert(0, line);
        }
    }
}
