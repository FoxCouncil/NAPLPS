// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Runtime.Versioning;
using Avalonia.Threading;
using Foundation;
using UIKit;

namespace Telidraw.iOS;

/// <summary>
/// Apple Pencil double-tap (second-generation Pencil, Pencil Pro): switch between the tool
/// in use and the Eraser.
///
/// Avalonia does not forward this gesture, so it is taken from UIKit. A UIPencilInteraction
/// is not tied to a place on the screen: one on the window's root view gets every double-tap.
/// </summary>
internal sealed class PencilDoubleTap : UIPencilInteractionDelegate
{
    private static readonly PencilDoubleTap Handler = new();

    // Held so the observer is not collected.
    private static NSObject? keyWindowObserver;

    /// <summary>
    /// Call once, before UIApplication.Main. The window does not exist yet: Avalonia makes it
    /// when the scene connects, so the interaction is added when a window becomes key.
    /// </summary>
    public static void Install()
    {
        keyWindowObserver = UIWindow.Notifications.ObserveDidBecomeKey((_, args) =>
        {
            // The app's own window only: the keyboard and alerts have windows too, and they
            // become key as well. Positions in those are not positions in the Avalonia view.
            if (args.Notification.Object is not UIWindow { RootViewController.View: Avalonia.iOS.AvaloniaView view })
            {
                return;
            }

            if (view.Interactions.Any(interaction => interaction is UIPencilInteraction))
            {
                return;
            }

            view.AddInteraction(new UIPencilInteraction { Delegate = Handler });
            PencilHover.Attach(view);
            PencilForce.Attach(view);
        });
    }

    public override void DidTap(UIPencilInteraction interaction)
    {
        ToggleEraser();
    }

    // iOS 17.5 and later call this one in place of DidTap.
    [SupportedOSPlatform("ios17.5")]
    public override void DidReceiveTap(UIPencilInteraction interaction, UIPencilInteractionTap tap)
    {
        ToggleEraser();
    }

    private static void ToggleEraser()
    {
        // Settings > Apple Pencil can turn the gesture off. The other choices there each
        // name one action of a drawing app; this app has the one, so they all do it.
        if (UIPencilInteraction.PreferredTapAction == UIPencilPreferredAction.Ignore)
        {
            return;
        }

        Dispatcher.UIThread.Post(() => Telidraw.Services.Shell.MainViewModel?.ToggleEraserCommand.Execute(null));
    }
}
