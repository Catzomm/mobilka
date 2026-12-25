using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RouteMap.Core;
using LineGeometry = RouteMap.Core.LineGeometry;

namespace RouteMap.Desktop.Controls;

/// <summary>Отрисовка Avalonia отделена от геометрии, состояния и источника тайлов.</summary>
public sealed class MapControl : Control, IDisposable
{
    private static readonly Pen RouteHitArea = RoutePen(Brushes.Black, 14);
    private readonly Dictionary<TileKey, Bitmap> _tiles = [];
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private CancellationTokenSource? _loading;
    private MapWorkspace? _workspace;
    private Point? _dragStart;
    private string? _hover;
    private bool _disposed;
    public ITileSource? TileSource { get; set; }
    public string TileStatus { get; private set; } = "";
    public event EventHandler? StatusChanged;

    public MapWorkspace? Workspace
    {
        get => _workspace;
        set
        {
            if (_workspace is not null) _workspace.Changed -= WorkspaceChanged;
            _workspace = value;
            if (_workspace is not null) _workspace.Changed += WorkspaceChanged;
            WorkspaceChanged(this, EventArgs.Empty);
        }
    }

    // Готовит компонент карты и таймер обновления подложки.
    public MapControl()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = new(StandardCursorType.Hand);
        _refresh.Tick += async (_, _) => { _refresh.Stop(); await RefreshTilesAsync(); };
        SizeChanged += (_, _) => WorkspaceChanged(this, EventArgs.Empty);
    }

    // Запрашивает перерисовку и планирует загрузку актуальных тайлов.
    private void WorkspaceChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
        _refresh.Stop();
        if (!_disposed) _refresh.Start();
    }

    // Находит индексы и экранные прямоугольники тайлов, видимых в окне.
    private IEnumerable<(TileKey Key, Rect Rectangle)> VisibleTiles()
    {
        if (Workspace is null || Bounds.Width <= 0 || Bounds.Height <= 0) yield break;
        var viewport = Workspace.Viewport;
        var center = WebMercator.Project(viewport.Center);
        // Левая и верхняя границы окна в пикселях всей карты.
        var left = center.X * viewport.WorldSize - Bounds.Width / 2;
        var top = center.Y * viewport.WorldSize - Bounds.Height / 2;
        var count = 1 << viewport.Zoom;
        for (var y = Math.Max(0, (int)Math.Floor(top / 256));
             y <= Math.Min(count - 1, (int)Math.Floor((top + Bounds.Height) / 256)); y++)
        for (var x = (int)Math.Floor(left / 256); x <= (int)Math.Floor((left + Bounds.Width) / 256); x++)
            yield return (new(viewport.Zoom, ((x % count) + count) % count, y),
                new(x * 256 - left, y * 256 - top, 256, 256));
    }

    // Отменяет старую загрузку и запрашивает недостающие тайлы.
    public async Task<bool> RefreshTilesAsync()
    {
        if (_disposed || TileSource is null) return false;
        _loading?.Cancel();
        var loading = new CancellationTokenSource();
        _loading = loading;
        var keys = VisibleTiles().Select(t => t.Key).Distinct().ToArray();
        SetStatus("Загрузка карты…");
        try
        {
            var missing = keys.Where(key => !_tiles.ContainsKey(key));
            var results = await Task.WhenAll(missing.Select(key => LoadTileAsync(key, TileSource, loading.Token)));
            if (loading.IsCancellationRequested) return false;
            // Ограничиваем память; дисковый кэш остаётся доступен при возврате к месту.
            if (_tiles.Count > 240)
                foreach (var key in _tiles.Keys.Except(keys).Take(_tiles.Count - 180).ToArray())
                { _tiles[key].Dispose(); _tiles.Remove(key); }
            var allLoaded = results.All(loaded => loaded);
            SetStatus(allLoaded ? "" : "Часть тайлов недоступна. Проверьте интернет и нажмите R.");
            return allLoaded && keys.Length > 0;
        }
        finally
        {
            if (ReferenceEquals(_loading, loading)) _loading = null;
            loading.Dispose();
        }
    }

    // Получает один тайл, превращает его в картинку и обновляет экран.
    private async Task<bool> LoadTileAsync(TileKey key, ITileSource source, CancellationToken token)
    {
        try
        {
            var bytes = await source.GetTileAsync(key, token);
            token.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(bytes);
            var bitmap = new Bitmap(stream);
            if (!_tiles.TryAdd(key, bitmap)) bitmap.Dispose();
            InvalidateVisual();
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or ArgumentException
            or OperationCanceledException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Записывает сообщение о тайлах и передаёт его подписчикам.
    private void SetStatus(string text)
    {
        TileStatus = text;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    // Запускает отрисовку, когда Avalonia просит обновить окно.
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        DrawMap(context);
    }

    // Преобразует географическую координату в точку Avalonia.
    private Point Screen(GeoCoordinate coordinate)
    {
        var p = Workspace!.Viewport.ToScreen(coordinate, Bounds.Width, Bounds.Height);
        return new(p.X, p.Y);
    }

    // Рисует подложку, фигуры и указание источника в нужном порядке.
    private void DrawMap(DrawingContext context)
    {
        context.DrawRectangle(new SolidColorBrush(Color.Parse("#E8EDE8")), null, new Rect(Bounds.Size));
        if (Workspace is not { } workspace) return;
        DrawTiles(context);
        DrawFeatures(context, workspace);
        DrawAttribution(context);
    }

    // Рисует загруженные картинки или временные квадраты на их месте.
    private void DrawTiles(DrawingContext context)
    {
        foreach (var (key, rect) in VisibleTiles())
        {
            if (_tiles.TryGetValue(key, out var tile)) context.DrawImage(tile, rect);
            else
            {
                context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#D8DFD9")), 1), rect);
                context.DrawText(Text("Загрузка карты…", Brushes.Gray, 12), new(rect.X + 55, rect.Y + 116));
            }
        }

    }

    // Рисует включённые зоны, линии и маркеры.
    private void DrawFeatures(DrawingContext context, MapWorkspace workspace)
    {
        // Зоны рисуются первыми, затем линии и точки идут поверх них.
        var shapes = workspace.Layers.Where(layer => layer.IsVisible)
            .SelectMany(layer => layer.Features.Select(feature => (feature.Geometry, layer.Color)))
            .OrderBy(shape => shape.Geometry switch { PolygonGeometry => 0, LineGeometry => 1, _ => 2 });

        foreach (var (geometry, layerColor) in shapes)
        {
            var color = Color.Parse(layerColor);
            var brush = new SolidColorBrush(color);
            switch (geometry)
            {
                case PolygonGeometry zone:
                    var fill = new SolidColorBrush(Color.FromArgb(48, color.R, color.G, color.B));
                    context.DrawGeometry(fill, new Pen(brush, 2), CreatePath(zone.Rings, closed: true));
                    break;
                case LineGeometry line:
                    var path = CreatePath([line.Points], closed: false);
                    context.DrawGeometry(null, RoutePen(Brushes.White, 7), path);
                    context.DrawGeometry(null, RoutePen(brush, 4), path);
                    break;
                case PointGeometry marker:
                    var point = Screen(marker.Position);
                    context.DrawEllipse(brush, new Pen(Brushes.White, 3), point, 8, 8);
                    context.DrawEllipse(Brushes.White, null, point, 2, 2);
                    break;
            }
        }
    }

    // Линия состоит из одного открытого контура. У зоны могут быть внутренние кольца.
    private StreamGeometry CreatePath(IEnumerable<IReadOnlyList<GeoCoordinate>> contours, bool closed)
    {
        var path = new StreamGeometry();
        using var drawing = path.Open();
        drawing.SetFillRule(FillRule.EvenOdd);
        foreach (var contour in contours)
        {
            drawing.BeginFigure(Screen(contour[0]), closed);
            foreach (var coordinate in contour.Skip(1)) drawing.LineTo(Screen(coordinate));
            drawing.EndFigure(closed);
        }
        return path;
    }

    // Настраивает толщину, цвет и скругления линии маршрута.
    private static Pen RoutePen(IBrush brush, double width) =>
        new(brush, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    // Рисует подпись OpenStreetMap внизу карты.
    private void DrawAttribution(DrawingContext context)
    {
        var attribution = "© OpenStreetMap contributors";
        var label = Text(attribution, Brushes.DimGray, 11);
        var box = new Rect(Math.Max(0, Bounds.Width - label.Width - 18), Bounds.Height - 25, label.Width + 18, 25);
        context.DrawRectangle(Brushes.White, null, box);
        context.DrawText(label, new(box.X + 9, box.Y + 5));
    }

    // Подготавливает текст для рисования на карте.
    private static FormattedText Text(string text, IBrush color, double size) => new(text,
        CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, color);

    // Дожидается тайлов и сохраняет вид карты в PNG.
    public async Task ExportAsync(string path)
    {
        _refresh.Stop();
        if (!await RefreshTilesAsync())
            throw new IOException("Экспорт отменён: не удалось загрузить все видимые тайлы. Проверьте интернет и повторите.");
        using var bitmap = new RenderTargetBitmap(new((int)Math.Ceiling(Bounds.Width), (int)Math.Ceiling(Bounds.Height)), new(96, 96));
        using (var context = bitmap.CreateDrawingContext()) DrawMap(context);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        bitmap.Save(fullPath, PngBitmapEncoderOptions.Default);
    }

    // Начинает перетаскивание или выполняет зум при двойном щелчке.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2)
        {
            var point = e.GetPosition(this);
            Workspace?.Viewport.ZoomAt(1, point.X, point.Y, Bounds.Width, Bounds.Height);
            return;
        }
        _dragStart = e.GetPosition(this);
        e.Pointer.Capture(this);
        _hover = null;
        ToolTip.SetTip(this, null);
    }

    // Сдвигает вид при перетаскивании или показывает имя фигуры.
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_dragStart is { } previous)
        {
            Workspace?.Viewport.Pan(previous.X - point.X, previous.Y - point.Y);
            _dragStart = point;
            return;
        }
        var name = HitTestFeature(point);
        if (_hover != name) { _hover = name; ToolTip.SetTip(this, name); }
    }

    // Заканчивает перетаскивание при отпускании кнопки.
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragStart = null;
        e.Pointer.Capture(null);
    }

    // Сбрасывает перетаскивание, если компонент потерял захват мыши.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    { base.OnPointerCaptureLost(e); _dragStart = null; }

    // Меняет масштаб вокруг указателя при прокрутке.
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var point = e.GetPosition(this);
        if (Math.Abs(e.Delta.Y) > .01)
            Workspace?.Viewport.ZoomAt(Math.Sign(e.Delta.Y), point.X, point.Y, Bounds.Width, Bounds.Height);
        e.Handled = true;
    }

    // Ищет фигуру под указателем для показа её названия.
    private string? HitTestFeature(Point point)
    {
        if (Workspace is null) return null;
        foreach (var feature in Workspace.VisibleFeatures.OrderBy(f => f.Geometry is PolygonGeometry ? 1 : 0))
        {
            // Проверяем попадание по тем же контурам, которые рисуются на карте.
            var hit = feature.Geometry switch
            {
                PointGeometry marker => Point.Distance(Screen(marker.Position), point) <= 12,
                LineGeometry line => CreatePath([line.Points], closed: false).StrokeContains(RouteHitArea, point),
                PolygonGeometry zone => CreatePath(zone.Rings, closed: true).FillContains(point),
                _ => false
            };
            if (hit) return feature.Name;
        }
        return null;
    }

    // Отменяет загрузку, снимает подписку и освобождает картинки.
    public void Dispose()
    {
        _disposed = true;
        _refresh.Stop();
        _loading?.Cancel();
        if (Workspace is not null) Workspace.Changed -= WorkspaceChanged;
        foreach (var bitmap in _tiles.Values) bitmap.Dispose();
        _tiles.Clear();
    }
}
