using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using FinancialAnalyzer.App.ViewModels;
using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Services;

namespace FinancialAnalyzer.App.Views;

public sealed partial class MainWindow : Window, IFileDialogs
{
    private MainViewModel Model => (MainViewModel)DataContext!;
    private static readonly FilePickerFileType CsvType = new("CSV") { Patterns = ["*.csv"] };
    private static readonly FilePickerFileType JsonType = new("JSON") { Patterns = ["*.json"] };

    // Загружает разметку окна.
    public MainWindow() => InitializeComponent();

    // Создаёт ViewModel, подключает тему, горячие клавиши и перетаскивание.
    public MainWindow(FinanceSession app) : this()
    {
        DataContext = new MainViewModel(app, this);
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Theme)) ApplyTheme();
        };
        ApplyTheme();
        AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, HandleDragOver);
        AddHandler(DragDrop.DropEvent, HandleDrop);
    }

    // Применяет светлую, тёмную или системную тему.
    private void ApplyTheme() => RequestedThemeVariant = Model.Theme?.Value switch
    {
        AppTheme.Light => ThemeVariant.Light,
        AppTheme.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };

    // Открывает диалог выбора CSV или резервной копии.
    public async Task<string?> OpenAsync(bool csv)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = csv ? "Выбрать CSV-файл" : "Открыть резервную копию",
            FileTypeFilter = [csv ? CsvType : JsonType]
        });
        return files.Count == 0 ? null : LocalPath(files[0]);
    }

    // Предлагает пользователю путь для записи резервной копии.
    public async Task<string?> SaveBackupAsync()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Сохранить резервную копию", SuggestedFileName = "finance-backup.json",
            DefaultExtension = "json", FileTypeChoices = [JsonType]
        });
        return file is null ? null : LocalPath(file);
    }

    // Извлекает локальный путь из результата диалога.
    private static string LocalPath(IStorageItem item) => item.TryGetLocalPath() ?? throw new IOException("Выберите локальный файл.");

    // Переводит курсор в поле поиска после открытия страницы операций.
    public void FocusSearch() => Dispatcher.UIThread.Post(TransactionsPage.FocusSearch, DispatcherPriority.Background);

    // Проверяет, можно ли принять перетаскиваемый файл.
    private void HandleDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = Model.CanUsePage && CsvPath(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    // Передаёт путь к перетащенному CSV во ViewModel.
    private void HandleDrop(object? sender, DragEventArgs e)
    {
        if (Model.CanUsePage && CsvPath(e) is { } path) Model.ChooseCsv(path);
        e.Handled = true;
    }

    // Находит среди перетаскиваемых файлов локальный CSV.
    private static string? CsvPath(DragEventArgs e) => e.DataTransfer.TryGetFiles()?
        .OfType<IStorageFile>().Select(file => file.TryGetLocalPath())
        .FirstOrDefault(path => string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase));

    // Вызывает команду по горячей клавише и закрывает формы по Escape.
    private void HandleKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Model.HasDialog)
        {
            Model.CloseDialogCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (!Model.CanUsePage) return;

        bool modifier = (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0;
        System.Windows.Input.ICommand? command = (modifier, e.Key) switch
        {
            (true, Key.N) => Model.AddTransactionCommand,
            (true, Key.O) => Model.PickCsvCommand,
            (true, Key.F) => Model.SearchCommand,
            (true, Key.S) => Model.SaveCommand,
            (false, Key.Delete) when Model.IsTransactions && e.Source is not TextBox => Model.DeleteTransactionCommand,
            _ => null
        };
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }
}
