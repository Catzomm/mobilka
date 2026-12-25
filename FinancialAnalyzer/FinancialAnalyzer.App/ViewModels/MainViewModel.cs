using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Models;
using FinancialAnalyzer.Core.Services;

namespace FinancialAnalyzer.App.ViewModels;

public interface IFileDialogs
{
    // Возвращает путь к выбранному CSV или резервному JSON.
    Task<string?> OpenAsync(bool csv);

    // Возвращает путь для создания резервной копии.
    Task<string?> SaveBackupAsync();

    // Ставит курсор в поле поиска операций.
    void FocusSearch();
}

public partial class MainViewModel : ViewModelBase
{
    private readonly FinanceSession _app;
    private readonly IFileDialogs _files;
    private Action? _confirmedAction;

    public string[] Pages { get; } = ["Обзор", "Операции", "Категории", "Импорт CSV", "Настройки"];
    [ObservableProperty] private string _page = "Обзор";
    [ObservableProperty] private string _status = "Данные сохраняются на этом компьютере";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanUsePage))] private bool _busy;
    [ObservableProperty] private TransactionEditor? _transactionEditor;
    [ObservableProperty] private CategoryEditor? _categoryEditor;
    [ObservableProperty] private string? _confirmation;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasDialogError))] private string _dialogError = "";

    public bool IsOverview => Page == "Обзор";
    public bool IsTransactions => Page == "Операции";
    public bool IsCategories => Page == "Категории";
    public bool IsImport => Page == "Импорт CSV";
    public bool IsSettings => Page == "Настройки";
    public bool IsEditingTransaction => TransactionEditor is not null;
    public bool IsEditingCategory => CategoryEditor is not null;
    public bool IsConfirming => Confirmation is not null;
    public bool CanUsePage => !Busy && !HasDialog;
    public bool HasDialogError => DialogError.Length > 0;
    public bool HasDialog => IsEditingTransaction || IsEditingCategory || IsConfirming;

    [ObservableProperty] private string? _importPath;
    [ObservableProperty] private ImportResult? _lastImport;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImportError))]
    private string? _importError;
    public bool HasImportError => !string.IsNullOrEmpty(ImportError);
    public bool HasImportResult => LastImport is not null;
    public string ImportFileName => ImportPath is null ? "Файл не выбран" : Path.GetFileName(ImportPath);

    public Option<AppTheme>[] Themes { get; } = [new(AppTheme.Light, "Светлая"), new(AppTheme.Dark, "Тёмная"), new(AppTheme.System, "Системная")];
    public Option<CategorizationMode>[] Modes { get; } = [new(CategorizationMode.Automatic, "Автоматический"), new(CategorizationMode.Manual, "Ручной")];
    [ObservableProperty] private Option<AppTheme> _theme;
    [ObservableProperty] private Option<CategorizationMode> _mode;
    [ObservableProperty] private bool _skipDuplicates;
    private bool _updatingSettings;

    // Читает настройки и подписывается на изменения операций и категорий.
    public MainViewModel(FinanceSession app, IFileDialogs files)
    {
        _app = app;
        _files = files;
        _theme = Themes.First(t => t.Value == app.Settings.Current.Theme);
        _mode = Modes.First(m => m.Value == app.Settings.Current.CategorizationMode);
        _skipDuplicates = app.Settings.Current.SkipDuplicates;
        _app.Transactions.TransactionsChanged += (_, _) => Refresh();
        _app.Categories.CategoriesChanged += (_, _) => Refresh();
        Refresh();
    }

    // Уведомляет разметку, какой раздел теперь нужно показать.
    partial void OnPageChanged(string value)
    {
        OnPropertyChanged(nameof(IsOverview));
        OnPropertyChanged(nameof(IsTransactions));
        OnPropertyChanged(nameof(IsCategories));
        OnPropertyChanged(nameof(IsImport));
        OnPropertyChanged(nameof(IsSettings));
    }

    // Обновляет видимость формы операции.
    partial void OnTransactionEditorChanged(TransactionEditor? value) => DialogChanged(nameof(IsEditingTransaction));
    // Обновляет видимость формы категории.
    partial void OnCategoryEditorChanged(CategoryEditor? value) => DialogChanged(nameof(IsEditingCategory));
    // Обновляет видимость окна подтверждения.
    partial void OnConfirmationChanged(string? value) => DialogChanged(nameof(IsConfirming));
    // Обновляет имя CSV, которое отображается на странице импорта.
    partial void OnImportPathChanged(string? value) => OnPropertyChanged(nameof(ImportFileName));
    // Показывает или скрывает результаты импорта.
    partial void OnLastImportChanged(ImportResult? value) => OnPropertyChanged(nameof(HasImportResult));
    // Обновляет видимость форм и доступность основного окна.
    private void DialogChanged(string name)
    {
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(HasDialog));
        OnPropertyChanged(nameof(CanUsePage));
    }

    // Переключает страницу, если она входит в список разделов.
    [RelayCommand]
    private void Navigate(string? page)
    {
        if (page is not null && Pages.Contains(page)) Page = page;
    }

    // Открывает пустую форму для новой операции.
    [RelayCommand]
    private void AddTransaction()
    {
        CloseDialog();
        TransactionEditor = new(_app.Categories.Items, null);
    }

    // Открывает форму с данными выбранной операции.
    [RelayCommand]
    private void EditTransaction()
    {
        if (SelectedTransaction is not { } row) { Status = "Выберите операцию в таблице."; return; }
        CloseDialog();
        TransactionEditor = new(_app.Categories.Items, row.Item);
    }

    // Проверяет поля формы и добавляет или изменяет операцию.
    [RelayCommand]
    private void SaveTransaction()
    {
        if (TransactionEditor is not { } editor) return;
        InDialog(() =>
        {
            if (editor.Date is not { } date) throw new ArgumentException("Укажите дату.");
            if (editor.Category is not { } category || editor.Type is null || category.Type != editor.Type.Value)
                throw new ArgumentException("Выберите подходящую категорию.");
            if (!decimal.TryParse(editor.Amount?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
                throw new ArgumentException("Введите сумму, например 500,50.");
            var original = editor.Original;
            var operationDate = date.Date + (original?.Date.TimeOfDay ?? DateTime.Now.TimeOfDay);
            var item = (original ?? new Transaction { Source = TransactionSource.Manual }) with
            {
                Date = operationDate,
                Amount = amount, Description = editor.Description?.Trim() ?? "", Type = editor.Type.Value,
                CategoryId = category.Id, IsRefund = original?.IsRefund == true && editor.Type.Value == TransactionType.Expense
            };
            if (original is null) _app.Transactions.Add(item);
            else _app.Transactions.Edit(item);
            Status = "Операция сохранена";
            CloseDialog();
        });
    }

    // Запрашивает подтверждение перед удалением выбранной операции.
    [RelayCommand]
    private void DeleteTransaction()
    {
        if (SelectedTransaction is not { } row) return;
        Ask("Удалить выбранную операцию?", () =>
        {
            _app.Transactions.Delete(row.Item.Id);
            Status = "Операция удалена";
        });
    }

    // Открывает форму создания категории выбранного типа.
    [RelayCommand]
    private void AddCategory()
    {
        CloseDialog();
        CategoryEditor = new(CategoryType.Value, null);
    }

    // Открывает редактор для выбранной собственной категории.
    [RelayCommand]
    private void EditCategory()
    {
        if (SelectedCategory is not { } row || row.Item.IsStandard)
        { Status = "Выберите собственную категорию."; return; }
        CloseDialog();
        CategoryEditor = new(row.Item.Type, row.Item);
    }

    // Передаёт заполненную форму категории в сервис.
    [RelayCommand]
    private void SaveCategory()
    {
        if (CategoryEditor is not { } editor) return;
        InDialog(() =>
        {
            _app.Categories.Save(new(editor.Original?.Id ?? Guid.NewGuid(), editor.Name ?? "", editor.Type, editor.Color ?? ""));
            Status = "Категория сохранена";
            CloseDialog();
        });
    }

    // Запрашивает подтверждение удаления и при необходимости переноса операций.
    [RelayCommand]
    private void DeleteCategory()
    {
        if (SelectedCategory is not { } row || row.Item.IsStandard)
        { Status = "Выберите собственную категорию."; return; }
        var fallback = _app.Categories.Default(row.Item.Type).Name;
        Ask(row.Count > 0
            ? $"Удалить категорию «{row.Item.Name}» и перенести её операции в «{fallback}»?"
            : $"Удалить категорию «{row.Item.Name}»?", () =>
        {
            _app.Categories.Delete(row.Item.Id, _app.Transactions, moveToDefault: true);
            Status = "Категория удалена";
        });
    }

    // Открывает страницу импорта и системный диалог выбора CSV.
    [RelayCommand]
    private async Task PickCsvAsync()
    {
        Page = "Импорт CSV";
        await WithFileAsync(async () =>
        {
            if (await _files.OpenAsync(csv: true) is { } path) ChooseCsv(path);
        }, message => ImportError = message);
    }

    // Запоминает выбранный файл и очищает предыдущий результат.
    public void ChooseCsv(string path)
    {
        if (!Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            ImportError = "Выберите файл с расширением .csv.";
            return;
        }
        Page = "Импорт CSV";
        ImportPath = path;
        LastImport = null;
        ImportError = null;
        Status = "Файл выбран. Нажмите «Импортировать».";
    }

    // Передаёт файл импортёру и показывает число операций или ошибку.
    [RelayCommand]
    private void Import()
    {
        LastImport = null;
        if (ImportPath is not { } path)
        {
            ImportError = "Сначала выберите CSV-файл.";
            return;
        }

        ImportError = null;
        try
        {
            var result = _app.Import.Import(path);
            LastImport = result;
            Status = result.ImportedCount == 0 && result.DuplicateCount > 0
                ? $"Новых операций нет. Уже загружено: {result.DuplicateCount}."
                : $"Импортировано операций: {result.ImportedCount}";
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            ImportError = ex.Message;
            Status = "Импорт не выполнен.";
        }
    }

    // Открывает список операций и переводит фокус в поиск.
    [RelayCommand]
    private void Search()
    {
        Page = "Операции";
        _files.FocusSearch();
    }

    // Отправляет список операций на запись по горячей клавише.
    [RelayCommand]
    private void Save() => Try(() => { _app.Save(); Status = "Данные сохранены"; });

    // Сохраняет настройки при смене темы.
    partial void OnThemeChanged(Option<AppTheme> value) => SaveSettings();
    // Сохраняет настройки при смене режима категоризации.
    partial void OnModeChanged(Option<CategorizationMode> value) => SaveSettings();
    // Сохраняет настройку пропуска дубликатов.
    partial void OnSkipDuplicatesChanged(bool value) => SaveSettings();

    // Проверяет выбранные настройки, записывает их и обрабатывает ошибку.
    private void SaveSettings()
    {
        if (_updatingSettings || Theme is null || Mode is null) return;
        try { _app.Settings.Save(new(Theme.Value, Mode.Value, SkipDuplicates)); }
        catch (Exception ex) when (IsUserError(ex))
        {
            Status = $"Не удалось сохранить настройки. {ex.Message}";
            RefreshSettings();
        }
    }

    // Загружает в элементы окна текущие настройки из сервиса.
    private void RefreshSettings()
    {
        _updatingSettings = true;
        var settings = _app.Settings.Current;
        Theme = Themes.First(t => t.Value == settings.Theme);
        Mode = Modes.First(m => m.Value == settings.CategorizationMode);
        SkipDuplicates = settings.SkipDuplicates;
        _updatingSettings = false;
    }

    // Выбирает путь и создаёт резервную копию.
    [RelayCommand]
    private Task BackupAsync() => WithFileAsync(async () =>
    {
        if (await _files.SaveBackupAsync() is not { } path) return;
        _app.Backup(path);
        Status = "Резервная копия сохранена";
    });

    // Выбирает копию и просит подтвердить замену данных.
    [RelayCommand]
    private Task RestoreAsync() => WithFileAsync(async () =>
    {
        if (await _files.OpenAsync(csv: false) is not { } path) return;
        Ask("Заменить операции, категории и настройки данными из резервной копии?", () =>
        {
            _app.Restore(path);
            RefreshSettings();
            Status = "Резервная копия восстановлена";
        });
    });

    // Запрашивает подтверждение очистки и сброса настроек.
    [RelayCommand]
    private void Clear() => Ask("Удалить все операции и собственные категории и сбросить настройки? Это действие нельзя отменить.", () =>
    {
        _app.Clear();
        RefreshSettings();
        Status = "Данные очищены";
    });

    // Открывает диалог с вопросом и запоминает ожидающее действие.
    private void Ask(string question, Action action)
    {
        CloseDialog();
        _confirmedAction = action;
        Confirmation = question;
    }

    // Выполняет подтверждённое действие и закрывает диалог при успехе.
    [RelayCommand]
    private void Confirm()
    {
        var action = _confirmedAction;
        if (action is null) return;
        InDialog(() => { action(); CloseDialog(); });
    }

    // Закрывает активную форму и очищает её состояние.
    [RelayCommand]
    private void CloseDialog()
    {
        TransactionEditor = null;
        CategoryEditor = null;
        Confirmation = null;
        DialogError = "";
        _confirmedAction = null;
    }

    // Выполняет действие формы и показывает ошибку внутри неё.
    private void InDialog(Action action)
    {
        try { action(); } catch (Exception ex) when (IsUserError(ex)) { DialogError = ex.Message; }
    }

    // Выполняет обычное действие и выводит ошибку в строку состояния.
    private void Try(Action action)
    {
        try { action(); } catch (Exception ex) when (IsUserError(ex)) { Status = ex.Message; }
    }

    // На время файловой операции блокирует интерфейс и обрабатывает ошибку.
    private async Task WithFileAsync(Func<Task> action, Action<string>? showError = null)
    {
        if (Busy) return;
        Busy = true;
        try { await action(); }
        catch (Exception ex) when (IsUserError(ex))
        {
            if (showError is null) Status = ex.Message;
            else showError(ex.Message);
        }
        finally { Busy = false; }
    }

    // Определяет исключения, для которых следует показать сообщение.
    private static bool IsUserError(Exception ex) => ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or CsvHelper.CsvHelperException;
}
