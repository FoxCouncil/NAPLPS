// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Editor;

namespace Telidraw.Views;

public partial class LayersView : UserControl
{
    public LayersView()
    {
        InitializeComponent();
    }

    public LayersView(LayerManager manager) : this()
    {
        DataContext = new LayersWindowViewModel(manager);
    }

    /// <summary>
    /// The name TextBox fills the row and swallows the press, so a tap on a row never
    /// reaches the ListBoxItem and never changes the active layer; Move Up / Down then act
    /// on the wrong layer. Focusing a row's name makes that row active.
    /// </summary>
    private void OnLayerNameGotFocus(object? sender, Avalonia.Input.FocusChangedEventArgs e)
    {
        if (sender is Control { DataContext: LayerInfo layer } && DataContext is LayersWindowViewModel vm)
        {
            vm.ActiveLayer = layer;
        }
    }
}
