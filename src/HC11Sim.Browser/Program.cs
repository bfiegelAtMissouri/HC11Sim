using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;

[assembly: SupportedOSPlatform("browser")]

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        HC11Sim.App.SimulatorApp.ExerciseFiles = new BrowserExerciseFileStore();
        return AppBuilder.Configure<HC11Sim.App.SimulatorApp>()
            .WithInterFont()
            .StartBrowserAppAsync("out");
    }
}
