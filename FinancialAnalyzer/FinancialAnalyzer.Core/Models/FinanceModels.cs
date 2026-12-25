using FinancialAnalyzer.Core.Enums;

namespace FinancialAnalyzer.Core.Models;

public sealed record Transaction
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime Date { get; init; }
    public decimal Amount { get; init; }
    public string Description { get; init; } = "";
    public TransactionType Type { get; init; }
    public Guid CategoryId { get; init; }
    public TransactionSource Source { get; init; }
    public string? ExternalId { get; init; }
    public string? ImportKey { get; init; }
    public bool IsRefund { get; init; }
}

public sealed record Category(Guid Id, string Name, TransactionType Type, string Color, bool IsStandard = false);
public sealed record AppSettings(AppTheme Theme = AppTheme.System,
    CategorizationMode CategorizationMode = CategorizationMode.Automatic, bool SkipDuplicates = true);
public sealed record FinancialSummary(decimal TotalIncome, decimal TotalExpenses, decimal NetIncome,
    decimal AverageDailyExpenses, int TransactionCount);
public sealed record MonthlyTotals(DateOnly Month, decimal Income, decimal Expenses);
public sealed record CategoryTotal(Guid CategoryId, int Count, decimal Amount);
public sealed record FinanceData(List<Transaction> Transactions, List<Category> Categories, AppSettings Settings);

public sealed class ImportResult
{
    public int TotalCount { get; internal set; }
    public int ImportedCount { get; internal set; }
    public int DuplicateCount { get; internal set; }
    public int SkippedCount { get; internal set; }
    public List<string> Errors { get; } = [];
}

public readonly record struct DateRange(DateOnly? Start, DateOnly? End)
{
    // Проверяет, находится ли дата операции между границами периода.
    public bool Contains(DateTime value)
    {
        var date = DateOnly.FromDateTime(value);
        return (Start is null || date >= Start) && (End is null || date <= End);
    }

    // Возвращает диапазон от первого до последнего дня месяца.
    public static DateRange Month(DateOnly date)
    {
        var first = new DateOnly(date.Year, date.Month, 1);
        return new(first, first.AddMonths(1).AddDays(-1));
    }
}
