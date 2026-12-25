namespace RouteMap.Desktop.ViewModels;

// Операции, для которых нужны окно или графическая карта.
public interface IMapView
{
    double MapWidth { get; }
    double MapHeight { get; }

    // Возвращает список путей к выбранным GeoJSON.
    Task<string[]> PickGeoJsonFilesAsync();

    // Возвращает путь к JSON, который пользователь хочет открыть.
    Task<string?> PickStateToOpenAsync();

    // Возвращает выбранный путь для записи JSON состояния.
    Task<string?> PickStateToSaveAsync();

    // Возвращает выбранный путь для экспорта PNG.
    Task<string?> PickImageToSaveAsync();

    // Записывает видимую карту в PNG по переданному пути.
    Task ExportImageAsync(string path);

    // Обновляет картинки видимой области карты.
    Task ReloadTilesAsync();

    // Показывает сообщение в окне приложения.
    Task ShowMessageAsync(string title, string text);
}
