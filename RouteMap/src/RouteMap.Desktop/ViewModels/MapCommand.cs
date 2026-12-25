using System.Windows.Input;

namespace RouteMap.Desktop.ViewModels;

// Avalonia передаёт CommandParameter в Execute при нажатии кнопки.
internal sealed class MapCommand(Action<object?> execute) : ICommand
{
    // Разрешает команду. Доступность кнопок определяется состоянием окна.
    public bool CanExecute(object? parameter) => true;
    // Запускает действие, переданное команде при создании.
    public void Execute(object? parameter) => execute(parameter);

    // Доступность кнопок обновляется через привязку IsIdle.
    public event EventHandler? CanExecuteChanged { add { } remove { } }
}
