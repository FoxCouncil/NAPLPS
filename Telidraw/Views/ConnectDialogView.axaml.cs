// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Telidraw.Services;

namespace Telidraw.Views;

public partial class ConnectDialogView : UserControl
{
    public ConnectDialogView()
    {
        InitializeComponent();
        DataContext = new ConnectDialogViewModel();

        if (DataContext is ConnectDialogViewModel vm)
        {
            vm.RequestClose += () => Shell.CloseHost(this);
        }
    }

    /// <summary>
    /// Shows the Connect dialog with the address used last. Returns the address that the user
    /// accepted, or null when the dialog was cancelled.
    /// </summary>
    public static async Task<(string Host, int Port)?> PromptAsync(string host, int port)
    {
        var view = new ConnectDialogView();

        if (view.DataContext is not ConnectDialogViewModel vm)
        {
            return null;
        }

        vm.Host = host;
        vm.Port = port;

        await Shell.ShowDialogAsync(view, new ChildShellOptions("Connect") { Width = 380, SizeToContentHeight = true, CanResize = false });

        return vm.IsCommitted ? (vm.Host.Trim(), vm.Port) : null;
    }
}
