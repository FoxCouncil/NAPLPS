// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Foundation;
using UIKit;

namespace Telidraw.iOS;

/// <summary>
/// Reads how hard an Apple Pencil can press, so that pen pressure can be measured against an
/// average touch.
///
/// Avalonia reports pressure as UITouch.force / UITouch.maximumPossibleForce. UIKit defines a
/// force of 1.0 as "the force of an average touch", so an average touch has the pressure
/// 1 / maximumPossibleForce. Avalonia does not pass the maximum on. This recognizer looks at
/// each Pencil touch as it begins, takes the number, and fails at once: it never recognizes
/// anything and takes no touch away from the view.
/// </summary>
internal sealed class PencilForce : UIGestureRecognizer
{
    public static void Attach(UIView view)
    {
        view.AddGestureRecognizer(new PencilForce
        {
            CancelsTouchesInView = false,
            DelaysTouchesBegan = false,
            DelaysTouchesEnded = false,
        });
    }

    public override void TouchesBegan(NSSet touches, UIEvent evt)
    {
        try
        {
            foreach (var item in touches)
            {
                if (item is UITouch { Type: UITouchType.Stylus } touch && touch.MaximumPossibleForce > 0)
                {
                    Telidraw.Services.Shell.NominalStylusPressure = 1.0 / touch.MaximumPossibleForce;
                }
            }
        }
        catch (Exception)
        {
            // Reading a number must never cost a stroke. The value already set stays.
        }

        State = UIGestureRecognizerState.Failed;
    }
}
