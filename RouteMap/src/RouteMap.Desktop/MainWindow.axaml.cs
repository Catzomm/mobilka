using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using RouteMap.Core;
using RouteMap.Desktop.ViewModels;

namespace RouteMap.Desktop;

public sealed partial class MainWindow : Window, IMapView
{
    private static readonly FilePickerFileType GeoJsonType = new("GeoJSON") { Patterns = ["*.geojson", "*.json"] };
    private static readonly FilePickerFileType StateType = new("Состояние карты") { Patterns = ["*.json"] };
    private static readonly FilePickerFileType PngType = new("PNG") { Patterns = ["*.png"] };

    private readonly MainWindowViewModel _model;
    private readonly OpenStreetMapTileSource _tiles;
    private bool _ready;
    private bool _closing;

    // Связывает разметку, карту, источник тайлов и ViewModel.
    public MainWindow()
    {
        InitializeComponent();
        var dataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RouteMap");
        _tiles = new(Path.Combine(dataPath, "tiles"));
        Map.TileSource = _tiles;

        // DataContext — объект, к свойствам и командам которого обращается XAML.
        _model = new MainWindowViewModel(this, new SettingsStore(Path.Combine(dataPath, "settings.json")));
        DataContext = _model;
        Map.Workspace = _model.Workspace;
        _model.PropertyChanged += ApplyTheme;
        Map.StatusChanged += (_, _) => _model.UpdateTileStatus(Map.TileStatus);
        AddHandler(KeyDownEvent, HandleKeys, RoutingStrategies.Tunnel);
        Opened += StartAsync;
        Closing += SaveSettingsBeforeClosing;
        Closed += (_, _) =>
        {
            _model.PropertyChanged -= ApplyTheme;
            Map.Dispose();
            _tiles.Dispose();
        };
    }

    // Применяет настройки и аргументы после открытия окна.
    private async void StartAsync(object? sender, EventArgs e)
    {
        var options = Program.Options;
        var success = await _model.InitializeAsync(options);
        if (options.ExportPath is not null)
        {
            await SaveSettingsAsync();
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                lifetime.Shutdown(success ? 0 : 1);
            return;
        }
        _ready = true;
        Map.Focus();
    }

    // Откладывает закрытие окна до окончания сохранения настроек.
    private async void SaveSettingsBeforeClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_ready) return;
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        await SaveSettingsAsync();
        _ready = false;
        Close();
    }

    // Просит ViewModel записать настройки и сообщает об ошибке записи.
    private async Task SaveSettingsAsync()
    {
        try
        {
            await _model.SaveSettingsAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Настройки не сохранены: {ex.Message}");
        }
    }

    // Переключает оформление окна вслед за настройкой ViewModel.
    private void ApplyTheme(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.DarkTheme))
            RequestedThemeVariant = _model.DarkTheme ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    double IMapView.MapWidth => Map.Bounds.Width;
    double IMapView.MapHeight => Map.Bounds.Height;

    // Открывает системный диалог выбора одного или нескольких GeoJSON.
    async Task<string[]> IMapView.PickGeoJsonFilesAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Добавить GeoJSON",
            AllowMultiple = true,
            FileTypeFilter = [GeoJsonType]
        });
        return files.Select(LocalPath).ToArray();
    }

    // Открывает диалог выбора сохранённого состояния карты.
    async Task<string?> IMapView.PickStateToOpenAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Открыть состояние",
            FileTypeFilter = [StateType]
        });
        return files.Count > 0 ? LocalPath(files[0]) : null;
    }

    // Предлагает путь и имя для сохранения состояния в JSON.
    Task<string?> IMapView.PickStateToSaveAsync() =>
        PickSavePathAsync("Сохранить состояние", "map-state.json", "json", StateType);

    // Предлагает путь и имя для экспорта в PNG.
    Task<string?> IMapView.PickImageToSaveAsync() =>
        PickSavePathAsync("Экспорт карты", "map.png", "png", PngType);

    // Показывает диалог сохранения с заданным форматом и возвращает путь.
    private async Task<string?> PickSavePathAsync(string title, string name, string extension, FilePickerFileType type)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = title,
            SuggestedFileName = name,
            DefaultExtension = extension,
            FileTypeChoices = [type]
        });
        return file is null ? null : LocalPath(file);
    }

    // Получает путь к выбранному локальному файлу.
    private static string LocalPath(IStorageItem item) => item.TryGetLocalPath()
        ?? throw new IOException("Выберите локальный файл.");

    // Передаёт компоненту карты путь для записи PNG.
    Task IMapView.ExportImageAsync(string path) => Map.ExportAsync(path);
    // Просит компонент карты снова загрузить видимые тайлы.
    Task IMapView.ReloadTilesAsync() => Map.RefreshTilesAsync();

    // Показывает сообщение в диалоговом окне.
    Task IMapView.ShowMessageAsync(string title, string text)
    {
        var dialog = new Window
        {
            Title = title, Width = 650, Height = 620, MinWidth = 450, MinHeight = 300,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant
        };
        var close = new Button { Content = "Закрыть", HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 12, 0, 0) };
        close.Click += (_, _) => dialog.Close();
        var panel = new DockPanel { Margin = new(24) };
        DockPanel.SetDock(close, Dock.Bottom);
        panel.Children.Add(close);
        panel.Children.Add(new ScrollViewer
        {
            Content = new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 14, LineHeight = 22 }
        });
        dialog.Content = panel;
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        return dialog.ShowDialog(this);
    }

    // Горячие клавиши вызывают те же команды, что и кнопки.
    private void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (!_model.IsIdle) return;
        var modifier = (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0;
        e.Handled = true;
        if (modifier)
        {
            switch (e.Key)
            {
                case Key.O: _model.OpenGeoJsonCommand.Execute(null); break;
                case Key.S: _model.SaveStateCommand.Execute(null); break;
                case Key.L: _model.OpenStateCommand.Execute(null); break;
                case Key.E: _model.ExportCommand.Execute(null); break;
                default: e.Handled = false; break;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.F or Key.Home: _model.FitCommand.Execute(null); break;
            case Key.Add or Key.OemPlus: _model.ZoomInCommand.Execute(null); break;
            case Key.Subtract or Key.OemMinus: _model.ZoomOutCommand.Execute(null); break;
            case Key.Left: _model.Pan(-80, 0); break;
            case Key.Right: _model.Pan(80, 0); break;
            case Key.Up: _model.Pan(0, -80); break;
            case Key.Down: _model.Pan(0, 80); break;
            case Key.Delete or Key.Back: _model.RemoveLayerCommand.Execute(_model.SelectedLayer); break;
            case Key.R: _model.ReloadTilesCommand.Execute(null); break;
            default: e.Handled = false; break;
        }
    }
}
