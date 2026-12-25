using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FinancialAnalyzer.App.ViewModels;
using FinancialAnalyzer.App.Views;
using FinancialAnalyzer.Core.Services;

namespace FinancialAnalyzer.App;

public sealed partial class App : Application
{
    // Загружает разметку приложения, палитру и общие стили.
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    // Открывает локальные данные, собирает сервисы и показывает окно или сообщение об ошибке.
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            JsonStorageService? storage = null;
            try
            {
                storage = new JsonStorageService(Environment.GetEnvironmentVariable("FINANCIAL_ANALYZER_DATA_DIR"));
                var window = new MainWindow(new FinanceSession(storage));
                desktop.MainWindow = window;
                desktop.Exit += (_, _) => storage.Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
            {
                storage?.Dispose();
                desktop.MainWindow = new Window
                {
                    Title = "Финансовый анализатор", Width = 570, Height = 220,
                    Content = new TextBlock { Text = $"Не удалось открыть данные.\n\n{ex.Message}\n\nЗакройте окно и проверьте файлы в системной папке приложения.", Margin = new Thickness(24),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap }
                };
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
