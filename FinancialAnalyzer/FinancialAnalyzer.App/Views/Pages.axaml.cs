using Avalonia.Controls;

namespace FinancialAnalyzer.App.Views;

public sealed partial class OverviewView : UserControl
{
    // Загружает разметку обзора с показателями и диаграммами.
    public OverviewView() => InitializeComponent();
}

public sealed partial class TransactionsView : UserControl
{
    // Загружает разметку таблицы операций и фильтров.
    public TransactionsView() => InitializeComponent();

    // Переводит фокус на поле поиска операций.
    public void FocusSearch() => SearchBox.Focus();
}

public sealed partial class CategoriesView : UserControl
{
    // Загружает разметку списка категорий.
    public CategoriesView() => InitializeComponent();
}

public sealed partial class ImportView : UserControl
{
    // Загружает разметку выбора CSV и результатов импорта.
    public ImportView() => InitializeComponent();
}

public sealed partial class SettingsView : UserControl
{
    // Загружает разметку настроек темы, импорта и резервных копий.
    public SettingsView() => InitializeComponent();
}
