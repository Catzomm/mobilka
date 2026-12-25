using System.Globalization;
using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Models;
using FinancialAnalyzer.Core.Services;

// Точка входа CLI. Проверяем команду, затем используем общие сервисы Core.
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
if (args.Length == 0 || args[0] is not ("import" or "list" or "summary" or "add"))
{
    Console.Error.WriteLine("Неизвестная или отсутствующая команда.");
    return 1;
}

try
{
    using var storage = new JsonStorageService(Environment.GetEnvironmentVariable("FINANCIAL_ANALYZER_DATA_DIR"));
    var app = new FinanceSession(storage);
    switch (args)
    {
        case ["import", var path]:
            var result = app.Import.Import(path);
            Console.WriteLine($"Прочитано: {result.TotalCount}, импортировано: {result.ImportedCount}, дубликатов: {result.DuplicateCount}, пропущено: {result.SkippedCount}, ошибок: {result.Errors.Count}");
            foreach (var error in result.Errors) Console.WriteLine(error);
            return result.Errors.Count > 0 ? 2 : 0;
        case ["list"]:
            foreach (var row in app.Transactions.Items.OrderByDescending(t => t.Date))
            {
                var category = app.Categories.Items.First(c => c.Id == row.CategoryId);
                Console.WriteLine($"{row.Date:dd.MM.yyyy HH:mm} | {category.Name} | {row.Amount:N2} ₽ | {row.Description}");
            }
            break;
        case ["summary"]:
        case ["summary", "--month", _]:
            DateRange period = default;
            if (args.Length == 3)
            {
                if (!DateOnly.TryParseExact(args[2] + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month))
                    throw new ArgumentException("Укажите месяц в формате ГГГГ-ММ.");
                period = DateRange.Month(month);
            }
            var summary = app.Analytics.Summarize(app.Transactions.Items, period);
            Console.WriteLine($"Доходы: {summary.TotalIncome:N2} ₽\nРасходы: {summary.TotalExpenses:N2} ₽\nРазница: {summary.NetIncome:N2} ₽\nВ среднем в день: {summary.AverageDailyExpenses:N2} ₽\nОпераций: {summary.TransactionCount}");
            break;
        default:
            if (args[0] != "add") throw new ArgumentException("Неизвестная команда или неверный набор параметров.");
            var options = ParseOptions(args.Skip(1).ToArray());
            var type = options.GetValueOrDefault("--type")?.ToLowerInvariant() switch
            {
                "income" => TransactionType.Income,
                "expense" => TransactionType.Expense,
                "transfer" => TransactionType.Transfer,
                _ => throw new ArgumentException("Выберите тип income, expense или transfer.")
            };
            var amountText = options.GetValueOrDefault("--amount")?.Replace(',', '.');
            if (!decimal.TryParse(amountText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
                throw new ArgumentException("Укажите сумму, например 500.50.");
            var name = options.GetValueOrDefault("--category");
            var selected = app.Categories.Items.FirstOrDefault(c => c.Type == type && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("Укажите существующую категорию выбранного типа.");
            app.Transactions.Add(new Transaction
            {
                Type = type, Amount = amount, CategoryId = selected.Id, Date = DateTime.Now,
                Description = options.GetValueOrDefault("--description", ""), Source = TransactionSource.Manual
            });
            Console.WriteLine("Операция добавлена.");
            break;
    }
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or CsvHelper.CsvHelperException)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    return 1;
}

// Разбирает пары аргументов команды add и отклоняет повторяющиеся ключи.
static Dictionary<string, string> ParseOptions(string[] arguments)
{
    Dictionary<string, string> result = [];
    for (var i = 0; i < arguments.Length; i += 2)
    {
        var key = arguments[i];
        if (key is not ("--type" or "--amount" or "--category" or "--description") || i + 1 >= arguments.Length
            || arguments[i + 1].StartsWith("--", StringComparison.Ordinal) || !result.TryAdd(key, arguments[i + 1]))
            throw new ArgumentException($"Неверный параметр {key}.");
    }
    return result;
}
