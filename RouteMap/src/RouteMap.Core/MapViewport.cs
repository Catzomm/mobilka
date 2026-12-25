namespace RouteMap.Core;

public static class WebMercator
{
    public const double MaxLatitude = 85.0511287798066;
    // Возвращает долготу в диапазон ширины карты при переходе через её край.
    public static double Wrap(double value) => value - Math.Floor(value);

    // Переводит широту и долготу в плоские координаты Web Mercator.
    public static MapPoint Project(GeoCoordinate coordinate)
    {
        var sin = Math.Sin(Math.Clamp(coordinate.Latitude, -MaxLatitude, MaxLatitude) * Math.PI / 180);
        return new((coordinate.Longitude + 180) / 360,
            Math.Clamp(.5 - Math.Log((1 + sin) / (1 - sin)) / (4 * Math.PI), 0, 1));
    }

    // Возвращает географические координаты из плоской проекции.
    public static GeoCoordinate Unproject(MapPoint point) => new(
        Wrap(point.X) * 360 - 180,
        Math.Atan(Math.Sinh(Math.PI * (1 - 2 * Math.Clamp(point.Y, 0, 1)))) * 180 / Math.PI);
}

public sealed class MapViewport
{
    public const int MinZoom = 1;
    public const int MaxZoom = 19;
    public GeoCoordinate Center { get; private set; } = new(37.6173, 55.7558);
    public int Zoom { get; private set; } = 12;
    public double WorldSize => 256d * (1 << Zoom);
    public event EventHandler? Changed;

    // Устанавливает допустимые центр и зум, затем сообщает об изменении.
    public void SetView(GeoCoordinate center, int zoom)
    {
        if (!double.IsFinite(center.Longitude) || !double.IsFinite(center.Latitude))
            throw new ArgumentException("Координаты центра должны быть конечными числами.");
        Center = new(WebMercator.Wrap((center.Longitude + 180) / 360) * 360 - 180,
            Math.Clamp(center.Latitude, -WebMercator.MaxLatitude, WebMercator.MaxLatitude));
        Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Вычисляет положение географической точки в пикселях окна.
    public MapPoint ToScreen(GeoCoordinate coordinate, double width, double height)
    {
        var point = WebMercator.Project(coordinate);
        var center = WebMercator.Project(Center);
        var dx = point.X - center.X;
        dx -= Math.Round(dx);
        return new(width / 2 + dx * WorldSize, height / 2 + (point.Y - center.Y) * WorldSize);
    }

    // Находит географическую координату по пикселям окна.
    public GeoCoordinate FromScreen(double x, double y, double width, double height)
    {
        var center = WebMercator.Project(Center);
        return WebMercator.Unproject(new(center.X + (x - width / 2) / WorldSize,
            center.Y + (y - height / 2) / WorldSize));
    }

    /// <summary>Сдвиг центра в экранных пикселях.</summary>
    public void Pan(double dx, double dy)
    {
        var center = WebMercator.Project(Center);
        SetView(WebMercator.Unproject(new(center.X + dx / WorldSize, center.Y + dy / WorldSize)), Zoom);
    }

    // Меняет зум, сохраняя географическую точку под указателем.
    public void ZoomAt(int delta, double x, double y, double width, double height)
    {
        var newZoom = Math.Clamp(Zoom + delta, MinZoom, MaxZoom);
        if (newZoom == Zoom) return;
        var anchor = WebMercator.Project(FromScreen(x, y, width, height));
        var size = 256d * (1 << newZoom);
        SetView(WebMercator.Unproject(new(anchor.X - (x - width / 2) / size,
            anchor.Y - (y - height / 2) / size)), newZoom);
    }

    // Подбирает центр и зум, чтобы координаты фигур поместились в окне.
    public bool Fit(IEnumerable<GeoCoordinate> coordinates, double width, double height, double padding = 60)
    {
        if (width <= padding * 2 || height <= padding * 2) return false;
        var points = coordinates.Select(WebMercator.Project).ToArray();
        if (points.Length == 0) return false;
        // Находим кратчайший интервал долгот, включая маршруты через 180-й меридиан.
        var xs = points.Select(p => WebMercator.Wrap(p.X)).Order().ToArray();
        var largestGap = -1d;
        var start = xs[0];
        for (var i = 0; i < xs.Length; i++)
        {
            var next = i + 1 < xs.Length ? xs[i + 1] : xs[0] + 1;
            if (next - xs[i] > largestGap)
            {
                largestGap = next - xs[i];
                start = WebMercator.Wrap(next);
            }
        }
        var spanX = Math.Max(0, 1 - largestGap);
        var minY = points.Min(p => p.Y);
        var maxY = points.Max(p => p.Y);
        var zoom = 16; // Удобный масштаб для единственной точки.
        if (spanX > 1e-12 || maxY - minY > 1e-12)
        {
            var scaleX = spanX > 1e-12 ? (width - 2 * padding) / (256 * spanX) : double.PositiveInfinity;
            var scaleY = maxY - minY > 1e-12 ? (height - 2 * padding) / (256 * (maxY - minY)) : double.PositiveInfinity;
            zoom = (int)Math.Floor(Math.Log2(Math.Min(scaleX, scaleY)));
        }
        SetView(WebMercator.Unproject(new(start + spanX / 2, (minY + maxY) / 2)), zoom);
        return true;
    }
}
