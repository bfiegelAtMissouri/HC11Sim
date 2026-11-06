using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using HC11Sim.App;

namespace HC11Sim.Android;

/// <summary>The Android entry point: starts the shared HC11Sim app (Avalonia 12's Android application class).</summary>
[Application]
public class AndroidApp : AvaloniaAndroidApplication<SimulatorApp>
{
    protected AndroidApp(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}
