using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Interfaces;

public interface IStorageService
{
    // Загружает набор операций, категорий и настроек.
    FinanceData Load();

    // Записывает список операций.
    void SaveTransactions(IReadOnlyList<Transaction> transactions);

    // Записывает список категорий.
    void SaveCategories(IReadOnlyList<Category> categories);

    // Записывает настройки приложения.
    void SaveSettings(AppSettings settings);

    // Экспортирует данные резервной копии в отдельный файл.
    void Export(string path, FinanceData data);

    // Читает данные резервной копии.
    FinanceData ReadBackup(string path);
}

public interface IImportService
{
    // Импортирует операции из файла и возвращает итог импорта.
    ImportResult Import(string path);
}
