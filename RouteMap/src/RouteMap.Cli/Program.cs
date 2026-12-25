using System.Globalization;
using RouteMap.Core;

// Точка входа CLI. Загружаем слои и выводим результат без графического окна.
try
{
    var options = CommandLineOptions.Parse(args);
    if (options.ExportPath is not null)
        throw new ArgumentException("Экспорт PNG доступен в RouteMap.Desktop. Console не запускает графический интерфейс.");
    IWorkspaceStore store = new JsonWorkspaceStore();
    var workspace = options.StatePath is null ? new MapWorkspace() : await store.LoadAsync(options.StatePath);
    await workspace.ImportAsync(options.GetInputPaths());
    if (options.Fit) workspace.Fit(1000, 700);
    if (options.SaveStatePath is not null)
    {
        await store.SaveAsync(workspace, options.SaveStatePath);
        Console.WriteLine($"Состояние сохранено: {Path.GetFullPath(options.SaveStatePath)}");
    }
    foreach (var layer in workspace.Layers)
        Console.WriteLine($"{(layer.IsVisible ? "[+]" : "[−]")} {layer.Name}: {layer.Summary}");
    var center = workspace.Viewport.Center;
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Слоёв: {workspace.Layers.Count}; центр: {center.Latitude:F5}, {center.Longitude:F5}; масштаб: {workspace.Viewport.Zoom}"));
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    return 1;
}
