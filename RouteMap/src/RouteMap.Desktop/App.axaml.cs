using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace RouteMap.Desktop;

public sealed partial class App : Application
{
    // Загружает XAML приложения и его общие стили.
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    // Создаёт главное окно после подготовки Avalonia.
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
