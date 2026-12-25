using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using RouteMap.Core;

namespace RouteMap.Desktop.ViewModels;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly IMapView _view;
    private readonly IWorkspaceStore _store = new JsonWorkspaceStore();
    private readonly SettingsStore _settingsStore;
    private bool _busy;
    private string _status = "Добавьте GeoJSON или загрузите примеры";

    public MapWorkspace Workspace { get; } = new();
    public int LayerCount => Workspace.Layers.Count;
    public bool HasNoLayers => LayerCount == 0;
    public bool IsIdle => !_busy;
    public MapLayer? SelectedLayer { get; set; }

    public bool AutoFit
    {
        get => Workspace.Settings.AutoFit;
        set => Workspace.Settings.AutoFit = value;
    }

    public bool DarkTheme
    {
        get => Workspace.Settings.Theme == "Dark";
        set => Workspace.Settings.Theme = value ? "Dark" : "Light";
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (_status == value) return;
            _status = value;
            Notify();
        }
    }

    public string ViewPosition => string.Create(CultureInfo.InvariantCulture,
        $"{Workspace.Viewport.Center.Latitude:F4}, {Workspace.Viewport.Center.Longitude:F4}   ·   Масштаб {Workspace.Viewport.Zoom}");

    public ICommand OpenGeoJsonCommand { get; }
    public ICommand LoadDemoCommand { get; }
    public ICommand SaveStateCommand { get; }
    public ICommand OpenStateCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand FitCommand { get; }
    public ICommand FitLayerCommand { get; }
    public ICommand RemoveLayerCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand ReloadTilesCommand { get; }

    // Создаёт команды интерфейса и подписывается на события модели карты.
    public MainWindowViewModel(IMapView view, SettingsStore settingsStore)
    {
        _view = view;
        _settingsStore = settingsStore;
        Workspace.Layers.CollectionChanged += (_, _) =>
        {
            Notify(nameof(LayerCount));
            Notify(nameof(HasNoLayers));
        };
        Workspace.Viewport.Changed += (_, _) => Notify(nameof(ViewPosition));
        Workspace.Settings.PropertyChanged += (_, _) =>
        {
            Notify(nameof(AutoFit));
            Notify(nameof(DarkTheme));
        };

        OpenGeoJsonCommand = AsyncCommand(OpenGeoJsonAsync);
        LoadDemoCommand = AsyncCommand(async () =>
        {
            await ImportFilesAsync(CommandLineOptions.GetDemoPaths());
            Status = "Загружены учебные примеры Москвы";
        });
        SaveStateCommand = AsyncCommand(SaveStateAsync);
        OpenStateCommand = AsyncCommand(OpenStateAsync);
        ExportCommand = AsyncCommand(ExportAsync);
        ReloadTilesCommand = AsyncCommand(_view.ReloadTilesAsync);
        FitCommand = new MapCommand(_ => Fit());
        FitLayerCommand = new MapCommand(parameter =>
        {
            if (parameter is MapLayer layer) FitLayer(layer);
        });
        RemoveLayerCommand = new MapCommand(parameter =>
        {
            if (parameter is MapLayer layer) Workspace.Layers.Remove(layer);
        });
        ZoomInCommand = new MapCommand(_ => Zoom(1));
        ZoomOutCommand = new MapCommand(_ => Zoom(-1));
    }

    // Загружает настройки и выполняет действия из аргументов запуска.
    public async Task<bool> InitializeAsync(CommandLineOptions options)
    {
        return await RunAsync(async () =>
        {
            await LoadSettingsAsync();
            if (options.StatePath is not null)
                Workspace.Apply(await _store.LoadAsync(options.StatePath));
            await ImportFilesAsync(options.GetInputPaths(), options.Fit);
            if (options.SaveStatePath is not null)
                await _store.SaveAsync(Workspace, options.SaveStatePath);
            if (options.ExportPath is not null)
                await _view.ExportImageAsync(options.ExportPath);
        }, showDialog: options.ExportPath is null);
    }

    // Читает сохранённые настройки и применяет их к текущей карте.
    private async Task LoadSettingsAsync()
    {
        try
        {
            var settings = await _settingsStore.LoadAsync();
            Workspace.Settings.Theme = settings.Theme;
            AutoFit = settings.AutoFit;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            Status = $"Настройки не прочитаны: {ex.Message}";
        }
    }

    // Передаёт настройки карты в хранилище для записи.
    public Task SaveSettingsAsync() => _settingsStore.SaveAsync(Workspace.Settings);

    // Обновляет строку состояния после загрузки подложки.
    public void UpdateTileStatus(string message)
    {
        if (!string.IsNullOrEmpty(message)) Status = message;
        else if (Status == "Загрузка карты…") Status = "Карта загружена";
    }

    // Передаёт сдвиг карты модели её положения.
    public void Pan(double dx, double dy) => Workspace.Viewport.Pan(dx, dy);

    // Получает пути из диалога и запускает импорт выбранных файлов.
    private async Task OpenGeoJsonAsync()
    {
        var files = await _view.PickGeoJsonFilesAsync();
        if (files.Length == 0) return;
        await ImportFilesAsync(files);
        Status = $"Добавлено файлов: {files.Length}";
    }

    // Добавляет слои и включает подбор вида, если он запрошен.
    private async Task ImportFilesAsync(IReadOnlyList<string> files, bool forceFit = false)
    {
        if (files.Count > 0) await Workspace.ImportAsync(files);
        if (forceFit || (files.Count > 0 && AutoFit)) Fit();
    }

    // Выбирает путь и сохраняет текущее состояние карты.
    private async Task SaveStateAsync()
    {
        var path = await _view.PickStateToSaveAsync();
        if (path is null) return;
        await _store.SaveAsync(Workspace, path);
        Status = "Состояние сохранено";
    }

    // Загружает состояние из выбранного JSON и применяет его.
    private async Task OpenStateAsync()
    {
        var path = await _view.PickStateToOpenAsync();
        if (path is null) return;
        Workspace.Apply(await _store.LoadAsync(path));
        Status = "Состояние восстановлено";
    }

    // Уточняет имя файла и запускает экспорт открытой карты.
    private async Task ExportAsync()
    {
        var path = await _view.PickImageToSaveAsync();
        if (path is null) return;
        await _view.ExportImageAsync(path);
        Status = "Карта сохранена в PNG";
    }

    // Показывает все видимые объекты и сообщает, если их нет.
    private void Fit()
    {
        if (!Workspace.Fit(_view.MapWidth, _view.MapHeight))
            Status = "Нет видимых объектов для масштабирования";
    }

    // Включает выбранный слой и подбирает вид по его фигурам.
    private void FitLayer(MapLayer layer)
    {
        layer.IsVisible = true;
        var coordinates = layer.Features.SelectMany(feature => feature.Geometry.Coordinates);
        Workspace.Viewport.Fit(coordinates, _view.MapWidth, _view.MapHeight);
    }

    // Меняет масштаб относительно центра видимой области.
    private void Zoom(int delta)
    {
        var width = _view.MapWidth;
        var height = _view.MapHeight;
        Workspace.Viewport.ZoomAt(delta, width / 2, height / 2, width, height);
    }

    // Оборачивает асинхронное действие в команду для кнопки.
    private ICommand AsyncCommand(Func<Task> action) => new MapCommand(async _ => await RunAsync(action));

    // Блокирует повторный запуск действия и обрабатывает ожидаемые ошибки.
    private async Task<bool> RunAsync(Func<Task> action, bool showDialog = true)
    {
        if (_busy) return false;
        _busy = true;
        Notify(nameof(IsIdle));
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
            or ArgumentException or HttpRequestException)
        {
            Status = "Ошибка: " + ex.Message;
            if (showDialog) await _view.ShowMessageAsync("Не удалось выполнить операцию", ex.Message);
            else Console.Error.WriteLine(ex.Message);
            return false;
        }
        finally
        {
            _busy = false;
            Notify(nameof(IsIdle));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    // Посылает интерфейсу имя изменившегося свойства.
    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
