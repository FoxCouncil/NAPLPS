// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using Foundation;
using UIKit;

namespace Telidraw.iOS;

public static class Application
{
    private static void Main(string[] args)
    {
        // The example corpus ships inside the bundle (see BundleResource in the csproj).
        // Set before Avalonia starts so the File menu sees it when it is built.
        if (NSBundle.MainBundle.ResourcePath is { } resources && Directory.Exists(Path.Combine(resources, "Examples")))
        {
            Telidraw.Services.Shell.BundledExamplesDirectory = resources;
        }

        PencilDoubleTap.Install();

        UIApplication.Main(args, null, typeof(AppDelegate));
    }
}
