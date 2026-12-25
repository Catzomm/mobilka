using System.Text.Json;

namespace RouteMap.Core;

public interface IGeoJsonReader
{
    // Возвращает фигуры, описанные в тексте GeoJSON.
    IReadOnlyList<MapFeature> Read(string json);
}

/// <summary>Читает все семь типов геометрии GeoJSON, Feature и FeatureCollection.</summary>
public sealed class GeoJsonReader : IGeoJsonReader
{
    // Читает документ GeoJSON и собирает из него объекты карты.
    public IReadOnlyList<MapFeature> Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var features = new List<MapFeature>();
            ReadObject(document.RootElement, "Объект", features);
            if (features.Count == 0)
                throw new FormatException("В GeoJSON нет геометрии для отображения.");
            return features.AsReadOnly();
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Некорректный JSON: {ex.Message}", ex);
        }
    }

    // Рекурсивно обходит коллекции и создаёт фигуры по типу GeoJSON.
    private static void ReadObject(JsonElement node, string name, List<MapFeature> result)
    {
        var type = Required(node, "type");
        if (type.ValueKind != JsonValueKind.String)
            throw new FormatException("Поле type должно быть строкой.");
        switch (type.GetString())
        {
            case "FeatureCollection":
                foreach (var feature in Array(Required(node, "features")))
                    ReadObject(feature, name, result);
                break;
            case "Feature":
                if (node.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object &&
                    props.TryGetProperty("name", out var title) && title.ValueKind == JsonValueKind.String)
                    name = title.GetString() ?? name;
                var geometry = Required(node, "geometry");
                if (geometry.ValueKind != JsonValueKind.Null)
                    ReadObject(geometry, name, result);
                break;
            case "GeometryCollection":
                foreach (var geometryItem in Array(Required(node, "geometries")))
                    ReadObject(geometryItem, name, result);
                break;
            case "Point":
                result.Add(new(name, new PointGeometry(Position(Required(node, "coordinates")))));
                break;
            case "MultiPoint":
                foreach (var point in Array(Required(node, "coordinates")))
                    result.Add(new(name, new PointGeometry(Position(point))));
                break;
            case "LineString":
                result.Add(new(name, new LineGeometry(Line(Required(node, "coordinates")))));
                break;
            case "MultiLineString":
                foreach (var line in Array(Required(node, "coordinates")))
                    result.Add(new(name, new LineGeometry(Line(line))));
                break;
            case "Polygon":
                result.Add(new(name, Polygon(Required(node, "coordinates"))));
                break;
            case "MultiPolygon":
                foreach (var polygon in Array(Required(node, "coordinates")))
                    result.Add(new(name, Polygon(polygon)));
                break;
            default:
                throw new FormatException($"Неизвестный тип GeoJSON: {type.GetString()}.");
        }
    }

    // Достаёт обязательное поле объекта или сообщает, что оно отсутствует.
    private static JsonElement Required(JsonElement node, string property) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(property, out var value)
            ? value : throw new FormatException($"В GeoJSON отсутствует поле {property}.");

    // Проверяет, что значение является массивом, и открывает его для перебора.
    private static JsonElement.ArrayEnumerator Array(JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray()
            : throw new FormatException("Ожидался массив координат или объектов.");

    // Проверяет пару долгота–широта и создаёт координату.
    private static GeoCoordinate Position(JsonElement node)
    {
        if (node.ValueKind != JsonValueKind.Array || node.GetArrayLength() < 2 ||
            node[0].ValueKind != JsonValueKind.Number || node[1].ValueKind != JsonValueKind.Number ||
            !node[0].TryGetDouble(out var lon) || !node[1].TryGetDouble(out var lat) ||
            !double.IsFinite(lon) || !double.IsFinite(lat) || lon is < -180 or > 180 || lat is < -90 or > 90)
            throw new FormatException("Координаты: [долгота от −180 до 180, широта от −90 до 90].");
        return new(lon, lat);
    }

    // Собирает точки линии или кольца и проверяет минимальную длину.
    private static IReadOnlyList<GeoCoordinate> Line(JsonElement node, int minimum = 2)
    {
        var points = Array(node).Select(Position).ToArray();
        if (points.Length < minimum)
            throw new FormatException($"Недостаточно координат: требуется не менее {minimum}.");
        return System.Array.AsReadOnly(points);
    }

    // Проверяет замкнутые кольца и собирает из них полигон.
    private static PolygonGeometry Polygon(JsonElement node)
    {
        var rings = Array(node).Select(r => Line(r, 4)).ToArray();
        if (rings.Length == 0 || rings.Any(r => r[0] != r[^1]))
            throw new FormatException("Кольца полигона должны быть замкнуты и содержать не менее четырёх координат.");
        return new(System.Array.AsReadOnly(rings));
    }
}
