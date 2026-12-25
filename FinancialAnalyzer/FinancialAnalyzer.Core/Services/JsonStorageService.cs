using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Interfaces;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

public sealed class JsonStorageService : IStorageService, IDisposable
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly FileStream _lock;
    public string Folder { get; }

    // Находит папку данных и получает блокировку для одного клиента.
    public JsonStorageService(string? folder = null)
    {
        Folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FinancialAnalyzer");
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, "data.lock");
        try { _lock = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new IOException("Не удалось открыть папку данных. Закройте другой экземпляр приложения и повторите.", ex); }
    }

    // Загружает три JSON-файла и создаёт стандартные данные при первом запуске.
    public FinanceData Load()
    {
        var categories = Path.Combine(Folder, "categories.json");
        var settings = Path.Combine(Folder, "settings.json");
        var operations = Path.Combine(Folder, "transactions.json");
        var data = new FinanceData(ReadIfExists<List<Transaction>>(operations) ?? [],
            ReadIfExists<List<Category>>(categories) ?? CategoryService.Standard(),
            ReadIfExists<AppSettings>(settings) ?? new());
        Validate(data);
        if (!File.Exists(categories)) SaveCategories(data.Categories);
        if (!File.Exists(settings)) SaveSettings(data.Settings);
        return data;
    }

    // Записывает список в transactions.json.
    public void SaveTransactions(IReadOnlyList<Transaction> transactions) =>
        Write(Path.Combine(Folder, "transactions.json"), transactions);

    // Записывает список в categories.json.
    public void SaveCategories(IReadOnlyList<Category> categories) =>
        Write(Path.Combine(Folder, "categories.json"), categories);

    // Записывает настройки в settings.json.
    public void SaveSettings(AppSettings settings) => Write(Path.Combine(Folder, "settings.json"), settings);

    // Проверяет путь и записывает полную резервную копию.
    public void Export(string path, FinanceData data)
    {
        CheckBackupPath(path);
        Write(path, data);
    }

    // Читает резервную копию и проверяет её структуру.
    public FinanceData ReadBackup(string path)
    {
        CheckBackupPath(path);
        var backup = Read<FinanceData>(path);
        Validate(backup);
        return backup;
    }

    // Защищает рабочие файлы хранилища от подмены резервной копией.
    private void CheckBackupPath(string path)
    {
        if (Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(path))!) == Path.GetFullPath(Folder)
            && new[] { "transactions.json", "categories.json", "settings.json", "data.lock" }
                .Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Выберите отдельный файл резервной копии.");
    }

    // Проверяет корректность настроек, категорий и связанных операций.
    internal static void Validate(FinanceData data)
    {
        if (data.Categories is null || data.Transactions is null || data.Settings is null
            || !Enum.IsDefined(data.Settings.Theme) || !Enum.IsDefined(data.Settings.CategorizationMode))
            throw new FormatException("В JSON отсутствуют операции, категории или настройки.");

        Dictionary<Guid, Category> categories = [];
        foreach (var category in data.Categories)
        {
            if (category is null || !categories.TryAdd(category.Id, category)) throw new FormatException("Некорректный список категорий.");
            CategoryService.Validate(category);
        }
        foreach (var standard in CategoryService.Standard())
            if (!categories.TryGetValue(standard.Id, out var found) || !found.IsStandard || found.Name != standard.Name || found.Type != standard.Type)
                throw new FormatException("В JSON отсутствует стандартная категория.");
        HashSet<Guid> ids = [];
        foreach (var item in data.Transactions)
        {
            if (item is null || !ids.Add(item.Id)) throw new FormatException("Некорректный список операций.");
            TransactionService.Validate(item);
            if (!categories.TryGetValue(item.CategoryId, out var category) || category.Type != item.Type)
                throw new FormatException("В JSON есть операция без подходящей категории.");
        }
    }

    // Читает JSON только при наличии файла.
    private static T? ReadIfExists<T>(string path) where T : class => File.Exists(path) ? Read<T>(path) : null;

    // Разбирает JSON и сообщает об ошибке формата.
    private static T Read<T>(string path) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
                ?? throw new FormatException($"Файл {Path.GetFileName(path)} пуст.");
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Файл {Path.GetFileName(path)} повреждён. Его содержимое сохранено.", ex);
        }
    }

    // Записывает временный JSON и заменяет им целевой файл.
    private static void Write<T>(string path, T value)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    // Закрывает служебный файл и снимает блокировку папки данных.
    public void Dispose() => _lock.Dispose();
}
