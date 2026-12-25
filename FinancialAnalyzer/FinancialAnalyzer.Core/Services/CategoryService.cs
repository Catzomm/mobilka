using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Interfaces;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.Core.Services;

public sealed class CategoryService(IStorageService storage, IEnumerable<Category> initial)
{
    private List<Category> _items = initial.ToList();
    public IReadOnlyList<Category> Items => _items.AsReadOnly();
    public event EventHandler? CategoriesChanged;

    // Находит стандартную категорию по умолчанию для типа операции.
    public Category Default(TransactionType type) => _items.First(c => c.IsStandard && c.Type == type &&
        c.Name == (type switch
        {
            TransactionType.Expense => "Прочее",
            TransactionType.Income => "Прочие доходы",
            _ => "Между своими счетами"
        }));

    // Проверяет имя и тип, затем добавляет или изменяет собственную категорию.
    public void Save(Category category)
    {
        category = category with { Name = category.Name.Trim() };
        Validate(category);
        if (_items.Any(c => c.Id != category.Id && c.Type == category.Type
            && string.Equals(c.Name, category.Name, StringComparison.CurrentCultureIgnoreCase)))
            throw new ArgumentException("Такая категория уже существует.");
        var old = _items.Find(c => c.Id == category.Id);
        if (old is not null && (old.IsStandard || old.Type != category.Type))
            throw new ArgumentException("Можно изменить название и цвет собственной категории.");
        Replace(old is null ? [.. _items, category] : _items.Select(c => c.Id == category.Id ? category : c).ToList());
    }

    // При подтверждении переносит связанные операции и удаляет категорию.
    public void Delete(Guid id, TransactionService transactions, bool moveToDefault)
    {
        var category = _items.First(c => c.Id == id);
        if (category.IsStandard) throw new ArgumentException("Стандартную категорию нельзя удалить.");
        if (transactions.Items.Any(t => t.CategoryId == id))
        {
            if (!moveToDefault) throw new ArgumentException("Сначала перенесите связанные операции.");
            var target = Default(category.Type).Id;
            transactions.Replace(transactions.Items.Select(t => t.CategoryId == id
                ? t with { CategoryId = target } : t).ToList());
        }
        Replace(_items.Where(c => c.Id != id).ToList());
    }

    // Записывает список категорий и уведомляет подписчиков.
    internal void Replace(List<Category> items)
    {
        storage.SaveCategories(items);
        _items = items;
        CategoriesChanged?.Invoke(this, EventArgs.Empty);
    }

    // Проверяет название, тип и шестнадцатеричный цвет.
    internal static void Validate(Category category)
    {
        if (string.IsNullOrWhiteSpace(category.Name)) throw new ArgumentException("Введите название категории.");
        if (!Enum.IsDefined(category.Type)) throw new ArgumentException("Выберите тип категории.");
        if (category.Color is not { Length: 7 } || category.Color[0] != '#' || !category.Color.Skip(1).All(Uri.IsHexDigit))
            throw new ArgumentException("Цвет должен быть в формате #RRGGBB.");
    }

    // Формирует набор стандартных категорий с постоянными идентификаторами.
    public static List<Category> Standard()
    {
        List<Category> result = [];
        Add(TransactionType.Expense, ["Продукты", "Кафе и рестораны", "Транспорт", "Развлечения",
            "Подписки и сервисы", "Связь и интернет", "Здоровье", "Одежда", "Покупки", "Дом и быт",
            "Образование", "Переводы людям", "Прочее"]);
        Add(TransactionType.Income, ["Заработная плата", "Стипендия", "Кешбэк", "Подарки", "Входящие переводы", "Прочие доходы"]);
        Add(TransactionType.Transfer, ["Между своими счетами"]);
        return result;

        // Добавляет стандартные категории одного типа и назначает им цвета.
        void Add(TransactionType type, string[] names)
        {
            string[] colors = ["#7976EC", "#268C7F", "#B46180", "#377FB7", "#B88C38", "#55774F", "#A76CCE",
                "#B26049", "#3F999C", "#5570BD", "#87913A", "#C5678E", "#7C879A"];
            foreach (var name in names)
            {
                int index = result.Count + 1;
                // Постоянные ID позволяют восстановить стандартные категории при первом запуске.
                result.Add(new(new Guid(index, 0, 0, new byte[8]), name, type, colors[(index - 1) % colors.Length], true));
            }
        }
    }
}
