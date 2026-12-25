using CommunityToolkit.Mvvm.ComponentModel;
using FinancialAnalyzer.Core.Enums;
using FinancialAnalyzer.Core.Models;

namespace FinancialAnalyzer.App.ViewModels;

public partial class TransactionEditor : ViewModelBase
{
    private readonly IReadOnlyList<Category> _categories;
    public Transaction? Original { get; }
    public Option<TransactionType>[] Types => Labels.Types;
    public string Title => Original is null ? "Добавить операцию" : "Изменить операцию";

    [ObservableProperty] private Option<TransactionType> _type;
    [ObservableProperty] private IReadOnlyList<Category> _categoriesForType = [];
    [ObservableProperty] private Category? _category;
    [ObservableProperty] private DateTimeOffset? _date;
    [ObservableProperty] private string _amount;
    [ObservableProperty] private string _description;

    // Заполняет форму новой операции или копирует значения существующей.
    public TransactionEditor(IReadOnlyList<Category> categories, Transaction? original)
    {
        _categories = categories;
        Original = original;
        _type = Types.First(o => o.Value == (original?.Type ?? TransactionType.Expense));
        _date = original is null ? DateTimeOffset.Now : new DateTimeOffset(original.Date);
        _amount = original?.Amount.ToString("0.##") ?? "";
        _description = original?.Description ?? "";
        UpdateCategories();
        Category = CategoriesForType.FirstOrDefault(c => c.Id == original?.CategoryId) ?? Category;
    }

    // Обновляет доступные категории после выбора типа операции.
    partial void OnTypeChanged(Option<TransactionType> value) => UpdateCategories();

    // Оставляет категории выбранного типа и подбирает допустимое значение.
    private void UpdateCategories()
    {
        if (Type is null) return;
        CategoriesForType = _categories.Where(c => c.Type == Type.Value).ToArray();
        Category = CategoriesForType.FirstOrDefault(c => c.Id == Category?.Id) ?? CategoriesForType.LastOrDefault(c => c.IsStandard);
    }
}

public partial class CategoryEditor : ViewModelBase
{
    public Category? Original { get; }
    public TransactionType Type { get; }
    public string Title => Original is null ? "Создать категорию" : "Изменить категорию";
    public string TypeLabel => Labels.Type(Type);
    public string[] Palette { get; } = ["#7976EC", "#268C7F", "#B46180", "#377FB7", "#9B762D", "#55774F", "#A76CCE"];
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _color;
    [ObservableProperty] private string? _selectedColor;

    // Заполняет форму категории именем, цветом и типом.
    public CategoryEditor(TransactionType type, Category? original)
    {
        Type = type;
        Original = original;
        _name = original?.Name ?? "";
        _color = original?.Color ?? Palette[0];
        _selectedColor = Palette.Contains(_color) ? _color : null;
    }

    // Копирует выбранный цвет из палитры в поле формы.
    partial void OnSelectedColorChanged(string? value)
    {
        if (value is not null) Color = value;
    }
}
