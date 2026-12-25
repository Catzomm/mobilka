using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Interfaces;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

public sealed class TransactionService(IStorageService storage, IEnumerable<Transaction> initial)
{
    private List<Transaction> _items = initial.ToList();
    public IReadOnlyList<Transaction> Items => _items.AsReadOnly();
    public event EventHandler? TransactionsChanged;

    // Передаёт одну операцию в общий метод пакетного добавления.
    public void Add(Transaction item) => AddRange([item]);

    // Проверяет и сохраняет несколько операций одной записью списка.
    public void AddRange(IEnumerable<Transaction> items)
    {
        var added = items.ToArray();
        if (added.Length == 0) return;
        foreach (var item in added) Validate(item);
        Replace([.. _items, .. added]);
    }

    // Находит операцию по идентификатору и сохраняет её обновлённую версию.
    public void Edit(Transaction item)
    {
        Validate(item);
        if (!_items.Any(t => t.Id == item.Id)) throw new ArgumentException("Операция не найдена.");
        Replace(_items.Select(t => t.Id == item.Id ? item : t).ToList());
    }

    // Удаляет операцию по идентификатору и сохраняет новый список.
    public void Delete(Guid id) => Replace(_items.Where(t => t.Id != id).ToList());

    // Сохраняет проверенный список и вызывает TransactionsChanged.
    internal void Replace(List<Transaction> items)
    {
        if (items.Select(t => t.Id).Distinct().Count() != items.Count)
            throw new ArgumentException("Идентификаторы операций должны быть уникальны.");
        storage.SaveTransactions(items);
        _items = items;
        TransactionsChanged?.Invoke(this, EventArgs.Empty);
    }

    // Фильтрует операции по описанию, типу, категории и датам, затем сортирует.
    public IEnumerable<Transaction> Search(string? description, TransactionType? type, Guid? category,
        DateRange period, TransactionSort sort)
    {
        var found = _items.Where(t => period.Contains(t.Date)
            && (string.IsNullOrWhiteSpace(description) || t.Description.Contains(description.Trim(), StringComparison.CurrentCultureIgnoreCase))
            && (type is null || t.Type == type)
            && (category is null || t.CategoryId == category));
        return sort switch
        {
            TransactionSort.Oldest => found.OrderBy(t => t.Date),
            TransactionSort.Highest => found.OrderByDescending(t => t.Amount).ThenByDescending(t => t.Date),
            TransactionSort.Lowest => found.OrderBy(t => t.Amount).ThenByDescending(t => t.Date),
            _ => found.OrderByDescending(t => t.Date)
        };
    }

    // Проверяет дату, сумму, категорию и допустимый тип операции.
    internal static void Validate(Transaction item)
    {
        if (item.Amount <= 0) throw new ArgumentException("Сумма должна быть больше нуля.");
        if (item.Date == default) throw new ArgumentException("Укажите корректную дату.");
        if (item.CategoryId == Guid.Empty) throw new ArgumentException("Выберите категорию.");
        if (!Enum.IsDefined(item.Type) || !Enum.IsDefined(item.Source) || item.Description is null
            || (item.IsRefund && item.Type != TransactionType.Expense))
            throw new ArgumentException("Некорректные данные операции.");
    }
}
