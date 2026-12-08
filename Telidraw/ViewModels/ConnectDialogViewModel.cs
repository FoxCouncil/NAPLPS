// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.ViewModels;

/// <summary>
/// State of the Connect dialog: the address of a NAPLPS byte stream. The host is a name or an IP
/// address for a TCP connection, or a ws:// or wss:// address for a WebSocket. A WebSocket
/// address carries its own port, so the port field is for TCP only.
/// </summary>
public partial class ConnectDialogViewModel : ObservableObject
{
    [ObservableProperty]
    private string host = string.Empty;

    [ObservableProperty]
    private int port = 5510;

    /// <summary>True when the dialog was closed with Connect.</summary>
    public bool IsCommitted { get; private set; }

    [RelayCommand]
    private void Ok()
    {
        if (string.IsNullOrWhiteSpace(Host))
        {
            return;
        }

        IsCommitted = true;
        RequestClose?.Invoke();
    }

    [RelayCommand]
    private void Cancel()
    {
        IsCommitted = false;
        RequestClose?.Invoke();
    }

    public event Action? RequestClose;
}
