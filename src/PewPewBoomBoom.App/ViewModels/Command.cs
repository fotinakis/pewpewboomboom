using System.Windows.Input;

namespace PewPewBoomBoom.App.ViewModels;

public sealed class Command(Action execute) : ICommand
{
    /// <summary>Commands are always available.</summary>
    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => execute();
}
