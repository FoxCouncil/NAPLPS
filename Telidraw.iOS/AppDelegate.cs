// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Avalonia;
using Avalonia.iOS;
using Foundation;

namespace Telidraw.iOS;

// UIKit hosts one AvaloniaView; App sees an ISingleViewApplicationLifetime and builds
// MainView, the same path the browser head takes.
[Register("AppDelegate")]
public partial class AppDelegate : AvaloniaAppDelegate<App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        return base.CustomizeAppBuilder(builder)
            .WithInterFont();
    }
}
