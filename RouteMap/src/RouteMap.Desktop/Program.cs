using Avalonia;
using RouteMap.Core;

namespace RouteMap.Desktop;

internal static class Program
{
    internal static CommandLineOptions Options { get; private set; } = new();

    // Разбирает параметры запуска и передаёт управление приложению Avalonia.
    [STAThread]
    public static int Main(string[] args)
    {
        try { Options = CommandLineOptions.Parse(args); }
        catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return 1; }
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Настраивает запуск Avalonia для текущей операционной системы.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
