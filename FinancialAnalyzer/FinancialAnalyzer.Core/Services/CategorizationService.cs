using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

public sealed class CategorizationService(CategoryService categories)
{
    private static readonly Dictionary<string, string> BankCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Супермаркеты"] = "Продукты", ["Кафе и рестораны"] = "Кафе и рестораны",
        ["Такси"] = "Транспорт", ["Общественный транспорт"] = "Транспорт",
        ["Услуги связи"] = "Связь и интернет", ["Цифровой контент"] = "Подписки и сервисы",
        ["Аптеки"] = "Здоровье", ["Бытовые услуги"] = "Дом и быт", ["Одежда и обувь"] = "Одежда",
        ["Маркетплейсы"] = "Покупки", ["Электроника"] = "Покупки",
        ["Зарплата"] = "Заработная плата", ["Кешбэк"] = "Кешбэк",
        ["Перевод человеку"] = "Переводы людям", ["Входящий перевод"] = "Входящие переводы"
    };

    private static readonly Dictionary<string, string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["магазин"] = "Продукты", ["супермаркет"] = "Продукты", ["кафе"] = "Кафе и рестораны",
        ["такси"] = "Транспорт", ["метро"] = "Транспорт", ["интернет"] = "Связь и интернет",
        ["подписка"] = "Подписки и сервисы", ["аптека"] = "Здоровье", ["кино"] = "Развлечения",
        ["зарплат"] = "Заработная плата", ["стипенди"] = "Стипендия", ["кешбэк"] = "Кешбэк"
    };

    // Ищет категорию по названию банка, ключевым словам или значению по умолчанию.
    public Category Find(TransactionType type, string bankCategory, string description)
    {
        if (FindByBank(type, bankCategory) is { } category) return category;
        foreach (var (keyword, match) in Keywords)
            if (description.Contains(keyword, StringComparison.OrdinalIgnoreCase) && FindByName(type, match) is { } found)
                return found;
        return categories.Default(type);
    }

    // Преобразует банковское название в категорию приложения.
    public Category? FindByBank(TransactionType type, string category) =>
        FindByName(type, BankCategories.GetValueOrDefault(category, category));

    // Ищет категорию с таким названием и подходящим типом.
    private Category? FindByName(TransactionType type, string name) => categories.Items.FirstOrDefault(c => c.Type == type
        && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
}
