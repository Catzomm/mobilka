namespace RouteMap.Core;

/// <summary>Координаты GeoJSON: сначала долгота, затем широта (WGS 84).</summary>
public readonly record struct GeoCoordinate(double Longitude, double Latitude);
public readonly record struct MapPoint(double X, double Y);

public abstract record MapGeometry
{
    public abstract IEnumerable<GeoCoordinate> Coordinates { get; }
}

public sealed record PointGeometry(GeoCoordinate Position) : MapGeometry
{
    public override IEnumerable<GeoCoordinate> Coordinates => [Position];
}

public sealed record LineGeometry(IReadOnlyList<GeoCoordinate> Points) : MapGeometry
{
    public override IEnumerable<GeoCoordinate> Coordinates => Points;
}

/// <summary>Первое кольцо — внешний контур, остальные — отверстия.</summary>
public sealed record PolygonGeometry(IReadOnlyList<IReadOnlyList<GeoCoordinate>> Rings) : MapGeometry
{
    public override IEnumerable<GeoCoordinate> Coordinates => Rings.SelectMany(r => r);
}

public sealed record MapFeature(string Name, MapGeometry Geometry);
