using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace HC11Sim.Android;

/// <summary>The Android screen that shows the app (Avalonia 12: the app itself starts in <see cref="AndroidApp"/>).</summary>
[Activity(
    Label = "HC11Sim",
    Theme = "@style/HC11SimTheme",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode
                           | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
}
