using System.Text.Json;

namespace RouteMap.Core;

public interface IWorkspaceStore
{
    // Сохраняет текущее состояние карты в указанный файл.
    Task SaveAsync(MapWorkspace workspace, string path);

    // Восстанавливает рабочую карту из сохранённого файла.
    Task<MapWorkspace> LoadAsync(string path);
}

/// <summary>Самодостаточный файл: исходный GeoJSON встроен, пути к исходным файлам не нужны.</summary>
public sealed class JsonWorkspaceStore : IWorkspaceStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    // Записывает слои, исходный GeoJSON, настройки, центр и зум в JSON.
    public Task SaveAsync(MapWorkspace workspace, string path)
    {
        var state = new WorkspaceData(1, workspace.Viewport.Center, workspace.Viewport.Zoom,
            workspace.Settings.Theme, workspace.Settings.AutoFit,
            workspace.Layers.Select(l => new LayerData(l.Name, l.Color, l.IsVisible, l.GeoJson)).ToArray());
        return JsonFile.WriteAsync(path, JsonSerializer.Serialize(state, Options));
    }

    // Проверяет JSON состояния и восстанавливает из него рабочую карту.
    public async Task<MapWorkspace> LoadAsync(string path)
    {
        WorkspaceData state;
        try
        {
            state = JsonSerializer.Deserialize<WorkspaceData>(await File.ReadAllTextAsync(path))
                ?? throw new FormatException("Файл состояния пуст.");
        }
        catch (JsonException ex) { throw new FormatException($"Повреждён файл состояния: {ex.Message}", ex); }
        if (state.Version != 1 || state.Layers is null || state.Center is null ||
            !double.IsFinite(state.Center.Value.Longitude) || !double.IsFinite(state.Center.Value.Latitude) ||
            state.Center.Value.Longitude is < -180 or > 180 ||
            Math.Abs(state.Center.Value.Latitude) > WebMercator.MaxLatitude + 1e-10 ||
            state.Zoom is < MapViewport.MinZoom or > MapViewport.MaxZoom || state.Theme is null)
            throw new FormatException("Неподдерживаемое или неполное состояние приложения.");

        var workspace = new MapWorkspace();
        workspace.Settings.Theme = state.Theme;
        workspace.Settings.AutoFit = state.AutoFit;
        foreach (var layer in state.Layers)
        {
            if (layer is null || layer.Name is null || layer.Color is null || layer.GeoJson is null)
                throw new FormatException("В файле состояния отсутствуют данные слоя.");
            workspace.Layers.Add(new(layer.Name, layer.Color, layer.GeoJson) { IsVisible = layer.IsVisible });
        }
        workspace.Viewport.SetView(state.Center.Value, state.Zoom);
        return workspace;
    }

    private sealed record WorkspaceData(int Version, GeoCoordinate? Center, int Zoom,
        string? Theme, bool AutoFit, LayerData?[]? Layers);
    private sealed record LayerData(string? Name, string? Color, bool IsVisible, string? GeoJson);
}

public static class JsonFile
{
    /// <summary>Замена готовым файлом, чтобы не оставить частично записанный JSON.</summary>
    public static async Task WriteAsync(string path, string content)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, content);
            File.Move(temporary, fullPath, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed class SettingsStore(string path)
{
    // Читает пользовательскую тему и автомасштаб либо берёт значения по умолчанию.
    public async Task<UserSettings> LoadAsync()
    {
        if (!File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<UserSettings>(await File.ReadAllTextAsync(path))
                ?? throw new FormatException("Файл настроек пуст.");
        }
        catch (JsonException ex) { throw new FormatException("Повреждён файл настроек.", ex); }
    }

    // Сохраняет тему и автомасштаб в отдельном файле настроек.
    public Task SaveAsync(UserSettings settings) => JsonFile.WriteAsync(path,
        JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
}
