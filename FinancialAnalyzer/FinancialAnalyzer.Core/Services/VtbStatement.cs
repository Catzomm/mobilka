using System.Globalization;
using FinancialAnalyzer.Core.Enums;

namespace FinancialAnalyzer.Core.Services;

internal static class VtbStatement
{
    public static readonly string[] Columns =
    [
        "Дата и время операции", "Списание/Зачисление", "Сумма в валюте счёта", "Валюта счёта",
        "Наименование операции", "Тип операции", "Категория", "Статус операции"
    ];

    internal sealed record Row(DateTime Date, decimal Amount, TransactionType Type,
        string Description, string BankCategory, bool IsRefund, bool IsPersonTransfer);

    // Разбирает строку ВТБ и определяет сумму, направление, перевод или возврат.
    public static Row Read(Func<string, string> field)
    {
        var culture = CultureInfo.GetCultureInfo("ru-RU");
        if (!DateTime.TryParseExact(field("Дата и время операции"), "dd.MM.yyyy HH:mm",
            culture, DateTimeStyles.None, out var date))
            throw new FormatException("Ожидается дата операции ДД.ММ.ГГГГ ЧЧ:ММ.");
        if (!field("Валюта счёта").Equals("RUB", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("В выписке ВТБ нужна сумма в рублёвой валюте счёта.");
        if (!decimal.TryParse(field("Сумма в валюте счёта"), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            culture, out var signedAmount) || signedAmount == 0)
            throw new FormatException("Некорректная сумма в валюте счёта.");

        var type = field("Списание/Зачисление") switch
        {
            "Списание" when signedAmount < 0 => TransactionType.Expense,
            "Зачисление" when signedAmount > 0 => TransactionType.Income,
            _ => throw new FormatException("Знак суммы не соответствует списанию или зачислению.")
        };
        var kind = field("Тип операции");
        var category = field("Категория");
        var description = field("Наименование операции");
        var isRefund = kind == "Возврат средств" && type == TransactionType.Income;
        var isOwnTransfer = kind == "Между своими счетами" || category == "Между счетами";
        var isPersonTransfer = !isOwnTransfer && (category is "Переводы людям" or "Входящие переводы" ||
            kind is "Исходящий перевод СБП" or "Входящий перевод СБП" or "По номеру телефона от клиента ВТБ"
                or "По номеру телефона клиенту ВТБ" or "Переводы через СБП");

        if (isRefund) type = TransactionType.Expense;
        else if (isOwnTransfer) type = TransactionType.Transfer;
        else if (isPersonTransfer)
            category = type == TransactionType.Expense ? "Перевод человеку" : "Входящий перевод";

        // Колонка «Кешбэк» показывает начисление. Доходом считается отдельная проведённая операция.
        return new(date, Math.Abs(signedAmount), type, description, category, isRefund, isPersonTransfer);
    }
}
