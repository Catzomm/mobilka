using System.Globalization;
using System.Text;
using System.Text.Json;
using CsvHelper;
using CsvHelper.Configuration;
using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Interfaces;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

/// Читает CSV и выгрузку операций
public sealed class CsvImportService(TransactionService transactions, CategoryService categories, SettingsService settings) : IImportService
{
    private static readonly string[] Columns = ["Date", "Amount", "Type", "Status", "Description", "BankCategory", "Currency"];
    private readonly CategorizationService _categorization = new(categories);

    // Распознаёт формат CSV, проверяет строки и сохраняет принятые операции пакетом.
    public ImportResult Import(string path)
    {
        var result = new ImportResult();
        using var reader = new StreamReader(path, new UTF8Encoding(false, true));
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture) { Delimiter = ";" });
        if (!csv.Read()) throw new FormatException("CSV-файл пуст.");
        csv.ReadHeader();
        var headers = csv.HeaderRecord ?? [];
        bool isVtb = VtbStatement.Columns.All(column => headers.Contains(column, StringComparer.Ordinal));
        var missing = Columns.Except(headers, StringComparer.Ordinal).ToArray();
        if (!isVtb && missing.Length > 0)
            throw new FormatException("Не удалось распознать заголовки. Выберите CSV-выписку. Оба формата используют разделитель «;».");
        if (headers.Distinct(StringComparer.Ordinal).Count() != headers.Length)
            throw new FormatException("В заголовке CSV есть повторяющиеся названия столбцов.");

        var knownKeys = transactions.Items.Where(t => t.ImportKey is not null).Select(t => t.ImportKey!).ToHashSet(StringComparer.Ordinal);
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        List<Transaction> accepted = [];
        while (csv.Read())
        {
            result.TotalCount++;
            try
            {
                if (csv.Parser.Count != headers.Length) throw new FormatException("Количество полей не совпадает с заголовком.");
                var status = Field(isVtb ? "Статус операции" : "Status").ToLowerInvariant();
                if (status is "declined" or "failed" or "pending" or "операция отклонена")
                {
                    result.SkippedCount++;
                    continue;
                }
                if (status != (isVtb ? "выполнено" : "completed"))
                    throw new FormatException("Неизвестный статус операции.");

                var item = isVtb ? ReadVtbTransaction() : ReadTransaction();
                var fingerprint = JsonSerializer.Serialize(new
                {
                    item.Date, Amount = item.Amount.ToString("G29", CultureInfo.InvariantCulture), item.Description,
                    item.Type, item.IsRefund, BankCategory = Field(isVtb ? "Категория" : "BankCategory")
                });
                // У ВТБ нет ID операции. Добавляем к ключу исходный банковский тип.
                if (isVtb) fingerprint += ":" + JsonSerializer.Serialize(Field("Тип операции"));
                // Номер появления сохраняет две одинаковые реальные операции внутри одной выписки.
                int number = occurrences.GetValueOrDefault(fingerprint) + 1;
                occurrences[fingerprint] = number;
                string key = item.ExternalId is { } id ? "id:" + id : $"{(isVtb ? "vtb" : "row")}:{fingerprint}:{number}";
                if (!knownKeys.Add(key))
                {
                    result.DuplicateCount++;
                    if (settings.Current.SkipDuplicates) continue;
                }
                accepted.Add(item with { ImportKey = key });
            }
            catch (Exception ex) when (ex is CsvHelperException or FormatException)
            {
                result.Errors.Add($"Строка {csv.Parser.Row}: {(ex is CsvHelperException ? "некорректное CSV-поле." : ex.Message)}");
                result.SkippedCount++;
            }
        }

        transactions.AddRange(accepted);
        result.ImportedCount = accepted.Count;
        return result;

        // Читает обязательное поле строки и убирает пробелы по краям.
        string Field(string name) => csv.GetField(name)?.Trim() ?? "";
        // Возвращает значение необязательного поля или пустую строку.
        string Optional(string name) => csv.TryGetField<string>(name, out var value) ? value?.Trim() ?? "" : "";

        // Преобразует разобранную строку ВТБ в операцию с категорией.
        Transaction ReadVtbTransaction()
        {
            var row = VtbStatement.Read(Field);
            var category = row.IsRefund
                ? _categorization.FindByBank(TransactionType.Expense, row.BankCategory) ?? categories.Default(TransactionType.Expense)
                : row.IsPersonTransfer || settings.Current.CategorizationMode == CategorizationMode.Automatic
                    ? _categorization.Find(row.Type, row.BankCategory, row.Description)
                    : categories.Default(row.Type);
            return new Transaction
            {
                Date = row.Date, Amount = row.Amount, Type = row.Type, Description = row.Description,
                CategoryId = category.Id, Source = TransactionSource.CsvImport, IsRefund = row.IsRefund
            };
        }

        // Разбирает дату, сумму, тип и категорию строки учебного CSV.
        Transaction ReadTransaction()
        {
            if (!DateTime.TryParseExact(Field("Date"), ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new FormatException("Ожидается дата ГГГГ-ММ-ДД с необязательным временем.");
            var amountText = Field("Amount");
            if (!Field("Currency").Equals("RUB", StringComparison.OrdinalIgnoreCase))
            {
                amountText = Optional("AccountAmountRub");
                if (string.IsNullOrEmpty(amountText))
                    throw new FormatException("Для валютной операции нужна рублёвая сумма AccountAmountRub.");
            }
            if (!decimal.TryParse(amountText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                throw new FormatException("Сумма должна быть положительной, дробная часть отделяется точкой.");

            var kind = Field("Type").ToLowerInvariant();
            var bankCategory = Field("BankCategory");
            var description = Field("Description");
            var type = kind switch
            {
                "income" or "transfer_in" => TransactionType.Income,
                "expense" or "refund" or "transfer_out" => TransactionType.Expense,
                "transfer_own" => TransactionType.Transfer,
                // Пользователь может отредактировать тип после импорта неопределённой строки.
                "unknown" => TransactionType.Expense,
                _ => throw new FormatException("Неизвестное значение Type. Используйте unknown для неопределённого типа.")
            };
            if (kind == "transfer_out") bankCategory = "Перевод человеку";
            if (kind == "transfer_in") bankCategory = "Входящий перевод";
            var category = kind switch
            {
                "refund" => _categorization.FindByBank(type, bankCategory)
                    ?? throw new FormatException("Для возврата укажите известную категорию исходной покупки."),
                "transfer_out" or "transfer_in" => _categorization.Find(type, bankCategory, description),
                "unknown" => categories.Default(type),
                _ when settings.Current.CategorizationMode == CategorizationMode.Automatic =>
                    _categorization.Find(type, bankCategory, description),
                _ => categories.Default(type)
            };
            var id = Optional("ExternalId");
            return new Transaction
            {
                Date = date, Amount = amount, Description = description, Type = type, CategoryId = category.Id,
                Source = TransactionSource.CsvImport, ExternalId = id.Length == 0 ? null : id, IsRefund = kind == "refund"
            };
        }
    }
}
