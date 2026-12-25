using FinancialAnalyzer.Core.Interfaces;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

// Графический и консольный клиенты создают один и тот же набор сервисов.
public sealed class FinanceSession
{
    private readonly IStorageService _storage;
    public TransactionService Transactions { get; }
    public CategoryService Categories { get; }
    public SettingsService Settings { get; }
    public AnalyticsService Analytics { get; } = new();
    public IImportService Import { get; }

    // Загружает данные и собирает сервисы для окна или CLI.
    public FinanceSession(IStorageService storage)
    {
        _storage = storage;
        var data = storage.Load();
        Transactions = new(storage, data.Transactions);
        Categories = new(storage, data.Categories);
        Settings = new(storage, data.Settings);
        Import = new CsvImportService(Transactions, Categories, Settings);
    }

    // Записывает текущий список операций.
    public void Save() => _storage.SaveTransactions(Transactions.Items);

    // Сохраняет операции, категории и настройки в отдельный JSON.
    public void Backup(string path) => _storage.Export(path, new(
        Transactions.Items.ToList(), Categories.Items.ToList(), Settings.Current));

    // Загружает резервную копию и заменяет рабочие данные.
    public void Restore(string path)
    {
        var data = _storage.ReadBackup(path);
        // Сначала объединяем категории, чтобы на любом шаге операции ссылались на существующие ID.
        var categories = Categories.Items.Concat(data.Categories).DistinctBy(c => c.Id).ToList();
        Categories.Replace(categories);
        Transactions.Replace(data.Transactions);
        Categories.Replace(data.Categories);
        Settings.Save(data.Settings);
    }

    // Очищает операции и возвращает стандартные категории и настройки.
    public void Clear()
    {
        Transactions.Replace([]);
        Categories.Replace(CategoryService.Standard());
        Settings.Save(new());
    }
}
