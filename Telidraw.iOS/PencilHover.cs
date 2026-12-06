// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Avalonia.Threading;
using Foundation;
using UIKit;

namespace Telidraw.iOS;

/// <summary>
/// Apple Pencil hover: the Pencil held above the screen of an iPad that senses it.
///
/// Avalonia does not report hover for a stylus, so it is taken from UIKit and passed to the
/// shared view, which shows where the Pencil will land. Only the Pencil is listened to: a
/// trackpad pointer also hovers, and Avalonia reports that one itself.
/// </summary>
internal static class PencilHover
{
    public static void Attach(UIView view)
    {
        var recognizer = new UIHoverGestureRecognizer(OnHover)
        {
            // A recognizer that takes the touches away would stop the strokes.
            CancelsTouchesInView = false,
            // UITouchType.Stylus is UIKit's touch type "pencil".
            AllowedTouchTypes = [NSNumber.FromInt64((long)UITouchType.Stylus)],
        };

        view.AddGestureRecognizer(recognizer);
    }

    private static void OnHover(UIHoverGestureRecognizer recognizer)
    {
        if (recognizer.View is not { } view)
        {
            return;
        }

        bool hovering = recognizer.State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed;
        var location = recognizer.LocationInView(view);

        // UIKit points are the units of the Avalonia view that fills this view.
        var position = new Avalonia.Point(location.X, location.Y);

        Dispatcher.UIThread.Post(() => Telidraw.Services.Shell.RaiseStylusHover(position, hovering));
    }
}
