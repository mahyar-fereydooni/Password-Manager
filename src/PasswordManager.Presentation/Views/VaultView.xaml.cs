using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PasswordManager.Presentation.ViewModels;

namespace PasswordManager.Presentation.Views;

public partial class VaultView : UserControl
{
    public VaultView() => InitializeComponent();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not VaultViewModel vm) return;

        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.C)
        {
            if (vm.CopyPasswordCommand.CanExecute(null)) vm.CopyPasswordCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.U)
        {
            if (vm.CopyUsernameCommand.CanExecute(null)) vm.CopyUsernameCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C && e.OriginalSource is not TextBox)
        {
            if (vm.CopyPasswordCommand.CanExecute(null))
            {
                vm.CopyPasswordCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N)
        {
            if (vm.AddCommand.CanExecute(null)) vm.AddCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.F2)
        {
            if (vm.EditCommand.CanExecute(null)) vm.EditCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Escape)
        {
            if (vm.Editor.IsOpen)
            {
                if (vm.CancelEditCommand.CanExecute(null)) vm.CancelEditCommand.Execute(null);
                e.Handled = true;
            }
            else if (vm.IsPasswordRevealed)
            {
                vm.HidePasswordCommand.Execute(null);
                e.Handled = true;
            }
            else if (SearchBox.IsKeyboardFocusWithin && vm.HasSearchText)
            {
                vm.ClearSearchCommand.Execute(null);
                e.Handled = true;
            }
        }
    }
}
