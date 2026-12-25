using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

public sealed class AnalyticsService
{
    // Считает общую сводку и средние расходы за день выбранного периода.
    public FinancialSummary Summarize(IEnumerable<Transaction> transactions, DateRange period)
    {
        var items = transactions.Where(t => period.Contains(t.Date)).ToArray();
        decimal income = items.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount);
        decimal expenses = items.Where(t => t.Type == TransactionType.Expense).Sum(ExpenseAmount);
        if (items.Length == 0) return new(0, 0, 0, 0, 0);
        var start = period.Start ?? DateOnly.FromDateTime(items.Min(t => t.Date));
        var end = period.End ?? DateOnly.FromDateTime(items.Max(t => t.Date));
        int days = Math.Max(1, end.DayNumber - start.DayNumber + 1);
        return new(income, expenses, income - expenses, expenses / days, items.Length);
    }

    // Группирует доходы и расходы по месяцам без внутренних переводов.
    public IReadOnlyList<MonthlyTotals> ByMonth(IEnumerable<Transaction> items) => items
        .Where(t => t.Type != TransactionType.Transfer)
        .GroupBy(t => new DateOnly(t.Date.Year, t.Date.Month, 1))
        .OrderBy(g => g.Key)
        .Select(g => new MonthlyTotals(g.Key, g.Where(t => t.Type == TransactionType.Income).Sum(t => t.Amount),
            g.Where(t => t.Type == TransactionType.Expense).Sum(ExpenseAmount)))
        .ToArray();

    // Считает число операций и чистую сумму по каждой категории.
    public IReadOnlyList<CategoryTotal> ByCategory(IEnumerable<Transaction> items) => items
        .GroupBy(t => t.CategoryId)
        .Select(g => new CategoryTotal(g.Key, g.Count(), g.Sum(t => t.Type == TransactionType.Expense ? ExpenseAmount(t) : t.Amount)))
        .OrderByDescending(c => c.Amount)
        .ToArray();

    // Возвращает расход со знаком плюс, а возврат со знаком минус.
    private static decimal ExpenseAmount(Transaction t) => t.IsRefund ? -t.Amount : t.Amount;
}
