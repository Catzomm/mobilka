using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Interfaces;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

public sealed class SettingsService(IStorageService storage, AppSettings initial)
{
    public AppSettings Current { get; private set; } = initial;

    // Проверяет, записывает и запоминает новые настройки приложения.
    public void Save(AppSettings value)
    {
        if (!Enum.IsDefined(value.Theme) || !Enum.IsDefined(value.CategorizationMode))
            throw new ArgumentException("Некорректные настройки.");
        storage.SaveSettings(value);
        Current = value;
    }
}
