using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Models;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace FinancialAnalyzer.App.ViewModels;

public sealed record TransactionRow(Transaction Item, string Category)
{
    public string Date => Item.Date.ToString("dd.MM.yyyy HH:mm");
    public string Description => Item.Description.Length == 0 ? "—" : Item.Description;
    public string Type => Item.IsRefund ? "Возврат" : Labels.Type(Item.Type);
    public string Source => Item.Source == TransactionSource.Manual ? "Вручную" : "CSV";
    public bool IsIncome => Item.Type == TransactionType.Income || Item.IsRefund;
    public bool IsExpense => Item.Type == TransactionType.Expense && !Item.IsRefund;
    public string Amount => $"{(IsIncome ? "+" : IsExpense ? "−" : "")}{Item.Amount:N2} ₽";
}

public sealed record CategoryRow(Category Item, int Count, decimal Total)
{
    public string Name => Item.Name;
    public IBrush Color => new SolidColorBrush(Avalonia.Media.Color.Parse(Item.Color));
    public string Amount => $"{Total:N2} ₽";
}

public partial class MainViewModel
{
    public string[] Periods { get; } = ["Текущий месяц", "Прошлый месяц", "Последние три месяца", "Текущий год", "Всё время", "Произвольный период"];
    public Option<TransactionType?>[] FilterTypes { get; } = [new(null, "Все типы"), .. Labels.Types.Select(o => new Option<TransactionType?>(o.Value, o.Label))];
    public Option<TransactionType>[] CategoryTypes => Labels.Types;
    public Option<TransactionSort>[] SortOptions { get; } =
        [new(TransactionSort.Newest, "Сначала новые"), new(TransactionSort.Oldest, "Сначала старые"),
         new(TransactionSort.Highest, "Сумма по убыванию"), new(TransactionSort.Lowest, "Сумма по возрастанию")];

    [ObservableProperty] private int _periodIndex;
    [ObservableProperty] private DateTimeOffset? _periodStart = DateTimeOffset.Now.AddDays(-30);
    [ObservableProperty] private DateTimeOffset? _periodEnd = DateTimeOffset.Now;
    [ObservableProperty] private string _overviewQuery = "";
    [ObservableProperty] private Option<Guid?>? _overviewCategory;
    [ObservableProperty] private FinancialSummary _summary = new(0, 0, 0, 0, 0);
    [ObservableProperty] private ISeries[] _monthlySeries = [];
    [ObservableProperty] private ISeries[] _expenseSeries = [];
    [ObservableProperty] private Axis[] _monthAxis = [];
    public Axis[] ValueAxis { get; } =
    [
        new Axis
        {
            Labeler = value => value.ToString("N0", CultureInfo.CurrentCulture),
            LabelsPaint = new SolidColorPaint(SKColor.Parse("#858D9F")),
            SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#567092")) { StrokeThickness = 0.6f }
        }
    ];
    [ObservableProperty] private TransactionRow[] _overviewRows = [];
    [ObservableProperty] private CategoryRow[] _expenseLegend = [];
    public bool HasOverviewFilters => OverviewCategory?.Value is not null || !string.IsNullOrWhiteSpace(OverviewQuery);
    public string OverviewListTitle => HasOverviewFilters ? $"Найдено операций: {Summary.TransactionCount}" : "Последние операции";
    public string OverviewEmptyTitle => HasOverviewFilters ? "Операции не найдены" : "За этот период пока нет операций";
    public bool HasOverviewData => Summary.TransactionCount > 0;
    public bool OverviewIsEmpty => !HasOverviewData;
    public bool HasExpensesChart => ExpenseSeries.Length > 0;
    public bool NoExpensesChart => !HasExpensesChart;
    public bool HasMonthlyChart => MonthlySeries.Length > 0;
    public bool NoMonthlyChart => !HasMonthlyChart;
    public bool CustomPeriod => PeriodIndex == 5;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private Option<TransactionType?> _filterType = new(null, "Все типы");
    [ObservableProperty] private Option<Guid?> _filterCategory = new(null, "Все категории");
    [ObservableProperty] private Option<Guid?>[] _filterCategories = [];
    [ObservableProperty] private DateTimeOffset? _filterStart;
    [ObservableProperty] private DateTimeOffset? _filterEnd;
    [ObservableProperty] private Option<TransactionSort> _sort = new(TransactionSort.Newest, "Сначала новые");
    [ObservableProperty] private ObservableCollection<TransactionRow> _transactionRows = [];
    [ObservableProperty] private TransactionRow? _selectedTransaction;
    public bool NoTransactions => TransactionRows.Count == 0;

    [ObservableProperty] private Option<TransactionType> _categoryType = Labels.Types[1];
    [ObservableProperty] private CategoryRow[] _categoryRows = [];
    [ObservableProperty] private CategoryRow? _selectedCategory;

    // Показывает нужные поля периода и пересчитывает обзор.
    partial void OnPeriodIndexChanged(int value) { OnPropertyChanged(nameof(CustomPeriod)); RefreshOverview(); }
    // Пересчитывает обзор при изменении начала периода.
    partial void OnPeriodStartChanged(DateTimeOffset? value) => RefreshOverview();
    // Пересчитывает обзор при изменении конца периода.
    partial void OnPeriodEndChanged(DateTimeOffset? value) => RefreshOverview();
    // Пересчитывает обзор после изменения поискового запроса.
    partial void OnOverviewQueryChanged(string value) => RefreshOverview();
    // Пересчитывает обзор после выбора категории.
    partial void OnOverviewCategoryChanged(Option<Guid?>? value) => RefreshOverview();
    // Обновляет таблицу операций при изменении поисковой строки.
    partial void OnQueryChanged(string value) => RefreshTransactions();
    // Обновляет таблицу операций при смене типа операции.
    partial void OnFilterTypeChanged(Option<TransactionType?> value) => RefreshTransactions();
    // Обновляет таблицу операций при смене категории.
    partial void OnFilterCategoryChanged(Option<Guid?> value) => RefreshTransactions();
    // Обновляет таблицу операций при смене начальной даты.
    partial void OnFilterStartChanged(DateTimeOffset? value) => RefreshTransactions();
    // Обновляет таблицу операций при смене конечной даты.
    partial void OnFilterEndChanged(DateTimeOffset? value) => RefreshTransactions();
    // Перестраивает таблицу операций по выбранной сортировке.
    partial void OnSortChanged(Option<TransactionSort> value) => RefreshTransactions();
    // Пересчитывает список категорий для выбранного типа.
    partial void OnCategoryTypeChanged(Option<TransactionType> value) => RefreshCategories();
    // Уведомляет интерфейс, что таблица могла стать пустой.
    partial void OnTransactionRowsChanged(ObservableCollection<TransactionRow> value) => OnPropertyChanged(nameof(NoTransactions));

    // Обновляет фильтры, обзор, таблицу операций и список категорий после изменений.
    private void Refresh()
    {
        RefreshCategoryFilters();
        RefreshOverview();
        RefreshTransactions();
        RefreshCategories();
    }

    // Обновляет варианты категорий и сохраняет текущий выбор, если он ещё доступен.
    private void RefreshCategoryFilters()
    {
        Option<Guid?>[] options = [new(null, "Все категории"), .. _app.Categories.Items
            .OrderBy(c => c.Name).Select(c => new Option<Guid?>(c.Id, c.Name))];
        if (FilterCategories.SequenceEqual(options)) return;

        var selected = FilterCategory?.Value;
        var overviewSelected = OverviewCategory?.Value;
        FilterCategories = options;
        FilterCategory = options.FirstOrDefault(c => c.Value == selected) ?? options[0];
        OverviewCategory = options.FirstOrDefault(c => c.Value == overviewSelected) ?? options[0];
    }

    // Очищает поиск и категорию на обзоре, сохраняя выбранный период.
    [RelayCommand]
    private void ResetOverviewFilters()
    {
        OverviewQuery = "";
        OverviewCategory = FilterCategories[0];
    }

    // Возвращает фильтры и сортировку страницы операций к исходным значениям.
    [RelayCommand]
    private void ResetFilters()
    {
        Query = "";
        FilterType = FilterTypes[0];
        FilterCategory = FilterCategories[0];
        FilterStart = null;
        FilterEnd = null;
        Sort = SortOptions[0];
    }

    // Получает отфильтрованные операции и готовит строки для таблицы.
    private void RefreshTransactions()
    {
        var previous = SelectedTransaction?.Item.Id;
        var range = new DateRange(Day(FilterStart), Day(FilterEnd));
        var labels = _app.Categories.Items.ToDictionary(c => c.Id, c => c.Name);
        var rows = _app.Transactions.Search(Query, FilterType?.Value, FilterCategory?.Value, range,
            Sort?.Value ?? TransactionSort.Newest).Select(t => new TransactionRow(t, labels.GetValueOrDefault(t.CategoryId, "—")));
        TransactionRows = new ObservableCollection<TransactionRow>(rows);
        SelectedTransaction = TransactionRows.FirstOrDefault(r => r.Item.Id == previous);
    }

    // Собирает категории выбранного типа и их итоги.
    private void RefreshCategories()
    {
        var previous = SelectedCategory?.Item.Id;
        var totals = _app.Analytics.ByCategory(_app.Transactions.Items).ToDictionary(t => t.CategoryId);
        CategoryRows = _app.Categories.Items.Where(c => c.Type == CategoryType?.Value)
            .Select(c => new CategoryRow(c, totals.GetValueOrDefault(c.Id)?.Count ?? 0,
                totals.GetValueOrDefault(c.Id)?.Amount ?? 0)).ToArray();
        SelectedCategory = CategoryRows.FirstOrDefault(r => r.Item.Id == previous);
    }

    // Фильтрует операции и собирает показатели, список и данные графиков.
    private void RefreshOverview()
    {
        var period = OverviewRange();
        var items = _app.Transactions.Search(OverviewQuery, null, OverviewCategory?.Value, period, TransactionSort.Newest).ToArray();
        var labels = _app.Categories.Items.ToDictionary(c => c.Id);
        Summary = _app.Analytics.Summarize(items, period);
        var displayed = HasOverviewFilters ? items.AsEnumerable() : items.Take(5);
        OverviewRows = displayed
            .Select(t => new TransactionRow(t, labels.GetValueOrDefault(t.CategoryId)?.Name ?? "—")).ToArray();
        var months = _app.Analytics.ByMonth(items);
        MonthAxis = [new Axis
        {
            Labels = months.Select(m => m.Month.ToString("MMM yy", CultureInfo.CurrentCulture)).ToArray(),
            LabelsPaint = new SolidColorPaint(SKColor.Parse("#858D9F"))
        }];
        MonthlySeries = months.Count == 0 ? [] :
        [
            new ColumnSeries<decimal> { Name = "Доходы", Values = months.Select(m => m.Income).ToArray(),
                Fill = new SolidColorPaint(SKColor.Parse("#3978EC")) },
            new ColumnSeries<decimal> { Name = "Расходы", Values = months.Select(m => m.Expenses).ToArray(),
                Fill = new SolidColorPaint(SKColor.Parse("#8A9BB8")) }
        ];

        ExpenseLegend = _app.Analytics.ByCategory(items.Where(t => t.Type == TransactionType.Expense))
            .Where(total => total.Amount > 0 && labels.ContainsKey(total.CategoryId))
            .Select(total => new CategoryRow(labels[total.CategoryId], total.Count, total.Amount)).ToArray();
        ExpenseSeries = ExpenseLegend.Select(row => (ISeries)new PieSeries<decimal>
        {
            Name = row.Name, Values = [row.Total], InnerRadius = 45,
            Fill = new SolidColorPaint(SKColor.Parse(row.Item.Color))
        }).ToArray();
        OnPropertyChanged(nameof(HasOverviewData));
        OnPropertyChanged(nameof(OverviewIsEmpty));
        OnPropertyChanged(nameof(HasExpensesChart));
        OnPropertyChanged(nameof(NoExpensesChart));
        OnPropertyChanged(nameof(HasMonthlyChart));
        OnPropertyChanged(nameof(NoMonthlyChart));
        OnPropertyChanged(nameof(HasOverviewFilters));
        OnPropertyChanged(nameof(OverviewListTitle));
        OnPropertyChanged(nameof(OverviewEmptyTitle));
    }

    // Преобразует выбранный период в начальную и конечную дату.
    private DateRange OverviewRange()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var month = DateRange.Month(today);
        return PeriodIndex switch
        {
            0 => month,
            1 => DateRange.Month(today.AddMonths(-1)),
            2 => new(month.Start!.Value.AddMonths(-2), month.End),
            3 => new(new DateOnly(today.Year, 1, 1), new DateOnly(today.Year, 12, 31)),
            5 => new(Day(PeriodStart), Day(PeriodEnd)),
            _ => default
        };
    }

    // Извлекает календарную дату из значения элемента выбора даты.
    private static DateOnly? Day(DateTimeOffset? value) => value is { } date ? DateOnly.FromDateTime(date.Date) : null;
}
