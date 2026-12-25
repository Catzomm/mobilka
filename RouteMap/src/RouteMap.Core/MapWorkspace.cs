using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace RouteMap.Core;

public sealed class MapLayer : INotifyPropertyChanged
{
    private bool _isVisible = true;
    public string Name { get; }
    public string Color { get; }
    public string GeoJson { get; }
    public IReadOnlyList<MapFeature> Features { get; }
    public string Summary => $"Точки: {Features.Count(f => f.Geometry is PointGeometry)} · " +
        $"Линии: {Features.Count(f => f.Geometry is LineGeometry)} · " +
        $"Зоны: {Features.Count(f => f.Geometry is PolygonGeometry)}";

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;
            _isVisible = value;
            PropertyChanged?.Invoke(this, new(nameof(IsVisible)));
        }
    }

    // Проверяет данные слоя и разбирает исходный GeoJSON на фигуры.
    public MapLayer(string name, string color, string geoJson, IGeoJsonReader? reader = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new FormatException("Не указано имя слоя.");
        if (!Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$")) throw new FormatException("Цвет слоя должен иметь вид #RRGGBB.");
        Name = name;
        Color = color;
        GeoJson = geoJson;
        Features = (reader ?? new GeoJsonReader()).Read(geoJson);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class UserSettings : INotifyPropertyChanged
{
    private string _theme = "Light";
    private bool _autoFit = true;

    public string Theme
    {
        get => _theme;
        set
        {
            if (value is not ("Light" or "Dark")) throw new FormatException("Тема должна быть Light или Dark.");
            if (_theme == value) return;
            _theme = value;
            Notify();
        }
    }

    public bool AutoFit
    {
        get => _autoFit;
        set { if (_autoFit != value) { _autoFit = value; Notify(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    // Оповещает интерфейс, что настройка изменилась.
    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

public sealed class MapWorkspace
{
    private readonly HashSet<MapLayer> _subscribed = [];
    public static IReadOnlyList<string> Palette { get; } = Array.AsReadOnly(new[]
        { "#2563EB", "#DC4C40", "#15956B", "#8B5CF6", "#D58A16", "#D6408A" });
    public ObservableCollection<MapLayer> Layers { get; } = [];
    public MapViewport Viewport { get; } = new();
    public UserSettings Settings { get; } = new();
    public IEnumerable<MapFeature> VisibleFeatures => Layers.Where(l => l.IsVisible).SelectMany(l => l.Features);
    public event EventHandler? Changed;

    // Подключает события слоёв, настроек и положения карты.
    public MapWorkspace()
    {
        Layers.CollectionChanged += LayersChanged;
        Viewport.Changed += OnChanged;
        Settings.PropertyChanged += OnPropertyChanged;
    }

    /// <summary>Сначала проверяются все файлы. При ошибке коллекция не меняется.</summary>
    public async Task ImportAsync(IEnumerable<string> paths)
    {
        var staged = new List<MapLayer>();
        foreach (var path in paths)
        {
            try
            {
                staged.Add(new(Path.GetFileName(path), Palette[(Layers.Count + staged.Count) % Palette.Count],
                    await File.ReadAllTextAsync(path)));
            }
            catch (FormatException ex) { throw new FormatException($"{Path.GetFileName(path)}: {ex.Message}", ex); }
        }
        foreach (var layer in staged) Layers.Add(layer);
    }

    // Подбирает вид карты по фигурам из включённых слоёв.
    public bool Fit(double width, double height) => Viewport.Fit(
        VisibleFeatures.SelectMany(f => f.Geometry.Coordinates), width, height);

    // Заменяет слои, настройки и вид карты данными открытого состояния.
    public void Apply(MapWorkspace other)
    {
        Layers.Clear();
        foreach (var layer in other.Layers) Layers.Add(layer);
        Settings.Theme = other.Settings.Theme;
        Settings.AutoFit = other.Settings.AutoFit;
        Viewport.SetView(other.Viewport.Center, other.Viewport.Zoom);
    }

    // Обновляет подписки при добавлении или удалении слоёв.
    private void LayersChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var layer in _subscribed) layer.PropertyChanged -= OnPropertyChanged;
        _subscribed.Clear();
        foreach (var layer in Layers)
            if (_subscribed.Add(layer)) layer.PropertyChanged += OnPropertyChanged;
        OnChanged(this, EventArgs.Empty);
    }

    // Переводит изменение свойства слоя или настройки в сигнал карты.
    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e) => OnChanged(sender, EventArgs.Empty);
    // Оповещает подписчиков, что состояние карты изменилось.
    private void OnChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
