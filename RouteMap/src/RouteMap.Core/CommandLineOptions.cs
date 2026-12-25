namespace RouteMap.Core;

public sealed class CommandLineOptions
{
    public List<string> Files { get; } = [];
    public string? StatePath { get; private set; }
    public string? SaveStatePath { get; private set; }
    public string? ExportPath { get; private set; }
    public bool Demo { get; private set; }
    public bool Fit { get; private set; }

    // Объединяет файлы из аргументов с учебными примерами при запуске с --demo.
    public IReadOnlyList<string> GetInputPaths() => Demo ? [.. Files, .. GetDemoPaths()] : Files;

    // Находит учебные GeoJSON в папке рядом с собранным приложением.
    public static string[] GetDemoPaths()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "samples");
        return Directory.GetFiles(folder, "*.geojson").Order().ToArray();
    }

    // Преобразует аргументы запуска в пути и переключатели приложения.
    public static CommandLineOptions Parse(string[] args)
    {
        var options = new CommandLineOptions();
        for (var i = 0; i < args.Length; i++)
        {
            // Читает значение ключа и сдвигает индекс к следующему аргументу.
            string Value()
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException($"Не указано значение {args[i]}.");
                return args[++i];
            }
            switch (args[i])
            {
                case "--demo": options.Demo = true; break;
                case "--fit": options.Fit = true; break;
                case "--open": options.Files.Add(Value()); break;
                case "--state": options.StatePath = Value(); break;
                case "--save-state": options.SaveStatePath = Value(); break;
                case "--export": options.ExportPath = Value(); break;
                default:
                    if (args[i].StartsWith('-')) throw new ArgumentException($"Неизвестный параметр: {args[i]}.");
                    options.Files.Add(args[i]);
                    break;
            }
        }
        return options;
    }
}
