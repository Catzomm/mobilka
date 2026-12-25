using CommunityToolkit.Mvvm.ComponentModel;
using FinancialAnalyzer.Core.Enums;

namespace FinancialAnalyzer.App.ViewModels;

public abstract class ViewModelBase : ObservableObject;

public sealed record Option<T>(T Value, string Label)
{
    // Отдаёт подпись варианта для показа в выпадающем списке.
    public override string ToString() => Label;
}

public static class Labels
{
    public static Option<TransactionType>[] Types { get; } =
        [new(TransactionType.Income, "Доход"), new(TransactionType.Expense, "Расход"), new(TransactionType.Transfer, "Перевод")];

    // Возвращает русское название типа операции.
    public static string Type(TransactionType type) => Types.First(option => option.Value == type).Label;
}
